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

        /// <summary>
        /// 历史数据聚合：按小时或按天求均值/最小/最大/条数。
        /// 看日报、月报或大范围趋势时用，避免一次拉几十万条原始数据。
        /// </summary>
        [HttpGet]
        public ActionResult HistoryAggregate(DataQuery query)
        {
            return Ok(DataService.GetAggregatedHistory(query ?? new DataQuery()));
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

            // 上限按「数据库行数」算：温湿度两个指标，20 万行 ≈ 10 万个时间点 ≈ Excel 10 万行。
            // 6 秒上报时约 7 天数据，够覆盖周报；再长的历史建议用按小时/按天聚合导出。
            // NPOI 2.3 是全内存模型，再往上加会顶到 500MB 内存，故止步于此。
            const int maxRows = 200000;

            // 选了按小时/按天，就导出聚合结果（长表：时间桶 + 指标 + 均值/最小/最大/条数）
            if (query.IsAggregated)
            {
                return ExportAggregate(query);
            }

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

            // 被上限截断时，在表格末尾追加两行醒目标注：
            // 用户拿到文件就能看到「实际只导到哪个时刻」，而不是以为拿到了全量。
            bool truncated = rows.Count >= maxRows;
            if (truncated && cells.Count > 0)
            {
                int exportedRows = cells.Count;
                DateTime lastTime = timeOrder.Count > 0 ? timeOrder[timeOrder.Count - 1] : DateTime.MinValue;

                cells.Add(new List<object> { "" }.ToArray());
                cells.Add(new List<object>
                {
                    "【已截断】已达单次导出上限：原始数据 " + rows.Count + " 条，归并为 " + exportedRows + " 行，"
                    + "实际截止到 " + lastTime.ToString("yyyy-MM-dd HH:mm:ss")
                    + "（选择的结束时间之后还有数据未导出）。"
                    + "如需完整数据：把统计粒度改成按小时/按天，或分成几段时间分别导出。"
                }.ToArray());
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
        /// 导出前查行数：超过单次上限时页面要明确提示，而不是静默截断。
        /// 只统计原始明细；聚合导出本身行数很少，不用查。
        /// </summary>
        [HttpGet]
        public ActionResult ExportCount(DataQuery query)
        {
            query = query ?? new DataQuery();
            if (query.DeviceId <= 0) return Ok(0);

            return Ok(DataService.CountHistory(query));
        }

        /// <summary>导出聚合结果：一行一个「时间桶 + 指标」，字段固定，方便直接做日报。</summary>
        private ActionResult ExportAggregate(DataQuery query)
        {
            var rows = DataService.GetAggregatedHistory(query);

            var headers = new[] { "时间", "指标", "单位", "平均值", "最小值", "最大值", "采样条数" };
            var cells = new List<object[]>();

            foreach (var r in rows)
            {
                int d = r.DecimalDigits < 0 ? 0 : r.DecimalDigits;

                cells.Add(new object[]
                {
                    r.Bucket,
                    r.TypeName,
                    r.Unit ?? "",
                    Math.Round(r.AvgValue, d),
                    Math.Round(r.MinValue, d),
                    Math.Round(r.MaxValue, d),
                    r.Cnt
                });
            }

            var widths = new int[] { 20, 12, 8, 12, 12, 12, 10 };
            string sheet = query.GroupBy == "day" ? "按天统计" : "按小时统计";
            byte[] bytes = ExcelHelper.Build(sheet, headers, cells, widths);

            string range = (query.BeginTime.HasValue ? query.BeginTime.Value.ToString("yyyy-MM-dd HH:mm") : "不限")
                         + " ~ "
                         + (query.EndTime.HasValue ? query.EndTime.Value.ToString("yyyy-MM-dd HH:mm") : "不限");

            WriteLog("历史数据", "导出历史数据",
                     "设备 Id=" + query.DeviceId + "，时间段 " + range + "，粒度 " + query.GroupBy + "，共 " + cells.Count + " 行");

            string fileName = (query.GroupBy == "day" ? "按天统计_" : "按小时统计_")
                            + DateTime.Now.ToString("yyyyMMddHHmmss") + ".xlsx";

            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        /// <summary>
        /// 数据修改记录：谁在什么时候把哪台设备哪个指标的值改成了什么、为什么改。
        /// 以前这张表只写不读，改了数据事后无从追溯。
        /// </summary>
        public ActionResult EditLogs(int? days)
        {
            int span = days ?? 30;
            if (span <= 0 || span > 365) span = 30;

            DateTime begin = DateTime.Today.AddDays(-span + 1);

            ViewBag.Days = span;
            return View(DataService.GetDataEditLogs(begin, 500));
        }

        #endregion

        #region 达标率

        /// <summary>
        /// 达标率页。数据由作业预统计在 MON_ComplianceRate，页面只查不算——
        /// 现算要扫明细并逐行判阈值，查一个月都够呛。
        /// </summary>
        public ActionResult Compliance(int deviceId = 0)
        {
            ViewBag.Devices = MonitorService.GetDevices(new DeviceQuery { PageIndex = 1, PageSize = 200 }).Items;
            ViewBag.DeviceId = deviceId;

            return View();
        }

        /// <summary>达标率数据：PeriodType 1 日 / 2 月 / 3 年。</summary>
        [HttpGet]
        public ActionResult ComplianceData(ComplianceQuery query)
        {
            return Ok(DataService.GetComplianceRates(query ?? new ComplianceQuery()));
        }

        /// <summary>导出达标率。行数很少（设备数×指标数×周期数），不分页。</summary>
        [HttpGet]
        [PermissionFilter("data:compliance")]
        public ActionResult ComplianceExport(ComplianceQuery query)
        {
            query = query ?? new ComplianceQuery();
            if (query.DeviceId <= 0) return Content("请先选择设备再导出");

            var rows = DataService.GetComplianceRates(query);

            string periodName = query.PeriodType == 3 ? "年" : (query.PeriodType == 2 ? "月" : "日");
            var headers = new[] { "周期", "指标", "单位", "采样条数", "达标条数", "未达标条数", "达标率(%)" };
            var cells = new List<object[]>();

            foreach (var r in rows)
            {
                cells.Add(new object[]
                {
                    r.PeriodKey,
                    r.TypeName,
                    r.Unit ?? "",
                    r.TotalCount,
                    r.OkCount,
                    r.NgCount,
                    r.Rate
                });
            }

            var widths = new int[] { 16, 12, 8, 12, 12, 14, 12 };
            byte[] bytes = ExcelHelper.Build("达标率(" + periodName + ")", headers, cells, widths);

            WriteLog("历史数据", "导出达标率",
                     "设备 Id=" + query.DeviceId + "，粒度 按" + periodName + "，共 " + cells.Count + " 行");

            string fileName = "达标率_" + periodName + "_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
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
