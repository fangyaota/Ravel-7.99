using System.Security.Cryptography;

namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class CryptoNative
{
    [RavelFn("AesSeal")]
    public static RuntimeValue AesSeal(RuntimeValue key, RuntimeValue nonce, RuntimeValue data) => Crypt(Messages.T("ext.crypto.op_seal"), () =>
    {
        var k = Key(key, "AesSeal");
        var n = Nonce(nonce, "AesSeal");
        var plain = Bytes(data, Messages.T("ext.crypto.arg_data", "AesSeal"));

        var cipher = new byte[plain.Length];
        var tag = new byte[TagBytes];
        using var aes = new AesGcm(k, TagBytes);
        aes.Encrypt(n, plain, cipher, tag);

        return BytesList([.. cipher, .. tag]);
    });

    [RavelFn("AesOpen")]
    public static RuntimeValue AesOpen(RuntimeValue key, RuntimeValue nonce, RuntimeValue blob) => Crypt(Messages.T("ext.crypto.op_open"), () =>
    {
        var k = Key(key, "AesOpen");
        var n = Nonce(nonce, "AesOpen");
        var all = Bytes(blob, Messages.T("ext.crypto.arg_ciphertext", "AesOpen"));
        if (all.Length < TagBytes)
            throw Fail(Messages.T("ext.crypto.ciphertext_too_short", TagBytes, all.Length), ErrorKind.Value);

        var cipher = all[..^TagBytes];
        var tag = all[^TagBytes..];
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(k, TagBytes);
        try
        {
            aes.Decrypt(n, cipher, tag, plain);
        }
        catch (CryptographicException)
        {
            throw Fail(Messages.T("ext.crypto.open_failed"), ErrorKind.Value);
        }

        return BytesList(plain);
    });

    [RavelFn("Pbkdf2")]
    public static RuntimeValue Pbkdf2(RuntimeValue password, RuntimeValue salt, RuntimeValue rounds) => Crypt(Messages.T("ext.crypto.op_derive_key"), () =>
    {
        var r = Int(rounds, Messages.T("ext.crypto.arg_rounds", "Pbkdf2"));
        if (r < 1)
            throw Fail(Messages.T("ext.crypto.bad_rounds", r), ErrorKind.Value);

        return BytesList(Rfc2898DeriveBytes.Pbkdf2(
            Bytes(password, Messages.T("ext.crypto.arg_password", "Pbkdf2")), Bytes(salt, Messages.T("ext.crypto.arg_salt", "Pbkdf2")),
            r, HashAlgorithmName.SHA256, KeyBytes));
    });

    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private static byte[] Key(RuntimeValue v, string what)
    {
        var k = Bytes(v, Messages.T("ext.crypto.arg_key", what));
        if (k.Length != KeyBytes)
            throw Fail(
                Messages.T("ext.crypto.bad_key_size", what, KeyBytes, k.Length), ErrorKind.Value);
        return k;
    }

    private static byte[] Nonce(RuntimeValue v, string what)
    {
        var n = Bytes(v, Messages.T("ext.crypto.arg_nonce", what));
        if (n.Length != NonceBytes)
            throw Fail(Messages.T("ext.crypto.bad_nonce_size", what, NonceBytes, n.Length), ErrorKind.Value);
        return n;
    }

    private static RuntimeValue Crypt(string what, Func<RuntimeValue> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or NotSupportedException
                                   or PlatformNotSupportedException)
        {
            throw Fail(Messages.T("ext.crypto.operation_failed", what, ex.Message), ErrorKind.Io);
        }
    }
}
