using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kingdee.K3Cloud.WebApi.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Kingdee.K3Cloud.WebApi
{
    /// <summary>
    /// 金蝶云星空 WebAPI 客户端（核心：HTTP 通信、登录会话管理、通用调用）。
    /// <para>特性：</para>
    /// <para>1. 同时支持 .NET Framework（net45/net461）与 .NET Core（netstandard2.0）；</para>
    /// <para>2. 每个功能均提供同步与异步双 API（如 Execute / ExecuteAsync）；</para>
    /// <para>3. 基于 CookieContainer 自动维护登录会话，支持自动登录与会话失效重试；</para>
    /// <para>4. 所有异步方法内部使用 ConfigureAwait(false)，可在任意同步上下文中安全调用同步版本。</para>
    /// <para>用法示例：</para>
    /// <code>
    ///   var options = new K3CloudOptions
    ///   {
    ///       ServerUrl = "http://localhost/k3cloud",
    ///       AcctID = "5e53350aa5f7ab",
    ///       UserName = "demo",
    ///       Password = "888888"
    ///   };
    ///   using (var client = new K3CloudClient(options))
    ///   {
    ///       var result = await client.SaveAsync("ORG_Organizations", "{\"Model\":{\"FNumber\":\"10009\"}}");
    ///       if (!result.IsSuccess) throw new Exception(result.Message);
    ///   }
    /// </code>
    /// </summary>
    public partial class K3CloudClient : IDisposable
    {
        private readonly K3CloudOptions _options;
        private readonly HttpClient _http;
        private readonly string _baseUrl;
        private readonly SemaphoreSlim _loginLock = new SemaphoreSlim(1, 1);
        private bool _loggedIn;
        private bool _disposed;

        /// <summary>当前客户端配置。</summary>
        public K3CloudOptions Options
        {
            get { return _options; }
        }

        /// <summary>是否已成功登录过（会话可能已过期，业务调用失败会自动重登）。</summary>
        public bool IsLoggedIn
        {
            get { return _loggedIn; }
        }

        /// <summary>
        /// 使用配置对象构造客户端。
        /// </summary>
        /// <param name="options">金蝶星空连接配置，不可为空。</param>
        public K3CloudClient(K3CloudOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException("options");
            }
            options.Validate();
            _options = options;
            _baseUrl = options.ServerUrl.TrimEnd('/') + "/";

            var handler = new HttpClientHandler();
            handler.CookieContainer = new CookieContainer();
            handler.UseCookies = true;
            _http = new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);

#if NETFRAMEWORK
            // .NET Framework 4.5 默认未启用 TLS 1.2，云星空 HTTPS 站点需要
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
                // 忽略：运行在不支持 Tls12 枚举值的旧系统上
            }
