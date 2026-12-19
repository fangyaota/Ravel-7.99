using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class ServerNative
{

    [RavelFn("HttpdMaxHead")]
    public static RuntimeValue HttpdMaxHead(RuntimeValue a)
    {
        if (a is not VoidVal) HttpWire.MaxHead = Limit("Httpd.MaxHead", a);
        return IntVal.Of(HttpWire.MaxHead);
    }

    [RavelFn("HttpdDrainCap")]
    public static RuntimeValue HttpdDrainCap(RuntimeValue a)
    {
        if (a is not VoidVal) HttpWire.DrainCap = Limit("Httpd.DrainCap", a);
        return IntVal.Of(HttpWire.DrainCap);
    }

    [RavelFn("HttpdMaxBody")]
    public static RuntimeValue HttpdMaxBody(RuntimeValue a)
    {
        if (a is not VoidVal) DefaultMaxBody = Limit("Httpd.MaxBody", a);
        return IntVal.Of(DefaultMaxBody);
    }
    private sealed class Listener
    {
        public TcpListener Tcp = null!;
        public X509Certificate2? Cert;
        public bool Closed;
        public int MaxBody = DefaultMaxBody;
    }

    private sealed class Conn
    {
        public TcpClient Client = null!;
        public Stream Stream = null!;
        public bool Closed;
        public int MaxBody;
        public int PendingBody;
    }

    // 监听器和连接共用一个号段：Close(handle) 只看号，两个桶的号必须互不重复
    private static readonly HandleIds Ids = new();

    private static DictVal Gone => new([]);

    [RavelFn("HttpListen")]
    public static RuntimeValue HttpListen(RuntimeValue a) => Guarded(Messages.T("ext.http.op_listen"), () =>
    {
        var cfg = Dict(a, Messages.T("ext.http.arg_listen_config", "HttpListen"));
        var port = OptInt(cfg, "port", 8080);
        var host = OptText(cfg, "host", "127.0.0.1");
        var backlog = OptInt(cfg, "backlog", 128);
        if (port is < 0 or > 65535) throw Fail(Messages.T("ext.http.port_range", port), ErrorKind.Value);

        var cert = OptText(cfg, "cert", "");
        var key = OptText(cfg, "key", "");
        var password = OptText(cfg, "password", "");

        var maxBody = OptInt(cfg, "max", 0);
        if (maxBody <= 0) maxBody = DefaultMaxBody;

        var listener = new Listener
        {
            Tcp = new TcpListener(Address(host), port),
            Cert = cert.Length == 0 ? null : TlsKit.LoadCert(cert, key, password),
            MaxBody = maxBody,
        };
        listener.Tcp.Start(backlog);
        var id = HandleKit<Listener>.Add(Ids, listener);
        var bound = ((IPEndPoint)listener.Tcp.LocalEndpoint).Port;
        var scheme = listener.Cert is null ? "http" : "https";
        return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("handle")] = IntVal.Of(id),
            [new StringVal("port")] = IntVal.Of(bound),

            [new StringVal("url")] = new StringVal($"{scheme}://{Show2Host(host)}:{bound}"),
        });
    });

    [RavelFn("HttpAccept")]
    public static RuntimeValue HttpAccept(RuntimeValue handle)
        => new WaitableVal(Accept(Int(handle, Messages.T("ext.http.arg_handle", "HttpAccept"))));

    private static async Task<RuntimeValue> Accept(int id)
    {
        while (true)
        {
            if (!HandleKit<Listener>.TryGet(id, out var l) || l.Closed) return Gone;

            TcpClient client;
            try
            {
                client = await l.Tcp.AcceptTcpClientAsync();
            }
            catch (Exception)
            {
                return Gone;
            }

            Stream stream = client.GetStream();
            var tls = false;
            if (l.Cert is { } c)
            {
                var ssl = new SslStream(stream, leaveInnerStreamOpen: false);
                try
                {
                    await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                    {
                        ServerCertificate = c,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    });
                }
                catch (Exception)
                {
                    ssl.Dispose();
                    client.Dispose();
                    continue;
                }

                stream = ssl;
                tls = true;
            }

            var connId = HandleKit<Conn>.Add(Ids, new Conn { Client = client, Stream = stream, MaxBody = l.MaxBody });
            var peer = client.Client.RemoteEndPoint?.ToString() ?? "";
            return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
            {
                [new StringVal("conn")] = IntVal.Of(connId),
                [new StringVal("peer")] = new StringVal(peer),
                [new StringVal("tls")] = new BoolVal(tls),
            });
        }
    }

    [RavelFn("HttpRead")]
    public static RuntimeValue HttpRead(RuntimeValue conn, RuntimeValue idle)
        => new WaitableVal(Read(Int(conn, Messages.T("ext.http.arg_handle", "HttpRead")), Int(idle, Messages.T("ext.http.arg_idle_timeout", "HttpRead"))));

    private static async Task<RuntimeValue> Read(int id, int idleMs)
    {
        if (!HandleKit<Conn>.TryGet(id, out var c) || c.Closed) return Gone;

        try
        {
            using var cts = new CancellationTokenSource(
                idleMs > 0 ? TimeSpan.FromMilliseconds(idleMs) : Timeout.InfiniteTimeSpan);

            var head = await HttpWire.ReadHead(c.Stream, cts.Token);
            if (head is null) return Gone;

            var (headText, extra) = head.Value;
            return await Parse(c, headText, extra, cts.Token);
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException)
        {
            return Gone;
        }
    }

    private static async Task<RuntimeValue> Parse(Conn c, string headText, byte[] extra, CancellationToken ct)
    {
        if (!HttpWire.TryParseHead(headText, out var head, out var badLine))
            throw Fail(Messages.T("ext.http.bad_request_line", badLine), ErrorKind.Io);

        var headDict = new Dictionary<RuntimeValue, RuntimeValue>();
        foreach (var (k, v) in head.Headers) headDict[new StringVal(k)] = new StringVal(string.Join(", ", v));

        if (head.Headers.ContainsKey("transfer-encoding"))
            throw Fail(Messages.T("ext.http.transfer_encoding"),
                       ErrorKind.Io);

        var want = 0;
        if (head.Headers.TryGetValue("content-length", out var cl))
        {
            if (!int.TryParse(cl[0], out var size) || size < 0)
            {
                var bad = System.Text.Encoding.UTF8.GetBytes(Messages.T("http.bad_content_length", cl[0]));
                var (badHead, _, _) = HttpWire.BuildHead(400, [], bad.Length, close: true);
                await c.Stream.WriteAsync(badHead, ct);
                await c.Stream.WriteAsync(bad, ct);
                await c.Stream.FlushAsync(ct);
                return Gone;
            }

            want = size;
        }

        if (want > c.MaxBody)
        {

            c.PendingBody = want;
            return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
            {
                [new StringVal("method")] = new StringVal(head.Method),
                [new StringVal("path")] = new StringVal(Uri.UnescapeDataString(head.Path)),
                [new StringVal("query")] = new StringVal(head.Query),
                [new StringVal("version")] = new StringVal(head.Version),
                [new StringVal("headers")] = new DictVal(headDict),
                [new StringVal("body")] = BytesList([]),
                [new StringVal("keepAlive")] = new BoolVal(false),
                [new StringVal("oversize")] = new BoolVal(true),

                [new StringVal("why")] = new StringVal(
                    Messages.T("ext.http.body_too_large", NetNative.Human(c.MaxBody), NetNative.Human(want))),
            });
        }

        c.PendingBody = 0;
        var body = await HttpWire.ReadBody(c.Stream, want, extra, ct);

        var keep = head.Version.Contains("1.1");
        if (head.Headers.TryGetValue("connection", out var connHdr))
        {
            var v = string.Join(",", connHdr).ToLowerInvariant();
            if (v.Contains("close")) keep = false;
            else if (v.Contains("keep-alive")) keep = true;
        }

        return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("method")] = new StringVal(head.Method),
            [new StringVal("path")] = new StringVal(Uri.UnescapeDataString(head.Path)),
            [new StringVal("query")] = new StringVal(head.Query),
            [new StringVal("version")] = new StringVal(head.Version),
            [new StringVal("headers")] = new DictVal(headDict),
            [new StringVal("body")] = BytesList(body),
            [new StringVal("keepAlive")] = new BoolVal(keep),
        });
    }

    [RavelFn("HttpAnswer")]
    public static RuntimeValue HttpAnswer(RuntimeValue a)
        => new WaitableVal(Answer(Dict(a, Messages.T("ext.http.arg_answer_response", "HttpAnswer"))));

    private static async Task<RuntimeValue> Answer(DictVal resp)
    {
        var connArg = Opt(resp, "conn") ?? throw Fail(Messages.T("ext.http.conn_required"), ErrorKind.Argument);
        var id = Int(connArg, Messages.T("ext.http.arg_conn", "HttpAnswer"));
        if (!HandleKit<Conn>.TryGet(id, out var c) || c.Closed)
            throw Fail(Messages.T("ext.http.conn_gone"), ErrorKind.Io);

        var status = OptInt(resp, "status", 200);
        var body = Opt(resp, "body") is { } b ? Bytes(b, Messages.T("ext.http.arg_body", "HttpAnswer")) : Array.Empty<byte>();
        var close = OptBool(resp, "close", true);
        var omitBody = OptBool(resp, "omit_body", false);

        var headers = new List<(string Name, string Value)>();
        if (Opt(resp, "headers") is DictVal hs)
        {
            foreach (var (k, v) in hs.Entries)
            {
                var name = k as StringVal ?? throw Fail(Messages.T("ext.http.response_header_name_not_string", k.Type), ErrorKind.Type);
                headers.Add((name.Value, Show(v)));
            }
        }

        var (head, closeOut, bodyless) = HttpWire.BuildHead(status, headers, body.Length, close);
        close = closeOut;

        try
        {
            await c.Stream.WriteAsync(head);
            if (!bodyless && !omitBody && body.Length > 0) await c.Stream.WriteAsync(body);
            await c.Stream.FlushAsync();
        }
        catch (Exception)
        {
            return Void;
        }

        if (close)
        {

            if (c.PendingBody > 0) await HttpWire.Drain(c.Stream, c.PendingBody);
            Close(id);
        }
        return Narrow(head.Length + (long)body.Length);
    }

    [RavelFn("HttpClose")]
    public static RuntimeValue HttpClose(RuntimeValue handle)
    {
        var id = Int(handle, Messages.T("ext.http.arg_handle", "HttpClose"));
        Close(id);
        return Void;
    }

    private static void Close(int id)
    {
        if (HandleKit<Conn>.Remove(id, out var c)) Dispose(c);
        else if (HandleKit<Listener>.Remove(id, out var l)) DisposeListen(l);
    }

    private static void Dispose(Conn c)
    {
        c.Closed = true;
        try { c.Stream.Dispose(); } catch (Exception) {  }
        try { c.Client.Dispose(); } catch (Exception) {  }
    }

    private static void DisposeListen(Listener l)
    {
        l.Closed = true;
        try { l.Tcp.Stop(); } catch (Exception) {  }
        l.Cert?.Dispose();
    }

    private static IPAddress Address(string host) => host switch
    {
        "" or "localhost" or "127.0.0.1" => IPAddress.Loopback,
        "0.0.0.0" or "*" => IPAddress.Any,
        "::1" => IPAddress.IPv6Loopback,
        _ => IPAddress.TryParse(host, out var ip)
            ? ip
            : throw Fail(Messages.T("ext.http.bad_host", host), ErrorKind.Value),
    };

    private static string Show2Host(string host) => host is "0.0.0.0" or "*" ? "127.0.0.1" : host;

    private static int DefaultMaxBody = 16 * 1024 * 1024;
}
