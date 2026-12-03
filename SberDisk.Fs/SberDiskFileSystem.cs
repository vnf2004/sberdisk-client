using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Fsp;
using Fsp.Interop;
using SberDisk.Core.Api;
using FileInfo = Fsp.Interop.FileInfo;
using IoFileAttributes = System.IO.FileAttributes;

namespace SberDisk.Fs;

internal sealed class SberDiskFileSystem : FileSystemBase
{
    private readonly SberDiskShareClient _client;
    private readonly bool _readOnly;
    private readonly string _volumeLabel;
    private readonly object _cacheGate = new();
    private readonly Dictionary<string, DirectoryCache> _dirCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _writeBuffers = new(StringComparer.OrdinalIgnoreCase);

    public SberDiskFileSystem(SberDiskShareClient client, bool readOnly, string? volumeLabel = null)
    {
        _client = client;
        _readOnly = readOnly;
        _volumeLabel = string.IsNullOrWhiteSpace(volumeLabel) ? "SberDisk" : volumeLabel!;
    }

    public override int Init(object host0)
    {
        var host = (FileSystemHost)host0;
        host.SectorSize = 4096;
        host.SectorsPerAllocationUnit = 1;
        host.MaxComponentLength = 255;
        host.FileInfoTimeout = 1000;
        host.CaseSensitiveSearch = false;
        host.CasePreservedNames = true;
        host.UnicodeOnDisk = true;
        host.PersistentAcls = true;
        host.PostCleanupWhenModifiedOnly = true;
        host.FlushAndPurgeOnCleanup = true;
        host.VolumeCreationTime = (ulong)DateTime.UtcNow.ToFileTimeUtc();
        host.VolumeSerialNumber = (uint)Environment.TickCount64;
        return STATUS_SUCCESS;
    }

    public override int GetVolumeInfo(out VolumeInfo volumeInfo)
    {
        volumeInfo = default;
        volumeInfo.TotalSize = 1UL << 40;
        volumeInfo.FreeSize = 1UL << 39;
        volumeInfo.SetVolumeLabel(_volumeLabel);
        return STATUS_SUCCESS;
    }

    public override int GetSecurityByName(
        string fileName,
        out uint fileAttributes,
        ref byte[] securityDescriptor)
    {
        fileAttributes = 0;
        try
        {
            var node = Resolve(fileName);
            if (node is null)
            {
                return STATUS_OBJECT_NAME_NOT_FOUND;
            }

            fileAttributes = node.IsDirectory
                ? (uint)IoFileAttributes.Directory
                : (uint)IoFileAttributes.Archive;
            if (_readOnly)
            {
                fileAttributes |= (uint)IoFileAttributes.ReadOnly;
            }

            // WinFsp passes null when it only wants attributes — do not invent an SD then.
            if (securityDescriptor is not null)
            {
                securityDescriptor = DefaultSecurityDescriptor;
            }

            return STATUS_SUCCESS;
        }
        catch
        {
            return STATUS_OBJECT_NAME_NOT_FOUND;
        }
    }

    public override int GetSecurity(object fileNode, object fileDesc, ref byte[] securityDescriptor)
    {
        securityDescriptor = DefaultSecurityDescriptor;
        return STATUS_SUCCESS;
    }

    public override int Open(
        string fileName,
        uint createOptions,
        uint grantedAccess,
        out object fileNode,
        out object fileDesc,
        out FileInfo fileInfo,
        out string normalizedName)
    {
        fileNode = null!;
        fileDesc = null!;
        fileInfo = default;
        normalizedName = fileName;

        var node = Resolve(fileName);
        if (node is null)
        {
            return STATUS_OBJECT_NAME_NOT_FOUND;
        }

        var handle = new FileHandle(node);
        fileNode = handle;
        fileDesc = handle;
        FillFileInfo(node, out fileInfo);
        normalizedName = node.Path;
        return STATUS_SUCCESS;
    }

