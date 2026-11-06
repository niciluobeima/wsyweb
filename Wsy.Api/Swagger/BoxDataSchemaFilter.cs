using System;
using System.Collections.Generic;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Wsy.Api.Swagger
{
    /// <summary>
    /// 采集接口的请求体参数声明为 JsonElement（为了保住现场容错：大小写、别名、字符串数值都能吃），
    /// Swashbuckle 推断不出字段结构，只能生成空 schema —— Swagger 页面里就退化成一个 "string" 输入框。
    ///
    /// 这里按接口分别补 schema：
    ///   POST /api/BoxData        单个数据点（object）
    ///   POST /api/BoxData/batch  多个数据点（array of object）
    /// </summary>
    public class BoxDataSchemaFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var path = context.ApiDescription.RelativePath;
            if (path == null ||
                !path.StartsWith("api/BoxData", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(context.ApiDescription.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            bool isBatch = path.EndsWith("/batch", StringComparison.OrdinalIgnoreCase);

            // 两个接口的状态码约定相同：只有成功才回 200
            operation.Responses = new OpenApiResponses
            {
                ["200"] = new OpenApiResponse { Description = "处理成功（可能含部分忽略，看 body 的 accepted / ignored）" },
                ["400"] = new OpenApiResponse { Description = "客户端问题：报文格式错、编号未登记、指标未启用等，重发也无用" },
                ["503"] = new OpenApiResponse { Description = "服务端故障：数据库不可用等，设备应稍后重试" }
            };

            var itemSchema = BuildItemSchema();

            var point1 = new OpenApiObject
            {
                ["BN"] = new OpenApiString("1"),
                ["DT"] = new OpenApiString("1"),
                ["V"] = new OpenApiDouble(26.5),
                ["T"] = new OpenApiString("2026-11-04 15:30:00")
            };

            var point2 = new OpenApiObject
            {
                ["BN"] = new OpenApiString("1"),
                ["DT"] = new OpenApiString("2"),
                ["V"] = new OpenApiDouble(58),
                ["T"] = new OpenApiString("2026-11-04 15:30:00")
            };

            if (isBatch)
            {
                var arrayExample = new OpenApiArray { point1, point2 };

                operation.Summary = "批量上报数据点";
                operation.Description =
                    "请求体是 JSON 数组，一次可传多条：\n\n" +
                    "[{\"BN\":\"1\",\"DT\":\"1\",\"V\":26.5,\"T\":\"2026-11-04 15:30:00\"}, {\"BN\":\"1\",\"DT\":\"2\",\"V\":58}]\n\n" +
                    "T 是采集时间，可选：不传就用服务器收到的时间。\n" +
                    "未知编号、未启用指标的条目会被忽略，不影响其它条目入库。";

                operation.RequestBody = new OpenApiRequestBody
                {
                    Required = true,
                    Description = "数据点数组",
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["application/json"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = "array",
                                Items = itemSchema
                            },
                            Example = arrayExample
                        }
                    }
                };
            }
            else
            {
                operation.Summary = "上报单个数据点";
                operation.Description =
                    "请求体是一个 JSON 对象，只传一条数据：\n\n" +
                    "{\"BN\":\"1\",\"DT\":\"1\",\"V\":26.5,\"T\":\"2026-11-04 15:30:00\"}\n\n" +
                    "T 是采集时间，可选：不传就用服务器收到的时间；传了就按设备时间入库。\n" +
                    "多组数据请用 POST /api/BoxData/batch。";

                operation.RequestBody = new OpenApiRequestBody
                {
                    Required = true,
                    Description = "单个数据点",
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["application/json"] = new OpenApiMediaType
                        {
                            Schema = itemSchema,
                            Example = point1
                        }
                    }
                };
            }
        }

        private static OpenApiSchema BuildItemSchema()
        {
            return new OpenApiSchema
            {
                Type = "object",
                Properties = new Dictionary<string, OpenApiSchema>
                {
                    ["BN"] = new OpenApiSchema
                    {
                        Type = "string",
                        Description = "设备编号，对应「设备管理」里配置的编号",
                        Example = new OpenApiString("1")
                    },
                    ["DT"] = new OpenApiSchema
                    {
                        Type = "string",
                        Description = "监测类型：数字 Id（1=温度、2=湿度）或类型编码（temp / humi）",
                        Example = new OpenApiString("1")
                    },
                    ["V"] = new OpenApiSchema
                    {
                        Type = "number",
                        Format = "double",
                        Description = "读数",
                        Example = new OpenApiDouble(26.5)
                    },
                    ["T"] = new OpenApiSchema
                    {
                        Type = "string",
                        Format = "date-time",
                        Description = "可选：采集时间，不传用服务器时间",
                        Nullable = true
                    }
                }
            };
        }
    }
}
