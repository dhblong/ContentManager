using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using ContentManager.Application.Settings;

namespace ContentManager.Infrastructure.Settings;

public sealed class WindowsCredentialStore : ICredentialStore
{
    private const uint GenericCredential = 1;
    private const uint PersistLocalMachine = 2;
    private const int MaximumCredentialBlobBytes = 5 * 512;
    private const int NotFound = 1168;

    public bool Contains(string target)
    {
        if (!CredRead(target, GenericCredential, 0, out var credentialPointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == NotFound)
            {
                return false;
            }

            throw new Win32Exception(error, "Không thể đọc thông tin xác thực của Windows.");
        }

        CredFree(credentialPointer);
        return true;
    }

    public SecureString? Read(string target)
    {
        if (!CredRead(target, GenericCredential, 0, out var credentialPointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == NotFound)
            {
                return null;
            }

            throw new Win32Exception(error, "Không thể đọc thông tin xác thực của Windows.");
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(credentialPointer);
            var secret = new SecureString();
            for (var index = 0; index < credential.CredentialBlobSize / sizeof(char); index++)
            {
                secret.AppendChar((char)Marshal.ReadInt16(credential.CredentialBlob, index * sizeof(char)));
            }

            secret.MakeReadOnly();
            return secret;
        }
        finally
        {
            CredFree(credentialPointer);
        }
    }

    public void Save(string target, SecureString secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Length * sizeof(char) > MaximumCredentialBlobBytes)
        {
            throw new SettingsValidationException("Thông tin xác thực vượt quá giới hạn kích thước của Trình quản lý thông tin xác thực Windows.");
        }

        var credentialBlob = Marshal.SecureStringToCoTaskMemUnicode(secret);
        try
        {
            var credential = new NativeCredential
            {
                Type = GenericCredential,
                TargetName = target,
                CredentialBlobSize = checked((uint)(secret.Length * sizeof(char))),
                CredentialBlob = credentialBlob,
                Persist = PersistLocalMachine,
                UserName = Environment.UserName
            };

            if (!CredWrite(ref credential, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Không thể lưu thông tin xác thực của Windows.");
            }
        }
        finally
        {
            Marshal.ZeroFreeCoTaskMemUnicode(credentialBlob);
        }
    }

    public void Delete(string target)
    {
        if (!CredDelete(target, GenericCredential, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error != NotFound)
            {
                throw new Win32Exception(error, "Không thể xóa thông tin xác thực của Windows.");
            }
        }
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(
        string target,
        uint type,
        uint flags,
        out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite(ref NativeCredential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll", SetLastError = false)]
    private static extern void CredFree(IntPtr buffer);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string TargetName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? TargetAlias;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? UserName;
    }
}
