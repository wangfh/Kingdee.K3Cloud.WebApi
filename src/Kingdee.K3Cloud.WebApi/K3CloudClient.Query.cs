using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kingdee.K3Cloud.WebApi.Models;
using Newtonsoft.Json.Linq;

namespace Kingdee.K3Cloud.WebApi
{
    /// <summary>
    /// K3CloudClient 的查询与组织上下文部分：
    /// 单据查询（ExecuteBillQuery）、元数据查询、切换组织、即时库存、预算余额、自定义接口调用。
    /// </summary>
    public partial class K3CloudClient
    {
        #region 单据查询

        /// <summary>
        /// 单据查询（异步，对应 ExecuteBillQuery 接口），返回原始 JSON 二维数组。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="request">查询参数。</param>
        /// <returns>原始 JSON，如 [["CGDD000178","10001"],["CGDD000179","10002"]]。</returns>
        public Task<string> ExecuteBillQueryRawAsync(BillQueryRequest request, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExecuteAsync(K3Services.ExecuteBillQuery, new object[] { request }, cancellationToken);
        }

        /// <summary>
        /// 单据查询（异步），按 FieldKeys 顺序返回二维字符串数组。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="request">查询参数。</param>
        /// <returns>每行一个 string[]，元素顺序与 FieldKeys 一致。</returns>
        public async Task<List<string[]>> ExecuteBillQueryAsync(BillQueryRequest request, CancellationToken cancellationToken = default(CancellationToken))
        {
            var raw = await ExecuteBillQueryRawAsync(request, cancellationToken).ConfigureAwait(false);
            return ParseBillQueryResult(raw);
        }

        /// <summary>
        /// 单据查询便捷重载（异步）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID。</param>
        /// <param name="fieldKeys">返回字段，逗号分隔。</param>
        /// <param name="filterString">过滤条件（可空）。</param>
        /// <param name="orderString">排序（可空）。</param>
        /// <param name="startRow">起始行。</param>
        /// <param name="limit">行数限制，0 不限。</param>
        /// <param name="topRowCount">最大行数，0 不限。</param>
        public Task<List<string[]>> ExecuteBillQueryAsync(string formId, string fieldKeys, string filterString = null, string orderString = null, int startRow = 0, int limit = 0, int topRowCount = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            var request = new BillQueryRequest
            {
                FormId = formId,
                FieldKeys = fieldKeys,
                FilterString = filterString,
                OrderString = orderString,
                StartRow = startRow,
                Limit = limit,
                TopRowCount = topRowCount
            };
            return ExecuteBillQueryAsync(request, cancellationToken);
        }

        /// <summary>同步单据查询（原始 JSON），见 <see cref="ExecuteBillQueryRawAsync"/>。</summary>
        public string ExecuteBillQueryRaw(BillQueryRequest request)
        {
            return ExecuteBillQueryRawAsync(request).GetAwaiter().GetResult();
        }

        /// <summary>同步单据查询，见 <see cref="ExecuteBillQueryAsync(BillQueryRequest, CancellationToken)"/>。</summary>
        public List<string[]> ExecuteBillQuery(BillQueryRequest request)
        {
            return ExecuteBillQueryAsync(request).GetAwaiter().GetResult();
        }

        /// <summary>同步单据查询便捷重载，见 <see cref="ExecuteBillQueryAsync(string, string, string, string, int, int, int, CancellationToken)"/>。</summary>
        public List<string[]> ExecuteBillQuery(string formId, string fieldKeys, string filterString = null, string orderString = null, int startRow = 0, int limit = 0, int topRowCount = 0)
        {
            return ExecuteBillQueryAsync(formId, fieldKeys, filterString, orderString, startRow, limit, topRowCount).GetAwaiter().GetResult();
        }

        /// <summary>解析 ExecuteBillQuery 返回的二维数组 JSON。</summary>

        internal static List<string[]> ParseBillQueryResult(string raw)
        {
            var rows = new List<string[]>();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return rows;
            }
            var root = JArray.Parse(raw);
            foreach (var rowToken in root)
            {
                var row = rowToken as JArray;
                if (row == null)
                {
                    rows.Add(new[] { rowToken.ToString() });
                    continue;
                }
                var values = new string[row.Count];
                for (var i = 0; i < row.Count; i++)
                {
                    var cell = row[i];
                    values[i] = cell == null || cell.Type == JTokenType.Null ? null : cell.ToString();
                }
                rows.Add(values);
            }
            return rows;
        }

