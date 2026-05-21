// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Providers;
// using System;
// using System.Globalization;
// using System.IO;
// using System.IO.Ports;
// using System.Linq;
// using System.Threading;
//
// namespace HardwareMonitorService.Core
// {
//     public sealed class HardwareMonitorWorker : IDisposable
//     {
//         private readonly string _baseDir;
//         private readonly string _configPath;
//
//         private readonly ConfigManager _configManager;
//
//         private readonly CpuUsageProvider _cpuUsageProvider = new CpuUsageProvider();
//         private readonly MemoryUsageProvider _memoryUsageProvider = new MemoryUsageProvider();
//         private readonly IntelCpuTemperatureProvider _cpuTemperatureProvider = new IntelCpuTemperatureProvider();
//         private readonly DiskIoProvider _diskIoProvider = new DiskIoProvider();
//         private readonly NetworkReachabilityProvider _networkReachabilityProvider = new NetworkReachabilityProvider();
//         private readonly NvidiaTemperatureProvider _nvidiaTemperatureProvider = new NvidiaTemperatureProvider();
//         private readonly NvidiaVramProvider _nvidiaVramProvider = new NvidiaVramProvider();
//         private readonly ProcessMonitorProvider _processMonitorProvider = new ProcessMonitorProvider();
//
//         private readonly object _motherboardLock = new object();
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
//             _configPath = Path.Combine(_baseDir, "conf", "HMS.config.json");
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
//             if (_config.enable_cpu_usage)
//                 _cpuUsageProvider.Initialize();
//
//             _cpuTemperatureProvider.Initialize();
//             _diskIoProvider.Initialize();
//             _nvidiaTemperatureProvider.Initialize();
//             _nvidiaVramProvider.Initialize();
//             _processMonitorProvider.Initialize();
//
//             RebuildMotherboardProvider(_config.motherboard_temperature);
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
//
//                 _cpuUsageProvider.Dispose();
//                 _cpuTemperatureProvider.Dispose();
//                 _diskIoProvider.Dispose();
//                 _nvidiaTemperatureProvider.Dispose();
//                 _processMonitorProvider.Dispose();
//
//                 lock (_motherboardLock)
//                 {
//                     _motherboardProvider?.Dispose();
//                     _motherboardProvider = null;
//                 }
//
//                 _stopEvent.Reset();
//                 _workerThread = null;
//             }
//         }
//
//         private void OnConfigChanged(object sender, EventArgs e)
//         {
//             _config = _configManager.Current ?? new MonitorConfig();
//             RebuildMotherboardProvider(_config.motherboard_temperature);
//         }
//
//         private void RebuildMotherboardProvider(MotherboardTemperatureConfig config)
//         {
//             lock (_motherboardLock)
//             {
//                 _motherboardProvider?.Dispose();
//
//                 _motherboardProvider = new MotherboardTemperatureProvider(
//                     config ?? new MotherboardTemperatureConfig());
//
//                 _motherboardProvider.Initialize();
//             }
//         }
//
//         private void Loop()
//         {
//             while (true)
//             {
//                 try
//                 {
//                     var cfg = _config ?? new MonitorConfig();
//                     var snapshot = new MonitorSnapshot
//                     {
//                         Timestamp = DateTime.Now
//                     };
//
//                     if (cfg.enable_cpu_usage)
//                         snapshot.CpuUsagePercent = _cpuUsageProvider.ReadCpuUsagePercent();
//
//                     if (cfg.enable_physical_memory || cfg.enable_virtual_memory)
//                     {
//                         var mem = _memoryUsageProvider.ReadCurrent();
//
//                         if (cfg.enable_physical_memory)
//                         {
//                             snapshot.PhysicalMemoryUsagePercent = mem.PhysicalUsagePercent;
//                             snapshot.PhysicalMemoryUsedGB = mem.PhysicalUsedGB;
//                             snapshot.PhysicalMemoryTotalGB = mem.PhysicalTotalGB;
//                         }
//
//                         if (cfg.enable_virtual_memory)
//                         {
//                             snapshot.VirtualMemoryUsagePercent = mem.VirtualUsagePercent;
//                             snapshot.VirtualMemoryUsedGB = mem.VirtualUsedGB;
//                             snapshot.VirtualMemoryTotalGB = mem.VirtualTotalGB;
//                         }
//                     }
//
//                     if (cfg.enable_cpu_temperature)
//                     {
//                         var cpu = _cpuTemperatureProvider.ReadCurrent();
//                         snapshot.CpuPackageTemperatureC = cpu.PackageC;
//                         snapshot.CpuCoreMaxTemperatureC = cpu.CoreMaxC;
//                     }
//
//                     if (cfg.enable_motherboard_temperature)
//                     {
//                         MotherboardTemperatureProvider mbProvider;
//                         lock (_motherboardLock)
//                         {
//                             mbProvider = _motherboardProvider;
//                         }
//
//                         snapshot.MotherboardTemperatureC = mbProvider?.ReadTemperatureC();
//                     }
//
//                     if (cfg.enable_nvidia_temperature)
//                         snapshot.NvidiaTemperatureC = _nvidiaTemperatureProvider.ReadTemperatureC();
//
//                     if (cfg.enable_nvidia_vram)
//                     {
//                         var vram = _nvidiaVramProvider.ReadCurrent();
//                         snapshot.NvidiaVramUsagePercent = vram.UsagePercent;
//                         snapshot.NvidiaVramUsedGB = vram.UsedGB;
//                         snapshot.NvidiaVramTotalGB = vram.TotalGB;
//                     }
//
//                     if (cfg.enable_disk_io_speed)
//                         snapshot.DiskIoReadings.AddRange(_diskIoProvider.ReadCurrent());
//
//                     if (cfg.enable_network_reachability_monitor)
//                     {
//                         var netCfg = cfg.network_reachability ?? new NetworkReachabilityConfig();
//                         snapshot.NetworkReachabilityReadings.AddRange(
//                             _networkReachabilityProvider.ReadCurrent(
//                                 netCfg.targets,
//                                 Math.Max(100, netCfg.ping_timeout_ms)));
//                     }
//
//                     if (cfg.enable_process_monitor)
//                     {
//                         var procCfg = cfg.process_monitor ?? new ProcessMonitorConfig();
//                         snapshot.ProcessUsages.AddRange(
//                             _processMonitorProvider.ReadCurrent(procCfg.targets));
//                     }
//
//                     LogSnapshot(snapshot, cfg);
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
//         // private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
//         // {
//         //     var parts = new System.Collections.Generic.List<string>();
//         //
//         //     if (cfg.enable_cpu_usage)
//         //         parts.Add($"CPU_LOAD={FmtPct(s.CpuUsagePercent)}");
//         //
//         //     if (cfg.enable_cpu_temperature)
//         //     {
//         //         parts.Add($"CPU={FmtTemp(s.SelectedCpuTemperatureC)}");
//         //         parts.Add($"CPU_PKG={FmtTemp(s.CpuPackageTemperatureC)}");
//         //         parts.Add($"CPU_CORE_MAX={FmtTemp(s.CpuCoreMaxTemperatureC)}");
//         //     }
//         //
//         //     if (cfg.enable_physical_memory)
//         //         parts.Add($"PMEM={FmtMem(s.PhysicalMemoryUsagePercent, s.PhysicalMemoryUsedGB, s.PhysicalMemoryTotalGB)}");
//         //
//         //     if (cfg.enable_virtual_memory)
//         //         parts.Add($"VMEM={FmtMem(s.VirtualMemoryUsagePercent, s.VirtualMemoryUsedGB, s.VirtualMemoryTotalGB)}");
//         //
//         //     if (cfg.enable_motherboard_temperature)
//         //         parts.Add($"MB_T={FmtTemp(s.MotherboardTemperatureC)}");
//         //
//         //     if (cfg.enable_nvidia_temperature)
//         //         parts.Add($"NVIDIA_T={FmtTemp(s.NvidiaTemperatureC)}");
//         //
//         //     if (cfg.enable_disk_io_speed)
//         //     {
//         //         if (s.DiskIoReadings.Count == 0)
//         //         {
//         //             parts.Add("DISK=N/A");
//         //         }
//         //         else
//         //         {
//         //             var disks = string.Join("; ",
//         //                 s.DiskIoReadings.Select(d =>
//         //                     $"{d.Name}:R={FmtSpeed(d.ReadMBps)} W={FmtSpeed(d.WriteMBps)}"));
//         //             parts.Add($"DISK=[{disks}]");
//         //         }
//         //     }
//         //
//         //     if (cfg.enable_network_reachability_monitor)
//         //     {
//         //         if (s.NetworkReachabilityReadings.Count == 0)
//         //         {
//         //             parts.Add("PING=N/A");
//         //         }
//         //         else
//         //         {
//         //             var pings = string.Join("; ",
//         //                 s.NetworkReachabilityReadings.Select(n =>
//         //                     n.IsReachable
//         //                         ? $"{n.Target}:OK:{(n.RoundTripTimeMs.HasValue ? n.RoundTripTimeMs.Value.ToString(CultureInfo.InvariantCulture) + "ms" : "NA")}"
//         //                         : $"{n.Target}:DOWN:{n.Status}"));
//         //             parts.Add($"PING=[{pings}]");
//         //         }
//         //     }
//         //
//         //     if (cfg.enable_process_monitor)
//         //     {
//         //         if (s.ProcessUsages.Count == 0)
//         //         {
//         //             parts.Add("PROC=N/A");
//         //         }
//         //         else
//         //         {
//         //             var procs = string.Join("; ",
//         //                 s.ProcessUsages.Select(p =>
//         //                 {
//         //                     var pidText = p.Pids != null && p.Pids.Count > 0
//         //                         ? string.Join(",", p.Pids)
//         //                         : "NA";
//         //
//         //                     var runText = p.IsRunning ? "RUN" : "DOWN";
//         //
//         //                     return $"{p.DisplayName}({runText},x{p.InstanceCount}):CPU={FmtPct(p.CpuUsagePercent)} MEM={FmtProcMem(p.WorkingSetMB)} PID={pidText}";
//         //                 }));
//         //
//         //             parts.Add($"PROC=[{procs}]");
//         //         }
//         //     }
//         //
//         //     TkLog.Info("METRIC | " + string.Join(" | ", parts));
//         //
//         //     bool missing =
//         //         (cfg.enable_cpu_usage && !s.CpuUsagePercent.HasValue) ||
//         //         (cfg.enable_cpu_temperature && !s.SelectedCpuTemperatureC.HasValue) ||
//         //         (cfg.enable_physical_memory && !s.PhysicalMemoryUsagePercent.HasValue) ||
//         //         (cfg.enable_virtual_memory && !s.VirtualMemoryUsagePercent.HasValue) ||
//         //         (cfg.enable_motherboard_temperature && !s.MotherboardTemperatureC.HasValue) ||
//         //         (cfg.enable_nvidia_temperature && !s.NvidiaTemperatureC.HasValue) ||
//         //         (cfg.enable_disk_io_speed && s.DiskIoReadings.Count == 0) ||
//         //         (cfg.enable_network_reachability_monitor && s.NetworkReachabilityReadings.Count == 0) ||
//         //         (cfg.enable_process_monitor && s.ProcessUsages.Count == 0);
//         //
//         //     if (missing && Interlocked.CompareExchange(ref _warnOnce, 1, 0) == 0)
//         //     {
//         //         TkLog.Warn("Some requested metrics are unavailable on this machine. Null values are preserved; no fallback values are fabricated.");
//         //     }
//         // }
//         private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             // ==========================================
//             // 1. 系统级指标输出 (displayName: "metric")
//             // ==========================================
//             var metricParts = new System.Collections.Generic.List<string>();
//
//             if (cfg.enable_cpu_usage)
//                 metricParts.Add($"CPU={FmtPct(s.CpuUsagePercent)}");
//
//             if (cfg.enable_cpu_temperature)
//             {
//                 metricParts.Add($"CPU_T={FmtTemp(s.SelectedCpuTemperatureC)}");
//                 // metricParts.Add($"CPU_PKG_T={FmtTemp(s.CpuPackageTemperatureC)}");
//                 // metricParts.Add($"CPU_CORE_MAX_T={FmtTemp(s.CpuCoreMaxTemperatureC)}");
//             }
//
//             if (cfg.enable_physical_memory)
//                 metricParts.Add($"PMEM={FmtMem(s.PhysicalMemoryUsagePercent, s.PhysicalMemoryUsedGB, s.PhysicalMemoryTotalGB)}");
//
//             if (cfg.enable_virtual_memory)
//                 metricParts.Add($"VMEM={FmtMem(s.VirtualMemoryUsagePercent, s.VirtualMemoryUsedGB, s.VirtualMemoryTotalGB)}");
//
//             if (cfg.enable_motherboard_temperature)
//                 metricParts.Add($"MB_T={FmtTemp(s.MotherboardTemperatureC)}");
//
//             if (cfg.enable_nvidia_temperature)
//                 metricParts.Add($"NVIDIA_T={FmtTemp(s.NvidiaTemperatureC)}");
//             if (cfg.enable_nvidia_vram)
//                 metricParts.Add($"NVIDIA_VRAM={FmtMem(s.NvidiaVramUsagePercent, s.NvidiaVramUsedGB, s.NvidiaVramTotalGB)}");
//
//             if (cfg.enable_disk_io_speed)
//             {
//                 if (s.DiskIoReadings.Count == 0)
//                 {
//                     metricParts.Add("DISK=N/A");
//                 }
//                 else
//                 {
//                     var disks = string.Join("; ",
//                         s.DiskIoReadings.Select(d =>
//                             $"{d.Name}:R={FmtSpeed(d.ReadMBps)} W={FmtSpeed(d.WriteMBps)}"));
//                     metricParts.Add($"DISK=[{disks}]");
//                 }
//             }
//
//             // 只有当启动了任意一个系统级指标，并且收集到了数据，才输出 metric 日志
//             if (metricParts.Count > 0)
//             {
//                 TkLog.Info(string.Join(" | ", metricParts), "metric");
//             }
//
//
//             // ==========================================
//             // 2. 网络监控输出 (displayName: "ping")
//             // ==========================================
//             if (cfg.enable_network_reachability_monitor)
//             {
//                 string pingLogMsg;
//                 if (s.NetworkReachabilityReadings.Count == 0)
//                 {
//                     pingLogMsg = "PING=N/A";
//                 }
//                 else
//                 {
//                     var pings = string.Join("; ",
//                         s.NetworkReachabilityReadings.Select(n =>
//                             n.IsReachable
//                                 ? $"{n.Target}:OK:{(n.RoundTripTimeMs.HasValue ? n.RoundTripTimeMs.Value.ToString(CultureInfo.InvariantCulture) + "ms" : "NA")}"
//                                 : $"{n.Target}:DOWN:{n.Status}"));
//                     pingLogMsg = $"PING=[{pings}]";
//                 }
//
//                 TkLog.Info(pingLogMsg, "ping");
//             }
//
//
//             // ==========================================
//             // 3. 进程监控输出 (displayName: "process")
//             // ==========================================
//             if (cfg.enable_process_monitor)
//             {
//                 string processLogMsg;
//                 if (s.ProcessUsages.Count == 0)
//                 {
//                     processLogMsg = "PROC=N/A";
//                 }
//                 else
//                 {
//                     var procs = string.Join("; ",
//                         s.ProcessUsages.Select(p =>
//                         {
//                             var pidText = p.Pids != null && p.Pids.Count > 0
//                                 ? string.Join(",", p.Pids)
//                                 : "NA";
//
//                             var runText = p.IsRunning ? "RUN" : "DOWN";
//
//                             return $"{p.DisplayName}({runText},x{p.InstanceCount}):CPU={FmtPct(p.CpuUsagePercent)} MEM={FmtProcMem(p.WorkingSetMB)} PID={pidText}";
//                         }));
//
//                     processLogMsg = $"PROC=[{procs}]";
//                 }
//
//                 TkLog.Info(processLogMsg, "process");
//             }
//
//
//             // ==========================================
//             // 4. 数据缺失单次警告逻辑 (保持原逻辑闭环)
//             // ==========================================
//             bool missing =
//                 (cfg.enable_cpu_usage && !s.CpuUsagePercent.HasValue) ||
//                 (cfg.enable_cpu_temperature && !s.SelectedCpuTemperatureC.HasValue) ||
//                 (cfg.enable_physical_memory && !s.PhysicalMemoryUsagePercent.HasValue) ||
//                 (cfg.enable_virtual_memory && !s.VirtualMemoryUsagePercent.HasValue) ||
//                 (cfg.enable_motherboard_temperature && !s.MotherboardTemperatureC.HasValue) ||
//                 (cfg.enable_nvidia_temperature && !s.NvidiaTemperatureC.HasValue) ||
//                 (cfg.enable_disk_io_speed && s.DiskIoReadings.Count == 0) ||
//                 (cfg.enable_network_reachability_monitor && s.NetworkReachabilityReadings.Count == 0) ||
//                 (cfg.enable_process_monitor && s.ProcessUsages.Count == 0);
//
//             if (missing && Interlocked.CompareExchange(ref _warnOnce, 1, 0) == 0)
//             {
//                 TkLog.Warn("Some requested metrics are unavailable on this machine. Null values are preserved; no fallback values are fabricated.");
//             }
//         }
//
//         private static string FmtPct(double? value)
//         {
//             return value.HasValue
//                 ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " %"
//                 : "N/A";
//         }
//
//         private static string FmtTemp(double? value)
//         {
//             return value.HasValue
//                 ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " C"
//                 : "N/A";
//         }
//
//         private static string FmtSpeed(double? value)
//         {
//             return value.HasValue
//                 ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " MB/s"
//                 : "N/A";
//         }
//
//         private static string FmtMem(double? percent, double? usedGB, double? totalGB)
//         {
//             if (!percent.HasValue || !usedGB.HasValue || !totalGB.HasValue)
//                 return "N/A";
//
//             return $"{percent.Value:0.##} % ({usedGB.Value:0.##}/{totalGB.Value:0.##} GB)";
//         }
//
//         private static string FmtProcMem(double? mb)
//         {
//             return mb.HasValue
//                 ? mb.Value.ToString("0.##", CultureInfo.InvariantCulture) + " MB"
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
using Newtonsoft.Json;
using System;
using System.Globalization;
using System.IO;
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
        private readonly object _storeLock = new object();

        private MotherboardTemperatureProvider _motherboardProvider;
        private SnapshotSqliteStore _snapshotStore;
        private string _snapshotStorePath;

        private Thread _workerThread;
        private Thread _watchdogThread;
        private Thread _retentionThread;
        private string _sqliteDatabasePath;

        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);

        private volatile MonitorConfig _config = new MonitorConfig();
        private int _warnOnce;

        private long _lastHeartbeatTicksUtc = DateTime.UtcNow.Ticks;
        private long _lastSuccessfulSnapshotTicksUtc = DateTime.UtcNow.Ticks;
        private int _consecutiveFailures;
        private int _watchdogStrikes;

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
            _networkReachabilityProvider.ReadCurrent(Array.Empty<string>(), 1);
            _nvidiaTemperatureProvider.Initialize();
            _nvidiaVramProvider.Initialize();
            _processMonitorProvider.Initialize();

            RebuildMotherboardProvider(_config.motherboard_temperature);
            RebuildSnapshotStore(_config.sqlite_output);

            if (_config.sqlite_output?.cleanup_on_startup ?? true)
            {
                QueueRetentionCleanup(startupMode: true);
            }

            StartRetentionThreadIfNeeded();

            if (_config.enable_sqlite_output && _snapshotStore == null)
                throw new InvalidOperationException("SQLite output is enabled, but the database store failed to initialize.");

            _workerThread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "HardwareMonitorWorker"
            };
            _workerThread.Start();
            TkLog.Info("WorkerThread started.");

            if ((_config.watchdog?.enabled ?? true))
            {
                _watchdogThread = new Thread(WatchdogLoop)
                {
                    IsBackground = true,
                    Name = "HardwareMonitorWatchdog"
                };
                _watchdogThread.Start();
            }
            TkLog.Info("WatchDogThread started.");

            TkLog.Info("HardwareMonitorWorker started.");
        }

        public void Stop()
        {
            try
            {
                _stopEvent.Set();

                if (_workerThread != null && _workerThread.IsAlive)
                    _workerThread.Join(TimeSpan.FromSeconds(5));

                if (_retentionThread != null && _retentionThread.IsAlive)
                {
                    _retentionThread.Join(TimeSpan.FromSeconds(3));
                }

                if (_watchdogThread != null && _watchdogThread.IsAlive)
                    _watchdogThread.Join(TimeSpan.FromSeconds(3));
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
                _memoryUsageProvider.Dispose();
                _cpuTemperatureProvider.Dispose();
                _diskIoProvider.Dispose();
                _nvidiaTemperatureProvider.Dispose();
                _nvidiaVramProvider.Dispose();
                _processMonitorProvider.Dispose();

                lock (_motherboardLock)
                {
                    _motherboardProvider?.Dispose();
                    _motherboardProvider = null;
                }

                lock (_storeLock)
                {
                    _snapshotStore?.Dispose();
                    _snapshotStore = null;
                    _snapshotStorePath = null;
                }

                _stopEvent.Reset();
                _workerThread = null;
                _watchdogThread = null;
            }
        }

        private void QueueRetentionCleanup(bool startupMode)
        {
            try
            {
                if (!(_config?.enable_sqlite_output ?? true))
                    return;

                var sqliteCfg = _config.sqlite_output ?? new SqliteOutputConfig();
                if (sqliteCfg.retention_days <= 0)
                    return;

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        // 启动阶段可选择跳过 vacuum，避免第一次清理太重
                        var vacuumAfterCleanup = startupMode ? false : sqliteCfg.vacuum_after_cleanup;

                        RunRetentionCleanupCore(
                            vacuumAfterCleanupOverride: vacuumAfterCleanup);
                    }
                    catch (Exception ex)
                    {
                        TkLog.Error($"Retention cleanup background task failed: {ex}");
                    }
                });
            }
            catch (Exception ex)
            {
                TkLog.Error($"QueueRetentionCleanup failed: {ex}");
            }
        }

        private void StartRetentionThreadIfNeeded()
        {
            var sqliteCfg = _config?.sqlite_output ?? new SqliteOutputConfig();

            if (!(_config?.enable_sqlite_output ?? true))
                return;

            if (sqliteCfg.retention_days <= 0)
                return;

            _retentionThread = new Thread(RetentionLoop)
            {
                IsBackground = true,
                Name = "HardwareMonitorRetention",
                Priority = ThreadPriority.BelowNormal
            };
            _retentionThread.Start();
            TkLog.Info("RetentionThread started.");
        }

        private void OnConfigChanged(object sender, EventArgs e)
        {
            _config = _configManager.Current ?? new MonitorConfig();
            RebuildMotherboardProvider(_config.motherboard_temperature);
            RebuildSnapshotStore(_config.sqlite_output);
        }

        private void RebuildMotherboardProvider(MotherboardTemperatureConfig config)
        {
            lock (_motherboardLock)
            {
                _motherboardProvider?.Dispose();
                _motherboardProvider = new MotherboardTemperatureProvider(config ?? new MotherboardTemperatureConfig());
                _motherboardProvider.Initialize();
            }
        }

        private void RebuildSnapshotStore(SqliteOutputConfig cfg)
        {
            var enabled = _config?.enable_sqlite_output ?? true;
            var dbPath = enabled ? ResolveDbPath(cfg?.db_path) : null;

            lock (_storeLock)
            {
                if (!enabled)
                {
                    _snapshotStore?.Dispose();
                    _snapshotStore = null;
                    _sqliteDatabasePath = null;
                    return;
                }

                if (_snapshotStore != null &&
                    string.Equals(_sqliteDatabasePath, dbPath, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var old = _snapshotStore;
                try
                {
                    var store = new SnapshotSqliteStore(dbPath);
                    store.Initialize();

                    _snapshotStore = store;
                    _sqliteDatabasePath = dbPath;

                    old?.Dispose();
                }
                catch (Exception ex)
                {
                    TkLog.Error($"SQLite store init failed: {ex}");

                    if (_snapshotStore == null)
                    {
                        _sqliteDatabasePath = null;
                    }
                }
            }
        }

        private static string ResolveDbPath(string dbPath)
        {
            if (string.IsNullOrWhiteSpace(dbPath))
                dbPath = @"data\monitor.db";

            if (Path.IsPathRooted(dbPath))
                return dbPath;

            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dbPath));
        }

        private void Loop()
        {
            while (true)
            {
                MarkHeartbeat();

                try
                {
                    var cfg = _config ?? new MonitorConfig();
                    var snapshot = new MonitorSnapshot { Timestamp = DateTime.Now };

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

                    Interlocked.Exchange(ref _consecutiveFailures, 0);
                    MarkSuccessfulSnapshot();
                }
                catch (Exception ex)
                {
                    var failures = Interlocked.Increment(ref _consecutiveFailures);
                    TkLog.Error($"Monitor loop exception: {ex}");

                    var wd = _config?.watchdog ?? new WatchdogConfig();
                    if (failures >= Math.Max(1, wd.consecutive_failure_threshold))
                        TriggerFailFast($"Consecutive snapshot failures reached {failures}. Process will terminate for service recovery.");
                }

                var intervalMs = Math.Max(1000, (_config?.interval_ms ?? 5000));
                if (_stopEvent.WaitOne(intervalMs))
                    break;
            }
        }

        private void RetentionLoop()
        {
            while (true)
            {
                var cfg = _config?.sqlite_output ?? new SqliteOutputConfig();

                if (_stopEvent.WaitOne(TimeSpan.FromMinutes(1)))
                    break;

                try
                {
                    if (!(_config?.enable_sqlite_output ?? true))
                        continue;

                    if (cfg.retention_days <= 0)
                        continue;

                    var now = DateTime.Now;
                    var nextRun = GetNextDailyRun(now, cfg.cleanup_hour, cfg.cleanup_minute);
                    var wait = nextRun - now;

                    if (wait.TotalMilliseconds > 0)
                    {
                        if (_stopEvent.WaitOne(wait))
                            break;
                    }

                    if (_stopEvent.WaitOne(1))
                        break;

                    // 只投递，不阻塞线程本身
                    QueueRetentionCleanup(startupMode: false);
                }
                catch (Exception ex)
                {
                    TkLog.Error($"Retention loop failed: {ex}");
                    if (_stopEvent.WaitOne(TimeSpan.FromMinutes(10)))
                        break;
                }
            }
        }

        private static DateTime GetNextDailyRun(DateTime nowLocal, int hour, int minute)
        {
            var todayRun = new DateTime(
                nowLocal.Year, nowLocal.Month, nowLocal.Day,
                hour, minute, 0,
                DateTimeKind.Local);

            if (nowLocal <= todayRun)
                return todayRun;

            return todayRun.AddDays(1);
        }

        private void RunRetentionCleanupCore(bool vacuumAfterCleanupOverride)
        {
            TkLog.Info("正在执行过期监控信息清理。");

            try
            {
                var cfg = _config?.sqlite_output ?? new SqliteOutputConfig();

                if (!(_config?.enable_sqlite_output ?? true))
                    return;

                if (cfg.retention_days <= 0)
                    return;

                string dbPath;
                lock (_storeLock)
                {
                    dbPath = _sqliteDatabasePath;
                }

                if (string.IsNullOrWhiteSpace(dbPath))
                    return;

                var cutoffUtc = DateTime.UtcNow.AddDays(-cfg.retention_days);

                TkLog.Debug("using maintenance store");
                using (var maintenanceStore = new SqliteRetentionMaintenance(dbPath))
                {
                    if (!maintenanceStore.HasAnyData())
                    {
                        if (_config?.enable_monitor_log_output ?? true)
                            TkLog.Info("SQLite retention cleanup skipped: database is empty.");

                        return;
                    }

                    var result = maintenanceStore.CleanupRetention(
                        cutoffUtc,
                        Math.Max(100, cfg.cleanup_batch_size),
                        cfg.vacuum_after_cleanup,
                        cfg.vacuum_pages_per_cycle);

                    if (_config?.enable_monitor_log_output ?? true)
                    {
                        TkLog.Info(
                            $"SQLite retention cleanup finished. cutoffUtc={cutoffUtc:O}, " +
                            $"deletedMetric={result.MetricDeletedRows}, deletedPing={result.PingDeletedRows}, " +
                            $"deletedProcess={result.ProcessDeletedRows}, vacuum={result.VacuumExecuted}");
                    }
                }
            }
            catch (Exception ex)
            {
                TkLog.Error($"Retention cleanup failed: {ex}");
            }

            TkLog.Info("过期监控信息清理完成。");
        }

        private void WatchdogLoop()
        {
            while (true)
            {
                var wd = (_config?.watchdog) ?? new WatchdogConfig();
                var checkInterval = Math.Max(1000, wd.check_interval_ms);

                if (_stopEvent.WaitOne(checkInterval))
                    break;

                try
                {
                    if (!wd.enabled)
                        continue;

                    if (_workerThread == null || !_workerThread.IsAlive)
                        TriggerFailFast("Worker thread is not alive. Process will terminate for service recovery.");

                    var now = DateTime.UtcNow;
                    var heartbeatAge = now - new DateTime(Interlocked.Read(ref _lastHeartbeatTicksUtc), DateTimeKind.Utc);
                    var successAge = now - new DateTime(Interlocked.Read(ref _lastSuccessfulSnapshotTicksUtc), DateTimeKind.Utc);

                    var staleThresholdMs = Math.Max(wd.stale_threshold_ms, ((_config?.interval_ms ?? 5000) * 3));
                    var staleThreshold = TimeSpan.FromMilliseconds(staleThresholdMs);

                    if (heartbeatAge > staleThreshold || successAge > staleThreshold)
                    {
                        var strikes = Interlocked.Increment(ref _watchdogStrikes);

                        if (_config?.enable_monitor_log_output ?? true)
                        {
                            TkLog.Warn(
                                $"Watchdog stale detected. heartbeatAge={heartbeatAge.TotalSeconds:0.0}s, " +
                                $"successAge={successAge.TotalSeconds:0.0}s, strike={strikes}/{Math.Max(1, wd.strike_threshold)}");
                        }

                        if (strikes >= Math.Max(1, wd.strike_threshold))
                        {
                            TriggerFailFast(
                                $"Watchdog triggered. heartbeatAge={heartbeatAge}, successAge={successAge}. " +
                                "Process will terminate for service recovery.");
                        }
                    }
                    else
                    {
                        Interlocked.Exchange(ref _watchdogStrikes, 0);
                    }
                }
                catch (Exception ex)
                {
                    TkLog.Error($"Watchdog loop exception: {ex}");
                }
            }
        }

        private void TriggerFailFast(string reason)
        {
            try
            {
                TkLog.Fatal(reason);
            }
            catch
            {
            }

            try
            {
                _snapshotStore?.Dispose();
            }
            catch
            {
            }

            Environment.FailFast(reason);
        }

        private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (cfg == null)
                return;

            bool anyEnabled =
                cfg.enable_cpu_usage ||
                cfg.enable_physical_memory ||
                cfg.enable_virtual_memory ||
                cfg.enable_cpu_temperature ||
                cfg.enable_motherboard_temperature ||
                cfg.enable_nvidia_temperature ||
                cfg.enable_nvidia_vram ||
                cfg.enable_disk_io_speed ||
                cfg.enable_network_reachability_monitor ||
                cfg.enable_process_monitor;

            if (!anyEnabled)
                return;

            var metricText = BuildMetricText(s, cfg);
            var pingText = BuildPingText(s, cfg);
            var processText = BuildProcessText(s, cfg);
            var missingText = BuildMissingText(s, cfg);
            var hasMissing = !string.IsNullOrWhiteSpace(missingText);
            var diskJson = BuildDiskJson(s, cfg);
            var pingJson = BuildPingJson(s, cfg);
            var processJson = BuildProcessJson(s, cfg);

            SnapshotSqliteStore store;
            lock (_storeLock)
            {
                store = _snapshotStore;
            }

            if (cfg.enable_sqlite_output && store != null)
            {
                store.InsertSnapshot(
                    s.Timestamp,
                    cfg.interval_ms,
                    s,
                    metricText,
                    diskJson,
                    pingJson,
                    processJson,
                    hasMissing,
                    missingText);
            }

            if (cfg.enable_monitor_log_output)
            {
                if (!string.IsNullOrWhiteSpace(metricText))
                    TkLog.Info(metricText, "metric");

                if (!string.IsNullOrWhiteSpace(pingText))
                    TkLog.Info(pingText, "ping");

                if (!string.IsNullOrWhiteSpace(processText))
                    TkLog.Info(processText, "process");

                if (hasMissing && Interlocked.CompareExchange(ref _warnOnce, 1, 0) == 0)
                {
                    TkLog.Warn("Some requested metrics are unavailable on this machine. Null values are preserved; no fallback values are fabricated.");
                }
            }
        }

        private static string BuildDiskText(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (!cfg.enable_disk_io_speed)
                return null;

            if (s.DiskIoReadings == null || s.DiskIoReadings.Count == 0)
                return "DISK=N/A";

            return string.Join("; ",
                s.DiskIoReadings.Select(d =>
                    $"{d.Name}:R={FmtSpeed(d.ReadMBps)} W={FmtSpeed(d.WriteMBps)}"));
        }

        private static string BuildDiskJson(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (!cfg.enable_disk_io_speed)
                return null;

            if (s.DiskIoReadings == null || s.DiskIoReadings.Count == 0)
                return "[]";

            var payload = s.DiskIoReadings.Select(d => new
            {
                name = d.Name,
                read_mbps = d.ReadMBps,
                write_mbps = d.WriteMBps
            });

            return JsonConvert.SerializeObject(payload, Formatting.None);
        }

        private static string BuildPingJson(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (!cfg.enable_network_reachability_monitor)
                return null;

            if (s.NetworkReachabilityReadings == null || s.NetworkReachabilityReadings.Count == 0)
                return "[]";

            var payload = s.NetworkReachabilityReadings.Select(n => new
            {
                target = n.Target,
                is_reachable = n.IsReachable,
                roundtrip_ms = n.RoundTripTimeMs,
                status = n.Status
            });

            return JsonConvert.SerializeObject(payload, Formatting.None);
        }

        private static string BuildProcessJson(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (!cfg.enable_process_monitor)
                return null;

            if (s.ProcessUsages == null || s.ProcessUsages.Count == 0)
                return "[]";

            var payload = s.ProcessUsages.Select(p => new
            {
                process_name = p.ProcessName,
                display_name = p.DisplayName,
                is_running = p.IsRunning,
                instance_count = p.InstanceCount,
                pids = p.Pids,
                cpu_usage_percent = p.CpuUsagePercent,
                working_set_mb = p.WorkingSetMB,
                // working_set_bytes = p.WorkingSetBytes
            });

            return JsonConvert.SerializeObject(payload, Formatting.None);
        }

        private static string BuildMetricText(MonitorSnapshot s, MonitorConfig cfg)
        {
            var metricParts = new System.Collections.Generic.List<string>();

            if (cfg.enable_cpu_usage)
                metricParts.Add($"CPU={FmtPct(s.CpuUsagePercent)}");

            if (cfg.enable_cpu_temperature)
                metricParts.Add($"CPU_T={FmtTemp(s.SelectedCpuTemperatureC)}");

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

            return metricParts.Count > 0 ? string.Join(" | ", metricParts) : null;
        }

        private static string BuildPingText(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (!cfg.enable_network_reachability_monitor)
                return null;

            if (s.NetworkReachabilityReadings.Count == 0)
                return "PING=N/A";

            var pings = string.Join("; ",
                s.NetworkReachabilityReadings.Select(n =>
                    n.IsReachable
                        ? $"{n.Target}:OK:{(n.RoundTripTimeMs.HasValue ? n.RoundTripTimeMs.Value.ToString(CultureInfo.InvariantCulture) + "ms" : "NA")}"
                        : $"{n.Target}:DOWN:{n.Status}"));

            return $"PING=[{pings}]";
        }

        private static string BuildProcessText(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (!cfg.enable_process_monitor)
                return null;

            if (s.ProcessUsages.Count == 0)
                return "PROC=N/A";

            var procs = string.Join("; ",
                s.ProcessUsages.Select(p =>
                {
                    var pidText = p.Pids != null && p.Pids.Count > 0
                        ? string.Join(",", p.Pids)
                        : "NA";

                    var runText = p.IsRunning ? "RUN" : "DOWN";

                    return $"{p.DisplayName}({runText},x{p.InstanceCount}):CPU={FmtPct(p.CpuUsagePercent)} MEM={FmtProcMem(p.WorkingSetMB)} PID={pidText}";
                }));

            return $"PROC=[{procs}]";
        }

        private static string BuildMissingText(MonitorSnapshot s, MonitorConfig cfg)
        {
            var missing = new System.Collections.Generic.List<string>();

            if (cfg.enable_cpu_usage && !s.CpuUsagePercent.HasValue)
                missing.Add("CPU_LOAD");

            if (cfg.enable_cpu_temperature && !s.SelectedCpuTemperatureC.HasValue)
                missing.Add("CPU_TEMP");

            if (cfg.enable_physical_memory && !s.PhysicalMemoryUsagePercent.HasValue)
                missing.Add("PMEM");

            if (cfg.enable_virtual_memory && !s.VirtualMemoryUsagePercent.HasValue)
                missing.Add("VMEM");

            if (cfg.enable_motherboard_temperature && !s.MotherboardTemperatureC.HasValue)
                missing.Add("MB_T");

            if (cfg.enable_nvidia_temperature && !s.NvidiaTemperatureC.HasValue)
                missing.Add("NVIDIA_T");

            if (cfg.enable_nvidia_vram && !s.NvidiaVramUsagePercent.HasValue)
                missing.Add("NVIDIA_VRAM");

            if (cfg.enable_disk_io_speed && s.DiskIoReadings.Count == 0)
                missing.Add("DISK_IO");

            if (cfg.enable_network_reachability_monitor && s.NetworkReachabilityReadings.Count == 0)
                missing.Add("PING");

            if (cfg.enable_process_monitor && s.ProcessUsages.Count == 0)
                missing.Add("PROC");

            return missing.Count > 0 ? string.Join(",", missing) : null;
        }

        private static string FmtPct(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "%" : "N/A";
        }

        private static string FmtTemp(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "C" : "N/A";
        }

        private static string FmtSpeed(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "MB/s" : "N/A";
        }

        private static string FmtMem(double? percent, double? usedGB, double? totalGB)
        {
            if (!percent.HasValue || !usedGB.HasValue || !totalGB.HasValue)
                return "N/A";

            return $"{percent.Value:0.##}% ({usedGB.Value:0.##}/{totalGB.Value:0.##}GB)";
        }

        private static string FmtProcMem(double? mb)
        {
            return mb.HasValue ? mb.Value.ToString("0.##", CultureInfo.InvariantCulture) + "MB" : "N/A";
        }

        private void MarkHeartbeat()
        {
            Interlocked.Exchange(ref _lastHeartbeatTicksUtc, DateTime.UtcNow.Ticks);
        }

        private void MarkSuccessfulSnapshot()
        {
            Interlocked.Exchange(ref _lastSuccessfulSnapshotTicksUtc, DateTime.UtcNow.Ticks);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}