namespace Ravel.Testing;

using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class LoopbackServer : IDisposable
{
    public const string EnvName = "RAVEL_TEST_HTTP";

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private int _flaky;
    private int _live;
    private int _peak;

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value
               && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }

    public string BaseUrl { get; }

    public LoopbackServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        Environment.SetEnvironmentVariable(EnvName, BaseUrl, EnvironmentVariableTarget.Process);
        new Thread(Accept) { IsBackground = true }.Start();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        Environment.SetEnvironmentVariable(EnvName, null, EnvironmentVariableTarget.Process);
    }

    private void Accept()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = _listener.AcceptTcpClient();
            }
            catch (SocketException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            new Thread(() => Serve(client)) { IsBackground = true }.Start();
        }
    }

    private void Serve(TcpClient client)
    {
        using var c = client;
        try
        {
            using var s = c.GetStream();
            Handle(s);
        }
        catch (Exception)
        {

        }
    }

    private void Handle(Stream s)
    {
        var (method, path, body, headers) = ReadRequest(s);

        switch (path)
        {
            case "/hello":
                Text(s, 200, "OK", "hello 你好", "text/plain; charset=utf-8");
                break;
            case "/json":
                Text(s, 200, "OK", """{"a":1,"b":[1,2],"s":"x"}""", "application/json");
                break;
            case "/gbk":

                Bytes(s, 200, "OK", Encoding.GetEncoding("gbk").GetBytes("中文网页"),
                      "text/html; charset=gbk");
                break;
            case "/redirect":
                s.Write(Encoding.ASCII.GetBytes(
                    "HTTP/1.1 302 Found\r\nLocation: /hello\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                break;
            case "/notfound":
                Text(s, 404, "Not Found", "nope", "text/plain; charset=utf-8");
                break;
            case "/slow":
                Thread.Sleep(1500);
                Text(s, 200, "OK", "总算回来了", "text/plain; charset=utf-8");
                break;

            case "/hold":
            {
                var now = Interlocked.Increment(ref _live);
                InterlockedMax(ref _peak, now);
                Thread.Sleep(400);
                Interlocked.Decrement(ref _live);
                Text(s, 200, "OK", "握完了", "text/plain; charset=utf-8");
                break;
            }
            case "/stats":
                Text(s, 200, "OK", $"{Volatile.Read(ref _peak)}", "text/plain; charset=utf-8");
                break;
            case "/reset":
                Volatile.Write(ref _peak, 0);
                Text(s, 200, "OK", "清了", "text/plain; charset=utf-8");
                break;
            case "/big":

                Bytes(s, 200, "OK", [.. Enumerable.Repeat((byte)'x', 300_000)], "application/octet-stream");
                break;
            case "/flaky":

                if (Interlocked.Increment(ref _flaky) <= 2) Text(s, 500, "Internal Server Error", "又坏了", "text/plain");
                else Text(s, 200, "OK", "好了", "text/plain; charset=utf-8");
                break;
            case "/echo":

                var echo = $"{method}|{Encoding.UTF8.GetString(body)}|{headers.GetValueOrDefault("x-test", "-")}";
                Text(s, 200, "OK", echo, "text/plain; charset=utf-8");
                break;
            case "/upload":

                var raw = Encoding.UTF8.GetString(body);
                Text(s, 200, "OK", $"name={FileOf(raw)} bytes={body.Length}", "text/plain; charset=utf-8");
                break;
            default:
                Text(s, 404, "Not Found", $"没有这条路由：{path}", "text/plain; charset=utf-8");
                break;
        }
    }

    private static string FileOf(string raw)
    {
        const string key = "filename=";
        var i = raw.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return "-";
        var start = i + key.Length;
        var end = raw.IndexOfAny([';', '\r', '\n'], start);
        return (end < 0 ? raw[start..] : raw[start..end]).Trim().Trim('"');
    }

    private static (string Method, string Path, byte[] Body, Dictionary<string, string> Headers) ReadRequest(Stream s)
    {
        var head = new MemoryStream();
        var one = new byte[1];
        while (head.Length < 65536)
        {
            if (s.Read(one, 0, 1) == 0) break;
            head.WriteByte(one[0]);
            var n = (int)head.Length;
            if (n >= 4 && head.GetBuffer()[n - 4] == '\r' && head.GetBuffer()[n - 3] == '\n'
                       && head.GetBuffer()[n - 2] == '\r' && head.GetBuffer()[n - 1] == '\n')
                break;
        }

        var lines = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n");
        var parts = lines[0].Split(' ');
        var method = parts.Length > 0 ? parts[0] : "GET";
        var path = parts.Length > 1 ? parts[1] : "/";
        var q = path.IndexOf('?');
        if (q >= 0) path = path[..q];

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var c = line.IndexOf(':');
            if (c > 0) headers[line[..c].Trim()] = line[(c + 1)..].Trim();
        }

        var len = headers.TryGetValue("Content-Length", out var l) && int.TryParse(l, out var size) ? size : 0;
        var body = new byte[len];
        for (var read = 0; read < len;)
        {
            var got = s.Read(body, read, len - read);
            if (got <= 0) break;
            read += got;
        }

        return (method, path, body, headers);
    }

    private static void Text(Stream s, int status, string reason, string text, string type)
        => Bytes(s, status, reason, Encoding.UTF8.GetBytes(text), type);

    private static void Bytes(Stream s, int status, string reason, byte[] body, string type)
    {
        var head = $"HTTP/1.1 {status} {reason}\r\n"
                 + $"Content-Type: {type}\r\n"
                 + $"Content-Length: {body.Length}\r\n"
                 + "Connection: close\r\n\r\n";
        s.Write(Encoding.ASCII.GetBytes(head));
        s.Write(body);
        s.Flush();
    }
}
