namespace Ravel.Extensions;

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class TlsKit
{
    [RavelFn("HttpMakeCert")]
    public static RuntimeValue HttpMakeCert(RuntimeValue a) => Guarded(Messages.T("ext.tls.op_sign_cert"), () =>
    {
        var cfg = Dict(a, Messages.T("ext.tls.arg_make_cert", "HttpMakeCert"));
        var path = PathOf(Opt(cfg, "path") ?? throw Fail(Messages.T("ext.tls.path_required", "HttpMakeCert"), ErrorKind.Argument),
                          Messages.T("ext.tls.arg_path", "HttpMakeCert"));
        NeedParentDir(path, Messages.T("ext.tls.arg_cert"));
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

    internal static X509Certificate2 LoadCert(string cert, string key, string password)
    {
        if (!File.Exists(cert)) throw Fail(Messages.T("ext.tls.cert_not_found", cert), ErrorKind.Io);
        if (key.Length > 0)
        {
            if (!File.Exists(key)) throw Fail(Messages.T("ext.tls.key_not_found", key), ErrorKind.Io);
            using var pem = X509Certificate2.CreateFromPemFile(cert, key);
            return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), null);
        }

        return X509CertificateLoader.LoadPkcs12FromFile(cert, password);
    }
}
