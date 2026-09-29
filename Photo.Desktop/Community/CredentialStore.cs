using System.Runtime.InteropServices;
using System.Text;

namespace Photo.Desktop.Community;

/// <summary>Keeps the Community refresh token between runs. Nothing else about the session is stored.</summary>
public interface ICredentialStore
{
    string? Read();
    void Write(string secret);
    void Delete();
}

/// <summary>
/// The Windows Credential Manager (a generic credential, per user, protected by the OS). On other platforms
/// the session is kept in memory only, so Desktop asks to sign in again after a restart.
/// </summary>
public sealed class CredentialStore(string target = "Talovyn Desktop/Community") : ICredentialStore
{
    const int CredTypeGeneric = 1;
    const int CredPersistLocalMachine = 2;
    /// <summary>CRED_MAX_CREDENTIAL_BLOB_SIZE.</summary>
    const int MaxBlobBytes = 5 * 512;

    string? _memory;

    public string? Read()
    {
        if (!OperatingSystem.IsWindows()) return _memory;
        if (!CredRead(target, CredTypeGeneric, 0, out var ptr)) return null;
        try
        {
            var cred = Marshal.PtrToStructure<Credential>(ptr);
            if (cred.CredentialBlob == IntPtr.Zero || cred.CredentialBlobSize == 0) return null;
            var bytes = new byte[cred.CredentialBlobSize];
            Marshal.Copy(cred.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally { CredFree(ptr); }
    }

    public void Write(string secret)
    {
        if (!OperatingSystem.IsWindows())
        {
            _memory = secret;
            return;
        }
        var bytes = Encoding.UTF8.GetBytes(secret);
        if (bytes.Length > MaxBlobBytes)
            throw new InvalidOperationException("The Community session is too large for the Windows Credential Manager.");
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var cred = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = target,
                CredentialBlobSize = bytes.Length,
                CredentialBlob = blob,
                Persist = CredPersistLocalMachine,
                UserName = Environment.UserName,
            };
            if (!CredWrite(ref cred, 0))
                throw new InvalidOperationException($"Could not save the Community session (Win32 error {Marshal.GetLastWin32Error()}).");
        }
        finally { Marshal.FreeHGlobal(blob); }
    }

    public void Delete()
    {
        _memory = null;
        if (OperatingSystem.IsWindows()) CredDelete(target, CredTypeGeneric, 0);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Credential
    {
        public int Flags;
        public int Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredWrite(ref Credential credential, int flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    static extern void CredFree(IntPtr buffer);
}
