using System.Threading;
using System.Threading.Tasks;
using Kingdee.K3Cloud.WebApi.Models;
using Newtonsoft.Json.Linq;

namespace Kingdee.K3Cloud.WebApi
{
    /// <summary>
    /// K3CloudClient 的动态表单（DynamicFormService）操作部分：
    /// 保存、批量保存、查看、删除、提交、审核、反审核、下推、分配、撤销、禁用、启用、作废、分组维护、通用操作。
    /// </summary>
    public partial class K3CloudClient
    {
        #region 保存 / 批量保存

        /// <summary>
        /// 保存表单（异步，对应 Save 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID，如 ORG_Organizations、SAL_SaleOrder。</param>
        /// <param name="jsonData">保存数据 JSON，如 {"Model":{"FNumber":"10009","FName":"上海分公司"}}。</param>
        public async Task<K3OperationResult> SaveAsync(string formId, string jsonData, CancellationToken cancellationToken = default(CancellationToken))
        {
            var raw = await ExecuteAsync(K3Services.Save, new object[] { formId, jsonData }, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>
        /// 批量保存（异步，对应 BatchSave 接口），jsonData 中 Model 为数组。
        /// </summary>
        public async Task<K3OperationResult> BatchSaveAsync(string formId, string jsonData, CancellationToken cancellationToken = default(CancellationToken))
        {
            var raw = await ExecuteAsync(K3Services.BatchSave, new object[] { formId, jsonData }, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>同步保存，见 <see cref="SaveAsync"/>。</summary>
        public K3OperationResult Save(string formId, string jsonData)
        {
            return SaveAsync(formId, jsonData).GetAwaiter().GetResult();
        }

        /// <summary>同步批量保存，见 <see cref="BatchSaveAsync"/>。</summary>
        public K3OperationResult BatchSave(string formId, string jsonData)
        {
            return BatchSaveAsync(formId, jsonData).GetAwaiter().GetResult();
        }

        #endregion

        #region 查看 / 删除

        /// <summary>
        /// 查看单据详情（异步，对应 View 接口），返回原始 JSON（完整的单据数据包）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID，如 PUR_PurchaseOrder。</param>
        /// <param name="number">单据编号（与 id 至少提供一个）。</param>
        /// <param name="id">单据内码。</param>
        public Task<string> ViewAsync(string formId, string number = null, string id = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new JObject();
            pk["Number"] = number ?? string.Empty;
            pk["Id"] = id ?? string.Empty;
            return ExecuteAsync(K3Services.View, new object[] { formId, pk.ToString(Newtonsoft.Json.Formatting.None) }, cancellationToken);
        }

        /// <summary>
        /// 删除单据（异步，对应 Delete 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID。</param>
        /// <param name="ids">内码集合，逗号分隔，如 "10001,10002"。</param>
        public async Task<K3OperationResult> DeleteAsync(string formId, string ids, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new JObject();
            pk["Ids"] = ids ?? string.Empty;
            var raw = await ExecuteAsync(K3Services.Delete, new object[] { formId, pk.ToString(Newtonsoft.Json.Formatting.None) }, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>同步查看，见 <see cref="ViewAsync(string, string, string, CancellationToken)"/>。</summary>
        public string View(string formId, string number = null, string id = null)
        {
            return ViewAsync(formId, number, id).GetAwaiter().GetResult();
        }

        /// <summary>同步删除，见 <see cref="DeleteAsync"/>。</summary>
        public K3OperationResult Delete(string formId, string ids)
        {
            return DeleteAsync(formId, ids).GetAwaiter().GetResult();
        }

        #endregion

        #region 提交 / 审核 / 反审核 / 撤销

        /// <summary>
        /// 提交单据（异步，对应 Submit 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID，如 SAL_SaleOrder。</param>
        /// <param name="numbers">单据编号数组。</param>
        /// <param name="ids">内码集合（与 numbers 二选一）。</param>
        /// <param name="createOrgId">创建组织内码，0 表示默认。</param>
        public Task<K3OperationResult> SubmitAsync(string formId, string[] numbers = null, string ids = null, int createOrgId = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExcuteOperationCoreAsync(K3Services.Submit, formId, null, BuildPkJson(numbers, ids, createOrgId), cancellationToken);
        }

        /// <summary>
        /// 审核单据（异步，对应 Audit 接口）。
        /// </summary>
        public Task<K3OperationResult> AuditAsync(string formId, string[] numbers = null, string ids = null, int createOrgId = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExcuteOperationCoreAsync(K3Services.Audit, formId, null, BuildPkJson(numbers, ids, createOrgId), cancellationToken);
        }

        /// <summary>
        /// 反审核单据（异步，内部通过 ExcuteOperation 调用 UnAudit 操作）。
        /// </summary>
        public Task<K3OperationResult> UnAuditAsync(string formId, string[] numbers = null, string ids = null, int createOrgId = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExcuteOperationAsync(formId, "UnAudit", BuildPkJson(numbers, ids, createOrgId), cancellationToken);
        }

        /// <summary>
        /// 撤销（取消分配，异步，对应 CancelAssign 接口）。
        /// </summary>
        public Task<K3OperationResult> CancelAssignAsync(string formId, string[] numbers = null, string ids = null, int createOrgId = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExcuteOperationCoreAsync(K3Services.CancelAssign, formId, null, BuildPkJson(numbers, ids, createOrgId), cancellationToken);
        }

        /// <summary>同步提交，见 <see cref="SubmitAsync"/>。</summary>
        public K3OperationResult Submit(string formId, string[] numbers = null, string ids = null, int createOrgId = 0)
        {
            return SubmitAsync(formId, numbers, ids, createOrgId).GetAwaiter().GetResult();
        }

        /// <summary>同步审核，见 <see cref="AuditAsync"/>。</summary>
        public K3OperationResult Audit(string formId, string[] numbers = null, string ids = null, int createOrgId = 0)
        {
            return AuditAsync(formId, numbers, ids, createOrgId).GetAwaiter().GetResult();
        }

        /// <summary>同步反审核，见 <see cref="UnAuditAsync"/>。</summary>
        public K3OperationResult UnAudit(string formId, string[] numbers = null, string ids = null, int createOrgId = 0)
        {
            return UnAuditAsync(formId, numbers, ids, createOrgId).GetAwaiter().GetResult();
        }

        /// <summary>同步撤销，见 <see cref="CancelAssignAsync"/>。</summary>
        public K3OperationResult CancelAssign(string formId, string[] numbers = null, string ids = null, int createOrgId = 0)
        {
            return CancelAssignAsync(formId, numbers, ids, createOrgId).GetAwaiter().GetResult();
        }

        #endregion

        #region 下推 / 分配

        /// <summary>
        /// 下推单据（异步，对应 Push 接口），如销售订单下推发货通知单。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">源单表单 ID，如 SAL_SaleOrder。</param>
        /// <param name="numbers">源单编号数组。</param>
        /// <param name="ruleId">转换规则 ID，如 "SaleOrder-DeliveryNotice"。</param>
        /// <param name="targetOrgId">目标组织内码。</param>
        /// <param name="targetFormId">目标单表单 ID（可空）。</param>
        /// <param name="enableDefaultRule">是否启用默认转换规则。</param>
        /// <param name="customParams">自定义参数（将作为 CustomParams 节点）。</param>
        public Task<K3OperationResult> PushAsync(string formId, string[] numbers, string ruleId = null, string targetOrgId = null, string targetFormId = null, bool enableDefaultRule = false, object customParams = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new JObject();
            pk["Ids"] = string.Empty;
            pk["Numbers"] = numbers == null ? new JArray() : new JArray(numbers);
            pk["RuleId"] = ruleId ?? string.Empty;
            pk["TargetBillTypeId"] = string.Empty;
            pk["TargetOrgId"] = targetOrgId ?? string.Empty;
            pk["TargetFormId"] = targetFormId ?? string.Empty;
            pk["IsEnableDefaultRule"] = enableDefaultRule.ToString().ToLowerInvariant();
            if (customParams != null)
            {
                pk["CustomParams"] = JToken.FromObject(customParams);
            }
            return ExcuteOperationCoreAsync(K3Services.Push, formId, null, pk.ToString(Newtonsoft.Json.Formatting.None), cancellationToken);
        }

        /// <summary>
        /// 分配基础资料（异步，对应 Allocate 接口），如客户分配到多个组织。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID，如 BD_Customer。</param>
        /// <param name="pkIds">源内码，逗号分隔，如 "207159"。</param>
        /// <param name="toOrgIds">目标组织内码集合，逗号分隔，如 "1,100001"。</param>
        /// <param name="autoSubmitAndAudit">分配后是否自动提交并审核。</param>
        public Task<K3OperationResult> AllocateAsync(string formId, string pkIds, string toOrgIds, bool autoSubmitAndAudit = false, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new JObject();
            pk["IsAutoSubmitAndAudit"] = autoSubmitAndAudit.ToString().ToLowerInvariant();
            pk["PkIds"] = pkIds ?? string.Empty;
            pk["TOrgIds"] = toOrgIds ?? string.Empty;
            return ExcuteOperationCoreAsync(K3Services.Allocate, formId, null, pk.ToString(Newtonsoft.Json.Formatting.None), cancellationToken);
        }

        /// <summary>同步下推，见 <see cref="PushAsync"/>。</summary>
        public K3OperationResult Push(string formId, string[] numbers, string ruleId = null, string targetOrgId = null, string targetFormId = null, bool enableDefaultRule = false, object customParams = null)
        {
            return PushAsync(formId, numbers, ruleId, targetOrgId, targetFormId, enableDefaultRule, customParams).GetAwaiter().GetResult();
        }

        /// <summary>同步分配，见 <see cref="AllocateAsync"/>。</summary>

        public K3OperationResult Allocate(string formId, string pkIds, string toOrgIds, bool autoSubmitAndAudit = false)
        {
            return AllocateAsync(formId, pkIds, toOrgIds, autoSubmitAndAudit).GetAwaiter().GetResult();
        }

        #endregion

        #region 通用单据操作（禁用/启用/作废/状态转换等）

        /// <summary>
        /// 通用单据操作（异步，对应 ExcuteOperation 接口）。
        /// </summary>
        /// <param name="formId">表单 ID。</param>
        /// <param name="operationNumber">操作编码：UnAudit（反审核）、Forbid（禁用）、Enable（启用）、Cancel（作废）、ToStart（开工）等。</param>
        /// <param name="jsonData">操作参数 JSON，如 {"CreateOrgId":0,"Numbers":["1001"],"Ids":""} 或 {"PkEntryIds":[{"Id":"100007","EntryIds":"100012"}]}。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        public async Task<K3OperationResult> ExcuteOperationAsync(string formId, string operationNumber, string jsonData, CancellationToken cancellationToken = default(CancellationToken))
        {
            return await ExcuteOperationCoreAsync(K3Services.ExcuteOperation, formId, operationNumber, jsonData, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 禁用（异步，Forbid）。
        /// </summary>
        public Task<K3OperationResult> ForbidAsync(string formId, string[] numbers = null, string ids = null, int createOrgId = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExcuteOperationAsync(formId, "Forbid", BuildPkJson(numbers, ids, createOrgId), cancellationToken);
        }

        /// <summary>
        /// 启用（异步，Enable）。
        /// </summary>
        public Task<K3OperationResult> EnableAsync(string formId, string[] numbers = null, string ids = null, int createOrgId = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExcuteOperationAsync(formId, "Enable", BuildPkJson(numbers, ids, createOrgId), cancellationToken);
        }

        /// <summary>
        /// 作废（异步，Cancel）。
        /// </summary>
        public Task<K3OperationResult> CancelAsync(string formId, string[] numbers = null, string ids = null, int createOrgId = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return ExcuteOperationAsync(formId, "Cancel", BuildPkJson(numbers, ids, createOrgId), cancellationToken);
        }

        /// <summary>同步通用操作，见 <see cref="ExcuteOperationAsync"/>。</summary>
        public K3OperationResult ExcuteOperation(string formId, string operationNumber, string jsonData)
        {
            return ExcuteOperationAsync(formId, operationNumber, jsonData).GetAwaiter().GetResult();
        }

        /// <summary>同步禁用，见 <see cref="ForbidAsync"/>。</summary>
        public K3OperationResult Forbid(string formId, string[] numbers = null, string ids = null, int createOrgId = 0)
        {
            return ForbidAsync(formId, numbers, ids, createOrgId).GetAwaiter().GetResult();
        }

        /// <summary>同步启用，见 <see cref="EnableAsync"/>。</summary>
        public K3OperationResult Enable(string formId, string[] numbers = null, string ids = null, int createOrgId = 0)
        {
            return EnableAsync(formId, numbers, ids, createOrgId).GetAwaiter().GetResult();
        }

        /// <summary>同步作废，见 <see cref="CancelAsync"/>。</summary>

        public K3OperationResult Cancel(string formId, string[] numbers = null, string ids = null, int createOrgId = 0)
        {
            return CancelAsync(formId, numbers, ids, createOrgId).GetAwaiter().GetResult();
        }

        #endregion

        #region 分组维护（物料分组/客户分组/费用项目分组等）

        /// <summary>
        /// 分组保存（异步，对应 GroupSave 接口），适用于物料分组 BD_MATERIAL、客户分组、费用项目分组 BD_Expense 等。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID。</param>
        /// <param name="jsonData">分组数据 JSON，如 {"FParentId":0,"FNumber":"001","FName":"分组名称","FDescription":"描述"}。</param>
        public async Task<K3OperationResult> GroupSaveAsync(string formId, string jsonData, CancellationToken cancellationToken = default(CancellationToken))
        {
            var raw = await ExecuteAsync(K3Services.GroupSave, new object[] { formId, jsonData }, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>
        /// 分组删除（异步，对应 GroupDelete 接口）。
        /// </summary>
        /// <param name="formId">表单 ID，如 BD_MATERIAL。</param>
        /// <param name="groupFieldKey">业务对象上的分组字段标识，如 FMaterialGroup。</param>
        /// <param name="groupPkIds">分组内码，逗号分隔，如 "202789"。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        public async Task<K3OperationResult> GroupDeleteAsync(string formId, string groupFieldKey, string groupPkIds, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new JObject();
            pk["FormId"] = formId;
            pk["GroupFieldKey"] = groupFieldKey ?? string.Empty;
            pk["GroupPkIds"] = groupPkIds ?? string.Empty;
            var raw = await ExecuteAsync(K3Services.GroupDelete, new object[] { pk.ToString(Newtonsoft.Json.Formatting.None) }, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>同步分组保存，见 <see cref="GroupSaveAsync"/>。</summary>
        public K3OperationResult GroupSave(string formId, string jsonData)
        {
            return GroupSaveAsync(formId, jsonData).GetAwaiter().GetResult();
        }

        /// <summary>同步分组删除，见 <see cref="GroupDeleteAsync"/>。</summary>
        public K3OperationResult GroupDelete(string formId, string groupFieldKey, string groupPkIds)
        {
            return GroupDeleteAsync(formId, groupFieldKey, groupPkIds).GetAwaiter().GetResult();
        }

        #endregion

        #region 内部辅助

        /// <summary>调用操作类服务（Save/Push/Submit 等，第一个参数为 formId，第二个参数可为操作编码）。</summary>
        private async Task<K3OperationResult> ExcuteOperationCoreAsync(string serviceMethod, string formId, string operationNumber, string jsonData, CancellationToken cancellationToken)
        {
            object[] parameters = operationNumber == null
                ? new object[] { formId, jsonData }
                : new object[] { formId, operationNumber, jsonData };
            var raw = await ExecuteAsync(serviceMethod, parameters, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>构建操作参数 JSON：{"CreateOrgId":..,"Numbers":[..],"Ids":".."}。</summary>
        private static string BuildPkJson(string[] numbers, string ids, int createOrgId)
        {
            var pk = new JObject();
            pk["CreateOrgId"] = createOrgId;
            pk["Numbers"] = numbers == null || numbers.Length == 0 ? new JArray() : new JArray(numbers);
            pk["Ids"] = ids ?? string.Empty;
            return pk.ToString(Newtonsoft.Json.Formatting.None);
        }

        #endregion
    }
}