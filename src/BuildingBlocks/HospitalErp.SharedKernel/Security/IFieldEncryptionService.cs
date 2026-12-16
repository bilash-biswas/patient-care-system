namespace HospitalErp.SharedKernel.Security;

/// <summary>
/// Authenticated encryption service (AES-256-GCM) for high-sensitivity PII fields at rest.
/// </summary>
public interface IFieldEncryptionService
{
    string? Encrypt(string? plaintext);
    string? Decrypt(string? ciphertext);
    string? Mask(string? plaintext);
}
