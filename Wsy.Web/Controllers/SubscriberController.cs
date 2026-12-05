using System.Web.Mvc;
using Wsy.Common.DtoModel;
using Wsy.Web.Filter;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 小程序订阅用户管理。
    ///
    /// 背景：用户在小程序里点「订阅报警通知」，微信按"一次性订阅"规则
    /// 给 1 次推送额度（存 MON_Subscriber.RemainCount，每推一条减一）。
    /// 之前这张表只有 Api 在写，后台看不到，导致：
    ///   · 用户说"我订阅了怎么没收到"，运维没法查（额度是不是用完了？）
    ///   · 想批量清理无效订阅，只能进数据库敲 SQL
    /// 这个页面补上"可见 + 可管"。
    /// </summary>
    public class SubscriberController : BaseController
    {
        public ActionResult Index()
        {
            return View();
        }

        /// <summary>列表（按账号 / 姓名 / 手机号搜）</summary>
        [HttpGet]
        public ActionResult List(string keyword)
        {
            var list = MonitorService.GetSubscribers(keyword);

            int usable = 0;
            foreach (var item in list)
            {
                if (item.RemainCount > 0) usable++;
            }

            return Ok(new
            {
                items = list,
                total = list.Count,
                usable = usable   // 还有推送额度的人数，列表顶部要显示
            });
        }

        /// <summary>解除订阅：只删订阅记录，不动用户账号</summary>
        [HttpPost]
        [PermissionFilter("subscriber:delete")]
        public ActionResult Delete(int id)
        {
            string message;
            bool success = MonitorService.DeleteSubscriber(id, out message);

            if (success) WriteLog("订阅用户", "解除订阅", "订阅记录 Id=" + id);

            return Result(success, message);
        }
    }
}
