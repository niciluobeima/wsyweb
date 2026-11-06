using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Common.DtoModel;
using Wsy.Common.Result;
using Wsy.Web.Filter;
using Wsy.Web.Helper;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 实时数据与历史数据。
    /// 实时页每 30 秒自动刷新一次；历史页按设备+指标+时间段查明细和曲线。
    /// </summary>
    public class DataController : BaseController
    {
        #region 实时数据

        public ActionResult Realtime(DeviceQuery query)
        {
            if (query == null) query = new DeviceQuery();

            ViewBag.Query = query;
            ViewBag.Areas = MonitorService.GetAreas(true);
            ViewBag.DeviceTypes = MonitorService.GetDeviceTypes(true);
            ViewBag.Data = MonitorService.GetRealtimeList(query);

            return View();
        }

        [HttpGet]
        public ActionResult RealtimeData(DeviceQuery query)
        {
            if (query == null) query = new DeviceQuery();
            query.PageIndex = 1;
            if (query.PageSize <= 0) query.PageSize = 60;

            return Ok(MonitorService.GetRealtimeList(query));
        }

        #endregion

        #region 历史数据

        public ActionResult History(int deviceId = 0)
        {
            ViewBag.Devices = MonitorService.GetDevices(new DeviceQuery { PageIndex = 1, PageSize = 200 }).Items;
            ViewBag.DeviceId = deviceId;

            // 只有母账户（data:edit）才显示「改数据」入口
            ViewBag.CanEdit = HasPermission("data:edit");
            ViewBag.Types = deviceId > 0
                ? MonitorService.GetSelectableTypes(MonitorService.GetDevice(deviceId).DeviceTypeId)
                : new List<Wsy.Domain.Entitys.Monitor.MON_Type>();

            // 设备已启用的指标（不是型号全部可选）
            if (deviceId > 0)
            {
                var enabled = MonitorService.GetDeviceMonTypes(deviceId)
                                           .Select(x => x.MonTypeId).ToList();
                var all = MonitorService.GetMonTypes(true).Where(x => enabled.Contains(x.Id)).ToList();
                ViewBag.Types = all;
            }

            ViewBag.FirstTypeId = 0;
            var types = ViewBag.Types as List<Wsy.Domain.Entitys.Monitor.MON_Type>;
            if (types != null && types.Count > 0) ViewBag.FirstTypeId = types[0].Id;

            return View();
        }

        [HttpGet]
        public ActionResult HistoryData(DataQuery query)
        {
            return Ok(DataService.GetHistory(query ?? new DataQuery()));
        }

        /// <summary>历史曲线数据：按时间正序返回，前端直接喂给 Chart.js。</summary>
        [HttpGet]
        public ActionResult ChartData(int deviceId, int monTypeId, DateTime? beginTime, DateTime? endTime)
        {
            if (deviceId <= 0 || monTypeId <= 0)
            {
                return Ok(new { labels = new string[0], values = new decimal[0] });
            }

            var query = new DataQuery
            {
                DeviceId = deviceId,
                MonTypeId = monTypeId,
                BeginTime = beginTime ?? DateTime.Now.AddHours(-12),
                EndTime = endTime ?? DateTime.Now,
                PageIndex = 1,
                PageSize = 1000
            };

            var result = DataService.GetHistory(query);

            // 接口返回倒序，画图要正序
            var ordered = result.Items.OrderBy(x => x.CollectTime).ToList();

            return Ok(new
            {
                labels = ordered.Select(x => x.CollectTime.ToString("MM-dd HH:mm")).ToArray(),
                values = ordered.Select(x => x.Value).ToArray()
            });
        }

        /// <summary>
        /// 导出历史数据 Excel。按当前筛选条件导出全部明细（不分页，时间正序），
        /// 单次封顶 5 万行，防止把服务器内存拉爆。
        /// </summary>
        [HttpGet]
        [PermissionFilter("data:export")]
        public ActionResult Export(DataQuery query)
        {
            if (query == null) query = new DataQuery();
            if (query.DeviceId <= 0) return Content("请先选择设备再导出");

            const int maxRows = 50000;
            var rows = DataService.GetHistoryForExport(query, maxRows);

            // 宽表导出：一行一个采集时间点，温度、湿度各占一列。
            // 后端按「一行一个指标值」查出来，这里按时间归并。
            var typeNames = new List<string>();
            var typeUnits = new Dictionary<string, string>();
            var typeDigits = new Dictionary<string, int>();
            foreach (var r in rows)
            {
                string name = string.IsNullOrWhiteSpace(r.TypeName) ? "数值" : r.TypeName;
                if (!typeUnits.ContainsKey(name))
                {
                    typeUnits[name] = r.Unit ?? "";
                    typeDigits[name] = r.DecimalDigits < 0 ? 0 : r.DecimalDigits;
                    typeNames.Add(name);
                }
            }

            var timeOrder = new List<DateTime>();
            var timeValues = new Dictionary<DateTime, Dictionary<string, decimal>>();
            foreach (var r in rows)
            {
                if (!timeValues.ContainsKey(r.CollectTime))
                {
                    timeValues[r.CollectTime] = new Dictionary<string, decimal>();
                    timeOrder.Add(r.CollectTime);
                }
                string name = string.IsNullOrWhiteSpace(r.TypeName) ? "数值" : r.TypeName;
                timeValues[r.CollectTime][name] = r.Value;
            }

            var headers = new List<string> { "采集时间" };
            foreach (var n in typeNames)
            {
                headers.Add(string.IsNullOrEmpty(typeUnits[n]) ? n : n + "(" + typeUnits[n] + ")");
            }

            var cells = new List<object[]>();
            foreach (var t in timeOrder)
            {
                var row = new List<object> { t.ToString("yyyy-MM-dd HH:mm:ss") };
                foreach (var n in typeNames)
                {
                    decimal v;
                    if (timeValues[t].TryGetValue(n, out v))
                    {
                        // 按指标的小数位取整，避免 Excel 里出现 25.300 这种
                        row.Add(Math.Round(v, typeDigits[n]));
                    }
                    else
                    {
                        row.Add("");
                    }
                }
                cells.Add(row.ToArray());
            }

            var widths = new int[headers.Count];
            widths[0] = 20;
            for (int i = 1; i < widths.Length; i++) widths[i] = 12;

            byte[] bytes = ExcelHelper.Build("历史数据", headers.ToArray(), cells, widths);

            string range = (query.BeginTime.HasValue ? query.BeginTime.Value.ToString("yyyy-MM-dd HH:mm") : "不限")
                         + " ~ "
                         + (query.EndTime.HasValue ? query.EndTime.Value.ToString("yyyy-MM-dd HH:mm") : "不限");
            WriteLog("历史数据", "导出历史数据",
                     "设备 Id=" + query.DeviceId + "，时间段 " + range + "，共 " + timeOrder.Count + " 个时间点（"
                     + rows.Count + " 条记录）"
                     + (rows.Count >= maxRows ? "（已达导出行数上限 " + maxRows + "）" : ""));

            string fileName = "历史数据_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        /// <summary>
        /// 修改一条历史数据。母账户专属（data:edit 权限），必须填原因，全程写审计日志。
        /// </summary>
        [HttpPost]
        [PermissionFilter("data:edit")]
        public ActionResult EditHistoryValue(long id, int deviceId, int monTypeId, string collectTime, decimal newValue, string reason)
        {
            DateTime ct;
            if (!DateTime.TryParse(collectTime, out ct))
            {
                return Fail("采集时间格式不正确");
            }

            string message;
            long editLogId;
            bool success = DataService.EditHistoryValue(id, deviceId, monTypeId, ct, newValue,
                reason, CurrentUserId, CurrentRealName, ClientIp, out message, out editLogId);

            if (success)
            {
                WriteLog("历史数据", "修改数据",
                         "记录Id=" + id + "，设备Id=" + deviceId + "，指标Id=" + monTypeId + "，" + message + "，原因：" + reason);
            }

            return Result(success, message, new { editLogId = editLogId });
        }

        #endregion

        /// <summary>取某台设备启用的指标（前端切换设备时联动下拉）。</summary>
        [HttpGet]
        public ActionResult DeviceTypes(int deviceId)
        {
            if (deviceId <= 0) return Ok(new List<object>());

            var enabledIds = MonitorService.GetDeviceMonTypes(deviceId).Select(x => x.MonTypeId).ToList();
            var types = MonitorService.GetMonTypes(true)
                            .Where(x => enabledIds.Contains(x.Id))
                            .Select(x => new { id = x.Id, name = x.TypeName, unit = x.Unit })
                            .ToList();

            return Ok(types);
        }
    }
}
