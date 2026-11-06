using System;
using System.Linq;
using System.Web.Mvc;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Web.Filter;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 监测类型字典。新增一个「氨气」这种指标就在这里加一行，
    /// 之后建型号、建设备都能勾到它。
    /// </summary>
    public class MonTypeController : BaseController
    {
        public ActionResult Index()
        {
            ViewBag.Data = MonitorService.GetMonTypes(false);
            return View();
        }

        [HttpGet]
        public ActionResult List()
        {
            return Ok(MonitorService.GetMonTypes(false));
        }

        [HttpGet]
        public ActionResult Get(int id)
        {
            var type = MonitorService.GetMonType(id);
            if (type == null) return Fail("类型不存在");
            return Ok(type);
        }

        [HttpPost]
        [PermissionFilter("montype:edit")]
        public ActionResult Save(MON_Type type)
        {
            if (type == null) return Fail("参数不正确");

            bool isNew = type.Id == 0;
            if (!HasPermission(isNew ? "montype:add" : "montype:edit"))
            {
                return Fail("没有" + (isNew ? "新增" : "编辑") + "监测类型的权限");
            }

            string message;
            bool success = MonitorService.SaveMonType(type, out message);

            if (success)
            {
                WriteLog("监测类型", isNew ? "新增" : "编辑", type.TypeCode + " / " + type.TypeName);
            }

            return Result(success, message, new { id = type.Id });
        }

        [HttpPost]
        [PermissionFilter("montype:delete")]
        public ActionResult Delete(int id)
        {
            var type = MonitorService.GetMonType(id);

            string message;
            bool success = MonitorService.DeleteMonType(id, out message);

            if (success && type != null)
            {
                WriteLog("监测类型", "删除", type.TypeCode + " / " + type.TypeName);
            }

            return Result(success, message);
        }
    }

    /// <summary>
    /// 区域管理。设备按区域归类，便于筛选和小程序分组。
    /// </summary>
    public class AreaController : BaseController
    {
        public ActionResult Index()
        {
            ViewBag.Data = MonitorService.GetAreas(false);
            return View();
        }

        [HttpGet]
        public ActionResult List()
        {
            return Ok(MonitorService.GetAreas(false));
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
