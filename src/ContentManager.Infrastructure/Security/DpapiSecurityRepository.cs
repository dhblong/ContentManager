using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using ContentManager.Application.Security;

namespace ContentManager.Infrastructure.Security;

public sealed class DpapiSecurityRepository(
    string filePath,
    IEncryptionService encryptionService) : ISecurityRepository
{
    private const int MaximumAuditEntries = 500;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<SecurityVaultData> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(filePath))
            {
                return SecurityVaultData.Empty;
            }

            var ciphertext = await File.ReadAllBytesAsync(filePath, cancellationToken);
            byte[] plaintext;
            try
            {
                plaintext = encryptionService.Unprotect(ciphertext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(ciphertext);
            }

            try
            {
                var data = JsonSerializer.Deserialize<SecurityVaultData>(plaintext, JsonOptions)
                    ?? throw new SecurityStoreException("Kho bảo mật không chứa dữ liệu.");
                if (data.AuditEntries is null)
                {
                    throw new SecurityStoreException("Kho bảo mật chứa nhật ký kiểm tra không hợp lệ.");
                }

                return data with
                {
                    AuditEntries = data.AuditEntries
                        .OrderByDescending(entry => entry.CreatedAtUtc)
                        .Take(MaximumAuditEntries)
                        .ToArray()
                };
            }
            catch (JsonException exception)
            {
                throw new SecurityStoreException("Kho bảo mật sau khi giải mã chứa dữ liệu không hợp lệ.", exception);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (IOException exception)
        {
            throw new SecurityStoreException("Không thể đọc kho bảo mật.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SecurityStoreException("Không có quyền truy cập kho bảo mật.", exception);
        }
        catch (CryptographicException exception)
        {
            throw new SecurityStoreException("Không thể giải mã kho bảo mật cho người dùng Windows này.", exception);
        }
        catch (Win32Exception exception)
        {
            throw new SecurityStoreException("DPAPI không thể giải mã kho bảo mật.", exception);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(SecurityVaultData data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        await _gate.WaitAsync(cancellationToken);
        string? temporaryPath = null;
        try
        {
            var directoryPath = Path.GetDirectoryName(filePath)
                ?? throw new SecurityStoreException("Đường dẫn kho bảo mật không có thư mục cha.");
            Directory.CreateDirectory(directoryPath);

            var boundedData = data with
            {
                AuditEntries = (data.AuditEntries ?? throw new SecurityStoreException(
                        "Thiếu nhật ký kiểm tra bảo mật."))
                    .OrderByDescending(entry => entry.CreatedAtUtc)
                    .Take(MaximumAuditEntries)
                    .ToArray()
            };
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(boundedData, JsonOptions);
            byte[] ciphertext;
            try
            {
                ciphertext = encryptionService.Protect(plaintext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }

            try
            {
                temporaryPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
                await File.WriteAllBytesAsync(temporaryPath, ciphertext, cancellationToken);
                File.Move(temporaryPath, filePath, true);
                temporaryPath = null;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(ciphertext);
            }
        }
        catch (IOException exception)
        {
            throw new SecurityStoreException("Không thể lưu kho bảo mật.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SecurityStoreException("Không có quyền truy cập kho bảo mật.", exception);
        }
        catch (CryptographicException exception)
        {
            throw new SecurityStoreException("DPAPI không thể mã hóa kho bảo mật.", exception);
        }
        catch (Win32Exception exception)
        {
            throw new SecurityStoreException("DPAPI không thể mã hóa kho bảo mật.", exception);
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            _gate.Release();
        }
    }
}
