namespace SberDisk.Core.Services;

public static class AppPaths
{
    public static string AppDataDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SberDisk");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string LocalDataDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SberDisk");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string LogsDir
    {
        get
        {
            var dir = Path.Combine(LocalDataDir, "logs");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
