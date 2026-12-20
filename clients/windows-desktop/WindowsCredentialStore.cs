using System.Runtime.InteropServices;
using System.Text;

namespace Freefall.Desktop;

internal static class WindowsCredentialStore
{
    private const uint Generic = 1;
    private const uint PersistLocalMachine = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref NativeCredential credential, uint flags);
    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);
    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);
    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    private static string Target(string account) => "Freefall/" + account;

    public static void Save(string account, string secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) { Delete(account); return; }
        var bytes = Encoding.Unicode.GetBytes(secret);
        var buffer = Marshal.AllocHGlobal(bytes.Length + sizeof(char));
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            Marshal.WriteInt16(buffer, bytes.Length, 0);
            var credential = new NativeCredential
            {
                Flags = 0, Type = Generic, TargetName = Target(account), Comment = "Freefall provider credential",
                CredentialBlobSize = (uint)bytes.Length, CredentialBlob = buffer,
                Persist = PersistLocalMachine, AttributeCount = 0, Attributes = IntPtr.Zero,
                TargetAlias = null, UserName = account
            };
            if (!CredWrite(ref credential, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(buffer); }
    }

    public static string? Read(string account)
    {
        if (!CredRead(Target(account), Generic, 0, out var ptr)) return null;
        try
        {
            var c = Marshal.PtrToStructure<NativeCredential>(ptr);
            if (c.CredentialBlob == IntPtr.Zero || c.CredentialBlobSize == 0) return null;
            var bytes = new byte[checked((int)c.CredentialBlobSize)];
            Marshal.Copy(c.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
        }
        finally { CredFree(ptr); }
    }

    public static void Delete(string account) => CredDelete(Target(account), Generic, 0);
}
