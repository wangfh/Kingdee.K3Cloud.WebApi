using System;
using Kingdee.K3Cloud.WebApi;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// K3CloudOptions 配置类单元测试：校验规则与默认值。
    /// </summary>
    public class K3CloudOptionsTest
    {
        /// <summary>ServerUrl 为 null / 空串 / 空白时，Validate 应抛 ArgumentException，且参数名指向 ServerUrl。</summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Validate_ShouldThrowArgumentException_WhenServerUrlMissing(string serverUrl)
        {
            // 安排：构造 ServerUrl 缺失的配置
            var options = new K3CloudOptions { ServerUrl = serverUrl };

            // 动作 + 断言：校验应抛出参数异常，且 ParamName 指明是 ServerUrl
            var ex = Assert.Throws<ArgumentException>(() => options.Validate());
            Assert.Equal("ServerUrl", ex.ParamName);
        }

        /// <summary>ServerUrl 非空时 Validate 不应抛异常。</summary>
        [Theory]
        [InlineData("http://localhost/k3cloud")]
        [InlineData("https://yourdomain.com/k3cloud")]
        [InlineData("http://127.0.0.1:8090/")]
        public void Validate_ShouldNotThrow_WhenServerUrlSet(string serverUrl)
        {
            var options = new K3CloudOptions { ServerUrl = serverUrl };

            // 不抛异常即通过（Record.Exception 返回 null）
            Assert.Null(Record.Exception(() => options.Validate()));
        }

        /// <summary>默认值应符合约定：简体中文 2052、超时 120 秒、自动登录与会话重试均开启。</summary>
        [Fact]
        public void Defaults_ShouldMatchExpectedConfiguration()
        {
            var options = new K3CloudOptions();

            Assert.Equal(2052, options.Lcid);
            Assert.Equal(120, options.TimeoutSeconds);
            Assert.True(options.AutoLogin);
            Assert.True(options.RetryOnSessionExpired);
        }

        /// <summary>各属性应可正常赋值读取（配置类为纯 POCO）。</summary>
        [Fact]
        public void Properties_ShouldPersistAssignedValues()
        {
            var options = new K3CloudOptions
            {
                ServerUrl = "http://localhost/k3cloud",
                AcctID = "5e53350aa5f7ab",
                UserName = "demo",
                Password = "888888",
                AppId = "app-001",
                AppSecret = "secret-001",
                SimplePassport = "passport-base64",
                Lcid = 1033,
                TimeoutSeconds = 30,
                AutoLogin = false,
                RetryOnSessionExpired = false
            };

            // 逐项断言赋值结果，防止属性 setter/getter 实现遗漏
            Assert.Equal("http://localhost/k3cloud", options.ServerUrl);
            Assert.Equal("5e53350aa5f7ab", options.AcctID);
            Assert.Equal("demo", options.UserName);
            Assert.Equal("888888", options.Password);
            Assert.Equal("app-001", options.AppId);
            Assert.Equal("secret-001", options.AppSecret);
            Assert.Equal("passport-base64", options.SimplePassport);
            Assert.Equal(1033, options.Lcid);
            Assert.Equal(30, options.TimeoutSeconds);
            Assert.False(options.AutoLogin);
            Assert.False(options.RetryOnSessionExpired);
        }
    }
}