    public override int Create(
        string fileName,
        uint createOptions,
        uint grantedAccess,
        uint fileAttributes,
        byte[] securityDescriptor,
        ulong allocationSize,
        out object fileNode,
        out object fileDesc,
        out FileInfo fileInfo,
        out string normalizedName)
    {
        fileNode = null!;
        fileDesc = null!;
        fileInfo = default;
        normalizedName = fileName;

        if (_readOnly)
        {
            return STATUS_MEDIA_WRITE_PROTECTED;
        }

        if ((createOptions & FILE_DIRECTORY_FILE) != 0)
        {
            return STATUS_NOT_SUPPORTED;
        }

        var normalized = NormalizePath(fileName);
        if (Resolve(normalized) is not null)
        {
            return STATUS_OBJECT_NAME_COLLISION;
        }

        var parent = GetParentPath(normalized);
        var name = Path.GetFileName(normalized.Replace('/', '\\'));
        var node = new FsNode
        {
            Path = normalized,
            Name = name,
            IsDirectory = false,
            Length = 0
        };

        lock (_cacheGate)
        {
            _writeBuffers[normalized] = Array.Empty<byte>();
            InvalidateDir(parent);
        }

        var handle = new FileHandle(node) { IsWritable = true };
        fileNode = handle;
        fileDesc = handle;
        FillFileInfo(node, out fileInfo);
        normalizedName = normalized;
        return STATUS_SUCCESS;
    }

    public override int Overwrite(
        object fileNode,
        object fileDesc,
        uint fileAttributes,
        bool replaceFileAttributes,
        ulong allocationSize,
        out FileInfo fileInfo)
    {
        fileInfo = default;
        if (_readOnly)
        {
            return STATUS_MEDIA_WRITE_PROTECTED;
        }

        var handle = (FileHandle)fileNode;
        handle.IsWritable = true;
        lock (_cacheGate)
        {
            _writeBuffers[handle.Node.Path] = Array.Empty<byte>();
            handle.Node.Length = 0;
            handle.Content = null;
        }

        FillFileInfo(handle.Node, out fileInfo);
        return STATUS_SUCCESS;
    }

    public override void Close(object fileNode, object fileDesc)
    {
        // flush handled in Cleanup
    }

    public override void Cleanup(object fileNode, object fileDesc, string fileName, uint flags)
    {
        var handle = (FileHandle)fileNode;

        if ((flags & CleanupDelete) != 0)
        {
            if (_readOnly || handle.Node.IsDirectory || handle.Node.Item is null || handle.Node.Item.Id == 0)
            {
                return;
            }

            try
            {
                _client.DeleteAsync(handle.Node.Item.Id)
                    .ConfigureAwait(false).GetAwaiter().GetResult();
                lock (_cacheGate)
                {
                    _writeBuffers.Remove(handle.Node.Path);
                    InvalidateDir(GetParentPath(handle.Node.Path));
                }
            }
            catch
            {
                // Cleanup cannot return NTSTATUS; Explorer may need refresh if API failed.
            }

            return;
        }

        if (_readOnly || !handle.IsWritable)
        {
            return;
        }

        try
        {
            byte[] data;
            lock (_cacheGate)
            {
                if (!_writeBuffers.TryGetValue(handle.Node.Path, out data!))
                {
                    return;
                }
            }

            var parent = GetParentPath(handle.Node.Path);
            var remoteDir = ToRemoteDirectory(parent);
            using var ms = new MemoryStream(data);
            var session = _client.UploadAsync(handle.Node.Name, data.LongLength, ms, remoteDir)
                .ConfigureAwait(false).GetAwaiter().GetResult();
            if (long.TryParse(session.FileId, out var uploadedId) && uploadedId != 0)
            {
                handle.Node.Item ??= new ShareItem { Name = handle.Node.Name };
                handle.Node.Item.Id = uploadedId;
                handle.Node.Item.Bytes = handle.Node.Length;
            }

            lock (_cacheGate)
            {
                _writeBuffers.Remove(handle.Node.Path);
                InvalidateDir(parent);
            }
        }
        catch
        {
            // Explorer will surface write errors via subsequent operations; keep silent here.
        }
    }

    public override int Read(
        object fileNode,
        object fileDesc,
        IntPtr buffer,
        ulong offset,
        uint length,
        out uint bytesTransferred)
    {
        bytesTransferred = 0;
        var handle = (FileHandle)fileNode;
        if (handle.Node.IsDirectory)
        {
            return STATUS_INVALID_DEVICE_REQUEST;
        }

        EnsureContentLoaded(handle);
        var data = handle.Content ?? Array.Empty<byte>();
        if ((long)offset >= data.LongLength)
        {
            bytesTransferred = 0;
            return STATUS_SUCCESS;
        }

        var remaining = data.LongLength - (long)offset;
        var toCopy = (uint)Math.Min(length, remaining);
        Marshal.Copy(data, (int)offset, buffer, (int)toCopy);
        bytesTransferred = toCopy;
        return STATUS_SUCCESS;
    }

