namespace Ravel.Extensions;

using System.Text;
using Ravel.Runtime;

internal static class HttpWire
{

    internal readonly record struct Head(
        string Method, string Target, string Path, string Query, string Version,
        Dictionary<string, List<string>> Headers);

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

    internal static async Task<(string Head, byte[] Extra)?> ReadHead(Stream s, CancellationToken ct)
    {
        var buf = new byte[8192];
        var acc = new MemoryStream();
        while (acc.Length < MaxHead)
        {
            var n = await s.ReadAsync(buf, ct);
            if (n == 0) return null;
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

        throw new HttpWireFault(Messages.T("ext.http.head_too_large", MaxHead));
    }

    internal static int EndOfHead(byte[] b, int len)
    {
        for (var i = 3; i < len; i++)
            if (b[i - 3] == '\r' && b[i - 2] == '\n' && b[i - 1] == '\r' && b[i] == '\n') return i + 1;
        return -1;
    }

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

        if (got != want)
            throw PluginKit.Fail(Messages.T("http.body_truncated", want, got), ErrorKind.Io);
        if (extra.Length > want)
            throw PluginKit.Fail(Messages.T("http.body_extra", extra.Length - want), ErrorKind.Io);

        return body;
    }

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

        }
    }

    internal static bool Bodyless(int status) => status is 204 or 304 || status < 200;

    internal static (byte[] Head, bool Close, bool Bodyless) BuildHead(
        int status, IReadOnlyList<(string Name, string Value)> headers, int bodyLength, bool close)
    {
        var sb = new StringBuilder();
        sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Reason(status)).Append("\r\n");

        var hasLength = false;
        var hasType = false;
        foreach (var (name, value) in headers)
        {
            if (name.Contains('\r') || name.Contains('\n') || value.Contains('\r') || value.Contains('\n'))
                throw PluginKit.Fail(Messages.T("http.bad_header", name, value), ErrorKind.Io);

            var low = name.ToLowerInvariant();
            if (low is "content-length") hasLength = true;
            if (low is "content-type") hasType = true;
            if (low is "connection") close = value.Contains("close", StringComparison.OrdinalIgnoreCase);
            if (low is "date" or "server") continue;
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

    internal static int MaxHead = 64 * 1024;

    internal static int DrainCap = 1024 * 1024;

    private static readonly TimeSpan DrainTimeout = TimeSpan.FromMilliseconds(250);
}

internal sealed class HttpWireFault(string message) : Exception(message);
