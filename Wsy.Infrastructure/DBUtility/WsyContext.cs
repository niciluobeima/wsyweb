using System.Data.Entity;
using System.Data.Entity.ModelConfiguration.Conventions;
using Wsy.Domain.Entitys.Monitor;
using Wsy.Domain.Entitys.System;

namespace Wsy.Infrastructure.DBUtility
{
    /// <summary>
    /// EF6 数据上下文。
    ///
    /// 注意：这里刻意关闭了自动迁移（SetInitializer(null)），建库建表全部由
    /// DBScript 目录下的 SQL 脚本负责。理由是现场可能禁网、DBA 要审核脚本，
    /// 自动迁移在生产环境反而容易出事故。
    ///
    /// DbConfigurationType 必须声明成 MySqlEFConfiguration：
    /// EF6 默认按 SQL Server 的方式开事务，换成 MySQL 后 SaveChanges 会抛
    /// EntityException「error occurred while starting a transaction on the provider connection」。
    /// </summary>
    [DbConfigurationType(typeof(MySql.Data.EntityFramework.MySqlEFConfiguration))]
    public class WsyContext : DbContext
    {
        public WsyContext() : base("name=WsyDb")
        {
            Database.SetInitializer<WsyContext>(null);

            // 关掉延迟加载，避免序列化时把整个对象图拖出来
            Configuration.LazyLoadingEnabled = false;
            Configuration.ProxyCreationEnabled = false;
        }

        protected override void OnModelCreating(DbModelBuilder modelBuilder)
        {
            // EF 默认会把表名变复数，这里去掉
            modelBuilder.Conventions.Remove<PluralizingTableNameConvention>();

            base.OnModelCreating(modelBuilder);
        }

        #region 系统域

        public DbSet<SYS_Company> SYS_Company { get; set; }
        public DbSet<SYS_User> SYS_User { get; set; }
        public DbSet<SYS_Role> SYS_Role { get; set; }
        public DbSet<SYS_User_Role> SYS_User_Role { get; set; }

        public DbSet<SYS_User_Device> SYS_User_Device { get; set; }
        public DbSet<SYS_Menu> SYS_Menu { get; set; }
        public DbSet<SYS_Role_Menu> SYS_Role_Menu { get; set; }
        public DbSet<SYS_LoginLog> SYS_LoginLog { get; set; }
        public DbSet<SYS_OperLog> SYS_OperLog { get; set; }
        public DbSet<SYS_Config> SYS_Config { get; set; }

        /// <summary>报警推送层级（工作人员/管理层/领导层…，层数可配）</summary>
        public DbSet<SYS_AlertLevel> SYS_AlertLevel { get; set; }

        /// <summary>数据修改审计日志</summary>
        public DbSet<MON_DataEditLog> MON_DataEditLog { get; set; }

        /// <summary>设备在线状态变更记录（只增不改）</summary>
        public DbSet<MON_DeviceStatusLog> MON_DeviceStatusLog { get; set; }

        /// <summary>下发给设备的指令（后台写、设备上报时取走）</summary>
        public DbSet<MON_DeviceCommand> MON_DeviceCommand { get; set; }

        #endregion

        #region 监测域

        public DbSet<MON_Type> MON_Type { get; set; }
        public DbSet<MON_Area> MON_Area { get; set; }
        public DbSet<MON_DeviceType> MON_DeviceType { get; set; }
        public DbSet<MON_DeviceType_Type> MON_DeviceType_Type { get; set; }
        public DbSet<MON_Device> MON_Device { get; set; }
        public DbSet<MON_Device_Type> MON_Device_Type { get; set; }
        public DbSet<MON_Data> MON_Data { get; set; }
        public DbSet<MON_DataHistory> MON_DataHistory { get; set; }
        public DbSet<MON_Alarm> MON_Alarm { get; set; }
        public DbSet<MON_PushLog> MON_PushLog { get; set; }
        public DbSet<MON_Subscriber> MON_Subscriber { get; set; }

        #endregion
    }
}
