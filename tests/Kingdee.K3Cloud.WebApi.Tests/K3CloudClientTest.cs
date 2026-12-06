using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kingdee.K3Cloud.WebApi.Models;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// K3CloudClient 核心客户端单元测试（覆盖 partial 类的全部成员）：
    /// <para>1. 构造与配置校验、BuildServiceUrl 拼接规则；</para>
    /// <para>2. 登录链路（账号密码/组织编码/AppSecret/秘钥文件/注销）与请求体参数顺序；</para>
    /// <para>3. Cookie 会话保持、自动登录、会话失效（401/登录页 HTML）自动重登重试；</para>
    /// <para>4. Form 操作（Save/BatchSave/Submit/Audit/UnAudit/Delete/Push/Allocate/ExcuteOperation/Forbid/Enable/Cancel/GroupSave/GroupDelete/View）；</para>
    /// <para>5. Query 操作（ExecuteBillQuery 及解析、QueryBusinessInfo、SwitchOrg、GetInventoryData、GetBudgetBalance、自定义接口）；</para>
    /// <para>6. Misc（WorkflowAudit、SendMsg）；</para>
    /// <para>7. 同步与异步版本结果一致性；</para>
    /// <para>所有场景均通过本地 K3MockServer 模拟金蝶服务，不依赖真实金蝶环境。</para>
    /// <para>说明：以 IClassFixture 共享单个 HttpListener 监听器（xunit 同类测试串行执行，无并发污染），
    /// 每个测试开始前通过 Reset() 恢复默认模拟状态。</para>
    /// </summary>
    public class K3CloudClientTest : IClassFixture<K3MockServer>
    {
        /// <summary>共享的本地模拟服务器（xunit 类装置：类级别创建、类结束后 Dispose）。</summary>
        private readonly K3MockServer _server;

        /// <summary>反序列化目标 DTO（ExecuteAsync&lt;T&gt; 成功场景用）。</summary>
        private sealed class ViewDto
        {
            public long? Id { get; set; }
            public string FBillNo { get; set; }
        }

        /// <summary>构造时注入共享服务器并重置状态（xunit 每个测试都会新建测试类实例）。</summary>
        public K3CloudClientTest(K3MockServer server)
        {
            _server = server;
            _server.Reset();
        }

        #region 测试辅助

        /// <summary>用默认账套配置创建客户端，可通过 configure 追加定制（AutoLogin 等）。</summary>
        private static K3CloudClient CreateClient(string baseUrl, Action<K3CloudOptions> configure = null)
        {
            var options = new K3CloudOptions
            {
                ServerUrl = baseUrl,
                AcctID = "5e53350aa5f7ab",
                UserName = "demo",
                Password = "888888"
            };
            if (configure != null)
            {
                configure(options);
            }
            return new K3CloudClient(options);
        }

        /// <summary>断言请求体符合金蝶协议格式：format=1、useragent 固定、parameters 数组存在。</summary>
        private static void AssertStandardBody(JObject body)
        {
            Assert.Equal(1, (int)body["format"]);
            Assert.Equal("Kingdee.K3Cloud.WebApi", (string)body["useragent"]);
            Assert.NotNull(body["parameters"]);
            Assert.True(((JArray)body["parameters"]).Count > 0, "parameters 数组不应为空");
        }

        /// <summary>断言捕获的请求 URL 等于 服务基地址 + 服务方法名 + .common.kdsvc（忽略转义差异）。</summary>
        private static void AssertServiceUrl(string capturedUrl, string baseUrl, string serviceMethod)
        {
            var expected = baseUrl + serviceMethod + ".common.kdsvc";
            Assert.Equal(Uri.UnescapeDataString(expected), Uri.UnescapeDataString(capturedUrl));
        }

        #endregion

        #region 构造与配置

        /// <summary>options 为 null 时构造函数应抛 ArgumentNullException。</summary>
        [Fact]
        public void Constructor_ShouldThrowArgumentNullException_WhenOptionsIsNull()
        {
            Assert.Throws<ArgumentNullException>(() => new K3CloudClient((K3CloudOptions)null));
        }

        /// <summary>ServerUrl 缺失时构造函数应抛 ArgumentException（内部先执行 Validate）。</summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Constructor_ShouldThrowArgumentException_WhenServerUrlMissing(string serverUrl)
        {
            var ex = Assert.Throws<ArgumentException>(() => new K3CloudClient(new K3CloudOptions { ServerUrl = serverUrl }));
            Assert.Equal("ServerUrl", ex.ParamName);
        }

        /// <summary>位置参数快速构造应把各值写入 Options（含自定义 Lcid）。</summary>
        [Fact]
        public void Constructor_WithPositionalArgs_ShouldApplyOptions()
        {
            using (var client = new K3CloudClient(_server.BaseUrl, "acct-9", "user-9", "pwd-9", 1033))
            {
                Assert.Equal(_server.BaseUrl, client.Options.ServerUrl);
                Assert.Equal("acct-9", client.Options.AcctID);
                Assert.Equal("user-9", client.Options.UserName);
                Assert.Equal("pwd-9", client.Options.Password);
                Assert.Equal(1033, client.Options.Lcid);
                Assert.False(client.IsLoggedIn);
            }
        }

        /// <summary>重复 Dispose 不应抛异常（幂等释放）。</summary>
        [Fact]
        public void Dispose_ShouldBeIdempotent()
        {
            var client = CreateClient(_server.BaseUrl);
            client.Dispose();
            client.Dispose();
        }

        #endregion

        #region BuildServiceUrl（internal）

        /// <summary>
        /// URL 拼接规则：无后缀自动补 .common.kdsvc；已带后缀不重复；带逗号程序集名的特殊服务名（如即时库存）同样补后缀。
        /// </summary>
        [Theory]
        [InlineData(
            "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save",
            "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save.common.kdsvc")]
        [InlineData(
            "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save.common.kdsvc",
            "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save.common.kdsvc")]
        [InlineData(
            "Kingdee.K3.SCM.WebApi.ServicesStub.InventoryQueryService.GetInventoryData,Kingdee.K3.SCM.WebApi.ServicesStub",
            "Kingdee.K3.SCM.WebApi.ServicesStub.InventoryQueryService.GetInventoryData,Kingdee.K3.SCM.WebApi.ServicesStub.common.kdsvc")]
        public void BuildServiceUrl_ShouldAppendSuffixCorrectly(string serviceMethod, string expected)
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var url = client.BuildServiceUrl(serviceMethod);
                Assert.Equal(_server.BaseUrl + expected, url);
            }
        }

        #endregion

        #region 登录 / 注销

        /// <summary>账号密码登录应 POST 到 ValidateUser 服务，参数顺序为 [acctId, userName, password, lcid]，请求体含 format/useragent。</summary>
        [Fact]
        public async Task LoginByPasswordAsync_ShouldSendValidateUserRequestInOrder()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                await client.LoginByPasswordAsync("acct-1", "demo", "888888", 2052);

                var req = Assert.Single(_server.GetRequests(K3Services.ValidateUser));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.ValidateUser);
                Assert.Equal("POST", req.HttpMethod);

                var body = JObject.Parse(req.Body);
                AssertStandardBody(body);
                var parameters = (JArray)body["parameters"];
                Assert.Equal(4, parameters.Count);
                Assert.Equal("acct-1", (string)parameters[0]);
                Assert.Equal("demo", (string)parameters[1]);
                Assert.Equal("888888", (string)parameters[2]);
                Assert.Equal(2052, (int)parameters[3]);
            }
        }

        /// <summary>LoginResultType=1 时登录成功：IsLoggedIn=true，且服务端下发的会话 Cookie 应在后续业务请求中携带。</summary>
        [Fact]
        public async Task LoginByPasswordAsync_ShouldKeepSessionCookie_ForSubsequentRequests()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                await client.LoginByPasswordAsync("acct-1", "demo", "888888", 2052);
                Assert.True(client.IsLoggedIn);

                await client.SaveAsync("SAL_SaleOrder", "{\"Model\":{}}");

                var loginRequests = _server.GetRequests(K3Services.ValidateUser);
                var saveRequests = _server.GetRequests(K3Services.Save);
                // 登录请求本身不携带会话 Cookie
                Assert.True(string.IsNullOrEmpty(loginRequests[0].CookieHeader), "登录前不应有会话 Cookie");
                // 登录成功后，业务请求应自动携带服务端下发的会话 Cookie
                Assert.NotNull(saveRequests[0].CookieHeader);
                Assert.Contains(K3MockServer.MockSessionCookieName, saveRequests[0].CookieHeader);
            }
        }

        /// <summary>LoginResultType != 1 时应抛 K3ApiException，消息中包含服务端 Message。</summary>
        [Fact]
        public async Task LoginByPasswordAsync_ShouldThrowK3ApiException_WhenLoginResultTypeNotOne()
        {
            _server.RespondWith(K3Services.ValidateUser, K3MockServer.LoginFailureJson);

            using (var client = CreateClient(_server.BaseUrl))
            {
                var ex = await Assert.ThrowsAsync<K3ApiException>(
                    () => client.LoginByPasswordAsync("acct-1", "demo", "bad-pwd", 2052));

                Assert.Contains("登录失败", ex.Message);
                Assert.Contains("用户名或密码错误", ex.Message);
                Assert.Contains(K3MockServer.LoginFailureJson, ex.ResponseBody);
                Assert.False(client.IsLoggedIn);
            }
        }

        /// <summary>登录返回非 JSON（登录页 HTML）时应抛 K3ApiException（容错分支）。</summary>
        [Fact]
        public async Task LoginByPasswordAsync_ShouldThrowK3ApiException_WhenServerReturnsHtml()
        {
            _server.RespondWith(K3Services.ValidateUser, K3MockServer.LoginPageHtml);

            using (var client = CreateClient(_server.BaseUrl))
            {
                var ex = await Assert.ThrowsAsync<K3ApiException>(
                    () => client.LoginByPasswordAsync("acct-1", "demo", "888888", 2052));

                Assert.Contains("登录失败", ex.Message);
                Assert.False(client.IsLoggedIn);
            }
        }

        /// <summary>Login() 按配置优先级应优先使用 SimplePassport（集成秘钥文件）。</summary>
        [Fact]
        public void Login_ShouldPreferSimplePassport_OverOtherCredentials()
        {
            using (var client = CreateClient(_server.BaseUrl, o =>
            {
                o.SimplePassport = "passport-base64-content";
                o.AppId = "app-id-x";
                o.AppSecret = "app-secret-x";
            }))
            {
                client.Login();

                Assert.True(client.IsLoggedIn);
                var req = Assert.Single(_server.GetRequests(K3Services.LoginBySimplePassport));
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("passport-base64-content", (string)parameters[0]);
                Assert.Equal(2052, (int)parameters[1]);
                // 不应触发账号密码登录
                Assert.Equal(0, _server.RequestCount(K3Services.ValidateUser));
            }
        }

        /// <summary>未配置 SimplePassport 但配置了 AppId/AppSecret 时，Login() 应走 AppSecret 登录。</summary>
        [Fact]
        public void Login_ShouldPreferAppSecret_WhenSimplePassportMissing()
        {
            using (var client = CreateClient(_server.BaseUrl, o =>
            {
                o.AppId = "app-id-x";
                o.AppSecret = "app-secret-x";
            }))
            {
                client.Login();

                Assert.True(client.IsLoggedIn);
                Assert.Equal(1, _server.RequestCount(K3Services.LoginByAppSecret));
                Assert.Equal(0, _server.RequestCount(K3Services.ValidateUser));
            }
        }

        /// <summary>仅账号密码配置时 Login() 应走 ValidateUser（同步入口）。</summary>
        [Fact]
        public void Login_ShouldUsePassword_WhenNoSecretConfigured()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                client.Login();

                Assert.True(client.IsLoggedIn);
                var req = Assert.Single(_server.GetRequests(K3Services.ValidateUser));
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("5e53350aa5f7ab", (string)parameters[0]);
                Assert.Equal("demo", (string)parameters[1]);
                Assert.Equal("888888", (string)parameters[2]);
            }
        }

        /// <summary>AppSecret 登录参数顺序应为 [acctId, userName, appId, appSecret, lcid]。</summary>
        [Fact]
        public async Task LoginByAppSecretAsync_ShouldSendCorrectParameters()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                await client.LoginByAppSecretAsync("acct-1", "demo", "app-id-1", "app-secret-1", 2052);

                var req = Assert.Single(_server.GetRequests(K3Services.LoginByAppSecret));
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal(5, parameters.Count);
                Assert.Equal("acct-1", (string)parameters[0]);
                Assert.Equal("demo", (string)parameters[1]);
                Assert.Equal("app-id-1", (string)parameters[2]);
                Assert.Equal("app-secret-1", (string)parameters[3]);
                Assert.Equal(2052, (int)parameters[4]);
            }
        }

        /// <summary>组织编码登录参数顺序应为 [acctId, userName, password, lcid, orgNumber]。</summary>
        [Fact]
        public async Task LoginByOrgNumberAsync_ShouldSendCorrectParameters()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                await client.LoginByOrgNumberAsync("acct-1", "demo", "888888", 2052, "101");

                var req = Assert.Single(_server.GetRequests(K3Services.ValidateUserByOrgNumber));
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal(5, parameters.Count);
                Assert.Equal("acct-1", (string)parameters[0]);
                Assert.Equal("demo", (string)parameters[1]);
                Assert.Equal("888888", (string)parameters[2]);
                Assert.Equal(2052, (int)parameters[3]);
                Assert.Equal("101", (string)parameters[4]);
            }
        }

        /// <summary>秘钥文件登录参数应为 [passport, lcid]。</summary>
        [Fact]
        public async Task LoginBySimplePassportAsync_ShouldSendCorrectParameters()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                await client.LoginBySimplePassportAsync("passport-x", 2052);

                var req = Assert.Single(_server.GetRequests(K3Services.LoginBySimplePassport));
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("passport-x", (string)parameters[0]);
                Assert.Equal(2052, (int)parameters[1]);
            }
        }

        /// <summary>注销应调用 Logout 服务并把登录状态复位；同步 Logout 行为一致。</summary>
        [Fact]
        public async Task Logout_ShouldCallLogoutService_AndResetLoginState()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                // 异步注销
                await client.LoginByPasswordAsync("acct-1", "demo", "888888", 2052);
                await client.LogoutAsync();
                Assert.False(client.IsLoggedIn);
                Assert.Equal(1, _server.RequestCount(K3Services.Logout));

                // 同步注销（重新登录后）
                client.Login();
                Assert.True(client.IsLoggedIn);
                client.Logout();
                Assert.False(client.IsLoggedIn);
                Assert.Equal(2, _server.RequestCount(K3Services.Logout));
            }
        }

        #endregion

        #region 通用调用 / 自动登录 / 会话失效重试

        /// <summary>serviceMethod 为空时应抛 ArgumentException，且不发出任何请求。</summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ExecuteAsync_ShouldThrowArgumentException_WhenServiceMethodMissing(string serviceMethod)
        {
            using (var client = CreateClient(_server.BaseUrl, o => o.AutoLogin = false))
            {
                await Assert.ThrowsAsync<ArgumentException>(
                    () => client.ExecuteAsync(serviceMethod, new object[0], CancellationToken.None));
                Assert.Empty(_server.GetRequests());
            }
        }

        /// <summary>AutoLogin=true 时业务调用前应自动完成登录（先 ValidateUser 再业务请求）。</summary>
        [Fact]
        public async Task ExecuteAsync_ShouldAutoLogin_BeforeBusinessCall_WhenEnabled()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var raw = await client.ExecuteAsync(K3Services.Save, "SAL_SaleOrder", "{}");

                Assert.NotNull(raw);
                Assert.True(client.IsLoggedIn);
                Assert.Equal(1, _server.RequestCount(K3Services.ValidateUser));
                Assert.Equal(1, _server.RequestCount(K3Services.Save));

                // 已登录后再次调用不应重复登录
                await client.ExecuteAsync(K3Services.Save, "SAL_SaleOrder", "{}");
                Assert.Equal(1, _server.RequestCount(K3Services.ValidateUser));
                Assert.Equal(2, _server.RequestCount(K3Services.Save));
            }
        }

        /// <summary>AutoLogin=false 时未登录直接调用：不触发登录请求，业务请求照常发送（不被重定向）。</summary>
        [Fact]
        public async Task ExecuteAsync_ShouldNotAutoLogin_WhenDisabled()
        {
            using (var client = CreateClient(_server.BaseUrl, o => o.AutoLogin = false))
            {
                var raw = await client.ExecuteAsync(K3Services.Save, "SAL_SaleOrder", "{}");

                Assert.NotNull(raw);
                Assert.False(client.IsLoggedIn);
                Assert.Equal(0, _server.RequestCount(K3Services.ValidateUser));
                Assert.Equal(1, _server.RequestCount(K3Services.Save));

                // 同步版本行为一致
                var syncRaw = client.Execute(K3Services.Save, "SAL_SaleOrder", "{}");
                Assert.NotNull(syncRaw);
                Assert.Equal(0, _server.RequestCount(K3Services.ValidateUser));
                Assert.Equal(2, _server.RequestCount(K3Services.Save));
            }
        }

        /// <summary>会话失效（401）时应自动重新登录并重试一次，重试请求携带重新登录后的新会话 Cookie。</summary>
        [Fact]
        public async Task ExecuteAsync_ShouldReloginAndRetry_WhenSessionExpiredWith401()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                // 第一步：登录建立会话（服务端下发 session-a）
                await client.LoginByPasswordAsync("acct-1", "demo", "888888", 2052);

                // 第二步：预设下一次 ValidateUser（即重登）下发新 Cookie session-b；第一次 Save 返回 401
                _server.RespondOnce(K3Services.ValidateUser, K3MockServer.LoginSuccessJson, 200, "kdservice-sessionid=session-b; Path=/");
                _server.RespondOnce(K3Services.Save, "{}", 401);

                var result = await client.SaveAsync("SAL_SaleOrder", "{\"Model\":{}}");

                // 第三步：断言最终成功，且重登与重试各发生一次
                Assert.True(result.IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.ValidateUser));
                Assert.Equal(2, _server.RequestCount(K3Services.Save));

                var saveRequests = _server.GetRequests(K3Services.Save);
                // 第一次 Save 带旧会话（session-a），重试的 Save 带重登后的新会话（session-b）
                Assert.Contains(K3MockServer.MockSessionCookieName, saveRequests[0].CookieHeader);
                Assert.Contains("kdservice-sessionid=session-b", saveRequests[1].CookieHeader);
            }
        }

        /// <summary>会话失效（响应为登录页 HTML）时同样应自动重登并重试成功。</summary>
        [Fact]
        public async Task ExecuteAsync_ShouldRetry_WhenResponseIsLoginPageHtml()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                await client.LoginByPasswordAsync("acct-1", "demo", "888888", 2052);

                // 第一次 Save 返回登录页 HTML，客户端应识别为会话失效并重试
                _server.RespondOnce(K3Services.Save, K3MockServer.LoginPageHtml, 200);

                var result = await client.SaveAsync("SAL_SaleOrder", "{}");

                Assert.True(result.IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.ValidateUser));
                Assert.Equal(2, _server.RequestCount(K3Services.Save));
            }
        }

        /// <summary>RetryOnSessionExpired=false 时 HTTP 500 应直接抛 K3ApiException（StatusCode=500），不重试。</summary>
        [Fact]
        public async Task ExecuteAsync_ShouldThrowK3ApiException_WhenHttpError_AndRetryDisabled()
        {
            using (var client = CreateClient(_server.BaseUrl, o =>
            {
                o.AutoLogin = false;
                o.RetryOnSessionExpired = false;
            }))
            {
                _server.RespondWith(K3Services.Save, "{\"error\":\"boom\"}", 500);

                var ex = await Assert.ThrowsAsync<K3ApiException>(
                    () => client.ExecuteAsync(K3Services.Save, new object[] { "SAL_SaleOrder", "{}" }, CancellationToken.None));

                Assert.Contains("HTTP 500", ex.Message);
                Assert.Equal(500, ex.StatusCode);
                Assert.Equal("{\"error\":\"boom\"}", ex.ResponseBody);
                Assert.Equal(1, _server.RequestCount(K3Services.Save));
            }
        }

        /// <summary>401 且 AutoLogin=false、RetryOnSessionExpired=false 时应直接抛 401 异常，不触发登录。</summary>
        [Fact]
        public async Task ExecuteAsync_ShouldThrow_WhenSessionExpired_AndRetryDisabled()
        {
            using (var client = CreateClient(_server.BaseUrl, o =>
            {
                o.AutoLogin = false;
                o.RetryOnSessionExpired = false;
            }))
            {
                _server.RespondWith(K3Services.Save, "{}", 401);

                var ex = await Assert.ThrowsAsync<K3ApiException>(
                    () => client.ExecuteAsync(K3Services.Save, new object[] { "SAL_SaleOrder", "{}" }, CancellationToken.None));

                Assert.Equal(401, ex.StatusCode);
                // 不应触发登录
                Assert.Equal(0, _server.RequestCount(K3Services.ValidateUser));
            }
        }

        /// <summary>ExecuteAsync&lt;T&gt; 成功场景：应正确反序列化服务端 JSON 为目标类型。</summary>
        [Fact]
        public async Task ExecuteGeneric_ShouldDeserializeToTargetType()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                _server.RespondWith(K3Services.View, "{\"Id\":100001,\"FBillNo\":\"XSDD001\"}", 200);

                var dto = await client.ExecuteAsync<ViewDto>(K3Services.View, new object[] { "PUR_PurchaseOrder" }, CancellationToken.None);

                Assert.NotNull(dto);
                Assert.Equal(100001, dto.Id);
                Assert.Equal("XSDD001", dto.FBillNo);
            }
        }

        /// <summary>ExecuteAsync&lt;T&gt; 失败场景：响应不是合法 JSON 时应抛 K3ApiException（带原始响应）。</summary>
        [Fact]
        public async Task ExecuteGeneric_ShouldThrowK3ApiException_WhenDeserializeFailed()
        {
            using (var client = CreateClient(_server.BaseUrl, o =>
            {
                o.AutoLogin = false;
                o.RetryOnSessionExpired = false;
            }))
            {
                _server.RespondWith(K3Services.Save, "not-a-json", 200);

                var ex = await Assert.ThrowsAsync<K3ApiException>(
                    () => client.ExecuteAsync<ViewDto>(K3Services.Save, new object[0], CancellationToken.None));

                Assert.Contains("反序列化", ex.Message);
                Assert.Contains("ViewDto", ex.Message);
                Assert.Equal("not-a-json", ex.ResponseBody);
            }
        }

        /// <summary>parameters 传 null 时应按空数组发送，请求体仍合法。</summary>
        [Fact]
        public async Task ExecuteAsync_ShouldSendEmptyParameters_WhenParametersNull()
        {
            using (var client = CreateClient(_server.BaseUrl, o =>
            {
                o.AutoLogin = false;
                o.RetryOnSessionExpired = false;
            }))
            {
                _server.RespondWith(K3Services.Logout, "{\"LoginResultType\":1}", 200);

                var raw = await client.ExecuteAsync(K3Services.Logout, null, CancellationToken.None);

                Assert.NotNull(raw);
                var req = Assert.Single(_server.GetRequests(K3Services.Logout));
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Empty(parameters);
            }
        }

        /// <summary>同步 Execute 与异步 ExecuteAsync 对同一服务应返回一致的原始 JSON。</summary>
        [Fact]
        public void Execute_ShouldReturnSameRawAsExecuteAsync()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var asyncRaw = client.ExecuteAsync(K3Services.View, "PUR_PurchaseOrder").GetAwaiter().GetResult();
                var syncRaw = client.Execute(K3Services.View, "PUR_PurchaseOrder");

                Assert.Equal(asyncRaw, syncRaw);
                Assert.Contains("XSDD001", syncRaw);
                Assert.Equal(2, _server.RequestCount(K3Services.View));
            }
        }

        #endregion

        #region Form 操作（保存/批量保存/查看/删除/提交/审核/反审核/撤销/下推/分配/通用操作/分组）

        /// <summary>SaveAsync 应 POST [formId, jsonData] 到 Save 服务，并正确解析 K3OperationResult。</summary>
        [Fact]
        public async Task SaveAsync_ShouldPostFormIdAndJsonData_AndParseOperationResult()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.SaveAsync("SAL_SaleOrder", "{\"Model\":{\"FNumber\":\"XSDD001\"}}");

                Assert.True(result.IsSuccess);
                Assert.Single(result.SuccessEntities);
                Assert.Equal(100001, result.SuccessEntities[0].Id);
                Assert.Equal("XSDD001", result.SuccessEntities[0].Number);

                var req = Assert.Single(_server.GetRequests(K3Services.Save));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.Save);
                var body = JObject.Parse(req.Body);
                AssertStandardBody(body);
                var parameters = (JArray)body["parameters"];
                Assert.Equal("SAL_SaleOrder", (string)parameters[0]);
                Assert.Equal("{\"Model\":{\"FNumber\":\"XSDD001\"}}", (string)parameters[1]);
            }
        }

        /// <summary>Save 失败响应：IsSuccess=false、Message 取第一条错误、无成功实体（同步版本）。</summary>
        [Fact]
        public void Save_ShouldReportFailure_WhenResponseStatusNotSuccess()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                _server.RespondWith(K3Services.Save, K3MockServer.OperationFailureJson, 200);

                var result = client.Save("SAL_SaleOrder", "{}");

                Assert.False(result.IsSuccess);
                Assert.Equal("单据不存在", result.Message);
                Assert.Empty(result.SuccessEntities);
                Assert.Equal("FBillNo", result.ResponseStatus.Errors[0].FieldName);
            }
        }

        /// <summary>同步 Save 与异步 SaveAsync 对同一响应应得到一致的解析结果。</summary>
        [Fact]
        public void Save_ShouldReturnSameResultAsSaveAsync()
        {
            K3OperationResult asyncResult;
            using (var asyncClient = CreateClient(_server.BaseUrl))
            {
                asyncResult = asyncClient.SaveAsync("SAL_SaleOrder", "{\"Model\":{}}").GetAwaiter().GetResult();
            }

            K3OperationResult syncResult;
            using (var syncClient = CreateClient(_server.BaseUrl))
            {
                syncResult = syncClient.Save("SAL_SaleOrder", "{\"Model\":{}}");
            }

            Assert.Equal(asyncResult.IsSuccess, syncResult.IsSuccess);
            Assert.Equal(asyncResult.Message, syncResult.Message);
            Assert.Equal(asyncResult.SuccessEntities[0].Id, syncResult.SuccessEntities[0].Id);
            Assert.Equal(asyncResult.SuccessEntities[0].Number, syncResult.SuccessEntities[0].Number);
            Assert.Equal(2, _server.RequestCount(K3Services.Save));
        }

        /// <summary>BatchSaveAsync 应 POST 到 BatchSave 服务并携带 [formId, jsonData]；同步版本结果一致。</summary>
        [Fact]
        public async Task BatchSaveAsync_ShouldPostToBatchSaveUrl_WithFormIdAndJsonData()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.BatchSaveAsync("BD_MATERIAL", "{\"Model\":[{\"FNumber\":\"M001\"}]}");

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.BatchSave));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.BatchSave);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("BD_MATERIAL", (string)parameters[0]);

                // 同步版本结果一致
                var syncResult = client.BatchSave("BD_MATERIAL", "{\"Model\":[{\"FNumber\":\"M001\"}]}");
                Assert.Equal(result.IsSuccess, syncResult.IsSuccess);
                Assert.Equal(result.SuccessEntities[0].Number, syncResult.SuccessEntities[0].Number);
            }
        }

        /// <summary>ViewAsync 应 POST [formId, {"Number":..,"Id":..}]，返回原始 JSON 文本；同步版本一致。</summary>
        [Fact]
        public async Task ViewAsync_ShouldPostNumberAndIdJson_AndReturnRawJson()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var raw = await client.ViewAsync("PUR_PurchaseOrder", "CGDD000178", "100001");

                Assert.Contains("XSDD001", raw);
                var req = Assert.Single(_server.GetRequests(K3Services.View));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.View);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("PUR_PurchaseOrder", (string)parameters[0]);
                var pk = JObject.Parse((string)parameters[1]);
                Assert.Equal("CGDD000178", (string)pk["Number"]);
                Assert.Equal("100001", (string)pk["Id"]);

                // 同步版本返回一致
                Assert.Equal(raw, client.View("PUR_PurchaseOrder", "CGDD000178", "100001"));
            }
        }

        /// <summary>View 仅按 Number 查询时 Id 应为空串。</summary>
        [Fact]
        public async Task ViewAsync_ShouldSendEmptyId_WhenOnlyNumberProvided()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                await client.ViewAsync("PUR_PurchaseOrder", "CGDD000178");

                var req = Assert.Single(_server.GetRequests(K3Services.View));
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[1]);
                Assert.Equal("CGDD000178", (string)pk["Number"]);
                Assert.Equal(string.Empty, (string)pk["Id"]);
            }
        }

        /// <summary>DeleteAsync 应 POST [formId, {"Ids":"10001,10002"}] 到 Delete 服务；同步版本行为一致。</summary>
        [Fact]
        public async Task DeleteAsync_ShouldPostIdsJson()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.DeleteAsync("SAL_SaleOrder", "10001,10002");

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Delete));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.Delete);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("SAL_SaleOrder", (string)parameters[0]);
                var pk = JObject.Parse((string)parameters[1]);
                Assert.Equal("10001,10002", (string)pk["Ids"]);

                // 同步版本行为一致
                Assert.True(client.Delete("SAL_SaleOrder", "10001,10002").IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.Delete));
            }
        }

        /// <summary>SubmitAsync 应 POST [formId, {"CreateOrgId":..,"Numbers":[..],"Ids":".."}] 到 Submit 服务。</summary>
        [Fact]
        public async Task SubmitAsync_ShouldPostNumbersAndIds()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.SubmitAsync("SAL_SaleOrder", new[] { "XSDD001" }, null, 0);

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Submit));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.Submit);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("SAL_SaleOrder", (string)parameters[0]);
                var pk = JObject.Parse((string)parameters[1]);
                Assert.Equal("XSDD001", (string)pk["Numbers"][0]);
                Assert.Equal(string.Empty, (string)pk["Ids"]);
                Assert.Equal(0, (int)pk["CreateOrgId"]);
            }
        }

        /// <summary>Submit 按 Ids 提交时 Numbers 应为空数组；同步版本行为一致。</summary>
        [Fact]
        public void Submit_ShouldSendEmptyNumbers_WhenIdsProvided()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = client.Submit("SAL_SaleOrder", null, "100001", 100);

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Submit));
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[1]);
                Assert.Empty((JArray)pk["Numbers"]);
                Assert.Equal("100001", (string)pk["Ids"]);
                Assert.Equal(100, (int)pk["CreateOrgId"]);
            }
        }

        /// <summary>AuditAsync 应 POST 到 Audit 服务并携带与 Submit 相同结构的 pk 参数；同步审核行为一致。</summary>
        [Fact]
        public async Task AuditAsync_ShouldPostToAuditUrl_WithPkJson()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.AuditAsync("SAL_SaleOrder", new[] { "XSDD001", "XSDD002" });

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Audit));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.Audit);
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[1]);
                Assert.Equal("XSDD001", (string)pk["Numbers"][0]);
                Assert.Equal("XSDD002", (string)pk["Numbers"][1]);

                // 同步审核行为一致
                Assert.True(client.Audit("SAL_SaleOrder", new[] { "XSDD001" }).IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.Audit));
            }
        }

        /// <summary>UnAuditAsync 应通过 ExcuteOperation 服务发送操作编码 UnAudit；同步反审核行为一致。</summary>
        [Fact]
        public async Task UnAuditAsync_ShouldUseExcuteOperationWithUnAuditOperation()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.UnAuditAsync("SAL_SaleOrder", new[] { "XSDD001" });

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.ExcuteOperation));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.ExcuteOperation);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("SAL_SaleOrder", (string)parameters[0]);
                Assert.Equal("UnAudit", (string)parameters[1]);
                var pk = JObject.Parse((string)parameters[2]);
                Assert.Equal("XSDD001", (string)pk["Numbers"][0]);

                // 同步反审核行为一致
                Assert.True(client.UnAudit("SAL_SaleOrder", new[] { "XSDD001" }).IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.ExcuteOperation));
            }
        }

        /// <summary>CancelAssignAsync 应 POST 到 CancelAssign 服务；同步版本行为一致。</summary>
        [Fact]
        public async Task CancelAssignAsync_ShouldPostToCancelAssignUrl()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.CancelAssignAsync("SAL_SaleOrder", new[] { "XSDD001" }, "100001");

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.CancelAssign));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.CancelAssign);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("SAL_SaleOrder", (string)parameters[0]);
                var pk = JObject.Parse((string)parameters[1]);
                Assert.Equal("XSDD001", (string)pk["Numbers"][0]);
                Assert.Equal("100001", (string)pk["Ids"]);

                // 同步版本行为一致
                Assert.True(client.CancelAssign("SAL_SaleOrder", new[] { "XSDD001" }).IsSuccess);
            }
        }

        /// <summary>PushAsync 应构建含 Numbers/RuleId/TargetOrgId/IsEnableDefaultRule/CustomParams 的下推参数。</summary>
        [Fact]
        public async Task PushAsync_ShouldBuildPushPayload()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var customParams = new Dictionary<string, string> { { "SrcEntryId", "100001" } };
                var result = await client.PushAsync(
                    "SAL_SaleOrder", new[] { "SO001", "SO002" }, "SaleOrder-DeliveryNotice",
                    "1", "SAL_DELIVERYNOTICE", true, customParams);

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Push));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.Push);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("SAL_SaleOrder", (string)parameters[0]);
                var pk = JObject.Parse((string)parameters[1]);
                Assert.Equal(string.Empty, (string)pk["Ids"]);
                Assert.Equal("SO001", (string)pk["Numbers"][0]);
                Assert.Equal("SO002", (string)pk["Numbers"][1]);
                Assert.Equal("SaleOrder-DeliveryNotice", (string)pk["RuleId"]);
                Assert.Equal("1", (string)pk["TargetOrgId"]);
                Assert.Equal("SAL_DELIVERYNOTICE", (string)pk["TargetFormId"]);
                Assert.Equal("true", (string)pk["IsEnableDefaultRule"]);
                Assert.Equal("100001", (string)pk["CustomParams"]["SrcEntryId"]);
            }
        }

        /// <summary>Push 未传自定义参数时不带 CustomParams 节点；同步版本行为一致。</summary>
        [Fact]
        public void Push_ShouldOmitCustomParams_WhenNotProvided()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = client.Push("SAL_SaleOrder", new[] { "SO001" });

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Push));
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[1]);
                Assert.Null(pk["CustomParams"]);
                Assert.Equal("false", (string)pk["IsEnableDefaultRule"]);
            }
        }

        /// <summary>AllocateAsync 应构建含 IsAutoSubmitAndAudit/PkIds/TOrgIds 的分配参数。</summary>
        [Fact]
        public async Task AllocateAsync_ShouldBuildAllocatePayload()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.AllocateAsync("BD_Customer", "207159", "1,100001", true);

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Allocate));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.Allocate);
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[1]);
                Assert.Equal("true", (string)pk["IsAutoSubmitAndAudit"]);
                Assert.Equal("207159", (string)pk["PkIds"]);
                Assert.Equal("1,100001", (string)pk["TOrgIds"]);
            }
        }

        /// <summary>Allocate 默认不自动提交审核；同步版本行为一致。</summary>
        [Fact]
        public void Allocate_ShouldDefaultAutoSubmitFalse()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                Assert.True(client.Allocate("BD_Customer", "207159", "1").IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.Allocate));
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[1]);
                Assert.Equal("false", (string)pk["IsAutoSubmitAndAudit"]);
            }
        }

        /// <summary>ExcuteOperationAsync 应 POST [formId, operationNumber, jsonData] 三参数；同步版本行为一致。</summary>
        [Fact]
        public async Task ExcuteOperationAsync_ShouldPostFormIdOperationAndJson()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var jsonData = "{\"CreateOrgId\":0,\"Numbers\":[\"1001\"],\"Ids\":\"\"}";
                var result = await client.ExcuteOperationAsync("SAL_SaleOrder", "ToStart", jsonData);

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.ExcuteOperation));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.ExcuteOperation);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("SAL_SaleOrder", (string)parameters[0]);
                Assert.Equal("ToStart", (string)parameters[1]);
                Assert.Equal(jsonData, (string)parameters[2]);

                // 同步版本行为一致
                Assert.True(client.ExcuteOperation("SAL_SaleOrder", "ToStart", jsonData).IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.ExcuteOperation));
            }
        }

        /// <summary>Forbid/Enable/Cancel 应分别通过 ExcuteOperation 发送对应操作编码。</summary>
        [Theory]
        [InlineData("Forbid")]
        [InlineData("Enable")]
        [InlineData("Cancel")]
        public async Task OperationMethods_ShouldUseExcuteOperationWithOperationNumber(string operation)
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                switch (operation)
                {
                    case "Forbid":
                        await client.ForbidAsync("BD_MATERIAL", new[] { "M001" });
                        break;
                    case "Enable":
                        await client.EnableAsync("BD_MATERIAL", new[] { "M001" });
                        break;
                    default:
                        await client.CancelAsync("BD_MATERIAL", new[] { "M001" });
                        break;
                }

                var req = Assert.Single(_server.GetRequests(K3Services.ExcuteOperation));
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("BD_MATERIAL", (string)parameters[0]);
                Assert.Equal(operation, (string)parameters[1]);
            }
        }

        /// <summary>同步 Forbid/Enable/Cancel 应与异步行为一致（各发一次请求）。</summary>
        [Fact]
        public void SyncOperationMethods_ShouldMatchAsyncBehavior()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                Assert.True(client.Forbid("BD_MATERIAL", new[] { "M001" }).IsSuccess);
                Assert.True(client.Enable("BD_MATERIAL", new[] { "M001" }).IsSuccess);
                Assert.True(client.Cancel("BD_MATERIAL", new[] { "M001" }).IsSuccess);

                Assert.Equal(3, _server.RequestCount(K3Services.ExcuteOperation));
                var requests = _server.GetRequests(K3Services.ExcuteOperation);
                Assert.Equal("Forbid", (string)((JArray)JObject.Parse(requests[0].Body)["parameters"])[1]);
                Assert.Equal("Enable", (string)((JArray)JObject.Parse(requests[1].Body)["parameters"])[1]);
                Assert.Equal("Cancel", (string)((JArray)JObject.Parse(requests[2].Body)["parameters"])[1]);
            }
        }

        /// <summary>GroupSaveAsync 应 POST [formId, jsonData] 到 GroupSave 服务；同步版本行为一致。</summary>
        [Fact]
        public async Task GroupSaveAsync_ShouldPostToGroupSaveUrl()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.GroupSaveAsync("BD_MATERIAL", "{\"FParentId\":0,\"FNumber\":\"001\",\"FName\":\"分组名称\"}");

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.GroupSave));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.GroupSave);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("BD_MATERIAL", (string)parameters[0]);
                Assert.Contains("FNumber", (string)parameters[1]);

                // 同步版本行为一致
                Assert.True(client.GroupSave("BD_MATERIAL", "{\"FNumber\":\"001\"}").IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.GroupSave));
            }
        }

        /// <summary>GroupDeleteAsync 应 POST 含 FormId/GroupFieldKey/GroupPkIds 的单参数 JSON；同步版本行为一致。</summary>
        [Fact]
        public async Task GroupDeleteAsync_ShouldPostGroupPkJson()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.GroupDeleteAsync("BD_MATERIAL", "FMaterialGroup", "202789");

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.GroupDelete));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.GroupDelete);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal(1, parameters.Count);
                var pk = JObject.Parse((string)parameters[0]);
                Assert.Equal("BD_MATERIAL", (string)pk["FormId"]);
                Assert.Equal("FMaterialGroup", (string)pk["GroupFieldKey"]);
                Assert.Equal("202789", (string)pk["GroupPkIds"]);

                // 同步版本行为一致
                Assert.True(client.GroupDelete("BD_MATERIAL", "FMaterialGroup", "202789").IsSuccess);
                Assert.Equal(2, _server.RequestCount(K3Services.GroupDelete));
            }
        }

        #endregion

        #region Query 操作（单据查询 / 元数据 / 切换组织 / 即时库存 / 预算 / 自定义接口）

        /// <summary>ExecuteBillQueryAsync 应把 BillQueryRequest 序列化为 parameters[0]，并解析二维数组结果。</summary>
        [Fact]
        public async Task ExecuteBillQueryAsync_ShouldPostRequestAndParse2DArray()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var request = new BillQueryRequest
                {
                    FormId = "SAL_SaleOrder",
                    FieldKeys = "FBillNo,FQty",
                    FilterString = "FBillNo like 'XSDD%'",
                    OrderString = "FID ASC",
                    StartRow = 10,
                    Limit = 20,
                    TopRowCount = 100
                };
                var rows = await client.ExecuteBillQueryAsync(request);

                // 解析结果：每行一个 string[]，顺序与 FieldKeys 一致
                Assert.Equal(2, rows.Count);
                Assert.Equal(new[] { "CGDD000178", "10001" }, rows[0]);
                Assert.Equal(new[] { "CGDD000179", "10002" }, rows[1]);

                var req = Assert.Single(_server.GetRequests(K3Services.ExecuteBillQuery));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.ExecuteBillQuery);
                // BillQueryRequest 以 JSON 对象形式作为 parameters[0]（与金蝶官方协议一致）
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                var query = (JObject)parameters[0];
                Assert.Equal("SAL_SaleOrder", (string)query["FormId"]);
                Assert.Equal("FBillNo,FQty", (string)query["FieldKeys"]);
                Assert.Equal("FBillNo like 'XSDD%'", (string)query["FilterString"]);
                Assert.Equal("FID ASC", (string)query["OrderString"]);
                Assert.Equal(10, (int)query["StartRow"]);
                Assert.Equal(20, (int)query["Limit"]);
                Assert.Equal(100, (int)query["TopRowCount"]);
            }
        }

        /// <summary>ExecuteBillQuery 便捷重载应把 formId/fieldKeys/分页参数装配进请求体。</summary>
        [Fact]
        public async Task ExecuteBillQueryOverload_ShouldBuildRequestFromArgs()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var rows = await client.ExecuteBillQueryAsync("PUR_PurchaseOrder", "FBillNo,FSupplierId.FNumber", "FBillNo like 'CGDD%'", null, 0, 50);

                Assert.Equal(2, rows.Count);
                var req = Assert.Single(_server.GetRequests(K3Services.ExecuteBillQuery));
                // parameters[0] 为 BillQueryRequest 序列化后的 JSON 对象
                var query = (JObject)((JArray)JObject.Parse(req.Body)["parameters"])[0];
                Assert.Equal("PUR_PurchaseOrder", (string)query["FormId"]);
                Assert.Equal("FBillNo,FSupplierId.FNumber", (string)query["FieldKeys"]);
                Assert.Equal(50, (int)query["Limit"]);
            }
        }

        /// <summary>ExecuteBillQueryRawAsync 返回原始 JSON；同步版本与异步版本一致。</summary>
        [Fact]
        public void ExecuteBillQueryRaw_ShouldReturnSameRawAsAsync()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var request = new BillQueryRequest { FormId = "SAL_SaleOrder", FieldKeys = "FBillNo" };
                var asyncRaw = client.ExecuteBillQueryRawAsync(request).GetAwaiter().GetResult();
                var syncRaw = client.ExecuteBillQueryRaw(request);

                Assert.Equal(asyncRaw, syncRaw);
                Assert.Equal(K3MockServer.BillQueryJson, syncRaw);

                // 强类型同步版本结果与异步版本一致
                var syncRows = client.ExecuteBillQuery(request);
                var asyncRows = client.ExecuteBillQueryAsync(request).GetAwaiter().GetResult();
                Assert.Equal(asyncRows.Count, syncRows.Count);
                Assert.Equal(asyncRows[0][0], syncRows[0][0]);
                Assert.Equal(asyncRows[1][1], syncRows[1][1]);
            }
        }

        /// <summary>查询返回空数组时应得到空列表，而非异常。</summary>
        [Fact]
        public async Task ExecuteBillQueryAsync_ShouldReturnEmpty_WhenServerReturnsEmptyArray()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                _server.RespondWith(K3Services.ExecuteBillQuery, "[]", 200);

                var rows = await client.ExecuteBillQueryAsync(new BillQueryRequest { FormId = "SAL_SaleOrder", FieldKeys = "FBillNo" });

                Assert.Empty(rows);
            }
        }

        /// <summary>查询结果中的 null 单元格应映射为 null，数字单元格应转为字符串。</summary>
        [Fact]
        public async Task ExecuteBillQueryAsync_ShouldHandleNullCellsAndNumbers()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                _server.RespondWith(K3Services.ExecuteBillQuery, "[[null,\"v2\",123]]", 200);

                var rows = await client.ExecuteBillQueryAsync(new BillQueryRequest { FormId = "SAL_SaleOrder", FieldKeys = "A,B,C" });

                Assert.Single(rows);
                Assert.Null(rows[0][0]);
                Assert.Equal("v2", rows[0][1]);
                Assert.Equal("123", rows[0][2]);
            }
        }

        /// <summary>ParseBillQueryResult：空串/空白应返回空列表（容错）。</summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ParseBillQueryResult_ShouldReturnEmpty_WhenRawMissing(string raw)
        {
            var rows = K3CloudClient.ParseBillQueryResult(raw);
            Assert.Empty(rows);
        }

        /// <summary>ParseBillQueryResult：行不是数组（如对象）时应包装为单元素行（容错）。</summary>
        [Fact]
        public void ParseBillQueryResult_ShouldWrapNonArrayRowIntoSingleCell()
        {
            var rows = K3CloudClient.ParseBillQueryResult("[{\"FBillNo\":\"XSDD001\"}]");

            Assert.Single(rows);
            Assert.Single(rows[0]);
            // 单元格内容应为该对象的 JSON 文本（可再解析）
            var parsed = JObject.Parse(rows[0][0]);
            Assert.Equal("XSDD001", (string)parsed["FBillNo"]);
        }

        /// <summary>ParseBillQueryResult：非法 JSON（非数组结构）应抛 JsonReaderException 而非静默返回错误数据。</summary>
        [Theory]
        [InlineData("not-a-json")]
        [InlineData("{\"a\":1}")]
        public void ParseBillQueryResult_ShouldThrow_WhenRawIsNotJsonArray(string raw)
        {
            Assert.Throws<Newtonsoft.Json.JsonReaderException>(() => K3CloudClient.ParseBillQueryResult(raw));
        }

        /// <summary>QueryBusinessInfoAsync 应 POST {"FormId":..} 到 QueryBusinessInfo 服务；同步版本一致。</summary>
        [Fact]
        public async Task QueryBusinessInfo_ShouldPostFormIdJson()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var raw = await client.QueryBusinessInfoAsync("SAL_SaleOrder");

                Assert.Contains("SAL_SaleOrder", raw);
                var req = Assert.Single(_server.GetRequests(K3Services.QueryBusinessInfo));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.QueryBusinessInfo);
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[0]);
                Assert.Equal("SAL_SaleOrder", (string)pk["FormId"]);

                // 同步版本行为一致
                Assert.Equal(raw, client.QueryBusinessInfo("SAL_SaleOrder"));
                Assert.Equal(2, _server.RequestCount(K3Services.QueryBusinessInfo));
            }
        }

        /// <summary>SwitchOrgAsync 应 POST {"OrgNumber":..} 到 SwitchOrg 服务；同步版本一致。</summary>
        [Fact]
        public async Task SwitchOrg_ShouldPostOrgNumberJson()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                _server.RespondWith(K3Services.SwitchOrg, "{\"OrgNumber\":\"102\"}", 200);

                var raw = await client.SwitchOrgAsync("102");

                Assert.Contains("102", raw);
                var req = Assert.Single(_server.GetRequests(K3Services.SwitchOrg));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.SwitchOrg);
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[0]);
                Assert.Equal("102", (string)pk["OrgNumber"]);

                // 同步版本行为一致
                Assert.Equal(raw, client.SwitchOrg("102"));
                Assert.Equal(2, _server.RequestCount(K3Services.SwitchOrg));
            }
        }

        /// <summary>GetInventoryDataAsync 应 POST 到带程序集名的特殊 URL；同步版本行为一致。</summary>
        [Fact]
        public async Task GetInventoryData_ShouldPostToAssemblyQualifiedUrl()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var jsonParams = "{\"fstocknumbers\":\"CK001,CK002\",\"isshowauxprop\":true,\"pageindex\":1,\"pagerows\":2}";
                _server.RespondWith(K3Services.GetInventoryData, "{\"Rows\":[],\"TotalRow\":0}", 200);

                var raw = await client.GetInventoryDataAsync(jsonParams);

                Assert.NotNull(raw);
                var req = Assert.Single(_server.GetRequests(K3Services.GetInventoryData));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.GetInventoryData);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal(jsonParams, (string)parameters[0]);

                // 同步版本行为一致
                Assert.Equal(raw, client.GetInventoryData(jsonParams));
                Assert.Equal(2, _server.RequestCount(K3Services.GetInventoryData));
            }
        }

        /// <summary>GetBudgetBalanceAsync 应 POST 到带程序集名的特殊 URL；同步版本行为一致。</summary>
        [Fact]
        public async Task GetBudgetBalance_ShouldPostToAssemblyQualifiedUrl()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var jsonParams = "{\"BillNo\":\"EBS20151011000001\",\"FormID\":\"ER_ExpenseRequest\"}";
                _server.RespondWith(K3Services.GetBudgetBalance, "{\"Batches\":[]}", 200);

                var raw = await client.GetBudgetBalanceAsync(jsonParams);

                Assert.NotNull(raw);
                var req = Assert.Single(_server.GetRequests(K3Services.GetBudgetBalance));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.GetBudgetBalance);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal(jsonParams, (string)parameters[0]);

                // 同步版本行为一致
                Assert.Equal(raw, client.GetBudgetBalance(jsonParams));
                Assert.Equal(2, _server.RequestCount(K3Services.GetBudgetBalance));
            }
        }

        /// <summary>自定义接口（含逗号程序集名）应拼接到正确 URL 并透传参数；同步版本一致。</summary>
        [Fact]
        public async Task ExecuteCustomService_ShouldPostToCustomServiceUrl()
        {
            const string customService = "WebAPIServiceTest.CustomBusinessService.ExecuteService,WebAPIServiceTest";
            using (var client = CreateClient(_server.BaseUrl, o => o.AutoLogin = false))
            {
                _server.RespondWith(customService, "{\"Result\":\"ok\"}", 200);

                var raw = await client.ExecuteCustomServiceAsync(customService, "{\"a\":1}");

                Assert.Equal("{\"Result\":\"ok\"}", raw);
                var req = Assert.Single(_server.GetRequests(customService));
                AssertServiceUrl(req.Url, _server.BaseUrl, customService);
                var parameters = (JArray)JObject.Parse(req.Body)["parameters"];
                Assert.Equal("{\"a\":1}", (string)parameters[0]);

                // 同步版本行为一致
                Assert.Equal(raw, client.ExecuteCustomService(customService, "{\"a\":1}"));
                Assert.Equal(2, _server.RequestCount(customService));
            }
        }

        #endregion

        #region Misc（工作流审批 / 发送消息）

        /// <summary>WorkflowAuditAsync 应构建含 FormId/Numbers/UserId/ApprovalType/CustomParams.Remark 的审批参数。</summary>
        [Fact]
        public async Task WorkflowAuditAsync_ShouldBuildWorkflowPayload()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.WorkflowAuditAsync("PUR_PurchaseOrder", new[] { "PO001" }, 16394, "demo", 1, null, "同意");

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.WorkflowAudit));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.WorkflowAudit);
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[0]);
                Assert.Equal("PUR_PurchaseOrder", (string)pk["FormId"]);
                Assert.Equal("PO001", (string)pk["Numbers"][0]);
                Assert.Equal(16394, (int)pk["UserId"]);
                Assert.Equal("demo", (string)pk["UserName"]);
                Assert.Equal(1, (int)pk["ApprovalType"]);
                Assert.Equal("同意", (string)pk["CustomParams"]["Remark"]);
            }
        }

        /// <summary>WorkflowAudit 未传 remark 时不应带 CustomParams 节点；同步版本行为一致。</summary>
        [Fact]
        public void WorkflowAudit_ShouldOmitCustomParams_WhenRemarkMissing()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                Assert.True(client.WorkflowAudit("PUR_PurchaseOrder", new[] { "PO001" }).IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.WorkflowAudit));
                var pk = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[0]);
                Assert.Null(pk["CustomParams"]);
                Assert.Equal(0, (int)pk["UserId"]);
            }
        }

        /// <summary>SendMsgAsync 应构建 {"Model":[{"FTitle":..,"FContent":..,"FReceivers":..,"FType":..}]} 消息体。</summary>
        [Fact]
        public async Task SendMsgAsync_ShouldBuildMessageModelPayload()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                var result = await client.SendMsgAsync("库存预警", "物料 XSDD001 库存不足", "demo", "1");

                Assert.True(result.IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.SendMsg));
                AssertServiceUrl(req.Url, _server.BaseUrl, K3Services.SendMsg);
                var body = JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[0]);
                var model = (JArray)body["Model"];
                Assert.Single(model);
                Assert.Equal("库存预警", (string)model[0]["FTitle"]);
                Assert.Equal("物料 XSDD001 库存不足", (string)model[0]["FContent"]);
                Assert.Equal("demo", (string)model[0]["FReceivers"]);
                Assert.Equal("1", (string)model[0]["FType"]);
            }
        }

        /// <summary>SendMsg 未传 type 时默认 "1"；同步版本行为一致。</summary>
        [Fact]
        public void SendMsg_ShouldDefaultTypeToOne()
        {
            using (var client = CreateClient(_server.BaseUrl))
            {
                Assert.True(client.SendMsg("标题", "内容", "demo").IsSuccess);
                var req = Assert.Single(_server.GetRequests(K3Services.SendMsg));
                var model = (JArray)JObject.Parse((string)((JArray)JObject.Parse(req.Body)["parameters"])[0])["Model"];
                Assert.Equal("1", (string)model[0]["FType"]);
            }
        }

        #endregion
    }
}