#endif
        }

        /// <summary>
        /// 使用账号密码方式快速构造客户端（简体中文环境）。
        /// </summary>
        public K3CloudClient(string serverUrl, string acctId, string userName, string password, int lcid = 2052)
            : this(new K3CloudOptions
            {
                ServerUrl = serverUrl,
                AcctID = acctId,
                UserName = userName,
                Password = password,
                Lcid = lcid
            })
        {
        }

        #region 登录 / 注销

        /// <summary>
        /// 按配置优先级登录：集成秘钥文件 &gt; AppSecret &gt; 账号密码。
        /// </summary>
        public Task LoginAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!string.IsNullOrEmpty(_options.SimplePassport))
            {
                return LoginBySimplePassportAsync(_options.SimplePassport, _options.Lcid, cancellationToken);
            }
            if (!string.IsNullOrEmpty(_options.AppId) && !string.IsNullOrEmpty(_options.AppSecret))
            {
                return LoginByAppSecretAsync(_options.AcctID, _options.UserName, _options.AppId, _options.AppSecret, _options.Lcid, cancellationToken);
            }
            return LoginByPasswordAsync(_options.AcctID, _options.UserName, _options.Password, _options.Lcid, cancellationToken);
        }

        /// <summary>
        /// 账号密码登录（对应 ValidateUser 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="acctId">账套 ID。</param>
        /// <param name="userName">用户名。</param>
        /// <param name="password">密码。</param>
        /// <param name="lcid">语言标识，简体中文 2052。</param>
        public Task LoginByPasswordAsync(string acctId, string userName, string password, int lcid = 2052, CancellationToken cancellationToken = default(CancellationToken))
        {
            return LoginCoreAsync(K3Services.ValidateUser, new object[] { acctId, userName, password, lcid }, cancellationToken);
        }

        /// <summary>
        /// 账号密码登录并指定当前组织（对应 ValidateUserByOrgNumber 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="acctId">账套 ID。</param>
        /// <param name="userName">用户名。</param>
        /// <param name="password">密码。</param>
        /// <param name="lcid">语言标识，简体中文 2052。</param>
        /// <param name="orgNumber">组织编码，如 "101"。</param>
        public Task LoginByOrgNumberAsync(string acctId, string userName, string password, int lcid, string orgNumber, CancellationToken cancellationToken = default(CancellationToken))
        {
            return LoginCoreAsync(K3Services.ValidateUserByOrgNumber, new object[] { acctId, userName, password, lcid, orgNumber }, cancellationToken);
        }

        /// <summary>
        /// AppSecret 登录（对应 LoginByAppSecret 接口，第三方应用授权场景）。
        /// </summary>
        public Task LoginByAppSecretAsync(string acctId, string userName, string appId, string appSecret, int lcid = 2052, CancellationToken cancellationToken = default(CancellationToken))
        {
            return LoginCoreAsync(K3Services.LoginByAppSecret, new object[] { acctId, userName, appId, appSecret, lcid }, cancellationToken);
        }

        /// <summary>
        /// 集成秘钥文件登录（对应 LoginBySimplePassport 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="passport">集成秘钥文件内容（Base64 密文）。</param>
        /// <param name="lcid">语言标识，简体中文 2052。</param>
        public Task LoginBySimplePassportAsync(string passport, int lcid = 2052, CancellationToken cancellationToken = default(CancellationToken))
        {
            return LoginCoreAsync(K3Services.LoginBySimplePassport, new object[] { passport, lcid }, cancellationToken);
        }

        /// <summary>
        /// 注销当前会话（对应 Logout 接口）。
        /// </summary>
        public async Task LogoutAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            await ExecuteCoreAsync(K3Services.Logout, new object[0], cancellationToken).ConfigureAwait(false);
            _loggedIn = false;
        }

        /// <summary>同步登录（按配置优先级），见 <see cref="LoginAsync"/>。</summary>
        public void Login()
        {
            LoginAsync().GetAwaiter().GetResult();
        }

        /// <summary>同步注销，见 <see cref="LogoutAsync"/>。</summary>
        public void Logout()
        {
            LogoutAsync().GetAwaiter().GetResult();
        }

        /// <summary>同步账号密码登录，见 <see cref="LoginByPasswordAsync"/>。</summary>
        public void LoginByPassword(string acctId, string userName, string password, int lcid = 2052)
        {
            LoginByPasswordAsync(acctId, userName, password, lcid).GetAwaiter().GetResult();
        }

        /// <summary>同步 AppSecret 登录，见 <see cref="LoginByAppSecretAsync"/>。</summary>
        public void LoginByAppSecret(string acctId, string userName, string appId, string appSecret, int lcid = 2052)
        {
            LoginByAppSecretAsync(acctId, userName, appId, appSecret, lcid).GetAwaiter().GetResult();
        }

        /// <summary>同步集成秘钥文件登录，见 <see cref="LoginBySimplePassportAsync"/>。</summary>
        public void LoginBySimplePassport(string passport, int lcid = 2052)
        {
            LoginBySimplePassportAsync(passport, lcid).GetAwaiter().GetResult();
        }

        private async Task LoginCoreAsync(string serviceMethod, object[] parameters, CancellationToken cancellationToken)
        {
            await _loginLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // 双检：会话失效重试与手动登录并发时避免重复登录；
                // 同时避免 ExecuteAsync 重试链路（EnsureLoginAsync → LoginAsync → 此处）形成不可重入死锁
                if (_loggedIn)
                {
                    return;
                }
                var raw = await ExecuteCoreAsync(serviceMethod, parameters, cancellationToken).ConfigureAwait(false);
                EnsureLoginSuccess(raw);
                _loggedIn = true;
            }
            finally
            {
                _loginLock.Release();
            }
        }

        /// <summary>校验登录响应：LoginResultType 存在且不为 1 时判定登录失败。</summary>
        private static void EnsureLoginSuccess(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new K3ApiException("登录失败：服务端返回为空", null, raw);
            }
            // 金蝶在账套不存在等场景返回 "response_error:..." 纯文本（Content-Type: text/plain），
            // 此时直接把服务端错误内容带给调用方，避免只见"非预期的内容"而丢失原因
            var trimmed = raw.TrimStart();
            if (trimmed.StartsWith("response_error", StringComparison.OrdinalIgnoreCase))
            {
                throw new K3ApiException("登录失败：" + ExtractPlainTextError(trimmed), null, raw);
            }
            try
            {
                var root = JsonConvert.DeserializeObject<JObject>(raw);
                var loginResultType = root == null ? null : root["LoginResultType"];
                if (loginResultType != null && loginResultType.Value<int>() != 1)
                {
                    var message = root["Message"] == null ? null : root["Message"].ToString();
                    throw new K3ApiException("登录失败：" + (message ?? raw), null, raw);
                }
            }
            catch (JsonReaderException)
            {
                // 返回非 JSON（如登录页 HTML）时同样视为失败
                throw new K3ApiException("登录失败：服务端返回了非预期的内容", null, raw);
            }
        }

        /// <summary>
        /// 从 "response_error:..." 纯文本响应中提取最后一条"错误信息："行（金蝶错误堆栈的根因行）。
        /// </summary>
        private static string ExtractPlainTextError(string raw)
        {
            var lines = raw.Replace("\r", string.Empty).Split('\n');
            for (var i = lines.Length - 1; i >= 0; i--)
            {
                var line = lines[i].Trim();
                if (line.StartsWith("错误信息", StringComparison.Ordinal) || line.StartsWith("错误编号", StringComparison.Ordinal))
                {
                    return line;
                }
            }
            // 未找到结构化行时返回前 200 字符，避免异常消息过长
            return raw.Length > 200 ? raw.Substring(0, 200) : raw;
        }

        #endregion

        #region 通用调用

        /// <summary>
        /// 通用调用金蝶星空 WebAPI 接口（异步）。
        /// </summary>
        /// <param name="serviceMethod">
        /// 服务方法名（不含 .common.kdsvc 后缀），例如：
        /// "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save"，或带程序集名的
        /// "WebAPIServiceTest.CustomBusinessService.ExecuteService,WebAPIServiceTest"（自定义接口）。
        /// </param>
        /// <param name="parameters">接口参数数组（将序列化为 {"format":1,"parameters":[...]}）。</param>
        /// <returns>服务端返回的原始 JSON 文本。</returns>
        public Task<string> ExecuteAsync(string serviceMethod, params object[] parameters)
        {
            return ExecuteAsync(serviceMethod, parameters, CancellationToken.None);
        }

        /// <summary>带取消令牌的通用调用，见 <see cref="ExecuteAsync(string, object[])"/>。</summary>
        public async Task<string> ExecuteAsync(string serviceMethod, object[] parameters, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(serviceMethod))
            {
                throw new ArgumentException("serviceMethod 不能为空", "serviceMethod");
            }
            if (parameters == null)
            {
                parameters = new object[0];
            }
            if (_options.AutoLogin && !_loggedIn)
            {
                await EnsureLoginAsync(cancellationToken).ConfigureAwait(false);
            }
            var url = BuildServiceUrl(serviceMethod);
            var response = await PostCoreAsync(url, parameters, cancellationToken).ConfigureAwait(false);
            if (_options.RetryOnSessionExpired && IsSessionExpired(response))
            {
                // 会话失效：强制重登一次并重试
                _loggedIn = false;
                await EnsureLoginAsync(cancellationToken).ConfigureAwait(false);
                response = await PostCoreAsync(url, parameters, cancellationToken).ConfigureAwait(false);
            }
            EnsureHttpSuccess(response);
            return response.Body;
        }

        /// <summary>
        /// 通用调用并反序列化为指定类型（异步）。
        /// </summary>
        /// <typeparam name="T">目标类型。</typeparam>
        public async Task<T> ExecuteAsync<T>(string serviceMethod, object[] parameters, CancellationToken cancellationToken)
        {
            var raw = await ExecuteAsync(serviceMethod, parameters, cancellationToken).ConfigureAwait(false);
            try
            {
                return JsonConvert.DeserializeObject<T>(raw);
            }
            catch (Exception ex)
            {
                throw new K3ApiException("响应反序列化为 " + typeof(T).Name + " 失败：" + ex.Message, null, raw);
            }
        }

        /// <summary>同步通用调用，见 <see cref="ExecuteAsync(string, object[])"/>。</summary>
        public string Execute(string serviceMethod, params object[] parameters)
        {
            return ExecuteAsync(serviceMethod, parameters).GetAwaiter().GetResult();
        }

        /// <summary>同步通用调用并反序列化，见 <see cref="ExecuteAsync{T}(string, object[], CancellationToken)"/>。</summary>
        public T Execute<T>(string serviceMethod, params object[] parameters)
        {
            return ExecuteAsync<T>(serviceMethod, parameters, CancellationToken.None).GetAwaiter().GetResult();
        }

        #endregion

        #region 内部实现

        /// <summary>确保已登录（登录链路 LoginCoreAsync 内部自带锁与双检；此处不可再加锁，否则形成不可重入的信号量死锁）。</summary>
        private async Task EnsureLoginAsync(CancellationToken cancellationToken)
        {
            if (_loggedIn)
            {
                return;
            }
            await LoginAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>拼接服务完整 URL：{ServerUrl}/{serviceMethod}.common.kdsvc。</summary>
        internal string BuildServiceUrl(string serviceMethod)
        {
            if (serviceMethod.EndsWith(".common.kdsvc", StringComparison.OrdinalIgnoreCase))
            {
                return _baseUrl + serviceMethod;
            }
            return _baseUrl + serviceMethod + ".common.kdsvc";
        }

        /// <summary>构造请求体并发送 POST，返回状态码与响应正文。</summary>
        private async Task<K3HttpResponse> PostCoreAsync(string url, object[] parameters, CancellationToken cancellationToken)
        {
            var body = "{\"format\":1,\"useragent\":\"Kingdee.K3Cloud.WebApi\",\"parameters\":"
                       + JsonConvert.SerializeObject(parameters ?? new object[0]) + "}";
            using (var content = new StringContent(body, Encoding.UTF8, "application/json"))
            using (var request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                request.Content = content;
                using (var resp = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false))
                {
                    var text = resp.Content == null
                        ? string.Empty
                        : await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return new K3HttpResponse((int)resp.StatusCode, text);
                }
            }
        }

        /// <summary>内部执行：只发送不登录不重试，供登录链路使用。</summary>
        private async Task<string> ExecuteCoreAsync(string serviceMethod, object[] parameters, CancellationToken cancellationToken)
        {
            var url = BuildServiceUrl(serviceMethod);
            var response = await PostCoreAsync(url, parameters, cancellationToken).ConfigureAwait(false);
            EnsureHttpSuccess(response);
            return response.Body;
        }

        /// <summary>判断响应是否为会话失效（401 / 302 跳登录 / 返回登录页 HTML）。</summary>
        private static bool IsSessionExpired(K3HttpResponse response)
        {
            if (response.StatusCode == 401 || response.StatusCode == 302)
            {
                return true;
            }
            var body = response.Body;
            if (body == null)
            {
                return false;
            }
            var trimmed = body.TrimStart();
            if (trimmed.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        /// <summary>HTTP 状态码非 2xx 时抛出异常。</summary>
        private static void EnsureHttpSuccess(K3HttpResponse response)
        {
            if (response.StatusCode < 200 || response.StatusCode >= 300)
            {
                throw new K3ApiException("金蝶星空接口调用失败，HTTP " + response.StatusCode, response.StatusCode, response.Body);
            }
        }

        #endregion

        /// <summary>释放底层 HttpClient。</summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>释放资源。</summary>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
            {
                return;
            }
            if (disposing)
            {
                if (_http != null)
                {
                    _http.Dispose();
                }
                if (_loginLock != null)
                {
                    _loginLock.Dispose();
                }
            }
            _disposed = true;
        }

        /// <summary>内部 HTTP 响应封装（状态码 + 正文）。</summary>
        internal sealed class K3HttpResponse
        {
            public int StatusCode { get; private set; }
            public string Body { get; private set; }

            public K3HttpResponse(int statusCode, string body)
            {
                StatusCode = statusCode;
                Body = body;
            }
        }
    }
}