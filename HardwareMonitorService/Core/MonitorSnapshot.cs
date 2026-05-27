using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HardwareMonitorService.Providers;

namespace HardwareMonitorService.Core
{
    public sealed class MonitorSnapshot
    {
        public DateTime Timestamp { get; set; } = DateTime.Now;

        public double? CpuUsagePercent { get; set; }

        public double? PhysicalMemoryUsagePercent { get; set; }
        public double? PhysicalMemoryUsedGB { get; set; }
        public double? PhysicalMemoryTotalGB { get; set; }

        public double? VirtualMemoryUsagePercent { get; set; }
        public double? VirtualMemoryUsedGB { get; set; }
        public double? VirtualMemoryTotalGB { get; set; }

        public double? CpuPackageTemperatureC { get; set; }
        public double? CpuCoreMaxTemperatureC { get; set; }

        public double? MotherboardTemperatureC { get; set; }
        public double? NvidiaTemperatureC { get; set; }
        public double? NvidiaVramUsagePercent { get; set; }
        public double? NvidiaVramUsedGB { get; set; }
        public double? NvidiaVramTotalGB { get; set; }

        public List<NvidiaHardwareProvider.NvidiaHardwareReading> NvidiaHardwareReadings { get; } = new List<NvidiaHardwareProvider.NvidiaHardwareReading>();

        public List<DiskIoReading> DiskIoReadings { get; } = new List<DiskIoReading>();
        public List<NetworkReachabilityReading> NetworkReachabilityReadings { get; } = new List<NetworkReachabilityReading>();
        public List<ProcessUsageReading> ProcessUsages { get; } = new List<ProcessUsageReading>();

        public double? SelectedCpuTemperatureC
        {
            get { return CpuPackageTemperatureC ?? CpuCoreMaxTemperatureC; }
        }
    }

    public sealed class MemoryUsageReading
    {
        public double? PhysicalUsagePercent { get; set; }
        public double? PhysicalUsedGB { get; set; }
        public double? PhysicalTotalGB { get; set; }

        public double? VirtualUsagePercent { get; set; }
        public double? VirtualUsedGB { get; set; }
        public double? VirtualTotalGB { get; set; }
    }

    public sealed class DiskIoReading
    {
        public string Name { get; set; }
        public double? ReadMBps { get; set; }
        public double? WriteMBps { get; set; }
    }

    public sealed class NetworkReachabilityReading
    {
        public string Target { get; set; }
        public bool IsReachable { get; set; }
        public long? RoundTripTimeMs { get; set; }
        public string Status { get; set; }
    }

    public sealed class ProcessUsageReading
    {
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }

        public bool IsRunning { get; set; }
        public int InstanceCount { get; set; }

        public List<int> Pids { get; set; } = new List<int>();

        public double? CpuUsagePercent { get; set; }
        public double? WorkingSetMB { get; set; }
        public long? WorkingSetBytes { get; set; }
        public double ? PrivateMemoryMB { get; set; }
        public long? PrivateMemoryBytes { get; set; }
    }
}
