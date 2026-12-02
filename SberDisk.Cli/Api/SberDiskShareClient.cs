using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SberDisk.Cli.Api;

internal sealed class SberDiskShareClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly CookieContainer _cookies;
    private readonly string _shareToken;
    private readonly string _timeZone;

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

    public string ShareToken => _shareToken;

    public async Task UnlockAsync(string password, CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Post, $"https://apigw.sberdisk.ru/share/link/check-password/{_shareToken}");
        req.Content = JsonContent(new { linkCode = password });

        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        EnsureSuccess(res, body, "check-password");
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
        int count = 100,
        string sort = "date",
        string direction = "desc",
        CancellationToken ct = default)
    {
        var url =
            $"https://apigw.sberdisk.ru/share/link/view?count={count}&page={page}&token={Uri.EscapeDataString(_shareToken)}" +
            $"&sort={Uri.EscapeDataString(sort)}&direction={Uri.EscapeDataString(direction)}";

        if (!string.IsNullOrWhiteSpace(path) && path != "/")
        {
            url += $"&path={Uri.EscapeDataString(path)}";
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
        if (item.IsFolder)
        {
            throw new InvalidOperationException("Folder download is not implemented yet. Download files one by one.");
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
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
        {
            var err = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            EnsureSuccess(res, err, "download");
        }

        var directory = Path.GetDirectoryName(localPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var input = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var output = File.Create(localPath);
        await input.CopyToAsync(output, ct).ConfigureAwait(false);
    }

    public async Task<UploadSession> UploadAsync(
        string localFilePath,
        string? remoteDirectory = "/",
        CancellationToken ct = default)
    {
        if (!File.Exists(localFilePath))
        {
            throw new FileNotFoundException("Local file not found.", localFilePath);
        }

        var fileInfo = new FileInfo(localFilePath);
        var fileName = fileInfo.Name;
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
                    Size = fileInfo.Length
                }
            ]
        };

        using (var sessionReq = CreateRequest(HttpMethod.Post, "https://upload.sberdisk.ru/upload/multisessions"))
        {
            sessionReq.Content = JsonContent(sessionRequest);
            using var sessionRes = await _http.SendAsync(sessionReq, ct).ConfigureAwait(false);
            var sessionBody = await sessionRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            EnsureSuccess(sessionRes, sessionBody, "upload session");

            var sessions = Deserialize<MultiSessionResponse>(sessionBody);
            var session = sessions.Sessions.FirstOrDefault()
                ?? throw new InvalidOperationException("Upload session was not created.");

            using var fileReq = CreateRequest(HttpMethod.Post, $"https://upload.sberdisk.ru/upload/file/{session.SessionId}");
            // Let multipart set Content-Type with boundary; do not force application/json.
            using var form = new MultipartFormDataContent();
            await using var stream = File.OpenRead(localFilePath);
            var streamContent = new StreamContent(stream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue(mime);
            form.Add(streamContent, "file", fileName);
            form.Add(new StringContent(remoteDir), "path");
            fileReq.Content = form;

            using var fileRes = await _http.SendAsync(fileReq, ct).ConfigureAwait(false);
            var fileBody = await fileRes.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            EnsureSuccess(fileRes, fileBody, "upload file");
            return session;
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

    private static string NormalizeRemoteDirectory(string? path)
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

    private static string GuessMimeType(string fileName)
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
            // Prefer IANA id when available (.NET on Windows 10+ with ICU).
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
}
