namespace Ravel.Extensions;

using System.Security.Cryptography;
using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class HashNative
{
    [RavelFn("HashBytes")]
    public static RuntimeValue HashBytes(RuntimeValue algo, RuntimeValue data) => Guarded("算摘要", () =>
        BytesList(Algorithm(algo).ComputeHash(Bytes(data, "HashBytes 的数据"))));

    [RavelFn("HashFile")]
    public static RuntimeValue HashFile(RuntimeValue algo, RuntimeValue path) => Guarded("算文件摘要", () =>
    {
        var p = PathOf(path, "HashFile");
        NeedFile(p, "算文件摘要");
        using var file = File.OpenRead(p);
        return BytesList(Algorithm(algo).ComputeHash(file));
    });

    [RavelFn("HmacBytes")]
    public static RuntimeValue HmacBytes(RuntimeValue algo, RuntimeValue key, RuntimeValue data) => Guarded("算 HMAC", () =>
    {
        using var mac = Hmac(algo, Bytes(key, "HmacBytes 的密钥"));
        return BytesList(mac.ComputeHash(Bytes(data, "HmacBytes 的数据")));
    });

    // **一张表说明一件事**：认识哪几种算法、每种怎么造。
    // 原来这儿是两段一字不差的 `switch`（摘要一遍、HMAC 一遍），算法名写了两处 ——
    // 加一种算法得动两处，漏一处就成"摘要认得、HMAC 报不认得"那种一半对一半错的状态，
    // 而且这种错只有在真去用 HMAC 时才露，平时测摘要测不出来。
    // 合成一张 (名字 → 摘要工厂, MAC 工厂) 之后，加算法只加一行，两条路同进同退。
    private static readonly Dictionary<string, (Func<HashAlgorithm> Plain, Func<byte[], HMAC> Mac)> Algos = new()
    {
        ["sha256"] = (() => SHA256.Create(), key => new HMACSHA256(key)),
        ["sha512"] = (() => SHA512.Create(), key => new HMACSHA512(key)),
        ["sha1"] = (() => SHA1.Create(), key => new HMACSHA1(key)),
        ["md5"] = (() => MD5.Create(), key => new HMACMD5(key)),
    };

    private static HashAlgorithm Algorithm(RuntimeValue v) => Lookup(Text(v, "算法名").Value).Plain();

    private static HMAC Hmac(RuntimeValue v, byte[] key) => Lookup(Text(v, "算法名").Value).Mac(key);

    // 查表**顺手归一化**：`sha-256` / `SHA_256` / `sha256` 都算同一种（见 `Normalize`）。
    // 查不到时报**用户写的那个名字**，不报归一化之后的 —— 后者用户认不出是自己哪句话写错了。
    private static (Func<HashAlgorithm> Plain, Func<byte[], HMAC> Mac) Lookup(string name)
        => Algos.TryGetValue(Normalize(name), out var algo) ? algo : throw Unknown(name);

    private static RuntimeException Unknown(string name)
        => Fail($"不认识的算法 '{name}'（有 sha256 / sha512 / sha1 / md5）");

    private static string Normalize(string name) => name.Replace("-", "").Replace("_", "").ToLowerInvariant();
}
