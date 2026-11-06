using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Mvc;
using Newtonsoft.Json;
using Wsy.AppService.IAppServices;
using Wsy.Common.DtoModel;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Web.Filter;

namespace Wsy.Web.Controllers
{
    /// <summary>
    /// 设备管理。建设备时先选型号，型号决定能勾哪些监测类型，
    /// 再逐个勾选本设备实际启用的指标并设阈值。
    /// </summary>
    public class DeviceController : BaseController
    {
        public ActionResult Index(DeviceQuery query)
        {
            if (query == null) query = new DeviceQuery();

            // 一页 50 条：默认 20 条会让 25 台设备分成两页，看着像少了设备
            query.PageSize = 50;

            ViewBag.Query = query;
            ViewBag.Areas = MonitorService.GetAreas(true);
            ViewBag.DeviceTypes = MonitorService.GetDeviceTypes(true);
            ViewBag.Data = MonitorService.GetDevices(query);

            return View();
        }

        [HttpGet]
        public ActionResult List(DeviceQuery query)
        {
            if (query == null) query = new DeviceQuery();
            query.PageSize = 50;   // 与首页列表保持一致，避免翻页/筛选时又回到 20 条

            return Ok(MonitorService.GetDevices(query));
        }

        /// <summary>取单台设备，附带已启用的指标配置。</summary>
        [HttpGet]
        public ActionResult Get(int id)
        {
            var device = MonitorService.GetDevice(id);
            if (device == null) return Fail("设备不存在");

            var items = MonitorService.GetDeviceMonTypes(id).Select(x => new
            {
                monTypeId = x.MonTypeId,
                minValue = x.MinValue,
                maxValue = x.MaxValue,
                alarmEnabled = x.AlarmEnabled,
                offset = x.Offset,
                sort = x.Sort
            }).ToList();

            return Ok(new { device = device, items = items });
        }

        /// <summary>
        /// 保存设备。
        /// itemsJson 形如：[{"monTypeId":1,"minValue":-10,"maxValue":40,"alarmEnabled":true}]
        /// 传空字符串表示这次不改指标配置。
        /// </summary>
        [HttpPost]
        [PermissionFilter("device:edit")]
        public ActionResult Save(MON_Device device, string itemsJson)
        {
            if (device == null) return Fail("参数不正确");

            bool isNew = device.Id == 0;

            // 新增要 device:add，编辑要 device:edit
            string needCode = isNew ? "device:add" : "device:edit";
            if (!HasPermission(needCode))
            {
                return Fail("没有" + (isNew ? "新增" : "编辑") + "设备的权限");
            }

            List<DeviceMonTypeInput> items = null;
            if (!string.IsNullOrWhiteSpace(itemsJson))
            {
                try
                {
                    items = JsonConvert.DeserializeObject<List<DeviceMonTypeInput>>(itemsJson);
                }
                catch
                {
                    return Fail("指标配置格式不正确");
                }
            }

            string message;
            bool success = MonitorService.SaveDevice(device, items, out message);

            if (success)
            {
                WriteLog("设备管理", isNew ? "新增设备" : "编辑设备",
                         device.DeviceNo + " / " + device.DeviceName);
            }

            return Result(success, message, new { id = device.Id });
        }

        [HttpPost]
        [PermissionFilter("device:delete")]
        public ActionResult Delete(int id)
        {
            var device = MonitorService.GetDevice(id);

            string message;
            bool success = MonitorService.DeleteDevice(id, out message);

            if (success && device != null)
            {
                WriteLog("设备管理", "删除设备", device.DeviceNo + " / " + device.DeviceName);
            }

            return Result(success, message);
        }

        /// <summary>选型号后，联动出这个型号支持哪些监测类型。</summary>
        [HttpGet]
        public ActionResult SelectableTypes(int deviceTypeId)
        {
            var types = MonitorService.GetSelectableTypes(deviceTypeId).Select(x => new
            {
                id = x.Id,
                typeCode = x.TypeCode,
                typeName = x.TypeName,
                unit = x.Unit,
                dataType = x.DataType,
                decimalDigits = x.DecimalDigits,
                defaultMin = x.DefaultMin,
                defaultMax = x.DefaultMax
            }).ToList();

            return Ok(types);
        }
    }
}
