namespace Kingdee.K3Cloud.WebApi
{
    /// <summary>
    /// 金蝶云星空 WebAPI 服务方法名常量。
    /// 完整 URL = {ServerUrl}/{方法名}.common.kdsvc
    /// </summary>
    internal static class K3Services
    {
        /// <summary>账号密码登录。</summary>
        public const string ValidateUser = "Kingdee.BOS.WebApi.ServicesStub.AuthService.ValidateUser";

        /// <summary>集成秘钥文件登录。</summary>
        public const string LoginBySimplePassport = "Kingdee.BOS.WebApi.ServicesStub.AuthService.LoginBySimplePassport";

        /// <summary>AppSecret 登录。</summary>
        public const string LoginByAppSecret = "Kingdee.BOS.WebApi.ServicesStub.AuthService.LoginByAppSecret";

        /// <summary>登录并指定当前组织编号。</summary>
        public const string ValidateUserByOrgNumber = "Kingdee.BOS.WebApi.ServicesStub.AuthService.ValidateUserByOrgNumber";

        /// <summary>注销登录。</summary>
        public const string Logout = "Kingdee.BOS.WebApi.ServicesStub.AuthService.Logout";

        /// <summary>切换组织上下文。</summary>
        public const string SwitchOrg = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.SwitchOrg";

        /// <summary>保存。</summary>
        public const string Save = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save";

        /// <summary>批量保存。</summary>
        public const string BatchSave = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.BatchSave";

        /// <summary>单据查询。</summary>
        public const string ExecuteBillQuery = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExecuteBillQuery";

        /// <summary>查看单据详情。</summary>
        public const string View = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.View";

        /// <summary>删除。</summary>
        public const string Delete = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Delete";

        /// <summary>提交。</summary>
        public const string Submit = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Submit";

        /// <summary>撤销（取消分配）。</summary>
        public const string CancelAssign = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.CancelAssign";

        /// <summary>审核。</summary>
        public const string Audit = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Audit";

        /// <summary>通用单据操作（反审核 UnAudit、禁用 Forbid、启用 Enable、作废 Cancel、状态转换等）。</summary>
        public const string ExcuteOperation = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExcuteOperation";

        /// <summary>工作流审批。</summary>
        public const string WorkflowAudit = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.WorkflowAudit";

        /// <summary>下推。</summary>
        public const string Push = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Push";

        /// <summary>分配。</summary>
        public const string Allocate = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Allocate";

        /// <summary>分组保存（物料分组、客户分组、费用项目分组等）。</summary>
        public const string GroupSave = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.GroupSave";

        /// <summary>分组删除。</summary>
        public const string GroupDelete = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.GroupDelete";

        /// <summary>元数据（业务信息）查询。</summary>
        public const string QueryBusinessInfo = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.QueryBusinessInfo";

        /// <summary>发送消息。</summary>
        public const string SendMsg = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.SendMsg";

        /// <summary>即时库存查询（注意：服务名包含程序集名，URL 格式特殊）。</summary>
        public const string GetInventoryData = "Kingdee.K3.SCM.WebApi.ServicesStub.InventoryQueryService.GetInventoryData,Kingdee.K3.SCM.WebApi.ServicesStub";

        /// <summary>预算余额查询（注意：服务名包含程序集名，URL 格式特殊）。</summary>
        public const string GetBudgetBalance = "Kingdee.K3.FIN.BM.App.Core.WebAPI.BudgetWebAPI.GetBudgetBalance,Kingdee.K3.FIN.BM.App.Core";
    }
}