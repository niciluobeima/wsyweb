using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Common.DtoModel;
using Wsy.Web.Filter;
using Wsy.Web.Helper;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 报警管理。列表 + 单条处理 + 批量处理。
    /// 「处理」是把报警标记为已处理/已忽略，不删数据，痕迹要留。
    /// </summary>
    public class AlarmController : BaseController
    {
        public ActionResult Index(AlarmQuery query)
        {
            if (query == null) query = new AlarmQuery();
            query.PageIndex = 1;
            if (query.PageSize <= 0) query.PageSize = 20;

            ViewBag.Query = query;
            ViewBag.Devices = MonitorService.GetDevices(new DeviceQuery { PageIndex = 1, PageSize = 200 }).Items;
            ViewBag.Types = MonitorService.GetMonTypes(true);
            ViewBag.Data = AlarmService.GetAlarms(query);

            return View();
        }

        /// <summary>
        /// 推送日志：每条报警推给了谁、成功没有、失败原因。
        /// 现场说「我没收到报警」时先看这里——一眼能分出是没订阅、模板字段错、还是 AppId 错。
        /// </summary>
        public ActionResult PushLogs(int? status, int? days)
        {
            int span = days ?? 7;
            if (span <= 0 || span > 90) span = 7;

            DateTime begin = DateTime.Today.AddDays(-span + 1);

            var logs = MonitorService.GetPushLogs(status, begin, 500);

            ViewBag.Status = status;
            ViewBag.Days = span;
            ViewBag.HasMiniBound = MonitorService.HasMiniBoundUser();

            return View(logs);
        }

        /// <summary>处理单条报警。status：1=已处理，2=已忽略。</summary>
        [HttpPost]
        [PermissionFilter("alarm:handle")]
        public ActionResult Handle(int id, int status, string remark)
        {
            string message;
            bool success = AlarmService.HandleAlarm(id, status, CurrentUserId, CurrentRealName, remark, out message);

            if (success)
            {
                WriteLog("报警管理", status == 1 ? "处理报警" : "忽略报警",
                         "报警 Id=" + id + "，备注：" + (remark ?? ""));
            }

            return Result(success, message);
        }

        /// <summary>批量处理。</summary>
        [HttpPost]
        [PermissionFilter("alarm:handle")]
        public ActionResult BatchHandle(string ids, int status, string remark)
        {
            int[] alarmIds = ParseIds(ids);

            string message;
            int count = AlarmService.BatchHandle(alarmIds, status, CurrentUserId, CurrentRealName, remark, out message);

            if (count > 0)
            {
                WriteLog("报警管理", "批量处理", "处理 " + count + " 条报警，状态=" + status);
            }

            return Result(count > 0, message, new { count = count });
        }

        /// <summary>
        /// 导出报警记录 Excel。按当前筛选条件导出全部记录（不分页，时间倒序），
        /// 单次封顶 5 万行，防止把服务器内存拉爆。
        /// </summary>
        [HttpGet]
        [PermissionFilter("alarm:export")]
        public ActionResult Export(AlarmQuery query)
        {
            if (query == null) query = new AlarmQuery();

            const int maxRows = 50000;
            var rows = AlarmService.GetAlarmsForExport(query, maxRows);

            string[] headers =
            {
                "报警时间", "级别", "设备", "设备编号", "区域", "指标",
                "报警值", "下限", "上限", "报警内容", "状态", "处理人", "处理时间", "处理备注",
                "恢复时间", "恢复值"
            };

            var cells = rows.Select(x => new object[]
            {
                x.AlarmTime,
                LevelText(x.AlarmLevel),
                x.DeviceName,
                x.DeviceNo,
                x.AreaName,
                x.TypeName,
                x.AlarmValue,
                x.MinValue,
                x.MaxValue,
                x.AlarmContent,
                StatusText(x.Status),
                x.HandleUserName,
                x.HandleTime,
                x.HandleRemark,
                x.RecoverTime,
                x.RecoverValue
            });

            byte[] bytes = ExcelHelper.Build("报警记录", headers, cells,
                new[] { 20, 8, 20, 12, 12, 12, 10, 10, 10, 36, 10, 12, 20, 24, 20, 10 });

            string range = (query.BeginTime.HasValue ? query.BeginTime.Value.ToString("yyyy-MM-dd") : "不限")
                         + " ~ "
                         + (query.EndTime.HasValue ? query.EndTime.Value.ToString("yyyy-MM-dd") : "不限");
            WriteLog("报警管理", "导出报警记录",
                     "时间段 " + range + "，共 " + rows.Count + " 行"
                     + (rows.Count >= maxRows ? "（已达导出上限 " + maxRows + " 行）" : ""));

            string fileName = "报警记录_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        #region 工具

        /// <summary>报警级别转中文，导出用。</summary>
        private static string LevelText(int level)
        {
            if (level == 3) return "严重";
            if (level == 2) return "警告";
            return "提示";
        }

        /// <summary>处理状态转中文，导出用。</summary>
        private static string StatusText(int status)
        {
            if (status == 1) return "已处理";
            if (status == 2) return "已忽略";
            if (status == 3) return "已恢复";
            return "未处理";
        }

        /// <summary>把 "1,2,3" 解析成数组，容忍空串和空格。</summary>
        private static int[] ParseIds(string ids)
        {
            if (string.IsNullOrWhiteSpace(ids)) return new int[0];

            return ids.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                      .Select(s => { int v; return int.TryParse(s.Trim(), out v) ? v : 0; })
                      .Where(v => v > 0)
                      .Distinct()
                      .ToArray();
        }

        #endregion
    }
}
