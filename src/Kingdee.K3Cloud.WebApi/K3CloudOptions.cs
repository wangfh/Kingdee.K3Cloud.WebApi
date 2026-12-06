using System;

namespace Kingdee.K3Cloud.WebApi
{
    /// <summary>
    /// 金蝶云星空 WebAPI 客户端配置项。
    /// </summary>
    public class K3CloudOptions
    {
        /// <summary>
        /// 星空服务地址，如 http://localhost/k3cloud 或 https://yourdomain.com/k3cloud。
        /// </summary>
        public string ServerUrl { get; set; }

        /// <summary>
        /// 账套 ID，如 "5e53350aa5f7ab"。
        /// </summary>
        public string AcctID { get; set; }

        /// <summary>
        /// 登录用户名。
        /// </summary>
        public string UserName { get; set; }

        /// <summary>
        /// 登录密码（使用账号密码登录时必填）。
        /// </summary>
        public string Password { get; set; }

        /// <summary>
        /// 第三方应用 AppId（使用 AppSecret 登录时填写，配置后优先于账号密码登录）。
        /// </summary>
        public string AppId { get; set; }

        /// <summary>
        /// 第三方应用 AppSecret（使用 AppSecret 登录时填写）。
        /// </summary>
        public string AppSecret { get; set; }

        /// <summary>
        /// 集成秘钥文件（使用 LoginBySimplePassport 登录时填写，配置后优先级最高）。
        /// </summary>
        public string SimplePassport { get; set; }

        /// <summary>
        /// 语言标识，简体中文为 2052，英文为 1033。默认 2052。
        /// </summary>
        public int Lcid { get; set; } = 2052;

        /// <summary>
        /// 请求超时时间（秒），默认 120 秒。
        /// </summary>
        public int TimeoutSeconds { get; set; } = 120;

        /// <summary>
        /// 调用业务接口前是否自动登录（默认 true）。
        /// </summary>
        public bool AutoLogin { get; set; } = true;

        /// <summary>
        /// 会话失效（401/登录页响应）时是否自动重新登录并重试一次（默认 true）。
        /// </summary>
        public bool RetryOnSessionExpired { get; set; } = true;

        /// <summary>
        /// 校验配置合法性，ServerUrl 不能为空。
        /// </summary>
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(ServerUrl))
            {
                throw new ArgumentException("ServerUrl 不能为空，例如 http://localhost/k3cloud", "ServerUrl");
            }
        }
    }
}