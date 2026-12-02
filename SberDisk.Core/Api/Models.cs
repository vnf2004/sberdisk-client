using System.Text.Json.Serialization;

namespace SberDisk.Core.Api;

public sealed class ShareMetaResponse
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("link_type")]
    public string? LinkType { get; set; }

    [JsonPropertyName("isPasswordSet")]
    public bool IsPasswordSet { get; set; }

    [JsonPropertyName("expired")]
    public bool Expired { get; set; }

    public bool IsReadOnly
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Mode))
            {
                return true;
            }

            if (Mode.Equals("Full", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (Mode.Contains("Upload", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // View, ViewDownload, etc.
            return true;
        }
    }
}


public sealed class ShareViewResponse
{
    [JsonPropertyName("data")]
    public List<ShareItem> Data { get; set; } = [];

    [JsonPropertyName("file")]
    public ShareItem? File { get; set; }
}

public sealed class ShareItem
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("ext")]
    public string? Ext { get; set; }

    [JsonPropertyName("mimeType")]
    public string? MimeType { get; set; }

    [JsonPropertyName("size")]
    public string? Size { get; set; }

    [JsonPropertyName("bytes")]
    public long Bytes { get; set; }

    [JsonPropertyName("filePath")]
    public string? FilePath { get; set; }

    [JsonPropertyName("isFolder")]
    public bool IsFolder { get; set; }

    [JsonPropertyName("downloadUrl")]
    public string? DownloadUrl { get; set; }

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("uploadAt")]
    public string? UploadAt { get; set; }
}

internal sealed class MultiSessionRequest
{
    [JsonPropertyName("files")]
    public List<UploadFileSpec> Files { get; set; } = [];
}

internal sealed class UploadFileSpec
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("autoRename")]
    public bool AutoRename { get; set; } = true;

    [JsonPropertyName("category")]
    public string Category { get; set; } = "Autoload";

    [JsonPropertyName("createsFolders")]
    public bool CreatesFolders { get; set; } = true;

    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = "";

    [JsonPropertyName("fileType")]
    public string FileType { get; set; } = "application/octet-stream";

    [JsonPropertyName("size")]
    public long Size { get; set; }
}

public sealed class UploadSession
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("sessionId")]
    public string SessionId { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("filePath")]
    public string? FilePath { get; set; }

    [JsonPropertyName("fileId")]
    public string? FileId { get; set; }
}

internal sealed class MultiSessionResponse
{
    [JsonPropertyName("sessions")]
    public List<UploadSession> Sessions { get; set; } = [];
}

internal sealed class ApiError
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }
}
