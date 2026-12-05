using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace ContentManager.Application.Security;

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public PasswordDigest Hash(SecureString password)
    {
        var passwordBytes = GetUtf8Bytes(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        try
        {
            var hash = Rfc2898DeriveBytes.Pbkdf2(
                passwordBytes,
                salt,
                Iterations,
                HashAlgorithmName.SHA256,
                HashSize);
            return new PasswordDigest(Convert.ToBase64String(salt), Convert.ToBase64String(hash));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(salt);
        }
    }

    public bool Verify(SecureString password, string salt, string hash)
    {
        byte[] saltBytes;
        byte[] expectedHash;
        try
        {
            saltBytes = Convert.FromBase64String(salt);
            expectedHash = Convert.FromBase64String(hash);
        }
        catch (FormatException exception)
        {
            throw new SecurityStoreException("Dữ liệu xác minh mật khẩu đã lưu không hợp lệ.", exception);
        }

        if (saltBytes.Length != SaltSize || expectedHash.Length != HashSize)
        {
            CryptographicOperations.ZeroMemory(saltBytes);
            CryptographicOperations.ZeroMemory(expectedHash);
            throw new SecurityStoreException("Độ dài dữ liệu xác minh mật khẩu đã lưu không hợp lệ.");
        }

        var passwordBytes = GetUtf8Bytes(password);
        try
        {
            var actualHash = Rfc2898DeriveBytes.Pbkdf2(
                passwordBytes,
                saltBytes,
                Iterations,
                HashAlgorithmName.SHA256,
                HashSize);
            try
            {
                return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(actualHash);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(saltBytes);
            CryptographicOperations.ZeroMemory(expectedHash);
        }
    }

    public bool AreEqual(SecureString left, SecureString right)
    {
        var leftBytes = GetUtf8Bytes(left);
        var rightBytes = GetUtf8Bytes(right);
        try
        {
            return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(leftBytes);
            CryptographicOperations.ZeroMemory(rightBytes);
        }
    }

    private static byte[] GetUtf8Bytes(SecureString value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(value);
        var characters = new char[value.Length];
        try
        {
            Marshal.Copy(pointer, characters, 0, characters.Length);
            return Encoding.UTF8.GetBytes(characters);
        }
        finally
        {
            Array.Clear(characters);
            Marshal.ZeroFreeGlobalAllocUnicode(pointer);
        }
    }
}
