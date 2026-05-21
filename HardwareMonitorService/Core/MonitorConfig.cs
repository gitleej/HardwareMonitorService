using System.Collections.Generic;

namespace HardwareMonitorService.Core
{
    public sealed class MonitorConfig
    {
        public int interval_ms { get; set; } = 5000;

        public bool enable_cpu_usage { get; set; } = true;

        public bool enable_physical_memory { get; set; } = true;
        public bool enable_virtual_memory { get; set; } = true;

        public bool enable_cpu_temperature { get; set; } = true;
        public bool enable_motherboard_temperature { get; set; } = true;
        public bool enable_nvidia_temperature { get; set; } = true;

        public bool enable_disk_io_speed { get; set; } = true;

        public bool enable_network_reachability_monitor { get; set; } = false;

        public bool enable_process_monitor { get; set; } = false;

        public bool enable_nvidia_vram { get; set; } = true;

        public bool enable_sqlite_output { get; set; } = true;
        public SqliteOutputConfig sqlite_output { get; set; } = new SqliteOutputConfig();

        public bool enable_monitor_log_output { get; set; } = true;

        public WatchdogConfig watchdog { get; set; } = new WatchdogConfig();

        public MotherboardTemperatureConfig motherboard_temperature { get; set; } = new MotherboardTemperatureConfig();

        public NetworkReachabilityConfig network_reachability { get; set; } = new NetworkReachabilityConfig();
        
        public ProcessMonitorConfig process_monitor { get; set; }
            = new ProcessMonitorConfig();
    }

    public sealed class MotherboardTemperatureConfig
    {
        public string[] preferred_thermal_zone_names { get; set; } = new[] { "TZ01" };

        public bool dump_all_zones_on_start { get; set; } = false;
    }

    public sealed class NetworkReachabilityConfig
    {
        public int ping_timeout_ms { get; set; } = 1000;

        public List<string> targets { get; set; } = new List<string>();
    }

    public sealed class ProcessMonitorConfig
    {
        public List<ProcessTargetConfig> targets { get; set; } = new List<ProcessTargetConfig>();
    }

    public sealed class ProcessTargetConfig
    {
        public string process_name { get; set; }

        public string display_name { get; set; }
    }

    public sealed class SqliteOutputConfig
    {
        public string db_path { get; set; } = @"data\monitor.db";

        // 0 表示不清理
        public int retention_days { get; set; } = 30;

        // 启动时是否清理一次
        public bool cleanup_on_startup { get; set; } = true;

        // 每天几点几分执行清理
        public int cleanup_hour { get; set; } = 3;
        public int cleanup_minute { get; set; } = 0;

        // 每次清理批量删除多少行，越小越不影响写入
        public int cleanup_batch_size { get; set; } = 1000;

        // 是否在清理后做 incremental vacuum
        public bool vacuum_after_cleanup { get; set; } = true;

        // incremental vacuum 每次释放多少页，0 表示让 SQLite 自行处理
        public int vacuum_pages_per_cycle { get; set; } = 0;
    }

    public sealed class WatchdogConfig
    {
        public bool enabled { get; set; } = true;

        public int check_interval_ms { get; set; } = 10000;

        public int stale_threshold_ms { get; set; } = 20000;

        public int consecutive_failure_threshold { get; set; } = 5;

        public int strike_threshold { get; set; } = 2;
    }
}