using System;
using Kingdee.K3Cloud.WebApi.Models;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// K3ApiException 异常类单元测试：消息、状态码、响应正文属性的保真性。
    /// </summary>
    public class K3ApiExceptionTest
    {
        /// <summary>带 HTTP 状态码构造时，三个属性都应完整保留。</summary>
        [Fact]
        public void Constructor_ShouldExposeMessageStatusCodeAndBody()
        {
            var ex = new K3ApiException("金蝶星空接口调用失败，HTTP 500", 500, "{\"error\":\"boom\"}");

            Assert.Equal("金蝶星空接口调用失败，HTTP 500", ex.Message);
            Assert.Equal(500, ex.StatusCode);
            Assert.Equal("{\"error\":\"boom\"}", ex.ResponseBody);
        }

        /// <summary>非 HTTP 错误（如登录明确失败）时状态码与响应正文可为 null。</summary>
        [Fact]
        public void Constructor_WithNullStatusCode_ShouldAllowNullableValues()
        {
            var ex = new K3ApiException("登录失败：用户名或密码错误", null, null);

            Assert.Equal("登录失败：用户名或密码错误", ex.Message);
            Assert.Null(ex.StatusCode);
            Assert.Null(ex.ResponseBody);
        }

        /// <summary>异常类型必须派生自 Exception，且可被 ToString 序列化输出。</summary>
        [Fact]
        public void Exception_ShouldDeriveFromException_AndProduceReadableText()
        {
            var ex = new K3ApiException("测试异常", 404, "not found");

            Assert.IsAssignableFrom<Exception>(ex);
            // ToString 应包含异常消息，便于日志排查
            Assert.Contains("测试异常", ex.ToString());
        }
    }
}