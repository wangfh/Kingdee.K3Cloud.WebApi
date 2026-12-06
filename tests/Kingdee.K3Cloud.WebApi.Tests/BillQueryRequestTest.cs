using Kingdee.K3Cloud.WebApi.Models;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// BillQueryRequest 查询请求参数模型单元测试：属性赋值与默认值。
    /// </summary>
    public class BillQueryRequestTest
    {
        /// <summary>整型/引用类型属性的默认值应为 0 与 null（序列化时由调用方控制）。</summary>
        [Fact]
        public void Defaults_ShouldBeZeroAndNull()
        {
            var request = new BillQueryRequest();

            Assert.Null(request.FormId);
            Assert.Null(request.FilterString);
            Assert.Null(request.OrderString);
            Assert.Null(request.FieldKeys);
            Assert.Equal(0, request.TopRowCount);
            Assert.Equal(0, request.Limit);
            Assert.Equal(0, request.StartRow);
        }

        /// <summary>全字段赋值后应完整读取，与金蝶接口参数对象一一对应。</summary>
        [Fact]
        public void Properties_ShouldPersistAssignedValues()
        {
            var request = new BillQueryRequest
            {
                FormId = "PUR_PurchaseOrder",
                TopRowCount = 100,
                Limit = 20,
                StartRow = 10,
                FilterString = "FBillNo like 'CGDD%'",
                OrderString = "FID ASC",
                FieldKeys = "FBillNo,FSupplierId.FNumber"
            };

            Assert.Equal("PUR_PurchaseOrder", request.FormId);
            Assert.Equal(100, request.TopRowCount);
            Assert.Equal(20, request.Limit);
            Assert.Equal(10, request.StartRow);
            Assert.Equal("FBillNo like 'CGDD%'", request.FilterString);
            Assert.Equal("FID ASC", request.OrderString);
            Assert.Equal("FBillNo,FSupplierId.FNumber", request.FieldKeys);
        }
    }
}