namespace SberDisk.Cli;

internal static class ShareLink
{
    public static string ExtractToken(string urlOrToken)
    {
        if (string.IsNullOrWhiteSpace(urlOrToken))
        {
            throw new ArgumentException("Share URL or token is required.");
        }

        urlOrToken = urlOrToken.Trim().TrimEnd('/');

        if (Uri.TryCreate(urlOrToken, UriKind.Absolute, out var uri))
        {
            // https://files.sberdisk.ru/s/{token}
            var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0].Equals("s", StringComparison.OrdinalIgnoreCase))
            {
                return parts[1];
            }

            if (parts.Length == 1)
            {
                return parts[0];
            }
        }

        if (urlOrToken.Contains('/'))
        {
            var idx = urlOrToken.LastIndexOf("/s/", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return urlOrToken[(idx + 3)..].Split('?', '#')[0].Trim('/');
            }
        }

        return urlOrToken;
    }
}
