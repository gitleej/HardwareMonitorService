// using Com.Tk.Logger.Client;
// using System;
// using System.Collections.Generic;
// using System.Globalization;
// using System.IO;
// using System.Linq;
// using System.Text;
// using System.Threading;
// using System.Threading.Tasks;
// using HardwareMonitorService.Providers;
//
// namespace HardwareMonitorService.Core
// {
//     public sealed class HardwareMonitorWorker : IDisposable
//     {
//         private readonly string _baseDir;
//         private readonly string _configPath;
//
//         private readonly ConfigManager _configManager;
//         private readonly IntelCpuTemperatureProvider _cpuProvider = new IntelCpuTemperatureProvider();
//         private MotherboardTemperatureProvider _motherboardProvider;
//
//         private Thread _workerThread;
//         private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);
//         private volatile MonitorConfig _config = new MonitorConfig();
//         private int _warnOnce;
//
//         public HardwareMonitorWorker()
//         {
//             _baseDir = AppDomain.CurrentDomain.BaseDirectory;
//             _configPath = Path.Combine(_baseDir, "./conf/HMS.config.json");
//             _configManager = new ConfigManager(_configPath);
//         }
//
//         public void Start()
//         {
//             _configManager.LoadOrCreate();
//             _config = _configManager.Current;
//             _configManager.ConfigChanged += OnConfigChanged;
//             _configManager.StartWatch();
//
//             _cpuProvider.Initialize();
//
//             _motherboardProvider = new MotherboardTemperatureProvider(
//                 _config.motherboard_temperature ?? new MotherboardTemperatureConfig());
//             _motherboardProvider.Initialize();
//
//             _workerThread = new Thread(Loop)
//             {
//                 IsBackground = true,
//                 Name = "HardwareMonitorWorker"
//             };
//             _workerThread.Start();
//
//             TkLog.Info("HardwareMonitorWorker started.");
//         }
//
//         public void Stop()
//         {
//             try
//             {
//                 _stopEvent.Set();
//
//                 if (_workerThread != null && _workerThread.IsAlive)
//                 {
//                     _workerThread.Join(TimeSpan.FromSeconds(5));
//                 }
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"Worker stop failed: {ex}");
//             }
//             finally
//             {
//                 _configManager.ConfigChanged -= OnConfigChanged;
//                 _configManager.Dispose();
//                 _cpuProvider.Dispose();
//                 _motherboardProvider.Dispose();
//                 _stopEvent.Reset();
//                 _workerThread = null;
//             }
//         }
//
//         private void OnConfigChanged(object sender, EventArgs e)
//         {
//             _config = _configManager.Current;
//         }
//
//         private void Loop()
//         {
//             while (true)
//             {
//                 try
//                 {
//                     var cfg = _config ?? new MonitorConfig();
//                     var snapshot = new MonitorSnapshot { Timestamp = DateTime.Now };
//
//                     if (cfg.enable_cpu_temperature)
//                     {
//                         var cpu = _cpuProvider.ReadCurrent();
//                         snapshot.CpuPackageTemperatureC = cpu.PackageC;
//                         snapshot.CpuCoreMaxTemperatureC = cpu.CoreMaxC;
//                     }
//
//                     if (cfg.enable_motherboard_temperature)
//                     {
//                         snapshot.MotherboardTemperatureC = _motherboardProvider?.ReadTemperatureC();
//                     }
//
//                     LogSnapshot(snapshot);
//                 }
//                 catch (Exception ex)
//                 {
//                     TkLog.Error($"Monitor loop exception: {ex}");
//                 }
//
//                 var intervalMs = Math.Max(1000, (_config?.interval_ms ?? 5000));
//                 if (_stopEvent.WaitOne(intervalMs))
//                     break;
//             }
//         }
//
//         private void LogSnapshot(MonitorSnapshot s)
//         {
//             TkLog.Info(
//                 $"METRIC | CPU={FmtTemp(s.SelectedCpuTemperatureC)} | " +
//                 // $"CPU_PKG={FmtTemp(s.CpuPackageTemperatureC)} | " +
//                 // $"CPU_CORE_MAX={FmtTemp(s.CpuCoreMaxTemperatureC)} | " +
//                 $"MB_T={FmtTemp(s.MotherboardTemperatureC)}");
//         }
//
//         private static string FmtTemp(double? value)
//         {
//             return value.HasValue
//                 ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " C"
//                 : "N/A";
//         }
//
//         public void Dispose()
//         {
//             Stop();
//         }
//     }
// }

using Com.Tk.Logger.Client;
using HardwareMonitorService.Providers;
using System;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Threading;

