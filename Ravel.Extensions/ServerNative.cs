using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

/// <summary>
/// 这台服务器**活着的部分**:监听器与连接(那两张表 + 那两个号的分配)、以及 Ravel 侧看得见的
/// 六个原语。<c>HttpAsk</c> 那一边的报文读写搬到了 <c>HttpWire.cs</c>(只认 Stream 和 byte[]),
/// 签证书搬到了 <c>TlsKit.cs</c> —— 三层各有各的变化理由,见那两个文件顶上的说明。
///
/// 这里只剩"谁在听、谁连着、收摊时怎么关"和"从 Ravel 传来的 DictVal 怎么变成上面那些东西"。
/// </summary>
[RavelModule("Native")]
internal static class ServerNative
{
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
        public int MaxBody;                    // 从它那台监听器上抄下来的一次请求正文上限
        public int PendingBody;                // 因为超限**没去读**的那些字节(见 Parse / Answer)
    }

    private static readonly Dictionary<int, Listener> Listeners = [];
    private static readonly Dictionary<int, Conn> Conns = [];
    private static int _next;                 // 两种号共用一个计数器:号落在哪张表上一查便知

    private static DictVal Gone => new([]);

    // ── 起一台 ──

    [RavelFn("HttpListen")]
    public static RuntimeValue HttpListen(RuntimeValue a) => Guarded("监听", () =>
    {
        var cfg = Dict(a, "HttpListen 的配置");
        var port = OptInt(cfg, "port", 8080);
        var host = OptText(cfg, "host", "127.0.0.1");
        var backlog = OptInt(cfg, "backlog", 128);
        if (port is < 0 or > 65535) throw Fail($"端口要在 0..65535 之间，得到 {port}", ErrorKind.Value);

        var cert = OptText(cfg, "cert", "");
        var key = OptText(cfg, "key", "");
        var password = OptText(cfg, "password", "");

        // `max` 缺省/给 0 都当"用默认上限"(0 在 Ravel 那边是"没设")
        var maxBody = OptInt(cfg, "max", 0);
        if (maxBody <= 0) maxBody = DefaultMaxBody;

        var listener = new Listener
        {
            Tcp = new TcpListener(Address(host), port),
            Cert = cert.Length == 0 ? null : TlsKit.LoadCert(cert, key, password),
            MaxBody = maxBody,
        };
        listener.Tcp.Start(backlog);
        var id = ++_next;
        Listeners[id] = listener;
        var bound = ((IPEndPoint)listener.Tcp.LocalEndpoint).Port;
        var scheme = listener.Cert is null ? "http" : "https";
        return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("handle")] = IntVal.Of(id),
            [new StringVal("port")] = IntVal.Of(bound),
            // 绑 0 的时候只有绑完才知道是哪个端口,所以 url 在这儿拼 —— 不能由 Ravel 那边按
            // "我给的那个 port" 拼(它给的是 0)
            [new StringVal("url")] = new StringVal($"{scheme}://{Show2Host(host)}:{bound}"),
        });
    });

    [RavelFn("HttpAccept")]
    public static RuntimeValue HttpAccept(RuntimeValue handle)
        => new WaitableVal(Accept(Int(handle, "HttpAccept 的句柄")));

    private static async Task<RuntimeValue> Accept(int id)
    {
        while (true)
        {
            if (!Listeners.TryGetValue(id, out var l) || l.Closed) return Gone;

            TcpClient client;
            try
            {
                client = await l.Tcp.AcceptTcpClientAsync();
            }
            catch (Exception)
            {
                return Gone;                       // Stop() 了,或者监听器没了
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
                    ssl.Dispose();                 // 这一条扔了,接着等下一条
                    client.Dispose();
                    continue;
                }

                stream = ssl;
                tls = true;
            }

            var connId = ++_next;
            Conns[connId] = new Conn { Client = client, Stream = stream, MaxBody = l.MaxBody };
            var peer = client.Client.RemoteEndPoint?.ToString() ?? "";
            return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
            {
                [new StringVal("conn")] = IntVal.Of(connId),
                [new StringVal("peer")] = new StringVal(peer),
                [new StringVal("tls")] = new BoolVal(tls),
            });
        }
    }

    // ── 收一个请求 ──

    [RavelFn("HttpRead")]
    public static RuntimeValue HttpRead(RuntimeValue conn, RuntimeValue idle)
        => new WaitableVal(Read(Int(conn, "HttpRead 的句柄"), Int(idle, "HttpRead 的空闲超时")));

    private static async Task<RuntimeValue> Read(int id, int idleMs)
    {
        if (!Conns.TryGetValue(id, out var c) || c.Closed) return Gone;

        try
        {
            using var cts = new CancellationTokenSource(
                idleMs > 0 ? TimeSpan.FromMilliseconds(idleMs) : Timeout.InfiniteTimeSpan);

            var head = await HttpWire.ReadHead(c.Stream, cts.Token);
            if (head is null) return Gone;         // 对面关了 / 空转超时

            var (headText, extra) = head.Value;
            return await Parse(c, headText, extra, cts.Token);
        }
        catch (Exception)
        {
            // 对面把连接掐了、或者读到一半断了 —— **这是网络上的家常便饭,不是这台服务器的错**。
            // 当"这一条结束了"交回空 dict,让库里那条 while 正常收摊(和 LoopbackServer.Serve 一个态度)。
            //
            // 这一网把**所有**异常都收了,包括"请求头太大""请求行读不动""用了 Transfer-Encoding":
            // 拆出 HttpWire 之前它们也是这么被收掉的 —— 报错要按"这一条连接结束了"来认,
            // 而不是让一个坏请求把整个 accept 循环带走。
            return Gone;
        }
    }

    /// <summary>
    /// 把一段已经读进来的头(字符串)+ 溢出到头的正文开头(字节)变成 Ravel 那张请求表。
    /// **格式层面的事已经在 <see cref="HttpWire"/> 做完了**,这儿只做三件 Ravel 侧的决定:
    /// 头怎么变成 <c>DictVal</c>、正文超限时怎么交回一个带 <c>oversize</c> 的请求、keep-alive 怎么定。
    /// </summary>
    private static async Task<RuntimeValue> Parse(Conn c, string headText, byte[] extra, CancellationToken ct)
    {
        if (!HttpWire.TryParseHead(headText, out var head, out var badLine))
            throw Fail($"请求行读不动：{badLine}", ErrorKind.Io);

        // 头一律小写、重复的用 ", " 连起来 —— 和 NetNative.HeaderDict 一个口径
        var headDict = new Dictionary<RuntimeValue, RuntimeValue>();
        foreach (var (k, v) in head.Headers) headDict[new StringVal(k)] = new StringVal(string.Join(", ", v));

        if (head.Headers.ContainsKey("transfer-encoding"))
            throw Fail("请求正文用了 Transfer-Encoding（chunked）—— 这儿只认 Content-Length，不猜",
                       ErrorKind.Io);

        var want = 0;
        if (head.Headers.TryGetValue("content-length", out var cl) && int.TryParse(cl[0], out var size)) want = size;

        // **超过上限就一个字都不读**:读了再丢等于"对面说多大我们就读多大",那个顶就白设了。
        // 交回一个带 `oversize` 的请求(正文空的),**连接明确标成不再复用** —— 库里那头据此
        // 回 413 然后断。之所以不是在这儿直接抛:抛了连接任务是没了,对面看到的只是断线,
        // 连句人话都收不到。
        if (want > c.MaxBody)
        {
            // 记下"有多少正文还在路上" —— 回完 413 要**把它收干净再关**(见 `Answer` 里的
            // 那一小段)。不收的话关这个连接会发 RST,对面看不到刚写出去的 413。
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
                // 文案在这儿拼成一整句 —— 和 `NetNative.Why` 一个道理:**报错只有一份**
                [new StringVal("why")] = new StringVal(
                    $"请求正文太大（超过 {NetNative.Human(c.MaxBody)}，它说 {NetNative.Human(want)}）"),
            });
        }

        // 正文正常读完了(或者本来就没有),把"还欠着"那笔账清掉
        c.PendingBody = 0;
        var body = await HttpWire.ReadBody(c.Stream, want, extra, ct);

        // 默认:HTTP/1.1 一直连着,HTTP/1.0 收完就断。`Connection` 头能盖掉它。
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

    // ── 回一个响应 ──

    [RavelFn("HttpAnswer")]
    public static RuntimeValue HttpAnswer(RuntimeValue a)
        => new WaitableVal(Answer(Dict(a, "HttpAnswer 的响应")));

    private static async Task<RuntimeValue> Answer(DictVal resp)
    {
        var connArg = Opt(resp, "conn") ?? throw Fail("HttpAnswer 要一个 conn 号", ErrorKind.Argument);
        var id = Int(connArg, "HttpAnswer 的 conn");
        if (!Conns.TryGetValue(id, out var c) || c.Closed)
            throw Fail("这条连接已经没了", ErrorKind.Io);

        var status = OptInt(resp, "status", 200);
        var body = Opt(resp, "body") is { } b ? Bytes(b, "HttpAnswer 的正文") : Array.Empty<byte>();
        var close = OptBool(resp, "close", true);

        // 头先在这儿**渲染成字符串**(`Show` 是 Ravel 的事),格式交给 HttpWire ——
        // 那边于是不必认识 RuntimeValue,这一边也不必认识"204 不许带 Content-Length"这种协议细节。
        var headers = new List<(string Name, string Value)>();
        if (Opt(resp, "headers") is DictVal hs)
        {
            foreach (var (k, v) in hs.Entries)
            {
                var name = k as StringVal ?? throw Fail($"响应头的名字要是字符串，得到 {k.Type}", ErrorKind.Type);
                headers.Add((name.Value, Show(v)));
            }
        }

        var (head, closeOut, bodyless) = HttpWire.BuildHead(status, headers, body.Length, close);
        close = closeOut;

        try
        {
            await c.Stream.WriteAsync(head);
            if (!bodyless && body.Length > 0) await c.Stream.WriteAsync(body);
            await c.Stream.FlushAsync();
        }
        catch (Exception)
        {
            return Void;                           // 对面走了,写不动就算了(和读那头一个态度)
        }

        if (close)
        {
            // **关之前先把对面还在路上的正文收干净。** 关一个"收下过东西、却没读它"的连接,
            // 内核发的是 **RST** 而不是 FIN —— 对面于是看不到我们刚写出去的那句 413,
            // 只看到"连接被重置"(HttpClient 那边直接抛异常)。实测约每 12 次撞 1 次。
            //
            // **只收这一小段**:真去把 2 GB 收完,那个"上限"就白设了(见 `Parse` 里那段)。
            // 所以是尽力而为 —— 常见那点超限(几十 KB)够用;恶意的大肚子照样吃 RST,
            // 那正是我们想要的。
            if (c.PendingBody > 0) await HttpWire.Drain(c.Stream, c.PendingBody);
            Close(id);
        }
        return Narrow(head.Length + (long)body.Length);
    }

    // ── 收摊 ──

    [RavelFn("HttpClose")]
    public static RuntimeValue HttpClose(RuntimeValue handle)
    {
        var id = Int(handle, "HttpClose 的句柄");
        Close(id);
        return Void;
    }

    // 两种号共用一张"号 → 谁"的认领逻辑:先当连接,不是就当监听器 —— 号是全表唯一的(见 `_next`)。
    private static void Close(int id)
    {
        if (Conns.Remove(id, out var c)) Dispose(c);
        else if (Listeners.Remove(id, out var l)) DisposeListen(l);
    }

    private static void Dispose(Conn c)
    {
        c.Closed = true;
        try { c.Stream.Dispose(); } catch (Exception) { /* 已经断了的连接,关它再抛一次没意义 */ }
        try { c.Client.Dispose(); } catch (Exception) { /* 同上 */ }
    }

    private static void DisposeListen(Listener l)
    {
        l.Closed = true;
        try { l.Tcp.Stop(); } catch (Exception) { /* 同上 */ }
        l.Cert?.Dispose();
    }

    // ── 零碎 ──

    private static IPAddress Address(string host) => host switch
    {
        "" or "localhost" or "127.0.0.1" => IPAddress.Loopback,
        "0.0.0.0" or "*" => IPAddress.Any,
        "::1" => IPAddress.IPv6Loopback,
        _ => IPAddress.TryParse(host, out var ip)
            ? ip
            : throw Fail($"host 得是个 IP 地址（或者 localhost / 0.0.0.0），得到：{host}", ErrorKind.Value),
    };

    private static string Show2Host(string host) => host is "0.0.0.0" or "*" ? "127.0.0.1" : host;

    private const int DefaultMaxBody = 16 * 1024 * 1024;
}
