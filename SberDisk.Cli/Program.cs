using SberDisk.Cli;
using SberDisk.Cli.Api;

static class Program
{
    static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintHelp();
            return args.Length == 0 ? 1 : 0;
        }

        try
        {
            return args[0].ToLowerInvariant() switch
            {
                "ls" or "list" => await CmdListAsync(args[1..]),
                "get" or "download" => await CmdGetAsync(args[1..]),
                "put" or "upload" => await CmdPutAsync(args[1..]),
                "meta" => await CmdMetaAsync(args[1..]),
                _ => Unknown(args[0])
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 1;
        }
    }

    static int Unknown(string cmd)
    {
        Console.Error.WriteLine($"Unknown command: {cmd}");
        PrintHelp();
        return 1;
    }

    static async Task<int> CmdMetaAsync(string[] args)
    {
        var (positional, options) = ParseArgs(args);
        if (positional.Count < 1)
        {
            Console.Error.WriteLine("Usage: sberdisk meta <share-url-or-token> [--password PWD]");
            return 1;
        }

        using var client = await CreateUnlockedClientAsync(positional[0], options);
        var meta = await client.GetMetaAsync();
        Console.WriteLine($"id:        {meta.Id}");
        Console.WriteLine($"name:      {meta.Name}");
        Console.WriteLine($"mode:      {meta.Mode}");
        Console.WriteLine($"link_type: {meta.LinkType}");
        Console.WriteLine($"password:  {meta.IsPasswordSet}");
        Console.WriteLine($"expired:   {meta.Expired}");
        return 0;
    }

    static async Task<int> CmdListAsync(string[] args)
    {
        var (positional, options) = ParseArgs(args);
        if (positional.Count < 1)
        {
            Console.Error.WriteLine("Usage: sberdisk ls <share-url-or-token> [--password PWD] [--path /] [--json]");
            return 1;
        }

        var path = GetOption(options, "path") ?? "/";
        using var client = await CreateUnlockedClientAsync(positional[0], options);
        var items = await client.ListAsync(path);

        if (options.ContainsKey("json"))
        {
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(items, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true
            }));
            return 0;
        }

        Console.WriteLine($"{"TYPE",-8} {"SIZE",12}  {"ID",-12}  NAME");
        foreach (var item in items)
        {
            var type = item.IsFolder ? "dir" : "file";
            var size = item.IsFolder ? "-" : (item.Size ?? item.Bytes.ToString());
            Console.WriteLine($"{type,-8} {size,12}  {item.Id,-12}  {item.Name}");
        }

        Console.WriteLine($"\n{items.Count} item(s)");
        return 0;
    }

    static async Task<int> CmdGetAsync(string[] args)
    {
        var (positional, options) = ParseArgs(args);
        if (positional.Count < 2)
        {
            Console.Error.WriteLine("Usage: sberdisk get <share-url-or-token> <remote-name-or-id> [local-path] [--password PWD] [--path /]");
            return 1;
        }

        var remote = positional[1];
        var localPath = positional.Count >= 3 ? positional[2] : Path.GetFileName(remote);
        var path = GetOption(options, "path") ?? "/";

        using var client = await CreateUnlockedClientAsync(positional[0], options);
        var items = await client.ListAsync(path);
        var item = FindItem(items, remote)
            ?? throw new InvalidOperationException($"File not found in share: {remote}");

        if (Directory.Exists(localPath) || localPath.EndsWith('/') || localPath.EndsWith('\\'))
        {
            localPath = Path.Combine(localPath, item.Name);
        }
        else if (!Path.HasExtension(localPath) && string.Equals(localPath, remote, StringComparison.OrdinalIgnoreCase))
        {
            localPath = item.Name;
        }

        Console.WriteLine($"Downloading {item.Name} ({item.Size ?? item.Bytes + " bytes"}) -> {localPath}");
        await client.DownloadAsync(item, localPath);
        Console.WriteLine("Done.");
        return 0;
    }

    static async Task<int> CmdPutAsync(string[] args)
    {
        var (positional, options) = ParseArgs(args);
        if (positional.Count < 2)
        {
            Console.Error.WriteLine("Usage: sberdisk put <share-url-or-token> <local-file> [--password PWD] [--path /]");
            return 1;
        }

        var localFile = positional[1];
        var remoteDir = GetOption(options, "path") ?? "/";

        using var client = await CreateUnlockedClientAsync(positional[0], options);
        Console.WriteLine($"Uploading {localFile} -> {remoteDir}");
        var session = await client.UploadAsync(localFile, remoteDir);
        Console.WriteLine($"Done. fileId={session.FileId} sessionId={session.SessionId}");
        return 0;
    }

    static async Task<SberDiskShareClient> CreateUnlockedClientAsync(
        string urlOrToken,
        Dictionary<string, string?> options)
    {
        var token = ShareLink.ExtractToken(urlOrToken);
        var password = ResolvePassword(options);
        var client = new SberDiskShareClient(token);

        var meta = await client.GetMetaAsync();
        if (meta.IsPasswordSet)
        {
            if (string.IsNullOrEmpty(password))
            {
                password = ReadPasswordInteractive();
            }

            await client.UnlockAsync(password);
        }

        return client;
    }

    static string? ResolvePassword(Dictionary<string, string?> options)
    {
        var fromArgs = GetOption(options, "password") ?? GetOption(options, "p");
        if (!string.IsNullOrEmpty(fromArgs))
        {
            return fromArgs;
        }

        return Environment.GetEnvironmentVariable("SBERDISK_PASSWORD");
    }

    static string ReadPasswordInteractive()
    {
        Console.Write("Password: ");
        var pwd = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (pwd.Length > 0)
                {
                    pwd.Length--;
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                pwd.Append(key.KeyChar);
            }
        }

        return pwd.ToString();
    }

    static ShareItem? FindItem(IReadOnlyList<ShareItem> items, string nameOrId)
    {
        if (long.TryParse(nameOrId, out var id))
        {
            var byId = items.FirstOrDefault(i => i.Id == id);
            if (byId is not null)
            {
                return byId;
            }
        }

        return items.FirstOrDefault(i => string.Equals(i.Name, nameOrId, StringComparison.OrdinalIgnoreCase))
            ?? items.FirstOrDefault(i => i.Name.Contains(nameOrId, StringComparison.OrdinalIgnoreCase));
    }

    static (List<string> Positional, Dictionary<string, string?> Options) ParseArgs(string[] args)
    {
        var positional = new List<string>();
        var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var key = arg[2..];
                var eq = key.IndexOf('=');
                if (eq >= 0)
                {
                    options[key[..eq]] = key[(eq + 1)..];
                    continue;
                }

                if (i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
                {
                    // flags without values: --json
                    if (key is "json" or "help")
                    {
                        options[key] = "true";
                    }
                    else
                    {
                        options[key] = args[++i];
                    }
                }
                else
                {
                    options[key] = "true";
                }
            }
            else if (arg.StartsWith("-", StringComparison.Ordinal) && arg.Length == 2)
            {
                var key = arg[1..];
                if (i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
                {
                    options[key] = args[++i];
                }
                else
                {
                    options[key] = "true";
                }
            }
            else
            {
                positional.Add(arg);
            }
        }

        return (positional, options);
    }

    static string? GetOption(Dictionary<string, string?> options, string name)
        => options.TryGetValue(name, out var value) ? value : null;

    static bool IsHelp(string value)
        => value is "-h" or "--help" or "help" or "/?";

    static void PrintHelp()
    {
        Console.WriteLine(
"""
sberdisk — CLI for SberDisk share links

Usage:
  sberdisk meta <share-url-or-token> [--password PWD]
  sberdisk ls   <share-url-or-token> [--password PWD] [--path /] [--json]
  sberdisk get  <share-url-or-token> <remote-name-or-id> [local-path] [--password PWD] [--path /]
  sberdisk put  <share-url-or-token> <local-file> [--password PWD] [--path /]

Password:
  --password / -p   share password
  env SBERDISK_PASSWORD

Examples:
  sberdisk ls https://files.sberdisk.ru/s/TOKEN -p secret
  sberdisk get https://files.sberdisk.ru/s/TOKEN cpp-mcp.bundle ./out/
  sberdisk put https://files.sberdisk.ru/s/TOKEN .\file.txt
""");
    }
}
