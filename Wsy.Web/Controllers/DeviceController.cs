using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using Newtonsoft.Json;
using Wsy.AppService.IAppServices;
using Wsy.Common.DtoModel;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Web.Filter;
using Wsy.Web.Helper;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 设备管理。建设备时先选型号，型号决定能勾哪些监测类型，
    /// 再逐个勾选本设备实际启用的指标并设阈值。
    /// </summary>
    public class DeviceController : BaseController
    {
        public ActionResult Index(DeviceQuery query)
        {
            if (query == null) query = new DeviceQuery();

            // 一页 50 条：默认 20 条会让 25 台设备分成两页，看着像少了设备
            query.PageSize = 50;

            ViewBag.Query = query;
            ViewBag.Areas = MonitorService.GetAreas(true);
            ViewBag.DeviceTypes = MonitorService.GetDeviceTypes(true);
            // 批量改阈值弹窗的指标下拉，只列启用的
            ViewBag.MonTypes = MonitorService.GetMonTypes(true);
            ViewBag.Data = MonitorService.GetDevices(query);

            return View();
        }

        /// <summary>取单台设备，附带已启用的指标配置。</summary>
        [HttpGet]
        public ActionResult Get(int id)
        {
            var device = MonitorService.GetDevice(id);
            if (device == null) return Fail("设备不存在");

            var items = MonitorService.GetDeviceMonTypes(id).Select(x => new
            {
                monTypeId = x.MonTypeId,
                minValue = x.MinValue,
                maxValue = x.MaxValue,
                alarmEnabled = x.AlarmEnabled,
                offset = x.Offset,
                sort = x.Sort
            }).ToList();

            return Ok(new { device = device, items = items });
        }

        /// <summary>
        /// 保存设备。
        /// itemsJson 形如：[{"monTypeId":1,"minValue":-10,"maxValue":40,"alarmEnabled":true}]
        /// 传空字符串表示这次不改指标配置。
        /// </summary>
        [HttpPost]
        [PermissionFilter("device:edit")]
        public ActionResult Save(MON_Device device, string itemsJson)
        {
            if (device == null) return Fail("参数不正确");

            bool isNew = device.Id == 0;

            // 新增要 device:add，编辑要 device:edit
            string needCode = isNew ? "device:add" : "device:edit";
            if (!HasPermission(needCode))
            {
                return Fail("没有" + (isNew ? "新增" : "编辑") + "设备的权限");
            }

            List<DeviceMonTypeInput> items = null;
            if (!string.IsNullOrWhiteSpace(itemsJson))
            {
                try
                {
                    items = JsonConvert.DeserializeObject<List<DeviceMonTypeInput>>(itemsJson);
                }
                catch
                {
                    return Fail("指标配置格式不正确");
                }
            }

            string message;
            bool success = MonitorService.SaveDevice(device, items, out message);

            if (success)
            {
                WriteLog("设备管理", isNew ? "新增设备" : "编辑设备",
                         device.DeviceNo + " / " + device.DeviceName);
            }

            return Result(success, message, new { id = device.Id });
        }

        [HttpPost]
        [PermissionFilter("device:delete")]
        public ActionResult Delete(int id)
        {
            var device = MonitorService.GetDevice(id);

            string message;
            bool success = MonitorService.DeleteDevice(id, out message);

            if (success && device != null)
            {
                WriteLog("设备管理", "删除设备", device.DeviceNo + " / " + device.DeviceName);
            }

            return Result(success, message);
        }

        #region 设备指令（临时改设备屏幕显示值）

        /// <summary>
        /// 下发「临时改显示值」指令。
        ///
        /// 服务器和设备之间没有直连的下行通道（只有设备往上发数据），
        /// 所以这里是写进 MON_DeviceCommand 这个"信箱"，等设备下次上报时自己取走执行。
        /// 三条设备侧接口见 docs/设备指令对接说明.md。
        ///
        /// valuesJson 形如 {"1":25.5,"2":60.0}，键是监测类型 Id、值是屏幕要显示的数字。
        /// 按这台设备启用的指标顺序（MON_Device_Type.Sort）拼成固件约定的位置串：
        /// 温湿度 → "25.5|60.0"，压差采集盒（单指标）→ "12.5"。
        /// 没填的指标留空位，固件按位置取值。
        /// </summary>
        [HttpPost]
        [PermissionFilter("device:edit")]
        public ActionResult SendCommand(int deviceId, string valuesJson, int ttlSeconds, string reason)
        {
            if (deviceId <= 0)
            {
                return Fail("设备不正确");
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                return Fail("请填写下发原因，便于事后追溯");
            }

            Dictionary<int, decimal> values;
            try
            {
                values = string.IsNullOrWhiteSpace(valuesJson)
                    ? new Dictionary<int, decimal>()
                    : Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<int, decimal>>(valuesJson)
                      ?? new Dictionary<int, decimal>();
            }
            catch
            {
                return Fail("显示值格式不正确");
            }

            if (values.Count == 0)
            {
                return Fail("至少要填一个显示值");
            }

            var deviceTypes = MonitorService.GetDeviceMonTypes(deviceId);
            if (deviceTypes == null || deviceTypes.Count == 0)
            {
                return Fail("这台设备还没有配置监测指标，无法下发");
            }

            var digitsMap = MonitorService.GetMonTypes(true).ToDictionary(x => x.Id, x => x.DecimalDigits);

            // 按设备指标的排序位置逐个取值，没填的留空位，固件按位置读
            var slots = deviceTypes.Select(dt =>
            {
                decimal v;
                if (!values.TryGetValue(dt.MonTypeId, out v)) return "";

                int digits = digitsMap.ContainsKey(dt.MonTypeId) ? digitsMap[dt.MonTypeId] : 1;
                return v.ToString("F" + digits, System.Globalization.CultureInfo.InvariantCulture);
            }).ToList();

            string payload = string.Join("|", slots);

            string message;
            long commandId;
            bool success = MonitorService.CreateDeviceCommand(deviceId, "setv", payload, ttlSeconds,
                reason, CurrentUserId, CurrentRealName, out message, out commandId);

            if (success)
            {
                WriteLog("设备管理", "下发显示值",
                    "设备Id=" + deviceId + "，内容=" + payload + "，有效 " + ttlSeconds + " 秒，原因：" + reason);
            }

            return Result(success, message, new { commandId = commandId });
        }

        /// <summary>指令记录，下发弹窗下方的列表用。</summary>
        [HttpGet]
        public ActionResult Commands(int? deviceId)
        {
            var list = MonitorService.GetDeviceCommands(deviceId, 50);

            // 实体上只有设备编号，设备名要另外查一次，前端就不用再取一遍设备列表
            var devices = MonitorService.GetDevices(new DeviceQuery { PageIndex = 1, PageSize = 500 }).Items;
            var nameMap = new Dictionary<int, string>();
            foreach (var d in devices)
            {
                nameMap[d.Id] = d.DeviceName;
            }

            var data = new List<object>();
            foreach (var x in list)
            {
                data.Add(new
                {
                    id = x.Id,
                    deviceId = x.DeviceId,
                    deviceName = nameMap.ContainsKey(x.DeviceId) ? nameMap[x.DeviceId] : x.DeviceNo,
                    commandType = x.CommandType,
                    payload = x.Payload,
                    ttlSeconds = x.TtlSeconds,
                    status = x.Status,
                    reason = x.Reason,
                    operatorName = x.OperatorName,
                    createTime = x.CreateTime.ToString("MM-dd HH:mm:ss"),
                    dispatchTime = x.DispatchTime.HasValue ? x.DispatchTime.Value.ToString("MM-dd HH:mm:ss") : "",
                    ackTime = x.AckTime.HasValue ? x.AckTime.Value.ToString("MM-dd HH:mm:ss") : "",
                    ackResult = x.AckResult
                });
            }

            return Ok(data);
        }

        #endregion

        #region 批量改阈值 / 导入导出

        /// <summary>
        /// 批量改阈值：勾选多台设备，一次性设置某个指标的上下限/补偿/报警开关。
        /// 参数用字符串收（表单编码传空串时，可空 decimal 的模型绑定容易出岔子）。
        /// </summary>
        [HttpPost]
        [PermissionFilter("device:batch")]
        public ActionResult BatchThreshold(string deviceIds, int monTypeId,
            string minValue, string maxValue, string offset, string alarmEnabled)
        {
            int[] ids = (deviceIds ?? "")
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x =>
                {
                    int v;
                    return int.TryParse(x.Trim(), out v) ? v : 0;
                })
                .Where(x => x > 0)
                .Distinct()
                .ToArray();

            if (ids.Length == 0) return Fail("请先勾选要修改的设备");

            var input = new BatchThresholdInput
            {
                DeviceIds = ids,
                MonTypeId = monTypeId,
                MinValue = ParseNullableDecimal(minValue),
                MaxValue = ParseNullableDecimal(maxValue),
                Offset = ParseNullableDecimal(offset),
                AlarmEnabled = ParseNullableBool(alarmEnabled)
            };

            var result = MonitorService.BatchSetThreshold(input);

            if (result.Success)
            {
                WriteLog("设备管理", "批量改阈值",
                         result.Message + (result.Skipped.Count > 0 ? "；跳过：" + string.Join("、", result.Skipped) : ""));
            }

            return Ok(new
            {
                updated = result.Updated,
                skipped = result.Skipped
            }, result.Message);
        }

        /// <summary>按当前筛选条件导出设备与指标配置（一行一个「设备+指标」）。</summary>
        [HttpGet]
        [PermissionFilter("device:export")]
        public ActionResult ExportExcel(DeviceQuery query)
        {
            var rows = MonitorService.GetDeviceConfigRows(query);

            if (rows.Count == 0) return Content("当前筛选条件下没有设备");

            byte[] bytes = DeviceConfigExcelHelper.Build(rows);

            WriteLog("设备管理", "导出设备配置", "共 " + rows.Count + " 行（设备×指标）");

            string fileName = "设备配置_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        /// <summary>下载导入模板（表头 + 三行示例 + 填写说明）。</summary>
        [HttpGet]
        [PermissionFilter("device:import")]
        public ActionResult Template()
        {
            byte[] bytes = DeviceConfigExcelHelper.BuildTemplate();
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "设备导入模板.xlsx");
        }

        /// <summary>
        /// 导入设备与指标配置。整份校验通过才写库，有任何一行不合法就全不写，
        /// 把逐行原因回给前端——半截导入比不导更难收拾。
        /// </summary>
        [HttpPost]
        [PermissionFilter("device:import")]
        public ActionResult ImportExcel(HttpPostedFileBase file)
        {
            if (file == null || file.ContentLength == 0)
            {
                return Fail("请选择要导入的 Excel 文件");
            }

            // 26 台设备的表撑死几十 KB，5MB 足够，防止误传大文件把内存顶爆
            if (file.ContentLength > 5 * 1024 * 1024)
            {
                return Fail("文件不能超过 5MB");
            }

            string ext = System.IO.Path.GetExtension(file.FileName ?? "");
            if (!".xlsx".Equals(ext, StringComparison.OrdinalIgnoreCase))
            {
                return Fail("只支持 .xlsx 文件。旧版 .xls 请在 Excel 里「另存为」xlsx 后再导入");
            }

            List<DeviceConfigRow> rows;
            try
            {
                using (var stream = file.InputStream)
                {
                    rows = DeviceConfigExcelHelper.Parse(stream);
                }
            }
            catch (Exception ex)
            {
                return Fail(ex.Message);
            }

            if (rows.Count == 0)
            {
                return Fail("文件里没有可识别的数据行（第一行必须是表头，第二行开始填数据）");
            }

            var result = MonitorService.ImportDeviceConfig(rows);

            if (result.Success)
            {
                WriteLog("设备管理", "导入设备配置", result.Message);
            }
            else
            {
                // 失败也记一条：现场反复导入失败时，能从操作日志看到每次的原因
                WriteLog("设备管理", "导入设备配置失败", result.Message);
            }

            return new JsonNetResult(new
            {
                code = result.Success ? 0 : -1,
                message = result.Message,
                data = new
                {
                    deviceCreated = result.DeviceCreated,
                    deviceUpdated = result.DeviceUpdated,
                    configRows = result.ConfigRows,
                    errors = result.Errors
                }
            });
        }

        private static decimal? ParseNullableDecimal(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            decimal value;
            return decimal.TryParse(raw.Trim(), out value) ? value : (decimal?)null;
        }

        private static bool? ParseNullableBool(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            string text = raw.Trim().ToLowerInvariant();
            if (text == "1" || text == "true") return true;
            if (text == "0" || text == "false") return false;

            return null;
        }

        #endregion

        /// <summary>选型号后，联动出这个型号支持哪些监测类型。</summary>
        [HttpGet]
        public ActionResult SelectableTypes(int deviceTypeId)
        {
            var types = MonitorService.GetSelectableTypes(deviceTypeId).Select(x => new
            {
                id = x.Id,
                typeCode = x.TypeCode,
                typeName = x.TypeName,
                unit = x.Unit,
                dataType = x.DataType,
                decimalDigits = x.DecimalDigits,
                defaultMin = x.DefaultMin,
                defaultMax = x.DefaultMax
            }).ToList();

            return Ok(types);
        }
    }
}
