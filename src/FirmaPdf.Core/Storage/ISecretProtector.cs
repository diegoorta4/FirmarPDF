using System.Security.Cryptography;

namespace FirmaPdf.Core.Storage;

/// <summary>Encrypts what only this user, on this device, must be able to read.</summary>
public interface ISecretProtector
{
    /// <exception cref="CryptographicException">The system could not encrypt it.</exception>
    byte[] Protect(byte[] data);

    /// <exception cref="CryptographicException">It is damaged, or from another user or device.</exception>
    byte[] Unprotect(byte[] data);
}

/// <summary>Encrypts with the Windows user account.</summary>
public sealed class WindowsProtector : ISecretProtector
{
    public byte[] Protect(byte[] data) => OperatingSystem.IsWindows()
        ? ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)
        : throw new PlatformNotSupportedException();

    public byte[] Unprotect(byte[] data) => OperatingSystem.IsWindows()
        ? ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser)
        : throw new PlatformNotSupportedException();
}
