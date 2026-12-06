using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Kingdee.K3Cloud.WebApi;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// 被模拟服务器捕获的一次请求信息，用于断言请求 URL、请求体与 Cookie。
    /// </summary>
    public sealed class K3CapturedRequest
    {
        /// <summary>完整请求 URL（绝对地址），如 http://127.0.0.1:53421/xxx.common.kdsvc。</summary>
        public string Url { get; set; }

        /// <summary>服务路径（已剥离 .common.kdsvc 后缀），如 Kingdee.BOS.WebApi.ServicesStub.AuthService.ValidateUser。</summary>
        public string Path { get; set; }

        /// <summary>原始请求体 JSON 文本。</summary>
        public string Body { get; set; }

        /// <summary>请求头中的 Cookie 原文（无 Cookie 时为 null）。</summary>
        public string CookieHeader { get; set; }

        /// <summary>HTTP 方法（金蝶 WebAPI 一律为 POST）。</summary>
        public string HttpMethod { get; set; }
    }

    /// <summary>模拟响应：HTTP 状态码 + 响应正文 + 可选 Set-Cookie 头。</summary>
    public sealed class K3MockResponse
    {
        /// <summary>HTTP 状态码，默认 200。</summary>
        public int StatusCode { get; set; } = 200;

        /// <summary>响应正文。</summary>
        public string Body { get; set; } = string.Empty;

        /// <summary>Set-Cookie 响应头（用于模拟登录会话下发）。</summary>
        public string SetCookie { get; set; }
    }

    /// <summary>
    /// 本地金蝶云星空模拟服务器（基于 TcpListener 纯托管实现 HTTP/1.1，绑定 127.0.0.1 随机端口，无需真实金蝶服务）。
    /// <para>1. 按服务路径注册持久响应（RespondWith）或一次性响应（RespondOnce），可精确控制第 N 次请求的返回；</para>
    /// <para>2. 捕获每个请求的完整 URL、请求体、Cookie，供测试断言；</para>
    /// <para>3. 后台线程接收连接、每连接一个后台线程处理请求，Dispose 时通过 CancellationTokenSource + listener.Stop 停止；</para>
    /// <para>4. 构造时已预注册常用服务路径的默认响应，多数测试无需显式设置即可工作；</para>
    /// <para>5. 每个响应带 Connection: close，客户端不复用连接，处理逻辑最简且稳定。</para>
    /// </summary>
    public sealed class K3MockServer : IDisposable
    {
        /// <summary>登录成功响应（LoginResultType = 1，金蝶约定 1 表示成功）。</summary>
        public const string LoginSuccessJson =
            "{\"Message\":null,\"IsSuccessByAPI\":true,\"LoginResultType\":1,\"Context\":{\"UserId\":16394,\"UserName\":\"demo\"}}";

        /// <summary>登录失败响应（LoginResultType != 1 视为失败）。</summary>
        public const string LoginFailureJson =
            "{\"Message\":\"用户名或密码错误\",\"IsSuccessByAPI\":false,\"LoginResultType\":2}";

        /// <summary>写操作成功响应（Save/Submit/Audit 等通用 Result.ResponseStatus 结构）。</summary>
        public const string OperationSuccessJson =
            "{\"Result\":{\"ResponseStatus\":{\"IsSuccess\":true,\"Errors\":[],\"SuccessEntitys\":[{\"Id\":100001,\"Number\":\"XSDD001\",\"DIndex\":0}]}}}";

        /// <summary>写操作失败响应（含错误明细，无成功实体）。</summary>
        public const string OperationFailureJson =
            "{\"Result\":{\"ResponseStatus\":{\"IsSuccess\":false,\"Errors\":[{\"FieldName\":\"FBillNo\",\"Message\":\"单据不存在\",\"DIndex\":0,\"Level\":1}],\"SuccessEntitys\":[]}}}";

        /// <summary>会话失效时金蝶返回的登录页 HTML（客户端据此判定需要重新登录）。</summary>
        public const string LoginPageHtml =
            "<!DOCTYPE html><html><head><title>登录</title></head><body>请先登录</body></html>";

        /// <summary>单据查询（ExecuteBillQuery）响应：二维字符串数组。</summary>
        public const string BillQueryJson = "[[\"CGDD000178\",\"10001\"],[\"CGDD000179\",\"10002\"]]";

        /// <summary>登录成功后服务端下发的会话 Cookie。</summary>
        public const string MockSessionCookie = "kdservice-sessionid=mock-session-abc123; Path=/";

        /// <summary>会话 Cookie 的名称=值 部分（断言请求是否携带会话时使用）。</summary>
        public const string MockSessionCookieName = "kdservice-sessionid=mock-session-abc123";

        private const string Suffix = ".common.kdsvc";

        private readonly TcpListener _listener;
        private readonly Thread _acceptor;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly object _gate = new object();

        // 一次性响应队列：下一次对某路径的请求先从队列弹出，队列空后回落到持久响应
        private readonly Dictionary<string, Queue<K3MockResponse>> _queued =
            new Dictionary<string, Queue<K3MockResponse>>(StringComparer.OrdinalIgnoreCase);

        // 持久响应：该路径的默认返回（可被 RespondWith 覆盖）
        private readonly Dictionary<string, K3MockResponse> _persist =
            new Dictionary<string, K3MockResponse>(StringComparer.OrdinalIgnoreCase);

        private readonly List<K3CapturedRequest> _requests = new List<K3CapturedRequest>();

        /// <summary>模拟服务器基地址（以 / 结尾），如 http://127.0.0.1:53421/。</summary>
        public string BaseUrl { get; }

        /// <summary>构造模拟服务器并启动后台监听线程。</summary>
        public K3MockServer()
        {
            // TcpListener 绑定 loopback 随机端口（端口 0 由系统分配，天然无冲突、无权限要求）
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            BaseUrl = "http://127.0.0.1:" + port + "/";

            // ---- 预注册默认响应：让大多数测试无需显式设置即可工作 ----
            InitializeDefaults();

            // 后台线程接收连接，Dispose 时随 listener.Stop 抛异常退出
            _acceptor = new Thread(AcceptClients) { IsBackground = true };
            _acceptor.Start();
        }

        /// <summary>
        /// 重置服务器状态：清空已捕获请求与一次性响应队列，并恢复默认响应注册。
        /// 供测试类以 IClassFixture 共享单个监听器时，在每个测试开始前调用。
        /// </summary>
        public void Reset()
        {
            lock (_gate)
            {
                _requests.Clear();
                _queued.Clear();
            }
            InitializeDefaults();
        }

        /// <summary>
        /// 为指定服务路径注册持久响应（覆盖默认注册），后续每次请求都返回该响应。
        /// </summary>
        /// <param name="servicePath">服务路径（不含 .common.kdsvc 后缀）。</param>
        /// <param name="body">响应正文。</param>
        /// <param name="statusCode">HTTP 状态码，默认 200。</param>
        /// <param name="setCookie">Set-Cookie 响应头（可空）。</param>
        public void RespondWith(string servicePath, string body, int statusCode = 200, string setCookie = null)
        {
            SetPersist(servicePath, body, statusCode, setCookie);
        }

        /// <summary>
        /// 为指定服务路径追加一次性响应：下一次请求返回它，之后回落到持久响应。
        /// 连续多次 RespondOnce 即可精确控制第 N 次请求的返回（用于会话失效重试等场景）。
        /// </summary>
        public void RespondOnce(string servicePath, string body, int statusCode = 200, string setCookie = null)
        {
            lock (_gate)
            {
                Queue<K3MockResponse> queue;
                if (!_queued.TryGetValue(servicePath, out queue))
                {
                    queue = new Queue<K3MockResponse>();
                    _queued[servicePath] = queue;
                }
                queue.Enqueue(new K3MockResponse { StatusCode = statusCode, Body = body, SetCookie = setCookie });
            }
        }

        /// <summary>获取全部已捕获请求（快照，按到达顺序）。</summary>
        public List<K3CapturedRequest> GetRequests()
        {
            lock (_gate)
            {
                return new List<K3CapturedRequest>(_requests);
            }
        }

        /// <summary>获取指定服务路径（不含 .common.kdsvc 后缀）的全部请求。</summary>
        public List<K3CapturedRequest> GetRequests(string servicePath)
        {
            var result = new List<K3CapturedRequest>();
            foreach (var r in GetRequests())
            {
                if (string.Equals(r.Path, servicePath, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(r);
                }
            }
            return result;
        }

        /// <summary>获取指定服务路径的请求次数。</summary>
        public int RequestCount(string servicePath)
        {
            return GetRequests(servicePath).Count;
        }

        /// <summary>停止监听并释放资源（可重复调用）。</summary>
        public void Dispose()
        {
            _cts.Cancel();
            try { _listener.Stop(); } catch { }
            try { _acceptor.Join(2000); } catch { }
            _cts.Dispose();
        }

        /// <summary>注册持久响应（内部方法）。</summary>
        private void SetPersist(string servicePath, string body, int statusCode = 200, string setCookie = null)
        {
            lock (_gate)
            {
                _persist[servicePath] = new K3MockResponse
                {
                    StatusCode = statusCode,
                    Body = body,
                    SetCookie = setCookie
                };
            }
        }

        /// <summary>预注册常用服务路径的默认响应（构造与 Reset 共用）。</summary>
        private void InitializeDefaults()
        {
            SetPersist(K3Services.ValidateUser, LoginSuccessJson, 200, MockSessionCookie);
            SetPersist(K3Services.ValidateUserByOrgNumber, LoginSuccessJson, 200, MockSessionCookie);
            SetPersist(K3Services.LoginByAppSecret, LoginSuccessJson, 200, MockSessionCookie);
            SetPersist(K3Services.LoginBySimplePassport, LoginSuccessJson, 200, MockSessionCookie);
            SetPersist(K3Services.Logout, "{\"LoginResultType\":1}");
            SetPersist(K3Services.Save, OperationSuccessJson);
            SetPersist(K3Services.BatchSave, OperationSuccessJson);
            SetPersist(K3Services.Submit, OperationSuccessJson);
            SetPersist(K3Services.Audit, OperationSuccessJson);
            SetPersist(K3Services.CancelAssign, OperationSuccessJson);
            SetPersist(K3Services.Push, OperationSuccessJson);
            SetPersist(K3Services.Allocate, OperationSuccessJson);
            SetPersist(K3Services.ExcuteOperation, OperationSuccessJson);
            SetPersist(K3Services.GroupSave, OperationSuccessJson);
            SetPersist(K3Services.GroupDelete, OperationSuccessJson);
            SetPersist(K3Services.Delete, OperationSuccessJson);
            SetPersist(K3Services.WorkflowAudit, OperationSuccessJson);
            SetPersist(K3Services.SendMsg, OperationSuccessJson);
            SetPersist(K3Services.View, "{\"Id\":100001,\"FBillNo\":\"XSDD001\"}");
            SetPersist(K3Services.ExecuteBillQuery, BillQueryJson);
            SetPersist(K3Services.QueryBusinessInfo, "{\"FormId\":\"SAL_SaleOrder\"}");
        }

        /// <summary>后台接收循环：接受 TCP 连接并为每个连接启动处理线程。</summary>
        private void AcceptClients()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient tcp;
                try
                {
                    tcp = _listener.AcceptTcpClient();
                }
                catch
                {
                    // listener 已停止（Dispose），退出循环
                    break;
                }
                var worker = new Thread(HandleClient) { IsBackground = true };
                worker.Start(tcp);
            }
        }

        /// <summary>处理单个 TCP 连接：解析一个 HTTP 请求，捕获信息并返回模拟响应。</summary>
        private void HandleClient(object state)
        {
            var tcp = (TcpClient)state;
            try
            {
                using (tcp)
                using (var stream = tcp.GetStream())
                {
                    // 请求行：POST /path HTTP/1.1
                    var requestLine = ReadLine(stream);
                    if (string.IsNullOrEmpty(requestLine))
                    {
                        return;
                    }
                    var rawPath = ExtractPath(requestLine);

                    // 请求头（读到空行为止）
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    while (true)
                    {
                        var headerLine = ReadLine(stream);
                        if (headerLine.Length == 0)
                        {
                            break;
                        }
                        var idx = headerLine.IndexOf(':');
                        if (idx > 0)
                        {
                            headers[headerLine.Substring(0, idx).Trim()] = headerLine.Substring(idx + 1).Trim();
                        }
                    }

                    // 请求体（按 Content-Length 读取）
                    var contentLength = 0;
                    string contentLengthValue;
                    if (headers.TryGetValue("Content-Length", out contentLengthValue))
                    {
                        int.TryParse(contentLengthValue, out contentLength);
                    }
                    var body = contentLength > 0 ? ReadBytes(stream, contentLength) : string.Empty;

                    // 剥离 .common.kdsvc 后缀，得到服务路径，便于测试按 K3Services 常量注册与检索
                    var path = Uri.UnescapeDataString(rawPath).Trim('/');
                    var servicePath = path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)
                        ? path.Substring(0, path.Length - Suffix.Length)
                        : path;

                    // 捕获请求（在发送响应之前完成，客户端收到响应后断言即为线程安全）
                    string cookieHeader;
                    var hasCookie = headers.TryGetValue("Cookie", out cookieHeader);
                    lock (_gate)
                    {
                        _requests.Add(new K3CapturedRequest
                        {
                            Url = BaseUrl + rawPath.TrimStart('/'),
                            Path = servicePath,
                            Body = body,
                            CookieHeader = hasCookie ? cookieHeader : null,
                            HttpMethod = requestLine.Split(' ')[0]
                        });
                    }

                    // 选择响应：一次性队列优先，其次持久响应，未注册路径返回 404
                    K3MockResponse response;
                    lock (_gate)
                    {
                        Queue<K3MockResponse> queue;
                        K3MockResponse persist;
                        if (_queued.TryGetValue(servicePath, out queue) && queue.Count > 0)
                        {
                            response = queue.Dequeue();
                        }
                        else if (_persist.TryGetValue(servicePath, out persist))
                        {
                            response = persist;
                        }
                        else
                        {
                            response = new K3MockResponse { StatusCode = 404, Body = "{}" };
                        }
                    }

                    WriteResponse(stream, response);
                }
            }
            catch
            {
                // 单个连接处理失败（客户端提前断开等）不影响服务器继续运行
            }
        }

        /// <summary>写出 HTTP/1.1 响应（带 Connection: close，处理完即断开）。</summary>
        private static void WriteResponse(NetworkStream stream, K3MockResponse response)
        {
            var bodyBytes = Encoding.UTF8.GetBytes(response.Body ?? string.Empty);
            var head = new StringBuilder();
            head.Append("HTTP/1.1 ").Append(response.StatusCode).Append(' ')
                .Append(GetReasonPhrase(response.StatusCode)).Append("\r\n");
            head.Append("Content-Type: application/json; charset=utf-8\r\n");
            head.Append("Content-Length: ").Append(bodyBytes.Length).Append("\r\n");
            if (!string.IsNullOrEmpty(response.SetCookie))
            {
                head.Append("Set-Cookie: ").Append(response.SetCookie).Append("\r\n");
            }
            head.Append("Connection: close\r\n");
            head.Append("\r\n");

            var headBytes = Encoding.ASCII.GetBytes(head.ToString());
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(bodyBytes, 0, bodyBytes.Length);
            stream.Flush();
        }

        /// <summary>从请求行提取请求路径，如 "POST /a/b HTTP/1.1" -> "/a/b"。</summary>
        private static string ExtractPath(string requestLine)
        {
            var parts = requestLine.Split(' ');
            return parts.Length > 1 ? parts[1] : "/";
        }

        /// <summary>常用状态码的原因短语（仅用于响应可读性，客户端只识别状态码）。</summary>
        private static string GetReasonPhrase(int statusCode)
        {
            switch (statusCode)
            {
                case 200: return "OK";
                case 302: return "Found";
                case 401: return "Unauthorized";
                case 404: return "Not Found";
                case 500: return "Internal Server Error";
                default: return "Status " + statusCode;
            }
        }

        /// <summary>按行读取（剥除 CRLF），连接关闭时返回空串。</summary>
        private static string ReadLine(NetworkStream stream)
        {
            var sb = new StringBuilder();
            var buf = new byte[1];
            while (stream.Read(buf, 0, 1) > 0)
            {
                var c = (char)buf[0];
                if (c == '\n')
                {
                    break;
                }
                if (c != '\r')
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        /// <summary>按指定长度读取请求体并按 UTF-8 解码。</summary>
        private static string ReadBytes(NetworkStream stream, int count)
        {
            var buf = new byte[count];
            var read = 0;
            while (read < count)
            {
                var n = stream.Read(buf, read, count - read);
                if (n <= 0)
                {
                    break;
                }
                read += n;
            }
            return Encoding.UTF8.GetString(buf, 0, read);
        }
    }
}