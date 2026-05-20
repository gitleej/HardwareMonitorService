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
}