namespace HardwareMonitorService.Core
{
    public sealed class HardwareMonitorWorker : IDisposable
    {
        private readonly string _baseDir;
        private readonly string _configPath;

        private readonly ConfigManager _configManager;

        private readonly CpuUsageProvider _cpuUsageProvider = new CpuUsageProvider();
        private readonly MemoryUsageProvider _memoryUsageProvider = new MemoryUsageProvider();
        private readonly IntelCpuTemperatureProvider _cpuTemperatureProvider = new IntelCpuTemperatureProvider();
        private readonly DiskIoProvider _diskIoProvider = new DiskIoProvider();
        private readonly NetworkReachabilityProvider _networkReachabilityProvider = new NetworkReachabilityProvider();
        private readonly NvidiaTemperatureProvider _nvidiaTemperatureProvider = new NvidiaTemperatureProvider();
        private readonly NvidiaVramProvider _nvidiaVramProvider = new NvidiaVramProvider();
        private readonly ProcessMonitorProvider _processMonitorProvider = new ProcessMonitorProvider();

        private readonly object _motherboardLock = new object();
        private MotherboardTemperatureProvider _motherboardProvider;

        private Thread _workerThread;
        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);
        private volatile MonitorConfig _config = new MonitorConfig();
        private int _warnOnce;

