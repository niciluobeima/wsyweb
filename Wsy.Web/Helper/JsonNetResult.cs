using System;
using System.Text;
using System.Web.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 基于 Newtonsoft 的 JSON 结果。
    ///
    /// 为什么不用 MVC 自带的 Json()？两个坑：
    ///   1. 自带的最大长度限制 2MB，设备多的时候列表直接报错
    ///   2. 日期序列化成 "\/Date(1234567890)\/"，前端还得再转一次
    /// 这里统一成 yyyy-MM-dd HH:mm:ss，前端拿到就能显示。
    /// </summary>
    public class JsonNetResult : JsonResult
    {
        /// <summary>
        /// 全站 JSON 字段统一小驼峰（code / message / data / typeName ...）。
        ///
        /// 为什么必须是 camelCase：前端 site.js 与各视图里的 JS 一律读 res.code、
        /// res.message、res.data.xxx；若用 DefaultContractResolver，输出的是
        /// Code / Message / Data，前端拿到 undefined，就会走失败分支弹「操作失败」。
        /// 命名策略放在静态字段里复用，避免每次请求重建契约缓存。
        /// </summary>
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            DateFormatString = "yyyy-MM-dd HH:mm:ss",
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            NullValueHandling = NullValueHandling.Include,
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };

        public JsonNetResult(object data)
        {
            Data = data;
            JsonRequestBehavior = JsonRequestBehavior.AllowGet;
        }

        public override void ExecuteResult(ControllerContext context)
        {
            if (context == null) throw new ArgumentNullException("context");

            var response = context.HttpContext.Response;
            response.ContentType = "application/json";
            response.ContentEncoding = Encoding.UTF8;

            response.Write(JsonConvert.SerializeObject(Data, Settings));
        }
    }
}
