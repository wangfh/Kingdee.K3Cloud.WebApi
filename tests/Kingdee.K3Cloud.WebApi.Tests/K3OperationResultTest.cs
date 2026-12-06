using Kingdee.K3Cloud.WebApi.Models;
using Xunit;

namespace Kingdee.K3Cloud.WebApi.Tests
{
    /// <summary>
    /// K3OperationResult 通用操作结果单元测试：Parse 解析、IsSuccess/Message/SuccessEntities 判定。
    /// </summary>
    public class K3OperationResultTest
    {
        /// <summary>原始 JSON 为 null 时不抛异常，Result 为 null、IsSuccess 为 false。</summary>
        [Fact]
        public void Parse_WithNullRaw_ShouldReturnResultWithoutSuccess()
        {
            var result = K3OperationResult.Parse(null);

            Assert.False(result.IsSuccess);
            Assert.Null(result.Result);
            Assert.Null(result.RawJson);
            Assert.Null(result.Message);
            Assert.Empty(result.SuccessEntities);
        }

        /// <summary>空白字符串与 null 行为一致：不解析、不抛异常。</summary>
        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Parse_WithWhitespaceRaw_ShouldReturnResultWithoutSuccess(string raw)
        {
            var result = K3OperationResult.Parse(raw);

            Assert.False(result.IsSuccess);
            Assert.Null(result.Result);
            Assert.Equal(raw, result.RawJson);
        }

        /// <summary>标准成功 JSON 应解析出 IsSuccess=true 与 SuccessEntities（Id/Number/DIndex）。</summary>
        [Fact]
        public void Parse_WithSuccessJson_ShouldParseStatusAndEntities()
        {
            var result = K3OperationResult.Parse(K3MockServer.OperationSuccessJson);

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.Result);
            Assert.NotNull(result.ResponseStatus);
            Assert.Single(result.SuccessEntities);
            Assert.Equal(100001, result.SuccessEntities[0].Id);
            Assert.Equal("XSDD001", result.SuccessEntities[0].Number);
            Assert.Equal(0, result.SuccessEntities[0].DIndex);
        }

        /// <summary>根节点无 Result 包装时，Result 应回退为根节点本身，IsSuccess 仍可判定。</summary>
        [Fact]
        public void Parse_WithoutResultNode_ShouldUseRootAsResult()
        {
            var raw = "{\"ResponseStatus\":{\"IsSuccess\":true}}";
            var result = K3OperationResult.Parse(raw);

            Assert.NotNull(result.Result);
            Assert.True(result.IsSuccess);
        }

        /// <summary>非法 JSON（如登录页 HTML）不抛异常，仅保留 RawJson，IsSuccess 为 false。</summary>
        [Fact]
        public void Parse_WithInvalidJson_ShouldNotThrowAndKeepRawJson()
        {
            var result = K3OperationResult.Parse(K3MockServer.LoginPageHtml);

            Assert.False(result.IsSuccess);
            Assert.Null(result.Result);
            Assert.Equal(K3MockServer.LoginPageHtml, result.RawJson);
        }

        /// <summary>ResponseStatus.Message 非空时应优先作为 Message（成功场景）。</summary>
        [Fact]
        public void Message_ShouldPreferStatusMessage()
        {
            var raw = "{\"Result\":{\"ResponseStatus\":{\"IsSuccess\":true,\"Message\":\"操作成功\",\"Errors\":[]}}}";

            Assert.Equal("操作成功", K3OperationResult.Parse(raw).Message);
        }

        /// <summary>ResponseStatus.Message 为空时应回退到第一条错误明细的消息。</summary>
        [Fact]
        public void Message_ShouldFallbackToFirstErrorMessage()
        {
            var raw = "{\"Result\":{\"ResponseStatus\":{\"IsSuccess\":false,\"Errors\":[{\"FieldName\":\"FBillNo\",\"Message\":\"单据不存在\"},{\"Message\":\"第二条\"}]}}}";

            Assert.Equal("单据不存在", K3OperationResult.Parse(raw).Message);
        }

        /// <summary>无 ResponseStatus 节点时 Message 应为 null 而非抛异常。</summary>
        [Fact]
        public void Message_ShouldBeNull_WhenStatusMissing()
        {
            var result = K3OperationResult.Parse(K3MockServer.OperationSuccessJson);
            // 用一个无 ResponseStatus 的原始 JSON 验证
            var noStatus = K3OperationResult.Parse("{\"Foo\":\"bar\"}");

            Assert.Equal("单据不存在", K3OperationResult.Parse(K3MockServer.OperationFailureJson).Message);
            Assert.Null(noStatus.Message);
        }

        /// <summary>SuccessEntitys 与 SuccessEntityIds 同时存在时应合并且按 Id/Number 去重。</summary>
        [Fact]
        public void SuccessEntities_ShouldMergeEntitysAndIdsWithoutDuplicates()
        {
            var raw = "{\"Result\":{\"ResponseStatus\":{\"IsSuccess\":true," +
                      "\"SuccessEntitys\":[{\"Id\":1,\"Number\":\"A\"}]," +
                      "\"SuccessEntityIds\":[{\"Id\":1,\"Number\":\"A\"},{\"Id\":2,\"Number\":\"B\"}]}}}";
            var result = K3OperationResult.Parse(raw);

            // Id=1/Number=A 出现在两个列表中应去重，Id=2/Number=B 追加，共 2 条
            Assert.Equal(2, result.SuccessEntities.Count);
            Assert.Equal(1, result.SuccessEntities[0].Id);
            Assert.Equal(2, result.SuccessEntities[1].Id);
        }

        /// <summary>仅 SuccessEntityIds 有数据时也应能解析出实体列表。</summary>
        [Fact]
        public void SuccessEntities_ShouldParseFromEntityIdsOnly()
        {
            var raw = "{\"Result\":{\"ResponseStatus\":{\"IsSuccess\":true,\"SuccessEntityIds\":[{\"Id\":9,\"Number\":\"N9\"}]}}}";

            var entities = K3OperationResult.Parse(raw).SuccessEntities;

            Assert.Single(entities);
            Assert.Equal(9, entities[0].Id);
            Assert.Equal("N9", entities[0].Number);
        }

        /// <summary>IsSuccess 为 null（缺失）时不应误判为成功。</summary>
        [Fact]
        public void IsSuccess_ShouldBeFalse_WhenStatusHasNoIsSuccessFlag()
        {
            var raw = "{\"Result\":{\"ResponseStatus\":{\"Errors\":[]}}}";

            Assert.False(K3OperationResult.Parse(raw).IsSuccess);
        }

        /// <summary>ResponseStatus 强类型属性应与原始 JSON 保持一致。</summary>
        [Fact]
        public void ResponseStatus_ShouldExposeStrongTypedProperties()
        {
            var result = K3OperationResult.Parse(K3MockServer.OperationFailureJson);
            var status = result.ResponseStatus;

            Assert.NotNull(status);
            Assert.False(status.IsSuccess.Value);
            Assert.Single(status.Errors);
            Assert.Equal("FBillNo", status.Errors[0].FieldName);
            Assert.Equal("单据不存在", status.Errors[0].Message);
            Assert.Equal(0, status.Errors[0].DIndex);
            Assert.Equal(1, status.Errors[0].Level);
        }
    }
}