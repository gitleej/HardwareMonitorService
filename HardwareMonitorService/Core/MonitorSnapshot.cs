using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HardwareMonitorService.Providers;

namespace HardwareMonitorService.Core
{
    /// <summary>汇集同一轮采样的硬件、网络和进程数据。可空数值在未取得读数时为空。</summary>
    public sealed class MonitorSnapshot
    {
        /// <summary>本轮采样的本地时间。</summary>
        public DateTime Timestamp { get; set; } = DateTime.Now;

        /// <summary>整机 CPU 占用率（百分比）。</summary>
        public double? CpuUsagePercent { get; set; }

        /// <summary>物理内存使用率（百分比）。</summary>
        public double? PhysicalMemoryUsagePercent { get; set; }
        /// <summary>已用物理内存（GB）。</summary>
        public double? PhysicalMemoryUsedGB { get; set; }
        /// <summary>物理内存总量（GB）。</summary>
        public double? PhysicalMemoryTotalGB { get; set; }

        /// <summary>虚拟内存使用率（百分比）。</summary>
        public double? VirtualMemoryUsagePercent { get; set; }
        /// <summary>已用虚拟内存（GB）。</summary>
        public double? VirtualMemoryUsedGB { get; set; }
        /// <summary>虚拟内存总量（GB）。</summary>
        public double? VirtualMemoryTotalGB { get; set; }

        /// <summary>CPU 封装温度（摄氏度）。</summary>
        public double? CpuPackageTemperatureC { get; set; }
        /// <summary>各 CPU 核心的最高温度（摄氏度）。</summary>
        public double? CpuCoreMaxTemperatureC { get; set; }

        /// <summary>主板温度（摄氏度）。</summary>
        public double? MotherboardTemperatureC { get; set; }
        /// <summary>本轮 NVIDIA 显卡中的最高温度（摄氏度）。</summary>
        public double? NvidiaTemperatureC { get; set; }
        /// <summary>采集结果中第一张 NVIDIA 显卡的显存使用率（百分比）。</summary>
        public double? NvidiaVramUsagePercent { get; set; }
        /// <summary>采集结果中第一张 NVIDIA 显卡的已用显存（GB）。</summary>
        public double? NvidiaVramUsedGB { get; set; }
        /// <summary>采集结果中第一张 NVIDIA 显卡的显存总量（GB）。</summary>
        public double? NvidiaVramTotalGB { get; set; }

        /// <summary>本轮按显卡分别记录的温度及显存数据。</summary>
        public List<NvidiaHardwareProvider.NvidiaHardwareReading> NvidiaHardwareReadings { get; } = new List<NvidiaHardwareProvider.NvidiaHardwareReading>();

        /// <summary>本轮各磁盘实例的读写速率。</summary>
        public List<DiskIoReading> DiskIoReadings { get; } = new List<DiskIoReading>();
        /// <summary>本轮各网络目标的 Ping 结果。</summary>
        public List<NetworkReachabilityReading> NetworkReachabilityReadings { get; } = new List<NetworkReachabilityReading>();
        /// <summary>本轮各进程目标的运行状态和资源用量。</summary>
        public List<ProcessUsageReading> ProcessUsages { get; } = new List<ProcessUsageReading>();

        /// <summary>优先采用 CPU 封装温度，缺失时采用最高核心温度。两者均缺失时返回空值。</summary>
        public double? SelectedCpuTemperatureC
        {
            get { return CpuPackageTemperatureC ?? CpuCoreMaxTemperatureC; }
        }
    }

    /// <summary>一次内存采样得到的物理内存和虚拟内存读数。</summary>
    public sealed class MemoryUsageReading
    {
        /// <summary>物理内存使用率（百分比）。</summary>
        public double? PhysicalUsagePercent { get; set; }
        /// <summary>已用物理内存（GB）。</summary>
        public double? PhysicalUsedGB { get; set; }
        /// <summary>物理内存总量（GB）。</summary>
        public double? PhysicalTotalGB { get; set; }

        /// <summary>虚拟内存使用率（百分比）。</summary>
        public double? VirtualUsagePercent { get; set; }
        /// <summary>已用虚拟内存（GB）。</summary>
        public double? VirtualUsedGB { get; set; }
        /// <summary>虚拟内存总量（GB）。</summary>
        public double? VirtualTotalGB { get; set; }
    }

    /// <summary>单个磁盘实例在采样间隔内的读写速率。</summary>
    public sealed class DiskIoReading
    {
        /// <summary>性能计数器返回的磁盘实例名称。</summary>
        public string Name { get; set; }
        /// <summary>磁盘读取速率（MB/s）。</summary>
        public double? ReadMBps { get; set; }
        /// <summary>磁盘写入速率（MB/s）。</summary>
        public double? WriteMBps { get; set; }
    }

    /// <summary>一次 Ping 探测的目标、可达性和响应时间。</summary>
    public sealed class NetworkReachabilityReading
    {
        /// <summary>本次探测的主机名或 IP 地址。</summary>
        public string Target { get; set; }
        /// <summary>目标是否成功响应 Ping 请求。</summary>
        public bool IsReachable { get; set; }
        /// <summary>请求和响应的往返时间（毫秒），未取得延迟时为空。</summary>
        public long? RoundTripTimeMs { get; set; }
        /// <summary>本次探测的状态说明。</summary>
        public string Status { get; set; }
    }

    /// <summary>按监控目标汇总的进程实例和资源用量。</summary>
    public sealed class ProcessUsageReading
    {
        /// <summary>用于匹配实例的进程名。</summary>
        public string ProcessName { get; set; }
        /// <summary>监控界面和日志中使用的进程名称。</summary>
        public string DisplayName { get; set; }

        /// <summary>本次采样是否发现匹配的进程。</summary>
        public bool IsRunning { get; set; }
        /// <summary>匹配到的进程实例数量。</summary>
        public int InstanceCount { get; set; }

        /// <summary>匹配到的进程 ID 列表。</summary>
        public List<int> Pids { get; set; } = new List<int>();

        /// <summary>匹配实例合计的 CPU 占用率（百分比）。</summary>
        public double? CpuUsagePercent { get; set; }
        /// <summary>匹配实例的工作集总量（MB）。</summary>
        public double? WorkingSetMB { get; set; }
        /// <summary>匹配实例的工作集总量（字节）。</summary>
        public long? WorkingSetBytes { get; set; }
        /// <summary>匹配实例的专用内存总量（MB）。</summary>
        public double ? PrivateMemoryMB { get; set; }
        /// <summary>匹配实例的专用内存总量（字节）。</summary>
        public long? PrivateMemoryBytes { get; set; }
    }
}
