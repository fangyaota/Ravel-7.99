using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;

namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class NetNative
{

    [RavelFn("HttpReq")]
    public static RuntimeValue HttpReq(RuntimeValue a)
        => Http(Messages.T("ext.net.op_request"), () => Send(Dict(a, Messages.T("ext.net.arg_request", "HttpReq")), null));

    [RavelFn("HttpReqTask")]
    public static RuntimeValue HttpReqTask(RuntimeValue a)
        => new WaitableVal(HttpAsync(Messages.T("ext.net.op_request"), () => Send(Dict(a, Messages.T("ext.net.arg_request", "HttpReq")), null)));

    [RavelFn("HttpDownload")]
    public static RuntimeValue HttpDownload(RuntimeValue a)
        => Http(Messages.T("ext.net.op_download"), () => Download(a));

    [RavelFn("HttpDownloadTask")]
    public static RuntimeValue HttpDownloadTask(RuntimeValue a)
        => new WaitableVal(HttpAsync(Messages.T("ext.net.op_download"), () => Download(a)));

    [RavelFn("HttpUpload")]
    public static RuntimeValue HttpUpload(RuntimeValue a)
        => Http(Messages.T("ext.net.op_upload"), () => Upload(a));

    [RavelFn("HttpUploadTask")]
    public static RuntimeValue HttpUploadTask(RuntimeValue a)
        => new WaitableVal(HttpAsync(Messages.T("ext.net.op_upload"), () => Upload(a)));

    private static async Task<RuntimeValue> Download(RuntimeValue a)
    {
        var req = Dict(a, Messages.T("ext.net.arg_request", "HttpDownload"));
        var path = OptText(req, "path", "");
        NeedParentDir(path, Messages.T("ext.net.op_download"));
        await using var file = new FileStream(path, FileMode.Create, FileAccess.Write,
                                              FileShare.Read, bufferSize: 81920, useAsync: true);
        return await Send(req, file);
    }

    private static Task<RuntimeValue> Upload(RuntimeValue a)
    {
        var req = Dict(a, Messages.T("ext.net.arg_request", "HttpUpload"));
        var path = OptText(req, "path", "");
        NeedFile(path, Messages.T("ext.net.arg_upload_file"));
        return Send(req, null, path, OptText(req, "field", "file"));
    }

    [RavelFn("HttpTimeoutMs")]
    public static RuntimeValue HttpTimeoutMs(RuntimeValue a)
    {
        if (a is not VoidVal) DefaultTimeoutMs = Limit("Http.TimeoutMs", a);
        return IntVal.Of(DefaultTimeoutMs);
    }

    [RavelFn("HttpMaxBytes")]
    public static RuntimeValue HttpMaxBytes(RuntimeValue a)
    {
        if (a is not VoidVal) DefaultMaxBytes = Limit("Http.MaxBytes", a);
        return IntVal.Of(DefaultMaxBytes);
    }

    [RavelFn("DecodeText")]
    public static RuntimeValue DecodeText(RuntimeValue a, RuntimeValue b) => Guarded(Messages.T("ext.net.op_decode_text"), () =>
        new StringVal(Decode(Bytes(a, Messages.T("ext.net.arg_bytes", "DecodeText")), Text(b, Messages.T("ext.net.arg_charset", "DecodeText")).Value)));

    public static readonly HttpClient Web = MakeWeb(true, false);
    public static readonly HttpClient WebNoRedirect = MakeWeb(false, false);
    public static readonly HttpClient WebLax = MakeWeb(true, true);
    public static readonly HttpClient WebLaxNoRedirect = MakeWeb(false, true);

    public static HttpClient MakeWeb(bool follow, bool insecure)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = follow,
            MaxAutomaticRedirections = 10,
            AutomaticDecompression = DecompressionMethods.All,
        };

        if (insecure) handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;

        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public static async Task<RuntimeValue> Send(DictVal req, Stream? bodyOut, string? uploadPath = null, string field = "file")
    {
        var url = OptText(req, "url", "");
        if (url.Length == 0) throw Fail(Messages.T("ext.net.missing_url"), ErrorKind.Argument);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var target) ||
            (target.Scheme != Uri.UriSchemeHttp && target.Scheme != Uri.UriSchemeHttps))
            throw Fail(Messages.T("ext.net.bad_url", url), ErrorKind.Value);

        var what = OptText(req, "method", uploadPath is null ? "GET" : "POST");
        var timeout = OptInt(req, "timeout", DefaultTimeoutMs);
        var max = OptInt(req, "max", 0) is var m && m > 0 ? m : DefaultMaxBytes;

        using var msg = new HttpRequestMessage(new HttpMethod(what), target);
        if (Opt(req, "headers") is DictVal hs) ApplyHeaders(msg, hs);
        if (uploadPath is { } up)
        {
            var form = new MultipartFormDataContent();
            form.Add(new StreamContent(File.OpenRead(up)), field, Path.GetFileName(up));
            msg.Content = form;
        }
        else if (Opt(req, "bodyFile") is StringVal bf)
        {
            NeedFile(bf.Value, Messages.T("ext.net.arg_upload_file"));
            msg.Content = new StreamContent(File.OpenRead(bf.Value));
        }
        else if (Opt(req, "body") is { } body)
        {
            msg.Content = new ByteArrayContent(Bytes(body, Messages.T("ext.net.arg_request_body")));
        }

        using var cts = new CancellationTokenSource(timeout <= 0 ? Timeout.Infinite : timeout);
        var follow = OptBool(req, "follow", true);
        var lax = OptBool(req, "insecure", false);
        var client = (follow, lax) switch
        {
            (true, false) => Web,
            (false, false) => WebNoRedirect,
            (true, true) => WebLax,
            _ => WebLaxNoRedirect,
        };
        try
        {

            using var resp = await client.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            var entries = new Dictionary<RuntimeValue, RuntimeValue>
            {
                [new StringVal("status")] = IntVal.Of((int)resp.StatusCode),
                [new StringVal("reason")] = new StringVal(resp.ReasonPhrase ?? ""),
                [new StringVal("headers")] = HeaderDict(resp),

                [new StringVal("url")] = new StringVal(resp.RequestMessage?.RequestUri?.ToString() ?? url),
            };
            if (bodyOut is null)
            {
                using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                entries[new StringVal("body")] = BytesList(await ReadCapped(stream, max, url, cts.Token));
            }
            else
            {
                using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                entries[new StringVal("bytes")] = Narrow(await CopyTo(stream, bodyOut, cts.Token));
            }

            return new DictVal(entries);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            throw Fail(Messages.T("ext.net.timeout", what, url, timeout), ErrorKind.Io);
        }
        catch (HttpRequestException ex)
        {

            throw Fail(Messages.T("ext.net.request_failed", what, url, Why(ex)), ErrorKind.Io);
        }
    }

    public static string Why(HttpRequestException ex) => ex.HttpRequestError switch
    {
        HttpRequestError.NameResolutionError => Messages.T("ext.net.err_name_resolution"),
        HttpRequestError.ConnectionError when ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused }
            => Messages.T("ext.net.err_connection_refused"),
        HttpRequestError.ConnectionError => Messages.T("ext.net.err_connection"),
        HttpRequestError.SecureConnectionError => Messages.T("ext.net.err_tls_handshake"),
        HttpRequestError.InvalidResponse => Messages.T("ext.net.err_bad_response"),
        _ => ex.Message,
    };

    public static void ApplyHeaders(HttpRequestMessage msg, DictVal headers)
    {
        foreach (var (k, v) in headers.Entries)
        {
            var name = k as StringVal ?? throw Fail(Messages.T("ext.net.header_name_not_string", k.Type), ErrorKind.Type);
            var values = (v is ListVal l ? l.Elements : [v]).Select(x => Show(x)).ToArray();
            if (name.Value.Contains('\r') || name.Value.Contains('\n')
                || values.Any(x => x.Contains('\r') || x.Contains('\n')))
                throw Fail(Messages.T("http.bad_header", name.Value, string.Join(", ", values)), ErrorKind.Io);
            if (!msg.Headers.TryAddWithoutValidation(name.Value, values))
            {
                msg.Content ??= new ByteArrayContent([]);
                msg.Content.Headers.TryAddWithoutValidation(name.Value, values);
            }
        }
    }

    public static DictVal HeaderDict(HttpResponseMessage resp)
    {
        var merged = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        void Take(IEnumerable<KeyValuePair<string, IEnumerable<string>>> src)
        {
            foreach (var (name, values) in src)
            {
                var key = name.ToLowerInvariant();
                if (!merged.TryGetValue(key, out var list)) merged[key] = list = [];
                list.AddRange(values);
            }
        }

        Take(resp.Headers);
        Take(resp.Content.Headers);

        return new DictVal(merged.ToDictionary(
            kv => (RuntimeValue)new StringVal(kv.Key),
            kv => (RuntimeValue)new StringVal(string.Join(", ", kv.Value))));
    }

    public static async Task<byte[]> ReadCapped(Stream s, long cap, string url, CancellationToken ct)
    {
        var ms = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = await s.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
        {
            if (ms.Length + n > cap)
                throw Fail(
                    Messages.T("ext.net.response_too_large", Human(cap), url), ErrorKind.Io);
            ms.Write(buffer, 0, n);
        }

        return ms.ToArray();
    }

    public static string Human(long n)
        => n >= 1024 * 1024 ? $"{n / (1024 * 1024)} MB"
         : n >= 1024 ? $"{n / 1024} KB"
         : Messages.T("ext.net.bytes_unit", n);

    public static async Task<long> CopyTo(Stream from, Stream to, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long total = 0;
        int n;
        while ((n = await from.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
        {
            await to.WriteAsync(buffer, 0, n, ct);
            total += n;
        }

        return total;
    }

    public static string Decode(byte[] bytes, string charset)
    {
        if (charset.Length == 0) return LenientUtf8.GetString(bytes);
        try
        {
            return Encoding.GetEncoding(charset.Trim().Trim('"', '\'')).GetString(bytes);
        }
        catch (ArgumentException)
        {
            return LenientUtf8.GetString(bytes);
        }
    }

    public static readonly UTF8Encoding LenientUtf8 = new(false, throwOnInvalidBytes: false);

    private static int DefaultTimeoutMs = 30_000;
    private static int DefaultMaxBytes = 16 * 1024 * 1024;

    private static readonly GuardRule[] NetFaults =
    [
        GuardRule.Keyed(IsNetFault, ErrorKind.Io, "ext.net.operation_failed"),
    ];

    public static RuntimeValue Http(string what, Func<Task<RuntimeValue>> body) => Await(HttpAsync(what, body));

    public static Task<RuntimeValue> HttpAsync(string what, Func<Task<RuntimeValue>> body)
        => GuardedAsync(what, body, NetFaults);

    private static bool IsNetFault(Exception ex)
        => ex is IOException or UnauthorizedAccessException or ArgumentException
           or NotSupportedException or InvalidOperationException
           or System.Security.SecurityException or System.Net.Sockets.SocketException;
}
