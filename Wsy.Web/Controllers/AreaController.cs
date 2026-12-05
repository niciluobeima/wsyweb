using System.Linq;
using System.Web.Mvc;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Web.Filter;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 区域管理（车间 / 楼层 / 库房这类空间分组）。
    ///
    /// 设备表 MON_Device.AreaId 指向这里，作用是：
    ///   1. 后台「设备管理」可以按区域筛选
    ///   2. 小程序首页按区域分组展示
    ///   3. 报警内容里带上区域名，一眼知道是哪儿报的
    ///
    /// 说明：这个类原来和 MonTypeController 挤在同一个 .cs 文件里，
    /// 按文件名找会漏掉，现已拆到独立文件。
    /// </summary>
    public class AreaController : BaseController
    {
        public ActionResult Index()
        {
            ViewBag.Data = MonitorService.GetAreas(false);
            return View();
        }

        [HttpGet]
        public ActionResult Get(int id)
        {
            var area = MonitorService.GetAreas(false).FirstOrDefault(x => x.Id == id);
            if (area == null) return Fail("区域不存在");
            return Ok(area);
        }

        [HttpPost]
        [PermissionFilter("area:edit")]
        public ActionResult Save(MON_Area area)
        {
            if (area == null) return Fail("参数不正确");

            bool isNew = area.Id == 0;
            if (!HasPermission(isNew ? "area:add" : "area:edit"))
            {
                return Fail("没有" + (isNew ? "新增" : "编辑") + "区域的权限");
            }

            string message;
            bool success = MonitorService.SaveArea(area, out message);

            if (success)
            {
                WriteLog("区域管理", isNew ? "新增" : "编辑", area.AreaName);
            }

            return Result(success, message, new { id = area.Id });
        }

        [HttpPost]
        [PermissionFilter("area:delete")]
        public ActionResult Delete(int id)
        {
            string message;
            bool success = MonitorService.DeleteArea(id, out message);

            if (success) WriteLog("区域管理", "删除", "区域 Id=" + id);

            return Result(success, message);
        }
    }
}
