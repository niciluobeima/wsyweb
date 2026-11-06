using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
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

        public ActionResult Index()
        {
            var query = new DeviceQuery { PageIndex = 1, PageSize = HomeDeviceLimit };

            // 注意：MonRepository.GetDeviceRealtime 只做了 Take(500) 保险截断，
            // 并不按 query.PageSize 截断，所以 PageSize 在这里不生效，必须自己 Take。
            var realtime = MonitorService.GetRealtimeList(query)
                                          .Take(HomeDeviceLimit)
                                          .ToList();

            ViewBag.Stat = MonitorService.GetOverviewStat();
            ViewBag.Realtime = realtime;
            ViewBag.RecentAlarms = AlarmService.GetAlarms(new AlarmQuery { PageIndex = 1, PageSize = 8 }).Items;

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
            return Ok(AlarmService.GetAlarms(new AlarmQuery { PageIndex = 1, PageSize = 8 }).Items);
        }
    }
}
