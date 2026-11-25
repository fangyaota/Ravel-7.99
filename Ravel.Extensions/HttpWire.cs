namespace Ravel.Extensions;

using System.Text;

/// <summary>
/// HTTP 的**线**那一层:只认 <see cref="Stream"/> 和 <c>byte[]</c>,**不认识 Ravel 的任何类型**
/// (<c>RuntimeValue</c> / <c>DictVal</c> / <c>RuntimeException</c> 一个都不出现)。
///
/// 为什么要这么切:这台服务器原来一个 491 行的 <c>ServerNative.cs</c> 里挤着三件事 ——
/// 监听器与连接的生命周期、HTTP 报文的读写、自签证书。它们的**变化原因完全不同**:
/// 报文格式(头怎么读、状态码怎么拼)是 RFC 的事,生命周期是并发与资源的事,证书是 TLS 的事。
/// 按 HTTP 方法(GET/POST…)切是另一种切法,但那等于"每个文件都要摸一遍那两张全局表",
/// 反而把三件事缝得更紧 —— 所以按层切:报文在这一层,连接在 ServerNative,证书在 TlsKit。
/// 这一层能完全不提 Ravel,是因为它的输入输出本来就只有字节和字符串;
/// 把 DictVal 拼出来那是 ServerNative 的事(它才是"Ravel 的脸")。
/// </summary>
internal static class HttpWire
{
    /// <summary>请求头(含末尾空行)拆出来的东西。<c>Path</c> 去掉查询串,<c>Query</c> 不带 <c>?</c>。</summary>
    internal readonly record struct Head(
        string Method, string Target, string Path, string Query, string Version,
        Dictionary<string, List<string>> Headers);

