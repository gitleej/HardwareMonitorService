using System.Collections.Generic;

namespace HardwareMonitorService.Core
{
    /// <summary>描述监控服务的采样间隔、采集项目、输出方式和运行维护策略。</summary>
    public sealed class MonitorConfig
    {
        /// <summary>每轮采样结束后的等待时间（毫秒），配置校验下限为 1000。</summary>
        public int interval_ms { get; set; } = 5000;

        /// <summary>是否采集整机 CPU 占用率。</summary>
        public bool enable_cpu_usage { get; set; } = true;

        /// <summary>是否采集物理内存使用情况。</summary>
        public bool enable_physical_memory { get; set; } = true;
        /// <summary>是否采集虚拟内存使用情况。</summary>
        public bool enable_virtual_memory { get; set; } = true;

        /// <summary>是否采集 CPU 封装和核心温度。</summary>
        public bool enable_cpu_temperature { get; set; } = true;
        /// <summary>是否采集主板温度。</summary>
        public bool enable_motherboard_temperature { get; set; } = true;
        /// <summary>是否采集 NVIDIA 显卡温度。</summary>
        public bool enable_nvidia_temperature { get; set; } = true;

        /// <summary>是否采集各磁盘的读写速率。</summary>
        public bool enable_disk_io_speed { get; set; } = true;

        /// <summary>是否对配置的网络目标执行 Ping 探测。</summary>
        public bool enable_network_reachability_monitor { get; set; } = false;

        /// <summary>是否采集指定进程的运行状态和资源用量。</summary>
        public bool enable_process_monitor { get; set; } = false;

        /// <summary>是否采集 NVIDIA 显卡的显存容量和使用率。</summary>
        public bool enable_nvidia_vram { get; set; } = true;

        /// <summary>是否将采样快照写入 SQLite 数据库。</summary>
        public bool enable_sqlite_output { get; set; } = true;
        /// <summary>快照数据库的路径、数据保留期限和清理计划。</summary>
        public SqliteOutputConfig sqlite_output { get; set; } = new SqliteOutputConfig();

        /// <summary>是否将监控快照写入日志。</summary>
        public bool enable_monitor_log_output { get; set; } = true;

        /// <summary>采样线程的健康检查间隔和故障判定阈值。</summary>
        public WatchdogConfig watchdog { get; set; } = new WatchdogConfig();

        /// <summary>用于选择主板温度来源的 ACPI 热区设置。</summary>
        public MotherboardTemperatureConfig motherboard_temperature { get; set; } = new MotherboardTemperatureConfig();

        /// <summary>网络探测目标和单次 Ping 超时时间。</summary>
        public NetworkReachabilityConfig network_reachability { get; set; } = new NetworkReachabilityConfig();
        
        /// <summary>需要按进程名监控的目标列表及其显示设置。</summary>
        public ProcessMonitorConfig process_monitor { get; set; }
            = new ProcessMonitorConfig();
    }

    /// <summary>指定主板温度采集时使用的 ACPI 热区及诊断选项。</summary>
    public sealed class MotherboardTemperatureConfig
    {
        /// <summary>用于匹配热区实例名或名称的关键字列表。</summary>
        public string[] preferred_thermal_zone_names { get; set; } = new[] { "TZ01" };

        /// <summary>是否在采集启动时将全部热区信息写入日志。</summary>
        public bool dump_all_zones_on_start { get; set; } = false;
    }

    /// <summary>配置 Ping 探测的目标和超时时间。</summary>
    public sealed class NetworkReachabilityConfig
    {
        /// <summary>单个目标的 Ping 超时时间（毫秒）。</summary>
        public int ping_timeout_ms { get; set; } = 1000;

        /// <summary>要探测的主机名或 IP 地址列表。</summary>
        public List<string> targets { get; set; } = new List<string>();
    }

    /// <summary>配置按进程名聚合资源用量的监控任务。</summary>
    public sealed class ProcessMonitorConfig
    {
        /// <summary>本轮需要检查的进程目标列表。</summary>
        public List<ProcessTargetConfig> targets { get; set; } = new List<ProcessTargetConfig>();
    }

    /// <summary>指定一个进程监控目标及其显示方式。</summary>
    public sealed class ProcessTargetConfig
    {
        /// <summary>用于匹配进程实例的进程名。</summary>
        public string process_name { get; set; }

        /// <summary>在监控输出和图表中标识此目标的名称。</summary>
        public string display_name { get; set; }
    }

    /// <summary>配置 SQLite 快照存储位置和过期数据清理策略。</summary>
    public sealed class SqliteOutputConfig
    {
        /// <summary>数据库文件路径，相对路径以程序目录为基准。</summary>
        public string db_path { get; set; } = @"data\monitor.db";

        // 0 表示不清理
        /// <summary>历史快照的保留天数，设为 0 时关闭过期清理。</summary>
        public int retention_days { get; set; } = 30;

        // 启动时是否清理一次
        /// <summary>是否在监控启动时安排一次过期数据清理。</summary>
        public bool cleanup_on_startup { get; set; } = true;

        // 每天几点几分执行清理
        /// <summary>每日清理的本地时间小时数（0 至 23）。</summary>
        public int cleanup_hour { get; set; } = 3;
        /// <summary>每日清理的本地时间分钟数（0 至 59）。</summary>
        public int cleanup_minute { get; set; } = 0;

        // 每次清理批量删除多少行，越小越不影响写入
        /// <summary>每批从单张表删除的最大行数，最小为 100。</summary>
        public int cleanup_batch_size { get; set; } = 1000;

        // 是否在清理后做 incremental vacuum
        /// <summary>删除过期数据后是否尝试增量回收数据库空间。</summary>
        public bool vacuum_after_cleanup { get; set; } = true;

        // incremental vacuum 每次释放多少页，0 表示让 SQLite 自行处理
        /// <summary>每轮增量回收的页数上限，设为 0 时由 SQLite 决定。</summary>
        public int vacuum_pages_per_cycle { get; set; } = 0;
    }

    /// <summary>定义监控线程的健康检查和进程故障恢复阈值。</summary>
    public sealed class WatchdogConfig
    {
        /// <summary>是否启用看门狗线程的健康检查。</summary>
        public bool enabled { get; set; } = true;

        /// <summary>两次健康检查之间的等待时间（毫秒），至少为 1000。</summary>
        public int check_interval_ms { get; set; } = 10000;

        /// <summary>心跳或成功快照的超时阈值（毫秒），实际阈值至少为采样间隔的 12 倍。</summary>
        public int stale_threshold_ms { get; set; } = 20000;

        /// <summary>触发进程终止以便服务恢复的连续采样异常次数。</summary>
        public int consecutive_failure_threshold { get; set; } = 5;

        /// <summary>触发进程终止所需的连续超时检查次数，恢复正常后重新计数。</summary>
        public int strike_threshold { get; set; } = 2;
    }
}