        public HardwareMonitorWorker()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _configPath = Path.Combine(_baseDir, "conf", "HMS.config.json");
            _configManager = new ConfigManager(_configPath);
        }

        public void Start()
        {
            _configManager.LoadOrCreate();
            _config = _configManager.Current;
            _configManager.ConfigChanged += OnConfigChanged;
            _configManager.StartWatch();

            if (_config.enable_cpu_usage)
                _cpuUsageProvider.Initialize();

            _cpuTemperatureProvider.Initialize();
            _diskIoProvider.Initialize();
            _nvidiaTemperatureProvider.Initialize();
            _nvidiaVramProvider.Initialize();
            _processMonitorProvider.Initialize();

            RebuildMotherboardProvider(_config.motherboard_temperature);

            _workerThread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "HardwareMonitorWorker"
            };
            _workerThread.Start();

            TkLog.Info("HardwareMonitorWorker started.");
        }

        public void Stop()
        {
            try
            {
                _stopEvent.Set();

                if (_workerThread != null && _workerThread.IsAlive)
                {
                    _workerThread.Join(TimeSpan.FromSeconds(5));
                }
            }
            catch (Exception ex)
            {
                TkLog.Error($"Worker stop failed: {ex}");
            }
            finally
            {
                _configManager.ConfigChanged -= OnConfigChanged;
                _configManager.Dispose();

                _cpuUsageProvider.Dispose();
                _cpuTemperatureProvider.Dispose();
                _diskIoProvider.Dispose();
                _nvidiaTemperatureProvider.Dispose();
                _processMonitorProvider.Dispose();

                lock (_motherboardLock)
                {
                    _motherboardProvider?.Dispose();
                    _motherboardProvider = null;
                }

                _stopEvent.Reset();
                _workerThread = null;
            }
        }

        private void OnConfigChanged(object sender, EventArgs e)
        {
            _config = _configManager.Current ?? new MonitorConfig();
            RebuildMotherboardProvider(_config.motherboard_temperature);
        }

        private void RebuildMotherboardProvider(MotherboardTemperatureConfig config)
        {
            lock (_motherboardLock)
            {
                _motherboardProvider?.Dispose();

                _motherboardProvider = new MotherboardTemperatureProvider(
                    config ?? new MotherboardTemperatureConfig());

                _motherboardProvider.Initialize();
            }
        }

        private void Loop()
        {
            while (true)
            {
                try
                {
                    var cfg = _config ?? new MonitorConfig();
                    var snapshot = new MonitorSnapshot
                    {
                        Timestamp = DateTime.Now
                    };

                    if (cfg.enable_cpu_usage)
                        snapshot.CpuUsagePercent = _cpuUsageProvider.ReadCpuUsagePercent();

                    if (cfg.enable_physical_memory || cfg.enable_virtual_memory)
                    {
                        var mem = _memoryUsageProvider.ReadCurrent();

                        if (cfg.enable_physical_memory)
                        {
                            snapshot.PhysicalMemoryUsagePercent = mem.PhysicalUsagePercent;
                            snapshot.PhysicalMemoryUsedGB = mem.PhysicalUsedGB;
                            snapshot.PhysicalMemoryTotalGB = mem.PhysicalTotalGB;
                        }

                        if (cfg.enable_virtual_memory)
                        {
                            snapshot.VirtualMemoryUsagePercent = mem.VirtualUsagePercent;
                            snapshot.VirtualMemoryUsedGB = mem.VirtualUsedGB;
                            snapshot.VirtualMemoryTotalGB = mem.VirtualTotalGB;
                        }
                    }

                    if (cfg.enable_cpu_temperature)
                    {
                        var cpu = _cpuTemperatureProvider.ReadCurrent();
                        snapshot.CpuPackageTemperatureC = cpu.PackageC;
                        snapshot.CpuCoreMaxTemperatureC = cpu.CoreMaxC;
                    }

                    if (cfg.enable_motherboard_temperature)
                    {
                        MotherboardTemperatureProvider mbProvider;
                        lock (_motherboardLock)
                        {
                            mbProvider = _motherboardProvider;
                        }

                        snapshot.MotherboardTemperatureC = mbProvider?.ReadTemperatureC();
                    }

                    if (cfg.enable_nvidia_temperature)
                        snapshot.NvidiaTemperatureC = _nvidiaTemperatureProvider.ReadTemperatureC();

                    if (cfg.enable_nvidia_vram)
                    {
                        var vram = _nvidiaVramProvider.ReadCurrent();
                        snapshot.NvidiaVramUsagePercent = vram.UsagePercent;
                        snapshot.NvidiaVramUsedGB = vram.UsedGB;
                        snapshot.NvidiaVramTotalGB = vram.TotalGB;
                    }

                    if (cfg.enable_disk_io_speed)
                        snapshot.DiskIoReadings.AddRange(_diskIoProvider.ReadCurrent());

                    if (cfg.enable_network_reachability_monitor)
                    {
                        var netCfg = cfg.network_reachability ?? new NetworkReachabilityConfig();
                        snapshot.NetworkReachabilityReadings.AddRange(
                            _networkReachabilityProvider.ReadCurrent(
                                netCfg.targets,
                                Math.Max(100, netCfg.ping_timeout_ms)));
                    }

                    if (cfg.enable_process_monitor)
                    {
                        var procCfg = cfg.process_monitor ?? new ProcessMonitorConfig();
                        snapshot.ProcessUsages.AddRange(
                            _processMonitorProvider.ReadCurrent(procCfg.targets));
                    }

                    LogSnapshot(snapshot, cfg);
                }
                catch (Exception ex)
                {
                    TkLog.Error($"Monitor loop exception: {ex}");
                }

                var intervalMs = Math.Max(1000, (_config?.interval_ms ?? 5000));
                if (_stopEvent.WaitOne(intervalMs))
                    break;
            }
        }

        // private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
        // {
        //     var parts = new System.Collections.Generic.List<string>();
        //
        //     if (cfg.enable_cpu_usage)
        //         parts.Add($"CPU_LOAD={FmtPct(s.CpuUsagePercent)}");
        //
        //     if (cfg.enable_cpu_temperature)
        //     {
        //         parts.Add($"CPU={FmtTemp(s.SelectedCpuTemperatureC)}");
        //         parts.Add($"CPU_PKG={FmtTemp(s.CpuPackageTemperatureC)}");
        //         parts.Add($"CPU_CORE_MAX={FmtTemp(s.CpuCoreMaxTemperatureC)}");
        //     }
        //
        //     if (cfg.enable_physical_memory)
        //         parts.Add($"PMEM={FmtMem(s.PhysicalMemoryUsagePercent, s.PhysicalMemoryUsedGB, s.PhysicalMemoryTotalGB)}");
        //
        //     if (cfg.enable_virtual_memory)
        //         parts.Add($"VMEM={FmtMem(s.VirtualMemoryUsagePercent, s.VirtualMemoryUsedGB, s.VirtualMemoryTotalGB)}");
        //
        //     if (cfg.enable_motherboard_temperature)
        //         parts.Add($"MB_T={FmtTemp(s.MotherboardTemperatureC)}");
        //
        //     if (cfg.enable_nvidia_temperature)
        //         parts.Add($"NVIDIA_T={FmtTemp(s.NvidiaTemperatureC)}");
        //
        //     if (cfg.enable_disk_io_speed)
        //     {
        //         if (s.DiskIoReadings.Count == 0)
        //         {
        //             parts.Add("DISK=N/A");
        //         }
        //         else
        //         {
        //             var disks = string.Join("; ",
        //                 s.DiskIoReadings.Select(d =>
        //                     $"{d.Name}:R={FmtSpeed(d.ReadMBps)} W={FmtSpeed(d.WriteMBps)}"));
        //             parts.Add($"DISK=[{disks}]");
        //         }
        //     }
        //
        //     if (cfg.enable_network_reachability_monitor)
        //     {
        //         if (s.NetworkReachabilityReadings.Count == 0)
        //         {
        //             parts.Add("PING=N/A");
        //         }
        //         else
        //         {
        //             var pings = string.Join("; ",
        //                 s.NetworkReachabilityReadings.Select(n =>
        //                     n.IsReachable
        //                         ? $"{n.Target}:OK:{(n.RoundTripTimeMs.HasValue ? n.RoundTripTimeMs.Value.ToString(CultureInfo.InvariantCulture) + "ms" : "NA")}"
        //                         : $"{n.Target}:DOWN:{n.Status}"));
        //             parts.Add($"PING=[{pings}]");
        //         }
        //     }
        //
        //     if (cfg.enable_process_monitor)
        //     {
        //         if (s.ProcessUsages.Count == 0)
        //         {
        //             parts.Add("PROC=N/A");
        //         }
        //         else
        //         {
        //             var procs = string.Join("; ",
        //                 s.ProcessUsages.Select(p =>
        //                 {
        //                     var pidText = p.Pids != null && p.Pids.Count > 0
        //                         ? string.Join(",", p.Pids)
        //                         : "NA";
        //
        //                     var runText = p.IsRunning ? "RUN" : "DOWN";
        //
        //                     return $"{p.DisplayName}({runText},x{p.InstanceCount}):CPU={FmtPct(p.CpuUsagePercent)} MEM={FmtProcMem(p.WorkingSetMB)} PID={pidText}";
        //                 }));
        //
        //             parts.Add($"PROC=[{procs}]");
        //         }
        //     }
        //
        //     TkLog.Info("METRIC | " + string.Join(" | ", parts));
        //
        //     bool missing =
        //         (cfg.enable_cpu_usage && !s.CpuUsagePercent.HasValue) ||
        //         (cfg.enable_cpu_temperature && !s.SelectedCpuTemperatureC.HasValue) ||
        //         (cfg.enable_physical_memory && !s.PhysicalMemoryUsagePercent.HasValue) ||
        //         (cfg.enable_virtual_memory && !s.VirtualMemoryUsagePercent.HasValue) ||
        //         (cfg.enable_motherboard_temperature && !s.MotherboardTemperatureC.HasValue) ||
        //         (cfg.enable_nvidia_temperature && !s.NvidiaTemperatureC.HasValue) ||
        //         (cfg.enable_disk_io_speed && s.DiskIoReadings.Count == 0) ||
        //         (cfg.enable_network_reachability_monitor && s.NetworkReachabilityReadings.Count == 0) ||
        //         (cfg.enable_process_monitor && s.ProcessUsages.Count == 0);
        //
        //     if (missing && Interlocked.CompareExchange(ref _warnOnce, 1, 0) == 0)
        //     {
        //         TkLog.Warn("Some requested metrics are unavailable on this machine. Null values are preserved; no fallback values are fabricated.");
        //     }
        // }
        private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
        {
            // ==========================================
            // 1. 系统级指标输出 (displayName: "metric")
            // ==========================================
            var metricParts = new System.Collections.Generic.List<string>();

            if (cfg.enable_cpu_usage)
                metricParts.Add($"CPU={FmtPct(s.CpuUsagePercent)}");

            if (cfg.enable_cpu_temperature)
            {
                metricParts.Add($"CPU_T={FmtTemp(s.SelectedCpuTemperatureC)}");
                // metricParts.Add($"CPU_PKG_T={FmtTemp(s.CpuPackageTemperatureC)}");
                // metricParts.Add($"CPU_CORE_MAX_T={FmtTemp(s.CpuCoreMaxTemperatureC)}");
            }

            if (cfg.enable_physical_memory)
                metricParts.Add($"PMEM={FmtMem(s.PhysicalMemoryUsagePercent, s.PhysicalMemoryUsedGB, s.PhysicalMemoryTotalGB)}");

            if (cfg.enable_virtual_memory)
                metricParts.Add($"VMEM={FmtMem(s.VirtualMemoryUsagePercent, s.VirtualMemoryUsedGB, s.VirtualMemoryTotalGB)}");

            if (cfg.enable_motherboard_temperature)
                metricParts.Add($"MB_T={FmtTemp(s.MotherboardTemperatureC)}");

            if (cfg.enable_nvidia_temperature)
                metricParts.Add($"NVIDIA_T={FmtTemp(s.NvidiaTemperatureC)}");
            if (cfg.enable_nvidia_vram)
                metricParts.Add($"NVIDIA_VRAM={FmtMem(s.NvidiaVramUsagePercent, s.NvidiaVramUsedGB, s.NvidiaVramTotalGB)}");

            if (cfg.enable_disk_io_speed)
            {
                if (s.DiskIoReadings.Count == 0)
                {
                    metricParts.Add("DISK=N/A");
                }
                else
                {
                    var disks = string.Join("; ",
                        s.DiskIoReadings.Select(d =>
                            $"{d.Name}:R={FmtSpeed(d.ReadMBps)} W={FmtSpeed(d.WriteMBps)}"));
                    metricParts.Add($"DISK=[{disks}]");
                }
            }

            // 只有当启动了任意一个系统级指标，并且收集到了数据，才输出 metric 日志
            if (metricParts.Count > 0)
            {
                TkLog.Info(string.Join(" | ", metricParts), "metric");
            }


            // ==========================================
            // 2. 网络监控输出 (displayName: "ping")
            // ==========================================
            if (cfg.enable_network_reachability_monitor)
            {
                string pingLogMsg;
                if (s.NetworkReachabilityReadings.Count == 0)
                {
                    pingLogMsg = "PING=N/A";
                }
                else
                {
                    var pings = string.Join("; ",
                        s.NetworkReachabilityReadings.Select(n =>
                            n.IsReachable
                                ? $"{n.Target}:OK:{(n.RoundTripTimeMs.HasValue ? n.RoundTripTimeMs.Value.ToString(CultureInfo.InvariantCulture) + "ms" : "NA")}"
                                : $"{n.Target}:DOWN:{n.Status}"));
                    pingLogMsg = $"PING=[{pings}]";
                }

                TkLog.Info(pingLogMsg, "ping");
            }


            // ==========================================
            // 3. 进程监控输出 (displayName: "process")
            // ==========================================
            if (cfg.enable_process_monitor)
            {
                string processLogMsg;
                if (s.ProcessUsages.Count == 0)
                {
                    processLogMsg = "PROC=N/A";
                }
                else
                {
                    var procs = string.Join("; ",
                        s.ProcessUsages.Select(p =>
                        {
                            var pidText = p.Pids != null && p.Pids.Count > 0
                                ? string.Join(",", p.Pids)
                                : "NA";

                            var runText = p.IsRunning ? "RUN" : "DOWN";

                            return $"{p.DisplayName}({runText},x{p.InstanceCount}):CPU={FmtPct(p.CpuUsagePercent)} MEM={FmtProcMem(p.WorkingSetMB)} PID={pidText}";
                        }));

                    processLogMsg = $"PROC=[{procs}]";
                }

                TkLog.Info(processLogMsg, "process");
            }


            // ==========================================
            // 4. 数据缺失单次警告逻辑 (保持原逻辑闭环)
            // ==========================================
            bool missing =
                (cfg.enable_cpu_usage && !s.CpuUsagePercent.HasValue) ||
                (cfg.enable_cpu_temperature && !s.SelectedCpuTemperatureC.HasValue) ||
                (cfg.enable_physical_memory && !s.PhysicalMemoryUsagePercent.HasValue) ||
                (cfg.enable_virtual_memory && !s.VirtualMemoryUsagePercent.HasValue) ||
                (cfg.enable_motherboard_temperature && !s.MotherboardTemperatureC.HasValue) ||
                (cfg.enable_nvidia_temperature && !s.NvidiaTemperatureC.HasValue) ||
                (cfg.enable_disk_io_speed && s.DiskIoReadings.Count == 0) ||
                (cfg.enable_network_reachability_monitor && s.NetworkReachabilityReadings.Count == 0) ||
                (cfg.enable_process_monitor && s.ProcessUsages.Count == 0);

            if (missing && Interlocked.CompareExchange(ref _warnOnce, 1, 0) == 0)
            {
                TkLog.Warn("Some requested metrics are unavailable on this machine. Null values are preserved; no fallback values are fabricated.");
            }
        }

        private static string FmtPct(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " %"
                : "N/A";
        }

        private static string FmtTemp(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " C"
                : "N/A";
        }

        private static string FmtSpeed(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " MB/s"
                : "N/A";
        }

        private static string FmtMem(double? percent, double? usedGB, double? totalGB)
        {
            if (!percent.HasValue || !usedGB.HasValue || !totalGB.HasValue)
                return "N/A";

            return $"{percent.Value:0.##} % ({usedGB.Value:0.##}/{totalGB.Value:0.##} GB)";
        }

        private static string FmtProcMem(double? mb)
        {
            return mb.HasValue
                ? mb.Value.ToString("0.##", CultureInfo.InvariantCulture) + " MB"
                : "N/A";
        }

        public void Dispose()
        {
            Stop();
        }
    }
}