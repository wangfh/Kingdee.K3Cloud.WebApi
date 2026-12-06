using Kingdee.K3Cloud.WebApi.Models;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// K3Error 操作错误明细模型单元测试。
    /// </summary>
    public class K3ErrorTest
    {
        /// <summary>默认值应为 null 与可空 0 值。</summary>
        [Fact]
        public void Defaults_ShouldBeNull()
        {
            var error = new K3Error();

            Assert.Null(error.FieldName);
            Assert.Null(error.Message);
            Assert.False(error.DIndex.HasValue);
            Assert.False(error.Level.HasValue);
        }

        /// <summary>错误明细属性应完整赋值读取（FieldName/Message/DIndex/Level）。</summary>
        [Fact]
        public void Properties_ShouldPersistAssignedValues()
        {
            var error = new K3Error
            {
                FieldName = "FBillNo",
                Message = "单据不存在",
                DIndex = 0,
                Level = 1
            };

            Assert.Equal("FBillNo", error.FieldName);
            Assert.Equal("单据不存在", error.Message);
            Assert.Equal(0, error.DIndex);
            Assert.Equal(1, error.Level);
        }
    }
}