    public override int Write(
        object fileNode,
        object fileDesc,
        IntPtr buffer,
        ulong offset,
        uint length,
        bool writeToEndOfFile,
        bool constrainedIo,
        out uint bytesTransferred,
        out FileInfo fileInfo)
    {
        bytesTransferred = 0;
        fileInfo = default;
        if (_readOnly)
        {
            return STATUS_MEDIA_WRITE_PROTECTED;
        }

        var handle = (FileHandle)fileNode;
        handle.IsWritable = true;

        lock (_cacheGate)
        {
            if (!_writeBuffers.TryGetValue(handle.Node.Path, out var data))
            {
                data = handle.Content ?? Array.Empty<byte>();
            }

            var endOffset = writeToEndOfFile ? (ulong)data.LongLength : offset;
            var required = checked((int)endOffset + (int)length);
            if (data.Length < required)
            {
                Array.Resize(ref data, required);
            }

            var bytes = new byte[length];
            Marshal.Copy(buffer, bytes, 0, (int)length);
            Buffer.BlockCopy(bytes, 0, data, (int)endOffset, (int)length);
            _writeBuffers[handle.Node.Path] = data;
            handle.Content = data;
            handle.Node.Length = data.LongLength;
            bytesTransferred = length;
            FillFileInfo(handle.Node, out fileInfo);
        }

        return STATUS_SUCCESS;
    }

    public override int GetFileInfo(object fileNode, object fileDesc, out FileInfo fileInfo)
    {
        var handle = (FileHandle)fileNode;
        FillFileInfo(handle.Node, out fileInfo);
        return STATUS_SUCCESS;
    }

    public override int SetFileSize(
        object fileNode,
        object fileDesc,
        ulong newSize,
        bool setAllocationSize,
        out FileInfo fileInfo)
    {
        fileInfo = default;
        if (_readOnly)
        {
            return STATUS_MEDIA_WRITE_PROTECTED;
        }

        var handle = (FileHandle)fileNode;
        handle.IsWritable = true;
        lock (_cacheGate)
        {
            if (!_writeBuffers.TryGetValue(handle.Node.Path, out var data))
            {
                data = handle.Content ?? Array.Empty<byte>();
            }

            Array.Resize(ref data, (int)newSize);
            _writeBuffers[handle.Node.Path] = data;
            handle.Content = data;
            handle.Node.Length = (long)newSize;
            FillFileInfo(handle.Node, out fileInfo);
        }

        return STATUS_SUCCESS;
    }

