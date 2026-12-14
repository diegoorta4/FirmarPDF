using Android.Security.Keystore;
using FirmaPdf.Core.Storage;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using CryptographicException = System.Security.Cryptography.CryptographicException;

namespace FirmaPdf.Android;

/// <summary>Encrypts with a key that Android creates and never hands over, not even to this app.</summary>
internal sealed class KeystoreProtector : ISecretProtector
{
    private const string Store = "AndroidKeyStore";
    private const string KeyName = "signatures";
    private const string Algorithm = "AES/GCM/NoPadding";
    private const int NonceSize = 12;
    private const int TagBits = 128;

    public byte[] Protect(byte[] data) => Run(() =>
    {
        using var cipher = Cipher.GetInstance(Algorithm)!;
        cipher.Init(CipherMode.EncryptMode, GetKey());
        return [.. cipher.GetIV()!, .. cipher.DoFinal(data)!];
    });

    public byte[] Unprotect(byte[] data) => Run(() =>
    {
        if (data.Length <= NonceSize) throw new CryptographicException("The file is not complete.");
        using var cipher = Cipher.GetInstance(Algorithm)!;
        cipher.Init(CipherMode.DecryptMode, GetKey(), new GCMParameterSpec(TagBits, data, 0, NonceSize));
        return cipher.DoFinal(data, NonceSize, data.Length - NonceSize)!;
    });

    private static byte[] Run(Func<byte[]> work)
    {
        try
        {
            return work();
        }
        catch (GeneralSecurityException e)
        {
            throw new CryptographicException(e.Message, e);
        }
    }

    private static IKey GetKey()
    {
        var store = KeyStore.GetInstance(Store)!;
        store.Load(null);
        if (store.GetKey(KeyName, null) is { } saved) return saved;
        using var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
        generator.Init(new KeyGenParameterSpec.Builder(KeyName, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)!
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!
            .SetKeySize(256)
            .Build());
        return generator.GenerateKey()!;
    }
}
