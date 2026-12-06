using Kingdee.K3Cloud.WebApi.Models;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// K3SuccessEntity 成功实体模型单元测试（对应保存/提交/审核返回的 Id/Number/DIndex）。
    /// </summary>
    public class K3SuccessEntityTest
    {
        /// <summary>默认值应为 null 与可空 0 值。</summary>
        [Fact]
        public void Defaults_ShouldBeNull()
        {
            var entity = new K3SuccessEntity();

            Assert.Null(entity.Id);
            Assert.Null(entity.Number);
            Assert.False(entity.DIndex.HasValue);
        }

        /// <summary>成功实体属性应完整赋值读取，内码为 long 可空类型。</summary>
        [Fact]
        public void Properties_ShouldPersistAssignedValues()
        {
            var entity = new K3SuccessEntity
            {
                Id = 100001L,
                Number = "XSDD001",
                DIndex = 0
            };

            Assert.Equal(100001L, entity.Id);
            Assert.Equal("XSDD001", entity.Number);
            Assert.Equal(0, entity.DIndex);
        }
    }
}