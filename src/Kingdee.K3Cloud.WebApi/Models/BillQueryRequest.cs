namespace Kingdee.K3Cloud.WebApi.Models
{
    /// <summary>
    /// 单据查询（ExecuteBillQuery）请求参数。
    /// 对应金蝶接口参数对象：FormId、TopRowCount、Limit、StartRow、FilterString、OrderString、FieldKeys。
    /// </summary>
    public class BillQueryRequest
    {
        /// <summary>
        /// 业务对象表单 ID（必填），如 PUR_PurchaseOrder、SAL_SaleOrder、BD_MATERIAL。
        /// </summary>
        public string FormId { get; set; }

        /// <summary>
        /// 最大允许返回行数，0 表示不限制。
        /// </summary>
        public int TopRowCount { get; set; }

        /// <summary>
        /// 本次返回行数，0 表示不限制。
        /// </summary>
        public int Limit { get; set; }

        /// <summary>
        /// 起始行号（从 0 开始），用于分页。
        /// </summary>
        public int StartRow { get; set; }

        /// <summary>
        /// 过滤条件（星空过滤表达式），如 "FBillNo like 'CGDD%'"，可为空。
        /// </summary>
        public string FilterString { get; set; }

        /// <summary>
        /// 排序字段，如 "FID ASC"，可为空。
        /// </summary>
        public string OrderString { get; set; }

        /// <summary>
        /// 返回字段集合，逗号分隔（必填），支持基础资料属性点语法，如 "FBillNo,FSupplierId.FNumber"。
        /// </summary>
        public string FieldKeys { get; set; }
    }
}