        #endregion

        #region 元数据 / 组织上下文

        /// <summary>
        /// 元数据（业务信息）查询（异步，对应 QueryBusinessInfo 接口），返回表单的字段元数据 JSON。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID，如 SAL_SaleOrder。</param>
        public Task<string> QueryBusinessInfoAsync(string formId, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new JObject();
            pk["FormId"] = formId;
            return ExecuteAsync(K3Services.QueryBusinessInfo, new object[] { pk.ToString(Newtonsoft.Json.Formatting.None) }, cancellationToken);
        }

        /// <summary>
        /// 切换组织上下文（异步，对应 SwitchOrg 接口）。
        /// </summary>
        /// <param name="orgNumber">组织编码，如 "102"。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        public Task<string> SwitchOrgAsync(string orgNumber, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new JObject();
            pk["OrgNumber"] = orgNumber ?? string.Empty;
            return ExecuteAsync(K3Services.SwitchOrg, new object[] { pk.ToString(Newtonsoft.Json.Formatting.None) }, cancellationToken);
        }

        /// <summary>同步元数据查询，见 <see cref="QueryBusinessInfoAsync"/>。</summary>
        public string QueryBusinessInfo(string formId)
        {
            return QueryBusinessInfoAsync(formId).GetAwaiter().GetResult();
        }

        /// <summary>同步切换组织，见 <see cref="SwitchOrgAsync"/>。</summary>

        public string SwitchOrg(string orgNumber)
        {
            return SwitchOrgAsync(orgNumber).GetAwaiter().GetResult();
        }

        #endregion

        #region 即时库存 / 预算

        /// <summary>
        /// 即时库存查询（异步，对应 SCM InventoryQueryService.GetInventoryData 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="jsonParams">
        /// 查询参数 JSON，如 {"fstocknumbers":"CK001,CK002","isshowauxprop":true,"isshowstockloc":true,"pageindex":1,"pagerows":2}。
        /// </param>
        public Task<string> GetInventoryDataAsync(string jsonParams, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExecuteAsync(K3Services.GetInventoryData, new object[] { jsonParams }, cancellationToken);
        }

        /// <summary>
        /// 预算余额查询（异步，对应 BudgetWebAPI.GetBudgetBalance 接口）。
        /// </summary>
        /// <param name="jsonParams">
        /// 查询参数 JSON，如 {"BillNo":"EBS20151011000001","FormID":"ER_ExpenseRequest","QueryOption":{"ContianSubmitBill":false,"ContianSaveReport":false,"OnlyShowEffectCtrlRule":true}}。
        /// </param>
        /// <param name="cancellationToken">取消令牌。</param>
        public Task<string> GetBudgetBalanceAsync(string jsonParams, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExecuteAsync(K3Services.GetBudgetBalance, new object[] { jsonParams }, cancellationToken);
        }

        /// <summary>同步即时库存查询，见 <see cref="GetInventoryDataAsync"/>。</summary>
        public string GetInventoryData(string jsonParams)
        {
            return GetInventoryDataAsync(jsonParams).GetAwaiter().GetResult();
        }

        /// <summary>同步预算余额查询，见 <see cref="GetBudgetBalanceAsync"/>。</summary>
        public string GetBudgetBalance(string jsonParams)
        {
            return GetBudgetBalanceAsync(jsonParams).GetAwaiter().GetResult();
        }

        #endregion

        #region 自定义接口

        /// <summary>
        /// 调用金蝶星空自定义 WebAPI 接口（异步），如
        /// "WebAPIServiceTest.CustomBusinessService.ExecuteService,WebAPIServiceTest"。
        /// </summary>
        /// <param name="serviceMethod">自定义服务方法名（含程序集名，不带 .common.kdsvc 后缀）。</param>
        /// <param name="parameters">接口参数数组。</param>
        public Task<string> ExecuteCustomServiceAsync(string serviceMethod, params object[] parameters)
        {
            return ExecuteAsync(serviceMethod, parameters);
        }

        /// <summary>同步调用自定义接口，见 <see cref="ExecuteCustomServiceAsync"/>。</summary>
        public string ExecuteCustomService(string serviceMethod, params object[] parameters)
        {
            return ExecuteCustomServiceAsync(serviceMethod, parameters).GetAwaiter().GetResult();
        }

        #endregion
    }
}