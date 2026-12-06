using System.Collections.Generic;
using Kingdee.K3Cloud.WebApi.Models;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// K3ResponseStatus 操作响应状态模型单元测试（对应 Result.ResponseStatus 结构）。
    /// </summary>
    public class K3ResponseStatusTest
    {
        /// <summary>IsSuccess 为可空布尔，默认应无值（不误判为失败或成功）。</summary>
        [Fact]
        public void Defaults_IsSuccessShouldBeNullableWithoutValue()
        {
            var status = new K3ResponseStatus();

            Assert.False(status.IsSuccess.HasValue);
            Assert.Null(status.Message);
            Assert.Null(status.Errors);
            Assert.Null(status.SuccessEntitys);
        }

        /// <summary>强类型属性应可完整赋值读取，列表项反序列化后可用。</summary>
        [Fact]
        public void Properties_ShouldPersistAssignedValues()
        {
            var status = new K3ResponseStatus
            {
                IsSuccess = true,
                ErrorCode = 0,
                Message = "操作成功",
                Errors = new List<K3Error> { new K3Error { FieldName = "F", Message = "m" } },
                SuccessEntitys = new List<K3SuccessEntity> { new K3SuccessEntity { Id = 1, Number = "N1" } },
                SuccessEntityIds = new List<K3SuccessEntity> { new K3SuccessEntity { Id = 2, Number = "N2" } }
            };

            Assert.True(status.IsSuccess.Value);
            Assert.Equal(0, status.ErrorCode);
            Assert.Equal("操作成功", status.Message);
            Assert.Single(status.Errors);
            Assert.Equal("F", status.Errors[0].FieldName);
            Assert.Single(status.SuccessEntitys);
            Assert.Equal(1, status.SuccessEntitys[0].Id);
            Assert.Single(status.SuccessEntityIds);
            Assert.Equal(2, status.SuccessEntityIds[0].Id);
        }
    }
}