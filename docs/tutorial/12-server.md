# 12、服务端与网络

### 12.1 起一台服务回话

要在本机监听端口、按路由回内容，用 `Httpd.Server`。

```ravel
using "httpd.rav"
using "http.rav"
srv := Httpd.Server {"port"-> 0}
srv.Route "GET" "/hi" (req: object g: object) => { Httpd.Text "yo"; }
url := "http://127.0.0.1:" + (string srv.Port)
got := ""
Tasks.Cycle [
    (Tasks.Task (g: Tasks.TaskGroup) => { srv.RunIn g; })
    (Tasks.Task (g: Tasks.TaskGroup) => {
        r := g.Await (Http.GetTask (url + "/hi"))
        got = (string r.status) + " " + (r.ToString ())
        srv.Stop ()
    })
]
print got
```

```text
200 yo
```

坑：`port` 给 0 由系统挑空闲端口，真实端口在 `srv.Port`；`Run` 一直转到 `Stop`，客户端的调用要用任务版并在同一个 `Cycle` 里等，同步的 `Http.Get` 会占住唯一的线程，整个 `Cycle` 停在原地。

### 12.2 路由里的请求

handler 拿到请求对象，查询参数用 `Param`，正文用 `BodyText`。

```ravel
using "httpd.rav"
using "http.rav"
srv := Httpd.Server {"port"-> 0}
srv.Route "GET" "/echo" (req: object g: object) => { Httpd.Text (req.Param "name"); }
srv.Route "POST" "/echo" (req: object g: object) => { Httpd.Html ((req.BodyText ()) + "!"); }
url := "http://127.0.0.1:" + (string srv.Port)
got := ""
Tasks.Cycle [
    (Tasks.Task (g: Tasks.TaskGroup) => { srv.RunIn g; })
    (Tasks.Task (g: Tasks.TaskGroup) => {
        r := g.Await (Http.GetTask (url + "/echo?name=ravel"))
        got = got + (r.ToString ()) + " / "
        p := g.Await (Http.PostTask (url + "/echo") "hi")
        got = got + (p.ToString ())
        srv.Stop ()
    })
]
print got
```

```text
ravel / hi!
```

坑：查询串不参与路由匹配，`/echo?name=ravel` 照样命中 `/echo`；客户端的同步版叫 `Http.Get`、`Http.Post`，任务版叫 `Http.GetTask`、`Http.PostTask`，任务版要 `g.Await`。

### 12.3 TCP 那一层在 Native

仓库里未提供 `socket.rav` 或 `net.rav`，监听端口、交回连接句柄的接口在 `Native` 上，`Httpd.Server` 用的就是这一层。

```ravel
using "httpd.rav"
i := Native.HttpListen {"port"-> 0}
u := i.Get "url"
print (u.StartsWith "http://127.0.0.1:")
Native.HttpClose (i.Get "handle")
```

```text
true
```

坑：`port` 给 0 时端口由系统挑，每次不同，真实端口从 `url` 里取；`HttpListen` 只交回监听句柄，收连接要 `HttpAccept`，回话要 `HttpAnswer`。

### 12.4 测试里的 `# net`

带网络的用例要一台真服务器，用例文件头写一行 `# net`，`ravel test` 在跑它之前起一台回环服务器，绑 `127.0.0.1:0`，把 `http://127.0.0.1:端口` 写进环境变量 `RAVEL_TEST_HTTP`；用例里用 `System.Env "RAVEL_TEST_HTTP"` 取基址，端口每次都不同，所以用例不打印 URL。

实跑 `ravel test 269` 时，运行器起的基址是 `http://127.0.0.1:3016` 这种形状；该用例本身这次失败在 `lib/http.rav:217`，期望输出未复现。
