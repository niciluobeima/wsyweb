using System;
using System.Collections.Generic;
using System.Reflection;
using Wsy.AppService.AppServices;
using Wsy.AppService.IAppServices;
using Wsy.Infrastructure.DBUtility;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 极简服务定位器 —— 替代 Unity 这类 IoC 容器。
    ///
    /// 为什么不用 Unity？这套系统的服务一共就 5 个，生命周期也简单（每请求一个
    /// EF 上下文）。引入容器要多 3 个 DLL、多一层配置，出问题时排查路径还长。
    /// 这里用一张「接口 → 实现」的表 + 反射创建，行为完全确定，谁都看得懂。
    ///
    /// 如果将来服务数量涨到几十个、需要生命周期管理，再换回容器也不迟。
    /// </summary>
    public static class ServiceLocator
    {
        /// <summary>接口 → 实现类型 的映射。新增服务在这里登记一行即可。</summary>
        private static readonly Dictionary<Type, Type> Map = new Dictionary<Type, Type>
        {
            { typeof(IAuthAppService), typeof(AuthAppService) },
            { typeof(ISysAppService), typeof(SysAppService) },
            { typeof(IMonitorAppService), typeof(MonitorAppService) },
            { typeof(IDataAppService), typeof(DataAppService) },
            { typeof(IAlarmAppService), typeof(AlarmAppService) }
        };

        /// <summary>
        /// 按类型取实例。DbContext 每次返回当前请求共享的那个上下文，
        /// 其余服务都用它做构造参数，保证同一请求内事务一致。
        /// </summary>
        public static object GetService(Type serviceType)
        {
            if (serviceType == null) return null;

            if (serviceType == typeof(WsyContext))
            {
                return DbContextFactory.Create();
            }

            Type implementation;
            if (!Map.TryGetValue(serviceType, out implementation)) return null;

            return Activator.CreateInstance(implementation, DbContextFactory.Create());
        }

        /// <summary>
        /// 给控制器注入服务：遍历公共可写属性，类型能对上就填进去。
        /// 已经赋过值的不覆盖，方便单元测试时手工塞假实现。
        /// </summary>
        public static void InjectProperties(object target)
        {
            if (target == null) return;

            PropertyInfo[] properties = target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);

            foreach (PropertyInfo property in properties)
            {
                if (!property.CanWrite) continue;
                if (property.GetIndexParameters().Length > 0) continue;

                try
                {
                    if (property.GetValue(target, null) != null) continue;

                    object service = GetService(property.PropertyType);
                    if (service != null) property.SetValue(target, service, null);
                }
                catch
                {
                    // 单个属性注入失败不影响控制器创建，缺服务的地方自然会报空引用
                }
            }
        }
    }
}
