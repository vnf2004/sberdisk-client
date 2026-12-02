using System.Runtime.InteropServices;
using System.Text;

namespace SberDisk.Core.Storage;

public static class CredentialStore
{
    private const string TargetPrefix = "SberDisk/share/";

    public static void SavePassword(string shareToken, string password)
    {
        var target = TargetName(shareToken);
        var blob = Encoding.Unicode.GetBytes(password + "\0");
        var cred = new CREDENTIAL
        {
            Type = CRED_TYPE_GENERIC,
            TargetName = target,
            CredentialBlobSize = (uint)blob.Length,
            CredentialBlob = Marshal.AllocHGlobal(blob.Length),
            Persist = CRED_PERSIST_LOCAL_MACHINE,
            UserName = shareToken,
            AttributeCount = 0,
            Attributes = IntPtr.Zero,
            Comment = "SberDisk share password",
            TargetAlias = null
        };

        try
        {
            Marshal.Copy(blob, 0, cred.CredentialBlob, blob.Length);
            if (!CredWrite(ref cred, 0))
            {
                throw new InvalidOperationException(
                    $"Не удалось сохранить пароль в Credential Manager. Win32={Marshal.GetLastWin32Error()}");
            }
        }
        finally
        {
            if (cred.CredentialBlob != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(cred.CredentialBlob);
            }
        }
    }

    public static string? GetPassword(string shareToken)
    {
        if (!CredRead(TargetName(shareToken), CRED_TYPE_GENERIC, 0, out var credPtr) || credPtr == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var cred = Marshal.PtrToStructure<CREDENTIAL>(credPtr);
            if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0)
            {
                return null;
            }

            var bytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, bytes, 0, (int)cred.CredentialBlobSize);
            return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
        }
        finally
        {
            CredFree(credPtr);
        }
    }

    public static void DeletePassword(string shareToken)
    {
        CredDelete(TargetName(shareToken), CRED_TYPE_GENERIC, 0);
    }

    private static string TargetName(string shareToken) => TargetPrefix + shareToken;

    private const uint CRED_TYPE_GENERIC = 1;
    // Persists for the current Windows user on this machine (Credential Manager → Windows Credentials).
    private const uint CRED_PERSIST_LOCAL_MACHINE = 2;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite([In] ref CREDENTIAL userCredential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CredFree(IntPtr cred);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }
}
