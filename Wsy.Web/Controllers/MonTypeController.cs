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
}
