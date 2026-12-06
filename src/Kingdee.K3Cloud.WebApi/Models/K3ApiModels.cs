using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Kingdee.K3Cloud.WebApi.Models
{
    /// <summary>
    /// 金蝶星空操作响应中的状态信息（对应 Result.ResponseStatus）。
    /// </summary>
    public class K3ResponseStatus
    {
        /// <summary>是否成功。</summary>
        public bool? IsSuccess { get; set; }

        /// <summary>错误码。</summary>
        public int? ErrorCode { get; set; }

        /// <summary>提示消息。</summary>
        public string Message { get; set; }

        /// <summary>错误明细列表。</summary>
        public List<K3Error> Errors { get; set; }

        /// <summary>成功实体列表（Id/Number）。</summary>
        public List<K3SuccessEntity> SuccessEntitys { get; set; }

        /// <summary>成功实体 ID 列表。</summary>
        public List<K3SuccessEntity> SuccessEntityIds { get; set; }
    }

    /// <summary>
    /// 金蝶星空操作错误明细。
    /// </summary>
    public class K3Error
    {
        /// <summary>错误字段名。</summary>
        public string FieldName { get; set; }

        /// <summary>错误消息。</summary>
        public string Message { get; set; }

        /// <summary>分录序号。</summary>
        public int? DIndex { get; set; }

        /// <summary>错误级别。</summary>
        public int? Level { get; set; }
    }

    /// <summary>
    /// 金蝶星空操作成功实体（保存/提交/审核后返回的内码与编码）。
    /// </summary>
    public class K3SuccessEntity
    {
        /// <summary>单据内码 FID。</summary>
        public long? Id { get; set; }

        /// <summary>单据编号 FBillNo。</summary>
        public string Number { get; set; }

        /// <summary>分录序号。</summary>
        public int? DIndex { get; set; }
    }

    /// <summary>
    /// 金蝶星空 WebAPI 通用操作结果。
    /// 保存、批量保存、提交、审核、下推等写操作统一返回该结构，便于直接判断 IsSuccess。
    /// </summary>
    public class K3OperationResult
    {
        /// <summary>响应中的 Result 节点（原始 JToken，兼容不同接口的结构差异）。</summary>
        public JToken Result { get; set; }

        /// <summary>服务端返回的原始 JSON 文本。</summary>
        [JsonIgnore]
        public string RawJson { get; set; }

        /// <summary>是否成功（依据 Result.ResponseStatus.IsSuccess）。</summary>
        [JsonIgnore]
        public bool IsSuccess
        {
            get { return GetResponseStatus()?.IsSuccess == true; }
        }

        /// <summary>提示消息（成功或失败的第一条消息）。</summary>
        [JsonIgnore]
        public string Message
        {
            get
            {
                var status = GetResponseStatus();
                if (status == null)
                {
                    return null;
                }
                if (!string.IsNullOrEmpty(status.Message))
                {
                    return status.Message;
                }
                if (status.Errors != null && status.Errors.Count > 0)
                {
                    return status.Errors[0].Message;
                }
                return null;
            }
        }

        /// <summary>取 ResponseStatus 强类型对象（若存在）。</summary>
        [JsonIgnore]
        public K3ResponseStatus ResponseStatus
        {
            get { return GetResponseStatus(); }
        }

        /// <summary>成功实体内码/编码列表。</summary>
        [JsonIgnore]
        public IReadOnlyList<K3SuccessEntity> SuccessEntities
        {
            get
            {
                var status = GetResponseStatus();
                var list = new List<K3SuccessEntity>();
                if (status != null && status.SuccessEntitys != null)
                {
                    list.AddRange(status.SuccessEntitys);
                }
                if (status != null && status.SuccessEntityIds != null)
                {
                    foreach (var item in status.SuccessEntityIds)
                    {
                        if (!Contains(list, item))
                        {
                            list.Add(item);
                        }
                    }
                }
                return list;
            }
        }

        /// <summary>从原始 JSON 解析操作结果，解析失败时不抛异常，仅保留 RawJson。</summary>
        public static K3OperationResult Parse(string rawJson)
        {
            var result = new K3OperationResult { RawJson = rawJson };
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                return result;
            }
            try
            {
                var root = JToken.Parse(rawJson);
                var resultNode = root["Result"];
                result.Result = resultNode ?? root;
            }
            catch
            {
                // 响应不是合法 JSON（如返回了登录页 HTML）时保留原始文本，不中断调用方
            }
            return result;
        }

        private K3ResponseStatus GetResponseStatus()
        {
            var statusNode = Result == null ? null : (Result["ResponseStatus"] ?? (Result is JObject && ((JObject)Result).Property("ResponseStatus") == null ? Result["result"]?["ResponseStatus"] : null));
            if (statusNode == null)
            {
                return null;
            }
            try
            {
                return statusNode.ToObject<K3ResponseStatus>();
            }
            catch
            {
                return null;
            }
        }

        private static bool Contains(List<K3SuccessEntity> list, K3SuccessEntity item)
        {
            foreach (var exist in list)
            {
                if (exist.Id == item.Id && exist.Number == item.Number)
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// 金蝶星空 WebAPI 调用异常：HTTP 状态非成功或登录明确失败时抛出。
    /// </summary>
    public class K3ApiException : Exception
    {
        /// <summary>HTTP 状态码（非 HTTP 错误时为 null）。</summary>
        public int? StatusCode { get; private set; }

        /// <summary>服务端响应正文。</summary>
        public string ResponseBody { get; private set; }

        /// <summary>
        /// 构造调用异常。
        /// </summary>
        public K3ApiException(string message, int? statusCode, string responseBody)
            : base(message)
        {
            StatusCode = statusCode;
            ResponseBody = responseBody;
        }
    }
}