    public override bool ReadDirectoryEntry(
        object fileNode,
        object fileDesc,
        string pattern,
        string marker,
        ref object context,
        out string fileName,
        out FileInfo fileInfo)
    {
        fileName = "";
        fileInfo = default;
        var handle = (FileHandle)fileNode;
        if (!handle.Node.IsDirectory)
        {
            return false;
        }

        if (context is not IEnumerator<FsNode> enumerator)
        {
            var entries = ListChildren(handle.Node.Path).ToList();
            // WinFsp expects . and .. optionally; include them.
            var withDots = new List<FsNode>
            {
                new() { Name = ".", Path = handle.Node.Path, IsDirectory = true },
                new() { Name = "..", Path = GetParentPath(handle.Node.Path), IsDirectory = true }
            };
            withDots.AddRange(entries);

            if (!string.IsNullOrEmpty(marker))
            {
                var idx = withDots.FindIndex(e => string.Equals(e.Name, marker, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    withDots = withDots.Skip(idx + 1).ToList();
                }
            }

            enumerator = withDots.GetEnumerator();
            context = enumerator;
        }

        if (!enumerator.MoveNext())
        {
            return false;
        }

        var current = enumerator.Current;
        fileName = current.Name;
        FillFileInfo(current, out fileInfo);
        return true;
    }

    public override int CanDelete(object fileNode, object fileDesc, string fileName)
    {
        if (_readOnly)
        {
            return STATUS_MEDIA_WRITE_PROTECTED;
        }

        var handle = (FileHandle)fileNode;
        if (handle.Node.IsDirectory)
        {
            return STATUS_NOT_SUPPORTED;
        }

        if (handle.Node.Item is null || handle.Node.Item.Id == 0)
        {
            return STATUS_ACCESS_DENIED;
        }

        return STATUS_SUCCESS;
    }

    public override int Rename(
        object fileNode,
        object fileDesc,
        string fileName,
        string newFileName,
        bool replaceIfExists)
        => STATUS_NOT_SUPPORTED;

    private void EnsureContentLoaded(FileHandle handle)
    {
        if (handle.Content is not null || handle.Node.IsDirectory)
        {
            return;
        }

        lock (_cacheGate)
        {
            if (_writeBuffers.TryGetValue(handle.Node.Path, out var buffered))
            {
                handle.Content = buffered;
                return;
            }
        }

        if (handle.Node.Item is null)
        {
            handle.Content = Array.Empty<byte>();
            return;
        }

        handle.Content = _client.ReadAllBytesAsync(handle.Node.Item).ConfigureAwait(false).GetAwaiter().GetResult();
        handle.Node.Length = handle.Content.LongLength;
    }

    private FsNode? Resolve(string fileName)
    {
        var path = NormalizePath(fileName);
        if (path is "\\" or "/")
        {
            return new FsNode
            {
                Path = "\\",
                Name = "",
                IsDirectory = true
            };
        }

        var parent = GetParentPath(path);
        var name = Path.GetFileName(path.Replace('/', '\\'));
        return ListChildren(parent).FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private IEnumerable<FsNode> ListChildren(string directoryPath)
    {
        var normalized = NormalizePath(directoryPath);
        lock (_cacheGate)
        {
            if (_dirCache.TryGetValue(normalized, out var cached) &&
                DateTime.UtcNow - cached.FetchedAt < TimeSpan.FromSeconds(5))
            {
                return cached.Entries;
            }
        }

        var remote = ToRemoteDirectory(normalized);
        var items = _client.ListAsync(remote).ConfigureAwait(false).GetAwaiter().GetResult();
        var entries = items.Select(i => new FsNode
        {
            Name = i.Name,
            Path = CombinePath(normalized, i.Name),
            IsDirectory = i.IsFolder,
            Length = i.Bytes,
            Item = i
        }).ToList();

        lock (_cacheGate)
        {
            _dirCache[normalized] = new DirectoryCache(entries, DateTime.UtcNow);
        }

        return entries;
    }

    private void InvalidateDir(string directoryPath)
    {
        var normalized = NormalizePath(directoryPath);
        _dirCache.Remove(normalized);
    }

    private static void FillFileInfo(FsNode node, out FileInfo fileInfo)
    {
        fileInfo = default;
        fileInfo.FileAttributes = node.IsDirectory
            ? (uint)IoFileAttributes.Directory
            : (uint)IoFileAttributes.Archive;
        var now = (ulong)DateTime.UtcNow.ToFileTimeUtc();
        fileInfo.CreationTime = now;
        fileInfo.LastAccessTime = now;
        fileInfo.LastWriteTime = now;
        fileInfo.ChangeTime = now;
        fileInfo.FileSize = (ulong)Math.Max(0, node.Length);
        fileInfo.AllocationSize = (fileInfo.FileSize + 4095) / 4096 * 4096;
        fileInfo.IndexNumber = (ulong)(node.Item?.Id ?? node.Path.GetHashCode(StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path is "\\" or "/")
        {
            return "\\";
        }

        path = path.Replace('/', '\\');
        if (!path.StartsWith('\\'))
        {
            path = "\\" + path;
        }

        return path.TrimEnd('\\') is "" ? "\\" : path.TrimEnd('\\');
    }

    private static string GetParentPath(string path)
    {
        path = NormalizePath(path);
        if (path == "\\")
        {
            return "\\";
        }

        var idx = path.LastIndexOf('\\');
        return idx <= 0 ? "\\" : path[..idx];
    }

    private static string CombinePath(string parent, string name)
    {
        parent = NormalizePath(parent);
        return parent == "\\" ? "\\" + name : parent + "\\" + name;
    }

    private static string ToRemoteDirectory(string windowsPath)
        => SberDiskShareClient.NormalizeRemoteDirectory(NormalizePath(windowsPath).Replace('\\', '/'));


    private static readonly byte[] DefaultSecurityDescriptor = CreateDefaultSecurity();

    private static byte[] CreateDefaultSecurity()
    {
        // World FA; ReadOnly enforced via attributes/API, not ACL.
        var sd = new RawSecurityDescriptor("O:BAG:BAD:P(A;;FA;;;WD)");
        var bytes = new byte[sd.BinaryLength];
        sd.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private sealed class FileHandle
    {
        public FileHandle(FsNode node) => Node = node;
        public FsNode Node { get; }
        public byte[]? Content { get; set; }
        public bool IsWritable { get; set; }
    }

    private sealed class FsNode
    {
        public string Path { get; set; } = "\\";
        public string Name { get; set; } = "";
        public bool IsDirectory { get; set; }
        public long Length { get; set; }
        public ShareItem? Item { get; set; }
    }

    private sealed class DirectoryCache
    {
        public DirectoryCache(List<FsNode> entries, DateTime fetchedAt)
        {
            Entries = entries;
            FetchedAt = fetchedAt;
        }

        public List<FsNode> Entries { get; }
        public DateTime FetchedAt { get; }
    }
}
