using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Wsy.Common.Constants;
using Wsy.Common.DtoModel;
using Wsy.Common.Result;
using Wsy.Domain.Entitys.Monitor;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 首页概览。一屏看清：设备总数、在线率、今日报警、未处理报警，
    /// 下面是设备实时卡片和最近报警。
    /// </summary>
    public class HomeController : BaseController
    {
        const int HomeDeviceLimit = 5;

        // 最近报警取多少条：首页这张卡占满剩余高度，内部滚动。
        // 不要按"能显示几条"去卡，卡死了就滚不出更多历史，用户会以为只有 8 条报警。
        const int HomeAlarmLimit = 50;

        public ActionResult Index()
        {
            var query = new DeviceQuery { PageIndex = 1, PageSize = HomeDeviceLimit };

            // 注意：MonRepository.GetDeviceRealtime 只做了 Take(500) 保险截断，
            // 并不按 query.PageSize 截断，所以 PageSize 在这里不生效，必须自己 Take。
            var realtime = MonitorService.GetRealtimeList(query)
                                          .Take(HomeDeviceLimit)
                                          .ToList();

            var recentAlarms = AlarmService.GetAlarms(new AlarmQuery { PageIndex = 1, PageSize = HomeAlarmLimit }).Items;

            ViewBag.Stat = MonitorService.GetOverviewStat();
            ViewBag.Realtime = realtime;
            ViewBag.RecentAlarms = recentAlarms;

            // 待处理报警：置顶条用，最多 3 条。
            // 从最近 50 条里筛，不额外查库 —— 未处理的一般就在最前面，够了。
            ViewBag.PendingAlarms = recentAlarms
                .Where(x => x.Status == AppConstants.AlarmUnhandled)
                .Take(3)
                .ToList();

            return View();
        }

        /// <summary>概览数字（首页定时刷新用）。</summary>
        [HttpGet]
        public ActionResult Stat()
        {
            return Ok(MonitorService.GetOverviewStat());
        }

        /// <summary>设备实时卡片（首页定时刷新用）。</summary>
        [HttpGet]
        public ActionResult RealtimeCards(DeviceQuery query)
        {
            if (query == null) query = new DeviceQuery();
            query.PageIndex = 1;
            query.PageSize = HomeDeviceLimit;

            // 同上：仓储层不认 PageSize，这里显式截断
            var list = MonitorService.GetRealtimeList(query)
                                     .Take(HomeDeviceLimit)
                                     .ToList();

            return Ok(list);
        }

        /// <summary>最近报警（首页定时刷新用）。</summary>
        [HttpGet]
        public ActionResult RecentAlarms()
        {
            return Ok(AlarmService.GetAlarms(new AlarmQuery { PageIndex = 1, PageSize = HomeAlarmLimit }).Items);
        }
    }
}
