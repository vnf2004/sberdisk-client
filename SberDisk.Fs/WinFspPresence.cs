using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace SberDisk.Fs;

public static class WinFspPresence
{
    /// <summary>Version required by the referenced winfsp.net package.</summary>
    public static Version RequiredManagedVersion { get; } = GetManagedAssemblyVersion();

    public static bool IsInstalled() => !string.IsNullOrEmpty(GetInstallDir()) && File.Exists(GetNativeDllPath() ?? "");

    public static string? GetInstallDir()
    {
        try
        {
            foreach (var path in new[]
                     {
                         @"SOFTWARE\WOW6432Node\WinFsp",
                         @"SOFTWARE\WinFsp"
                     })
            {
                using var key = Registry.LocalMachine.OpenSubKey(path);
                if (key?.GetValue("InstallDir") is string dir && Directory.Exists(dir))
                {
                    return dir.TrimEnd('\\') + "\\";
                }
            }
        }
        catch
        {
            // ignore
        }

        foreach (var candidate in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "WinFsp"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WinFsp")
                 })
        {
            if (Directory.Exists(candidate))
            {
                return candidate.TrimEnd('\\') + "\\";
            }
        }

        return null;
    }

    public static string? GetNativeDllPath()
    {
        var installDir = GetInstallDir();
        if (installDir is null)
        {
            return null;
        }

        var name = Environment.Is64BitProcess ? "winfsp-x64.dll" : "winfsp-x86.dll";
        var path = Path.Combine(installDir, "bin", name);
        return File.Exists(path) ? path : null;
    }

    public static Version? GetInstalledNativeVersion()
    {
        var dll = GetNativeDllPath();
        if (dll is null)
        {
            return null;
        }

        var info = FileVersionInfo.GetVersionInfo(dll);
        return new Version(info.FileMajorPart, info.FileMinorPart);
    }

    public static bool IsCompatibleVersionInstalled(out string? detail)
    {
        if (!IsInstalled())
        {
            detail = "WinFsp не установлен.";
            return false;
        }

        var native = GetInstalledNativeVersion();
        var required = RequiredManagedVersion;
        if (native is null)
        {
            detail = "Не удалось определить версию WinFsp.";
            return false;
        }

        // Managed assembly requires native major.minor >= managed minor within same major,
        // matching Fsp.Interop.Api.CheckVersion: FileMajorPart must match, FileMinorPart of managed <= native.
        if (native.Major != required.Major || required.Minor > native.Minor)
        {
            detail =
                $"Несовместимая версия WinFsp: установлена {native.Major}.{native.Minor}, " +
                $"нужна {required.Major}.{required.Minor}+ (пакет winfsp.net {required}).";
            return false;
        }

        detail = $"WinFsp {native.Major}.{native.Minor} OK";
        return true;
    }

    public static string StatusText()
    {
        if (!IsCompatibleVersionInstalled(out var detail))
        {
            return detail ?? "WinFsp: проблема";
        }

        return $"WinFsp: установлен ({GetInstalledNativeVersion()}).";
    }

    public static string? FindInstallerHint()
        => "https://github.com/winfsp/winfsp/releases/download/v2.2/winfsp-2.2.26323.msi";

    private static Version GetManagedAssemblyVersion()
    {
        try
        {
            var asm = Assembly.Load("winfsp-msil");
            var info = FileVersionInfo.GetVersionInfo(asm.Location);
            return new Version(info.FileMajorPart, info.FileMinorPart);
        }
        catch
        {
            return new Version(2, 2);
        }
    }
}