    /// <summary>
    /// 请求头整段(不含正文)拆成 <see cref="Head"/>。头名一律小写、重复的收成一列
    /// (调用方再拿 <c>", "</c> 连起来)。
    ///
    /// 请求行读不动时返回 false 并把那一行交出去(<paramref name="bad"/>)—— 这一层不抛
    /// Ravel 的异常,报什么话交给上层。
    /// </summary>
    internal static bool TryParseHead(string text, out Head head, out string bad)
    {
        var lines = text.Split("\r\n");
        var parts = lines[0].Split(' ');
        if (parts.Length < 2)
        {
            head = default;
            bad = lines[0];
            return false;
        }

        var target = parts[1];
        var q = target.IndexOf('?');
        var headers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0) continue;
            var colon = line.IndexOf(':');
            if (colon <= 0) continue;
            var name = line[..colon].Trim().ToLowerInvariant();
            if (!headers.TryGetValue(name, out var list)) headers[name] = list = [];
            list.Add(line[(colon + 1)..].Trim());
        }

        bad = "";
        head = new Head(
            parts[0].ToUpperInvariant(),
            target,
            q < 0 ? target : target[..q],
            q < 0 ? "" : target[(q + 1)..],
            parts.Length > 2 ? parts[2] : "HTTP/1.1",
            headers);
        return true;
    }

    /// <summary>
    /// 读到 <c>\r\n\r\n</c> 为止。<c>Head</c> 是头那一段文本,<c>Extra</c> 是**同一批读进来、
    /// 已经落在头后面**的正文开头(客户端常把头和正文一块儿发,丢掉它正文就少一截)。
    /// 对面关掉时返回 null。
    /// </summary>
    internal static async Task<(string Head, byte[] Extra)?> ReadHead(Stream s, CancellationToken ct)
    {
        var buf = new byte[8192];
        var acc = new MemoryStream();
        while (acc.Length < MaxHead)
        {
            var n = await s.ReadAsync(buf, ct);
            if (n == 0) return null;               // 对面关了
            acc.Write(buf, 0, n);
            var at = EndOfHead(acc.GetBuffer(), (int)acc.Length);
            if (at >= 0)
            {
                var all = acc.GetBuffer();
                var head = Encoding.ASCII.GetString(all, 0, at);
                var extra = new byte[acc.Length - at];
                Array.Copy(all, at, extra, 0, extra.Length);
                return (head, extra);
            }
        }

        // 头没读完就到了上限。**不回 null**(那会被当成"对面关了"),得让上层说人话。
        throw new HttpWireFault($"请求头太大（超过 {MaxHead} 字节）");
    }

    internal static int EndOfHead(byte[] b, int len)
    {
        for (var i = 3; i < len; i++)
            if (b[i - 3] == '\r' && b[i - 2] == '\n' && b[i - 1] == '\r' && b[i] == '\n') return i + 1;
        return -1;
    }

    /// <summary>按 Content-Length 把正文读满(<paramref name="extra"/> 里已经有几字节就先算进去)。</summary>
    internal static async Task<byte[]> ReadBody(Stream s, int want, byte[] extra, CancellationToken ct)
    {
        var body = new byte[want];
        var got = Math.Min(want, extra.Length);
        Array.Copy(extra, body, got);
        while (got < want)
        {
            var n = await s.ReadAsync(body.AsMemory(got, want - got), ct);
            if (n == 0) break;
            got += n;
        }

        return body;
    }

    /// <summary>
    /// 尽力把对面还在路上的正文收掉(见 ServerNative 里调用它的那段说明:不收就发 RST,
    /// 对面看不到我们刚写的 413)。超时/对面断了都算正常,吞掉。
    /// </summary>
    internal static async Task Drain(Stream s, int cap)
    {
        var buf = new byte[8192];
        var left = Math.Min(cap, DrainCap);
        using var cts = new CancellationTokenSource(DrainTimeout);
        try
        {
            while (left > 0)
            {
                var n = await s.ReadAsync(buf.AsMemory(0, Math.Min(buf.Length, left)), cts.Token);
                if (n <= 0) break;
                left -= n;
            }
        }
        catch (Exception)
        {
            // 超时 / 对面断了 / 读不动了 —— 都无所谓,这一步本来就是尽力而为
        }
    }

    /// <summary>没有正文的状态码:204 / 304 带 Content-Length 是协议错,有些客户端会掐连接。</summary>
    internal static bool Bodyless(int status) => status is 204 or 304 || status < 200;

    /// <summary>
    /// 把状态行 + 头拼成字节。头名与值**已经渲染成字符串**传进来(渲染是 Ravel 的事),
    /// 这一层只管格式:按名字决定要不要补 Content-Length / Content-Type、跳到会变的头、
    /// 以及 <c>Connection</c> 那个开关。
    /// </summary>
    /// <returns>头字节、最终的 close(CONNECTION 头能盖掉调用方给的初值)、以及是不是无正文状态。</returns>
    internal static (byte[] Head, bool Close, bool Bodyless) BuildHead(
        int status, IReadOnlyList<(string Name, string Value)> headers, int bodyLength, bool close)
    {
        var sb = new StringBuilder();
        sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Reason(status)).Append("\r\n");

        var hasLength = false;
        var hasType = false;
        foreach (var (name, value) in headers)
        {
            var low = name.ToLowerInvariant();
            if (low is "content-length") hasLength = true;
            if (low is "content-type") hasType = true;
            if (low is "connection") close = value.Contains("close", StringComparison.OrdinalIgnoreCase);
            if (low is "date" or "server") continue;   // 会变的头不该由我们发(用例钉不住)
            sb.Append(name).Append(": ").Append(value).Append("\r\n");
        }

        var bodyless = Bodyless(status);
        if (!hasLength && !bodyless) sb.Append("Content-Length: ").Append(bodyLength).Append("\r\n");
        if (!hasType && !bodyless) sb.Append("Content-Type: application/octet-stream\r\n");
        sb.Append("Connection: ").Append(close ? "close" : "keep-alive").Append("\r\n\r\n");

        return (Encoding.ASCII.GetBytes(sb.ToString()), close, bodyless);
    }

    internal static string Reason(int status) => status switch
    {
        200 => "OK", 201 => "Created", 202 => "Accepted", 204 => "No Content",
        206 => "Partial Content", 301 => "Moved Permanently", 302 => "Found",
        303 => "See Other", 304 => "Not Modified", 307 => "Temporary Redirect",
        308 => "Permanent Redirect", 400 => "Bad Request", 401 => "Unauthorized",
        403 => "Forbidden", 404 => "Not Found", 405 => "Method Not Allowed",
        408 => "Request Timeout", 409 => "Conflict", 411 => "Length Required",
        413 => "Payload Too Large", 414 => "URI Too Long", 415 => "Unsupported Media Type",
        418 => "I'm a teapot", 429 => "Too Many Requests",
        500 => "Internal Server Error", 501 => "Not Implemented", 502 => "Bad Gateway",
        503 => "Service Unavailable", 504 => "Gateway Timeout",
        _ => "OK",
    };

    internal const int MaxHead = 64 * 1024;

    private const int DrainCap = 1024 * 1024;

    private static readonly TimeSpan DrainTimeout = TimeSpan.FromMilliseconds(250);
}

/// <summary>
/// 线路层自己报的错:这一层不引用 Ravel 的 <c>RuntimeException</c>(那会把"只认字节"这层
/// 又焊回 Ravel 上),但也不能悄悄把"头大过上限"说成"对面关了" —— 用一个自己的类型把话交给上层。
///
/// 上层(<c>ServerNative.Read</c>)的收法是 **catch 一切 → 当成"这一条连接结束了"**。
/// 这不是新行为:拆之前"请求头太大""请求行读不动""用了 Transfer-Encoding"那几句
/// <c>Fail(...)</c> 也是被同一个 catch 收掉的 —— 报错按"连接没了"处理,一个坏请求带不走
/// 整个 accept 循环。所以这个类型存在的意义是**让抛出点自己说清楚**,而不是改变谁看得见它;
/// 哪天要让用户看见这句话,得连着 <c>Read</c> 那个 catch 一起改(见报告里"拿不准"那节)。
/// </summary>
internal sealed class HttpWireFault(string message) : Exception(message);
