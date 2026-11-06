using System;
using System.Web.Mvc;
using System.Web.Routing;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 控制器工厂：创建控制器后顺手把服务注进去。
    /// 配合 ServiceLocator 使用，控制器里就不用写构造函数了。
    /// </summary>
    public class SimpleControllerFactory : DefaultControllerFactory
    {
        protected override IController GetControllerInstance(RequestContext requestContext, Type controllerType)
        {
            if (controllerType == null) return null;

            var controller = Activator.CreateInstance(controllerType) as IController;
            if (controller != null)
            {
                ServiceLocator.InjectProperties(controller);
            }
            return controller;
        }
    }
}
