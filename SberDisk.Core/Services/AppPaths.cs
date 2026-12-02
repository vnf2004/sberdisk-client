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
}
