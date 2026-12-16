using System.Security.Cryptography;
using System.Text;
using HospitalErp.SharedKernel.Security;
using Microsoft.Extensions.Configuration;

namespace HospitalErp.Infrastructure.Security;

public sealed class AesGcmFieldEncryptionService : IFieldEncryptionService
{
    public const string CipherPrefix = "enc:v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public AesGcmFieldEncryptionService(IConfiguration? configuration = null)
    {
        var configured = configuration?["Security:FieldEncryptionKey"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var decoded = Convert.FromBase64String(configured.Trim());
            if (decoded.Length != 32)
            {
                throw new InvalidOperationException("Security:FieldEncryptionKey must be a base64-encoded 256-bit (32-byte) key.");
            }
            _key = decoded;
            return;
        }

        var envName = configuration?["ASPNETCORE_ENVIRONMENT"]
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        if (string.Equals(envName, "Production", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Security:FieldEncryptionKey must be configured in Production.");
        }

        // Deterministic 256-bit development/testing fallback key
        _key = SHA256.HashData(Encoding.UTF8.GetBytes("PatientCare-HospitalErp-Dev-Only-FieldKey-v1"));
    }

    public string? Encrypt(string? plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext)) return null;
        var trimmed = plaintext.Trim();
        if (trimmed.StartsWith(CipherPrefix, StringComparison.Ordinal))
        {
            return trimmed;
        }

        var plainBytes = Encoding.UTF8.GetBytes(trimmed);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[NonceSize + TagSize + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, combined, NonceSize, TagSize);
        Buffer.BlockCopy(cipherBytes, 0, combined, NonceSize + TagSize, cipherBytes.Length);

        return CipherPrefix + Convert.ToBase64String(combined);
    }

    public string? Decrypt(string? ciphertext)
    {
        if (string.IsNullOrWhiteSpace(ciphertext)) return null;
        var trimmed = ciphertext.Trim();
        if (!trimmed.StartsWith(CipherPrefix, StringComparison.Ordinal))
        {
            return trimmed;
        }

        var raw = Convert.FromBase64String(trimmed[CipherPrefix.Length..]);
        if (raw.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Invalid encrypted field payload.");
        }

        var nonce = raw.AsSpan(0, NonceSize);
        var tag = raw.AsSpan(NonceSize, TagSize);
        var cipher = raw.AsSpan(NonceSize + TagSize);
        var plainBytes = new byte[cipher.Length];

        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plainBytes);

        return Encoding.UTF8.GetString(plainBytes);
    }

    public string? Mask(string? plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext)) return null;
        var value = plaintext.StartsWith(CipherPrefix, StringComparison.Ordinal) ? Decrypt(plaintext) : plaintext.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        return value.Length <= 4 ? new string('*', value.Length) : new string('*', value.Length - 4) + value[^4..];
    }
}
