using System.Threading;
using System.Threading.Tasks;
using Kingdee.K3Cloud.WebApi.Models;

namespace Kingdee.K3Cloud.WebApi
{
    /// <summary>
    /// K3CloudClient 的工作流与消息部分：工作流审批、发送消息。
    /// </summary>
    public partial class K3CloudClient
    {
        #region 工作流审批

        /// <summary>
        /// 工作流审批（异步，对应 WorkflowAudit 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="formId">表单 ID，如 PUR_PurchaseOrder。</param>
        /// <param name="numbers">单据编号数组。</param>
        /// <param name="userId">审批人内码，0 表示当前登录人。</param>
        /// <param name="userName">审批人账号，如 "demo"。</param>
        /// <param name="approvalType">审批动作：1 同意、2 驳回。</param>
        /// <param name="ids">内码集合（与 numbers 二选一）。</param>
        /// <param name="remark">审批意见（放入 CustomParams）。可为空。</param>
        public async Task<K3OperationResult> WorkflowAuditAsync(string formId, string[] numbers = null, int userId = 0, string userName = null, int approvalType = 1, string ids = null, string remark = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            var pk = new Newtonsoft.Json.Linq.JObject();
            pk["FormId"] = formId;
            pk["Ids"] = ids ?? string.Empty;
            pk["Numbers"] = numbers == null ? new Newtonsoft.Json.Linq.JArray() : new Newtonsoft.Json.Linq.JArray(numbers);
            pk["UserId"] = userId;
            pk["UserName"] = userName ?? string.Empty;
            pk["ApprovalType"] = approvalType;
            pk["ActionResultId"] = string.Empty;
            if (!string.IsNullOrEmpty(remark))
            {
                var custom = new Newtonsoft.Json.Linq.JObject();
                custom["Remark"] = remark;
                pk["CustomParams"] = custom;
            }
            var raw = await ExecuteAsync(K3Services.WorkflowAudit, new object[] { pk.ToString(Newtonsoft.Json.Formatting.None) }, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>同步工作流审批，见 <see cref="WorkflowAuditAsync"/>。</summary>
        public K3OperationResult WorkflowAudit(string formId, string[] numbers = null, int userId = 0, string userName = null, int approvalType = 1, string ids = null, string remark = null)
        {
            return WorkflowAuditAsync(formId, numbers, userId, userName, approvalType, ids, remark).GetAwaiter().GetResult();
        }

        #endregion

        #region 发送消息

        /// <summary>
        /// 发送站内消息（异步，对应 SendMsg 接口）。
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <param name="title">消息标题。</param>
        /// <param name="content">消息内容。</param>
        /// <param name="receivers">接收人账号，多个逗号分隔，如 "demo"。</param>
        /// <param name="type">消息类型：1 站内消息。</param>
        public async Task<K3OperationResult> SendMsgAsync(string title, string content, string receivers, string type = "1", CancellationToken cancellationToken = default(CancellationToken))
        {
            var model = new Newtonsoft.Json.Linq.JObject();
            model["FTitle"] = title ?? string.Empty;
            model["FContent"] = content ?? string.Empty;
            model["FReceivers"] = receivers ?? string.Empty;
            model["FType"] = type ?? "1";
            var body = new Newtonsoft.Json.Linq.JObject();
            body["Model"] = new Newtonsoft.Json.Linq.JArray { model };
            var raw = await ExecuteAsync(K3Services.SendMsg, new object[] { body.ToString(Newtonsoft.Json.Formatting.None) }, cancellationToken).ConfigureAwait(false);
            return K3OperationResult.Parse(raw);
        }

        /// <summary>同步发送消息，见 <see cref="SendMsgAsync"/>。</summary>
        public K3OperationResult SendMsg(string title, string content, string receivers, string type = "1")
        {
            return SendMsgAsync(title, content, receivers, type).GetAwaiter().GetResult();
        }

        #endregion
    }
}