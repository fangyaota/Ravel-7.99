namespace Ravel.Extensions;

using System.Security.Cryptography;
using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class HashNative
{
    [RavelFn("HashBytes")]
    public static RuntimeValue HashBytes(RuntimeValue algo, RuntimeValue data) => Guarded(Messages.T("ext.hash.op_bytes"), () =>
        BytesList(Algorithm(algo).ComputeHash(Bytes(data, Messages.T("ext.hash.arg_data", "HashBytes")))));

    [RavelFn("HashFile")]
    public static RuntimeValue HashFile(RuntimeValue algo, RuntimeValue path) => Guarded(Messages.T("ext.hash.op_file"), () =>
    {
        var p = PathOf(path, "HashFile");
        NeedFile(p, Messages.T("ext.hash.op_file"));
        using var file = File.OpenRead(p);
        return BytesList(Algorithm(algo).ComputeHash(file));
    });

    [RavelFn("HmacBytes")]
    public static RuntimeValue HmacBytes(RuntimeValue algo, RuntimeValue key, RuntimeValue data) => Guarded(Messages.T("ext.hash.op_hmac"), () =>
    {
        using var mac = Hmac(algo, Bytes(key, Messages.T("ext.hash.arg_key", "HmacBytes")));
        return BytesList(mac.ComputeHash(Bytes(data, Messages.T("ext.hash.arg_data", "HmacBytes"))));
    });

    private static readonly Dictionary<string, (Func<HashAlgorithm> Plain, Func<byte[], HMAC> Mac)> Algos = new()
    {
        ["sha256"] = (() => SHA256.Create(), key => new HMACSHA256(key)),
        ["sha512"] = (() => SHA512.Create(), key => new HMACSHA512(key)),
        ["sha1"] = (() => SHA1.Create(), key => new HMACSHA1(key)),
        ["md5"] = (() => MD5.Create(), key => new HMACMD5(key)),
    };

    private static HashAlgorithm Algorithm(RuntimeValue v) => Lookup(Text(v, Messages.T("ext.hash.arg_algorithm")).Value).Plain();

    private static HMAC Hmac(RuntimeValue v, byte[] key) => Lookup(Text(v, Messages.T("ext.hash.arg_algorithm")).Value).Mac(key);

    private static (Func<HashAlgorithm> Plain, Func<byte[], HMAC> Mac) Lookup(string name)
        => Algos.TryGetValue(Normalize(name), out var algo) ? algo : throw Unknown(name);

    private static RuntimeException Unknown(string name)
        => Fail(Messages.T("ext.hash.unknown_algorithm", name));

    private static string Normalize(string name) => name.Replace("-", "").Replace("_", "").ToLowerInvariant();
}
