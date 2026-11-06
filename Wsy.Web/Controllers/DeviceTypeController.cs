using System;
using System.Linq;
using System.Web.Mvc;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Web.Filter;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 设备型号管理。核心是「勾选这个型号能测哪些监测类型」，
    /// 这是设备指标选择的第一层范围。
    /// </summary>
    public class DeviceTypeController : BaseController
    {
        public ActionResult Index()
        {
            ViewBag.Data = MonitorService.GetDeviceTypes(false);
            ViewBag.MonTypes = MonitorService.GetMonTypes(true);
            return View();
        }

        [HttpGet]
        public ActionResult List()
        {
            return Ok(MonitorService.GetDeviceTypes(false));
        }

        /// <summary>取型号详情 + 已勾选的监测类型 Id。</summary>
        [HttpGet]
        public ActionResult Get(int id)
        {
            var type = MonitorService.GetDeviceType(id);
            if (type == null) return Fail("型号不存在");

            return Ok(new
            {
                deviceType = type,
                monTypeIds = MonitorService.GetDeviceTypeMonTypeIds(id)
            });
        }

        [HttpPost]
        [PermissionFilter("devicetype:edit")]
        public ActionResult Save(MON_DeviceType deviceType, string monTypeIds)
        {
            if (deviceType == null) return Fail("参数不正确");

            bool isNew = deviceType.Id == 0;
            if (!HasPermission(isNew ? "devicetype:add" : "devicetype:edit"))
            {
                return Fail("没有" + (isNew ? "新增" : "编辑") + "型号的权限");
            }

            int[] ids = ParseIds(monTypeIds);

            string message;
            bool success = MonitorService.SaveDeviceType(deviceType, ids, out message);

            if (success)
            {
                WriteLog("设备型号", isNew ? "新增" : "编辑",
                         deviceType.TypeName + "（" + ids.Length + " 项指标）");
            }

            return Result(success, message, new { id = deviceType.Id });
        }

        [HttpPost]
        [PermissionFilter("devicetype:delete")]
        public ActionResult Delete(int id)
        {
            var type = MonitorService.GetDeviceType(id);

            string message;
            bool success = MonitorService.DeleteDeviceType(id, out message);

            if (success && type != null)
            {
                WriteLog("设备型号", "删除", type.TypeName);
            }

            return Result(success, message);
        }

        private static int[] ParseIds(string ids)
        {
            if (string.IsNullOrWhiteSpace(ids)) return new int[0];

            return ids.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                      .Select(s => { int v; return int.TryParse(s.Trim(), out v) ? v : 0; })
                      .Where(v => v > 0)
                      .Distinct()
                      .ToArray();
        }
    }
}
