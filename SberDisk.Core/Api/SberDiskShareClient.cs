using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SberDisk.Core.Api;

public sealed class SberDiskShareClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly CookieContainer _cookies;
    private readonly string _shareToken;
    private readonly string _timeZone;
    private string? _accessToken;

    public SberDiskShareClient(string shareToken, string? timeZone = null)
    {
        _shareToken = shareToken;
        _timeZone = timeZone ?? GuessTimeZone();
        _cookies = new CookieContainer();

        var handler = new HttpClientHandler
        {
            CookieContainer = _cookies,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = true
        };

        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromHours(2)
        };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
    }

    public static async Task<(SberDiskShareClient Client, ShareMetaResponse Meta)> ConnectAsync(
        string shareUrlOrToken,
        string? password,
        CancellationToken ct = default)
    {
        var token = ShareLink.ExtractToken(shareUrlOrToken);
        var client = new SberDiskShareClient(token);
        try
        {
            var meta = await client.GetMetaAsync(ct).ConfigureAwait(false);
            if (meta.IsPasswordSet)
            {
                if (string.IsNullOrEmpty(password))
                {
                    throw new InvalidOperationException("Для этой ссылки требуется пароль.");
                }

                await client.UnlockAsync(password, ct).ConfigureAwait(false);
            }

            // Validate list access.
            _ = await client.ListAsync("/", ct: ct).ConfigureAwait(false);
            return (client, meta);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task UnlockAsync(string password, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, $"https://apigw.sberdisk.ru/share/link/check-password/{_shareToken}");
        req.Content = JsonContent(new { linkCode = password });

        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        EnsureSuccess(res, body, "check-password");

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("accessToken", out var tokenEl))
            {
                var token = tokenEl.GetString();
                if (!string.IsNullOrWhiteSpace(token))
                {
                    _accessToken = token;
                }
            }
        }
        catch (JsonException)
        {
            // cookie session may still be enough
        }
    }

    public async Task<ShareMetaResponse> GetMetaAsync(CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Get, $"https://apigw.sberdisk.ru/share/link/{_shareToken}");
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        EnsureSuccess(res, body, "share meta");
        return Deserialize<ShareMetaResponse>(body);
    }

    public async Task<IReadOnlyList<ShareItem>> ListAsync(
        string? path = null,
        int page = 1,
        int count = 200,
        string sort = "name",
        string direction = "asc",
        CancellationToken ct = default)
    {
        var url =
            $"https://apigw.sberdisk.ru/share/link/view?count={count}&page={page}&token={Uri.EscapeDataString(_shareToken)}" +
            $"&sort={Uri.EscapeDataString(sort)}&direction={Uri.EscapeDataString(direction)}";

        var normalized = NormalizeRemoteDirectory(path);
        if (normalized != "/")
        {
            url += $"&path={Uri.EscapeDataString(normalized)}";
        }

        using var req = CreateRequest(HttpMethod.Get, url);
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        EnsureSuccess(res, body, "list");

        var view = Deserialize<ShareViewResponse>(body);
        if (view.File is { IsFolder: false })
        {
            return [view.File];
        }

        return view.Data;
    }

    public async Task DownloadAsync(ShareItem item, string localPath, CancellationToken ct = default)
    {
        await using var input = await OpenReadAsync(item, ct).ConfigureAwait(false);
        var directory = Path.GetDirectoryName(localPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var output = File.Create(localPath);
        await input.CopyToAsync(output, ct).ConfigureAwait(false);
    }

    private async Task<Stream> OpenReadAsync(ShareItem item, CancellationToken ct = default)
    {
        if (item.IsFolder)
        {
            throw new InvalidOperationException("Нельзя скачать папку как файл.");
        }

        var downloadUrl = item.DownloadUrl;
        if (string.IsNullOrWhiteSpace(downloadUrl))
        {
            downloadUrl = $"https://download.sberdisk.ru/download/file/{item.Id}?purpose=download";
        }

        var separator = downloadUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        downloadUrl =
            $"{downloadUrl}{separator}token={Uri.EscapeDataString(_shareToken)}" +
            $"&filename={Uri.EscapeDataString(item.Name)}";

        using var req = CreateRequest(HttpMethod.Get, downloadUrl);
        var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            res.Dispose();
            EnsureSuccess(res, err, "download");
        }

        var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        return new HttpContentStream(res, stream);
    }

    public async Task<byte[]> ReadAllBytesAsync(ShareItem item, CancellationToken ct = default)
    {
        await using var stream = await OpenReadAsync(item, ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct).ConfigureAwait(false);
        return ms.ToArray();
    }

    /// <summary>
    /// Soft-deletes files (moves to trash) via share session headers.
    /// Server may return 401 if the share token has no delete scope (common for ViewDownload).
    /// </summary>
    public Task DeleteAsync(long fileId, CancellationToken ct = default)
        => DeleteAsync([fileId], ct);

    public async Task DeleteAsync(IReadOnlyList<long> fileIds, CancellationToken ct = default)
    {
        if (fileIds is null || fileIds.Count == 0)
        {
            throw new ArgumentException("At least one file id is required.", nameof(fileIds));
        }

        using var req = CreateRequest(HttpMethod.Post, "https://apigw.sberdisk.ru/files/delete");
        req.Content = JsonContent(new { fileIds });
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        EnsureSuccess(res, body, "delete");
    }

    public Task<UploadSession> UploadAsync(string localFilePath, string? remoteDirectory = "/", CancellationToken ct = default)
    {
        if (!File.Exists(localFilePath))
        {
            throw new FileNotFoundException("Local file not found.", localFilePath);
        }

        var info = new FileInfo(localFilePath);
        return UploadAsync(info.Name, info.Length, File.OpenRead(localFilePath), remoteDirectory, disposeStream: true, ct);
    }

    public async Task<UploadSession> UploadAsync(
        string fileName,
        long size,
        Stream content,
        string? remoteDirectory = "/",
        bool disposeStream = false,
        CancellationToken ct = default)
    {
        try
        {
            var remoteDir = NormalizeRemoteDirectory(remoteDirectory);
            var remotePath = remoteDir == "/" ? $"/{fileName}" : $"{remoteDir.TrimEnd('/')}/{fileName}";
            var mime = GuessMimeType(fileName);

            var sessionRequest = new MultiSessionRequest
            {
                Files =
                [
                    new UploadFileSpec
                    {
                        Id = 1,
                        AutoRename = true,
                        Category = "Autoload",
                        CreatesFolders = true,
                        FilePath = remotePath,
                        FileType = mime,
                        Size = size
                    }
                ]
            };

            using var sessionReq = CreateRequest(HttpMethod.Post, "https://upload.sberdisk.ru/upload/multisessions");
            sessionReq.Content = JsonContent(sessionRequest);
            using var sessionRes = await _http.SendAsync(sessionReq, ct).ConfigureAwait(false);
            var sessionBody = await sessionRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            EnsureSuccess(sessionRes, sessionBody, "upload session");

            var sessions = Deserialize<MultiSessionResponse>(sessionBody);
            var session = sessions.Sessions.FirstOrDefault()
                ?? throw new InvalidOperationException("Upload session was not created.");

            using var fileReq = CreateRequest(HttpMethod.Post, $"https://upload.sberdisk.ru/upload/file/{session.SessionId}");
            using var form = new MultipartFormDataContent();
            var streamContent = new StreamContent(content);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue(mime);
            form.Add(streamContent, "file", fileName);
            form.Add(new StringContent(remoteDir), "path");
            fileReq.Content = form;

            using var fileRes = await _http.SendAsync(fileReq, ct).ConfigureAwait(false);
            var fileBody = await fileRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            EnsureSuccess(fileRes, fileBody, "upload file");
            return session;
        }
        finally
        {
            if (disposeStream)
            {
                await content.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    public void Dispose() => _http.Dispose();

    private HttpRequestMessage CreateRequest(HttpMethod method, string url)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.TryAddWithoutValidation("Language", "ru");
        req.Headers.TryAddWithoutValidation("Platform", "web");
        req.Headers.TryAddWithoutValidation("TimeZone", _timeZone);
        req.Headers.TryAddWithoutValidation("Shared-Link-Token", _shareToken);
        req.Headers.TryAddWithoutValidation("Origin", "https://files.sberdisk.ru");
        req.Headers.TryAddWithoutValidation("Referer", "https://files.sberdisk.ru/");
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        if (!string.IsNullOrWhiteSpace(_accessToken))
        {
            req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _accessToken);
        }

        return req;
    }

    private static StringContent JsonContent<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, JsonOptions);
        return new StringContent(json, Encoding.UTF8, "application/json");
    }

    private static T Deserialize<T>(string json)
    {
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
            ?? throw new InvalidOperationException($"Failed to parse response as {typeof(T).Name}.");
    }

    private static void EnsureSuccess(HttpResponseMessage res, string body, string operation)
    {
        if (res.IsSuccessStatusCode)
        {
            return;
        }

        string detail = body;
        try
        {
            var err = JsonSerializer.Deserialize<ApiError>(body, JsonOptions);
            if (err is not null)
            {
                detail = string.Join(" | ", new[] { err.Code, err.Title, err.Message }.Where(s => !string.IsNullOrWhiteSpace(s)));
            }
        }
        catch
        {
            // keep raw body
        }

        throw new InvalidOperationException(
            $"{operation} failed: HTTP {(int)res.StatusCode} {res.ReasonPhrase}. {detail}".Trim());
    }

    public static string NormalizeRemoteDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path == "." || path == "./")
        {
            return "/";
        }

        path = path.Replace('\\', '/');
        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        return path.TrimEnd('/') is "" or "/" ? "/" : path.TrimEnd('/');
    }

    public static string GuessMimeType(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".exe" => "application/x-msdownload",
            ".deb" => "application/octet-stream",
            ".zip" => "application/zip",
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".txt" => "text/plain",
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".mp4" => "video/mp4",
            _ => "application/octet-stream"
        };
    }

    private static string GuessTimeZone()
    {
        try
        {
            var tz = TimeZoneInfo.Local;
            if (tz.HasIanaId)
            {
                return tz.Id;
            }
        }
        catch
        {
            // ignore
        }

        return "Europe/Moscow";
    }

    private sealed class HttpContentStream : Stream
    {
        private readonly HttpResponseMessage _response;
        private readonly Stream _inner;

        public HttpContentStream(HttpResponseMessage response, Stream inner)
        {
            _response = response;
            _inner = inner;
        }

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _inner.ReadAsync(buffer, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                _response.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
