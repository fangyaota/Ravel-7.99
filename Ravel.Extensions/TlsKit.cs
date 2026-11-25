namespace Ravel.Extensions;

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

/// <summary>
/// 证书那一格:本地起 HTTPS 要的那张自签证书(<c>HttpMakeCert</c>),以及
/// <c>HttpListen</c> 读证书文件时用的 <see cref="LoadCert"/>。
///
/// 从 <c>ServerNative.cs</c> 里切出来的原因:签证书和"监听器怎么起、连接怎么收"没有共同的变化理由 ——
/// 前者是 <c>System.Security.Cryptography</c> 那套 API(以及"证书过期/私钥找不到"这类错),
/// 后者是并发与资源。混在一个文件里,改证书有效期得先翻过四百行网络代码。
/// 它仍然挂在 <c>Native</c> 模块下(<see cref="RavelModule"/>),所以 Ravel 那边的名字
/// <c>Native.HttpMakeCert</c> 不变。
/// </summary>
[RavelModule("Native")]
internal static class TlsKit
{
    [RavelFn("HttpMakeCert")]
    public static RuntimeValue HttpMakeCert(RuntimeValue a) => Guarded("签证书", () =>
    {
        var cfg = Dict(a, "HttpMakeCert 的参数");
        var path = PathOf(Opt(cfg, "path") ?? throw Fail("HttpMakeCert 要 path", ErrorKind.Argument),
                          "HttpMakeCert 的 path");
        NeedParentDir(path, "证书");
        var password = OptText(cfg, "password", "");
        var days = OptInt(cfg, "days", 365);
        var names = Opt(cfg, "names") is ListVal ls && ls.Elements.Count > 0
            ? ls.Elements.Select(x => Show(x)).ToArray()
            : new[] { "localhost", "127.0.0.1" };

        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=" + names[0], rsa, HashAlgorithmName.SHA256,
                                         RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        foreach (var n in names)
        {
            if (IPAddress.TryParse(n, out var ip)) san.AddIpAddress(ip);
            else san.AddDnsName(n);
        }

        req.CertificateExtensions.Add(san.Build());
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));

        using var cert = req.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(days));
        File.WriteAllBytes(path, cert.Export(X509ContentType.Pfx, password));
        return new StringVal(path);
    });

    /// <summary>
    /// 读一张现成的证书:要么 PEM(证书 + 私钥两个文件),要么 PKCS#12(单文件,可能带口令)。
    /// 两条路都是"先读成 X509Certificate2 再挂到监听器上",所以收在一处。
    /// </summary>
    internal static X509Certificate2 LoadCert(string cert, string key, string password)
    {
        if (!File.Exists(cert)) throw Fail($"找不到证书文件：{cert}", ErrorKind.Io);
        if (key.Length > 0)
        {
            if (!File.Exists(key)) throw Fail($"找不到私钥文件：{key}", ErrorKind.Io);
            using var pem = X509Certificate2.CreateFromPemFile(cert, key);
            return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), null);
        }

        return X509CertificateLoader.LoadPkcs12FromFile(cert, password);
    }
}
