using System;
using System.Linq;
using System.Web.Mvc;
using Wsy.Common.DtoModel;
using Wsy.Web.Filter;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 在线记录。
    ///
    /// 数据来自 MON_DeviceStatusLog（只在状态翻转时写一行），
    /// 回答「这台设备最近掉线几次、每次多久、可用率多少」——
    /// 实时数据页只能看此刻在不在线，历史一覆盖就没有了。
    /// </summary>
    public class OnlineController : BaseController
    {
        public ActionResult Index(int? deviceId, int? days, string sort)
        {
            int span = days ?? 7;
            if (span <= 0 || span > 365) span = 7;

            // 总览排序：no=按设备编号（默认） rate=按在线率从差到好
            string orderBy = string.Equals(sort, "rate", StringComparison.OrdinalIgnoreCase) ? "rate" : "no";

            var devices = MonitorService.GetDevices(new DeviceQuery { PageIndex = 1, PageSize = 500 }).Items;
            int currentId = deviceId ?? (devices.Count > 0 ? devices[0].Id : 0);

            // 默认看最近 7 天（到当前时刻），传 days 可以看 30/90 天
            DateTime end = DateTime.Now;
            DateTime begin = end.AddDays(-span);

            ViewBag.Devices = devices;
            ViewBag.CurrentDeviceId = currentId;
            ViewBag.Days = span;
            ViewBag.Sort = orderBy;
            ViewBag.BeginTime = begin;
            ViewBag.EndTime = end;

            // 全部设备总览：先让用户一眼看到谁在掉线，再决定点哪台看细节
            ViewBag.Summary = MonitorService.GetOnlineSummary(begin, end, orderBy);

            var record = currentId > 0
                ? MonitorService.GetOnlineRecord(currentId, begin, end)
                : null;

            return View(record);
        }

        /// <summary>切换设备或时间范围时局部刷新用。</summary>
        [HttpGet]
        public ActionResult Record(int deviceId, int? days)
        {
            if (deviceId <= 0) return Fail("请选择设备");

            int span = days ?? 7;
            if (span <= 0 || span > 365) span = 7;

            DateTime end = DateTime.Now;
            DateTime begin = end.AddDays(-span);

            var record = MonitorService.GetOnlineRecord(deviceId, begin, end);
            if (record == null) return Fail("设备不存在");

            return Ok(record);
        }
    }
}
