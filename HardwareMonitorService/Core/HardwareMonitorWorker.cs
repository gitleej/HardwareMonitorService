// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Providers;
// using Newtonsoft.Json;
// using System;
// using System.Globalization;
// using System.IO;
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
//         private readonly object _storeLock = new object();
//
//         private MotherboardTemperatureProvider _motherboardProvider;
//         private SnapshotSqliteStore _snapshotStore;
//         private int _maintenanceRunning;
//         private string _snapshotStorePath;
//
//         private Thread _workerThread;
//         private Thread _watchdogThread;
//         private Thread _retentionThread;
//         private string _sqliteDatabasePath;
//
//         private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);
//
//         private volatile MonitorConfig _config = new MonitorConfig();
//         private int _warnOnce;
//
//         private long _lastHeartbeatTicksUtc = DateTime.UtcNow.Ticks;
//         private long _lastSuccessfulSnapshotTicksUtc = DateTime.UtcNow.Ticks;
//         private int _consecutiveFailures;
//         private int _watchdogStrikes;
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
//             _networkReachabilityProvider.ReadCurrent(Array.Empty<string>(), 1);
//             _nvidiaTemperatureProvider.Initialize();
//             _nvidiaVramProvider.Initialize();
//             _processMonitorProvider.Initialize();
//
//             RebuildMotherboardProvider(_config.motherboard_temperature);
//             RebuildSnapshotStore(_config.sqlite_output);
//
//             if (_config.sqlite_output?.cleanup_on_startup ?? true)
//             {
//                 QueueRetentionCleanup(startupMode: true);
//             }
//
//             StartRetentionThreadIfNeeded();
//
//             if (_config.enable_sqlite_output && _snapshotStore == null)
//                 throw new InvalidOperationException("SQLite output is enabled, but the database store failed to initialize.");
//
//             _workerThread = new Thread(Loop)
//             {
//                 IsBackground = true,
//                 Name = "HardwareMonitorWorker"
//             };
//             _workerThread.Start();
//             TkLog.Info("WorkerThread started.");
//
//             if ((_config.watchdog?.enabled ?? true))
//             {
//                 _watchdogThread = new Thread(WatchdogLoop)
//                 {
//                     IsBackground = true,
//                     Name = "HardwareMonitorWatchdog"
//                 };
//                 _watchdogThread.Start();
//             }
//             TkLog.Info("WatchDogThread started.");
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
//                     _workerThread.Join(TimeSpan.FromSeconds(5));
//
//                 if (_retentionThread != null && _retentionThread.IsAlive)
//                 {
//                     _retentionThread.Join(TimeSpan.FromSeconds(3));
//                 }
//
//                 if (_watchdogThread != null && _watchdogThread.IsAlive)
//                     _watchdogThread.Join(TimeSpan.FromSeconds(3));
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
//                 _memoryUsageProvider.Dispose();
//                 _cpuTemperatureProvider.Dispose();
//                 _diskIoProvider.Dispose();
//                 _nvidiaTemperatureProvider.Dispose();
//                 _nvidiaVramProvider.Dispose();
//                 _processMonitorProvider.Dispose();
//
//                 lock (_motherboardLock)
//                 {
//                     _motherboardProvider?.Dispose();
//                     _motherboardProvider = null;
//                 }
//
//                 lock (_storeLock)
//                 {
//                     _snapshotStore?.Dispose();
//                     _snapshotStore = null;
//                     _snapshotStorePath = null;
//                 }
//
//                 _stopEvent.Reset();
//                 _workerThread = null;
//                 _watchdogThread = null;
//             }
//         }
//
//         private void QueueRetentionCleanup(bool startupMode)
//         {
//             try
//             {
//                 if (!(_config?.enable_sqlite_output ?? true))
//                     return;
//
//                 var sqliteCfg = _config.sqlite_output ?? new SqliteOutputConfig();
//                 if (sqliteCfg.retention_days <= 0)
//                     return;
//
//                 ThreadPool.QueueUserWorkItem(_ =>
//                 {
//                     try
//                     {
//                         // 启动阶段可选择跳过 vacuum，避免第一次清理太重
//                         var vacuumAfterCleanup = startupMode ? false : sqliteCfg.vacuum_after_cleanup;
//
//                         RunRetentionCleanupCore(
//                             vacuumAfterCleanupOverride: vacuumAfterCleanup);
//                     }
//                     catch (Exception ex)
//                     {
//                         TkLog.Error($"Retention cleanup background task failed: {ex}");
//                     }
//                 });
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"QueueRetentionCleanup failed: {ex}");
//             }
//         }
//
//         private void StartRetentionThreadIfNeeded()
//         {
//             var sqliteCfg = _config?.sqlite_output ?? new SqliteOutputConfig();
//
//             if (!(_config?.enable_sqlite_output ?? true))
//                 return;
//
//             if (sqliteCfg.retention_days <= 0)
//                 return;
//
//             _retentionThread = new Thread(RetentionLoop)
//             {
//                 IsBackground = true,
//                 Name = "HardwareMonitorRetention",
//                 Priority = ThreadPriority.BelowNormal
//             };
//             _retentionThread.Start();
//             TkLog.Info("RetentionThread started.");
//         }
//
//         private void OnConfigChanged(object sender, EventArgs e)
//         {
//             _config = _configManager.Current ?? new MonitorConfig();
//             RebuildMotherboardProvider(_config.motherboard_temperature);
//             RebuildSnapshotStore(_config.sqlite_output);
//         }
//
//         private void RebuildMotherboardProvider(MotherboardTemperatureConfig config)
//         {
//             lock (_motherboardLock)
//             {
//                 _motherboardProvider?.Dispose();
//                 _motherboardProvider = new MotherboardTemperatureProvider(config ?? new MotherboardTemperatureConfig());
//                 _motherboardProvider.Initialize();
//             }
//         }
//
//         private void RebuildSnapshotStore(SqliteOutputConfig cfg)
//         {
//             var enabled = _config?.enable_sqlite_output ?? true;
//             var dbPath = enabled ? ResolveDbPath(cfg?.db_path) : null;
//
//             lock (_storeLock)
//             {
//                 if (!enabled)
//                 {
//                     _snapshotStore?.Dispose();
//                     _snapshotStore = null;
//                     _sqliteDatabasePath = null;
//                     return;
//                 }
//
//                 if (_snapshotStore != null &&
//                     string.Equals(_sqliteDatabasePath, dbPath, StringComparison.OrdinalIgnoreCase))
//                 {
//                     return;
//                 }
//
//                 var old = _snapshotStore;
//                 try
//                 {
//                     var store = new SnapshotSqliteStore(dbPath);
//                     store.Initialize();
//
//                     _snapshotStore = store;
//                     _sqliteDatabasePath = dbPath;
//
//                     old?.Dispose();
//                 }
//                 catch (Exception ex)
//                 {
//                     TkLog.Error($"SQLite store init failed: {ex}");
//
//                     if (_snapshotStore == null)
//                     {
//                         _sqliteDatabasePath = null;
//                     }
//                 }
//             }
//         }
//
//         private static string ResolveDbPath(string dbPath)
//         {
//             if (string.IsNullOrWhiteSpace(dbPath))
//                 dbPath = @"data\monitor.db";
//
//             if (Path.IsPathRooted(dbPath))
//                 return dbPath;
//
//             return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dbPath));
//         }
//
//         private void TouchHeartbeat()
//         {
//             Interlocked.Exchange(ref _lastHeartbeatTicksUtc, DateTime.UtcNow.Ticks);
//         }
//
//         private void Loop()
//         {
//             while (true)
//             {
//                 MarkHeartbeat();
//
//                 try
//                 {
//                     TouchHeartbeat();
//                     var cfg = _config ?? new MonitorConfig();
//                     var snapshot = new MonitorSnapshot { Timestamp = DateTime.Now };
//
//                     if (cfg.enable_cpu_usage)
//                     {
//                         TouchHeartbeat();
//                         snapshot.CpuUsagePercent = _cpuUsageProvider.ReadCpuUsagePercent();
//                     }
//
//                     if (cfg.enable_physical_memory || cfg.enable_virtual_memory)
//                     {
//                         TouchHeartbeat();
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
//                         TouchHeartbeat();
//                         var cpu = _cpuTemperatureProvider.ReadCurrent();
//                         snapshot.CpuPackageTemperatureC = cpu.PackageC;
//                         snapshot.CpuCoreMaxTemperatureC = cpu.CoreMaxC;
//                     }
//
//                     if (cfg.enable_motherboard_temperature)
//                     {
//                         TouchHeartbeat();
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
//                     {
//                         TouchHeartbeat();
//                         snapshot.NvidiaTemperatureC = _nvidiaTemperatureProvider.ReadTemperatureC();
//                     }
//
//                     if (cfg.enable_nvidia_vram)
//                     {
//                         TouchHeartbeat();
//                         var vram = _nvidiaVramProvider.ReadCurrent();
//                         snapshot.NvidiaVramUsagePercent = vram.UsagePercent;
//                         snapshot.NvidiaVramUsedGB = vram.UsedGB;
//                         snapshot.NvidiaVramTotalGB = vram.TotalGB;
//                     }
//
//                     if (cfg.enable_disk_io_speed)
//                     {
//                         TouchHeartbeat();
//                         snapshot.DiskIoReadings.AddRange(_diskIoProvider.ReadCurrent());
//                     }
//
//                     if (cfg.enable_network_reachability_monitor)
//                     {
//                         TouchHeartbeat();
//                         var netCfg = cfg.network_reachability ?? new NetworkReachabilityConfig();
//                         snapshot.NetworkReachabilityReadings.AddRange(
//                             _networkReachabilityProvider.ReadCurrent(
//                                 netCfg.targets,
//                                 Math.Max(100, netCfg.ping_timeout_ms)));
//                     }
//
//                     if (cfg.enable_process_monitor)
//                     {
//                         TouchHeartbeat();
//                         var procCfg = cfg.process_monitor ?? new ProcessMonitorConfig();
//                         snapshot.ProcessUsages.AddRange(
//                             _processMonitorProvider.ReadCurrent(procCfg.targets));
//                     }
//
//                     TouchHeartbeat();
//                     LogSnapshot(snapshot, cfg);
//
//                     Interlocked.Exchange(ref _consecutiveFailures, 0);
//                     MarkSuccessfulSnapshot();
//                 }
//                 catch (Exception ex)
//                 {
//                     var failures = Interlocked.Increment(ref _consecutiveFailures);
//                     TkLog.Error($"Monitor loop exception: {ex}");
//
//                     var wd = _config?.watchdog ?? new WatchdogConfig();
//                     if (failures >= Math.Max(1, wd.consecutive_failure_threshold))
//                         TriggerFailFast($"Consecutive snapshot failures reached {failures}. Process will terminate for service recovery.");
//                 }
//
//                 var intervalMs = Math.Max(1000, (_config?.interval_ms ?? 5000));
//                 if (_stopEvent.WaitOne(intervalMs))
//                     break;
//             }
//         }
//
//         private void RetentionLoop()
//         {
//             while (true)
//             {
//                 var cfg = _config?.sqlite_output ?? new SqliteOutputConfig();
//
//                 if (_stopEvent.WaitOne(TimeSpan.FromMinutes(1)))
//                     break;
//
//                 try
//                 {
//                     if (!(_config?.enable_sqlite_output ?? true))
//                         continue;
//
//                     if (cfg.retention_days <= 0)
//                         continue;
//
//                     var now = DateTime.Now;
//                     var nextRun = GetNextDailyRun(now, cfg.cleanup_hour, cfg.cleanup_minute);
//                     var wait = nextRun - now;
//
//                     if (wait.TotalMilliseconds > 0)
//                     {
//                         if (_stopEvent.WaitOne(wait))
//                             break;
//                     }
//
//                     if (_stopEvent.WaitOne(1))
//                         break;
//
//                     // 只投递，不阻塞线程本身
//                     QueueRetentionCleanup(startupMode: false);
//                 }
//                 catch (Exception ex)
//                 {
//                     TkLog.Error($"Retention loop failed: {ex}");
//                     if (_stopEvent.WaitOne(TimeSpan.FromMinutes(10)))
//                         break;
//                 }
//             }
//         }
//
//         private static DateTime GetNextDailyRun(DateTime nowLocal, int hour, int minute)
//         {
//             var todayRun = new DateTime(
//                 nowLocal.Year, nowLocal.Month, nowLocal.Day,
//                 hour, minute, 0,
//                 DateTimeKind.Local);
//
//             if (nowLocal <= todayRun)
//                 return todayRun;
//
//             return todayRun.AddDays(1);
//         }
//
//         private void RunRetentionCleanupCore(bool vacuumAfterCleanupOverride)
//         {
//             Interlocked.Exchange(ref _maintenanceRunning, 1);
//
//             try
//             {
//                 TkLog.Info("正在执行过期监控信息清理。");
//
//                 var cfg = _config?.sqlite_output ?? new SqliteOutputConfig();
//
//                 if (!(_config?.enable_sqlite_output ?? true))
//                     return;
//
//                 if (cfg.retention_days <= 0)
//                     return;
//
//                 string dbPath;
//                 lock (_storeLock)
//                 {
//                     dbPath = _sqliteDatabasePath;
//                 }
//
//                 if (string.IsNullOrWhiteSpace(dbPath))
//                     return;
//
//                 var cutoffUtc = DateTime.UtcNow.AddDays(-cfg.retention_days);
//
//                 using (var maintenanceStore = new SqliteRetentionMaintenance(dbPath))
//                 {
//                     if (!maintenanceStore.HasAnyData())
//                     {
//                         if (_config?.enable_monitor_log_output ?? true)
//                             TkLog.Info("SQLite retention cleanup skipped: database is empty.");
//
//                         return;
//                     }
//
//                     var result = maintenanceStore.CleanupRetention(
//                         cutoffUtc,
//                         Math.Max(100, cfg.cleanup_batch_size),
//                         cfg.vacuum_after_cleanup,
//                         cfg.vacuum_pages_per_cycle);
//
//                     if (_config?.enable_monitor_log_output ?? true)
//                     {
//                         TkLog.Info(
//                             $"过期监控信息清理完成。SQLite retention cleanup finished. cutoffUtc={cutoffUtc:O}, " +
//                             $"deletedMetric={result.MetricDeletedRows}, deletedPing={result.PingDeletedRows}, " +
//                             $"deletedProcess={result.ProcessDeletedRows}, vacuum={result.VacuumExecuted}");
//                     }
//                 }
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"Retention cleanup failed: {ex}");
//             }
//
//             Interlocked.Exchange(ref _maintenanceRunning, 0);
//
//             TkLog.Info("过期监控信息清理完成。");
//         }
//
//         private void WatchdogLoop()
//         {
//             while (true)
//             {
//                 var wd = (_config?.watchdog) ?? new WatchdogConfig();
//                 var checkInterval = Math.Max(1000, wd.check_interval_ms);
//
//                 if (_stopEvent.WaitOne(checkInterval))
//                     break;
//
//                 try
//                 {
//                     if (!wd.enabled)
//                         continue;
//
//                     if (Interlocked.CompareExchange(ref _maintenanceRunning, 0, 0) == 1)
//                     {
//                         // 正在做数据库清理/压缩，允许更长时间不出成功周期
//                         continue;
//                     }
//
//                     if (_workerThread == null || !_workerThread.IsAlive)
//                         TriggerFailFast("Worker thread is not alive. Process will terminate for service recovery.");
//
//                     var now = DateTime.UtcNow;
//                     var heartbeatAge = now - new DateTime(Interlocked.Read(ref _lastHeartbeatTicksUtc), DateTimeKind.Utc);
//                     var successAge = now - new DateTime(Interlocked.Read(ref _lastSuccessfulSnapshotTicksUtc), DateTimeKind.Utc);
//
//                     var staleThresholdMs = Math.Max(wd.stale_threshold_ms, ((_config?.interval_ms ?? 5000) * 3));
//                     var staleThreshold = TimeSpan.FromMilliseconds(staleThresholdMs);
//
//                     if (heartbeatAge > staleThreshold || successAge > staleThreshold)
//                     {
//                         var strikes = Interlocked.Increment(ref _watchdogStrikes);
//
//                         if (_config?.enable_monitor_log_output ?? true)
//                         {
//                             TkLog.Warn(
//                                 $"Watchdog stale detected. heartbeatAge={heartbeatAge.TotalSeconds:0.0}s, " +
//                                 $"successAge={successAge.TotalSeconds:0.0}s, strike={strikes}/{Math.Max(1, wd.strike_threshold)}");
//                         }
//
//                         if (strikes >= Math.Max(1, wd.strike_threshold))
//                         {
//                             TriggerFailFast(
//                                 $"Watchdog triggered. heartbeatAge={heartbeatAge}, successAge={successAge}. " +
//                                 "Process will terminate for service recovery.");
//                         }
//                     }
//                     else
//                     {
//                         Interlocked.Exchange(ref _watchdogStrikes, 0);
//                     }
//                 }
//                 catch (Exception ex)
//                 {
//                     TkLog.Error($"Watchdog loop exception: {ex}");
//                 }
//             }
//         }
//
//         private void TriggerFailFast(string reason)
//         {
//             try
//             {
//                 TkLog.Fatal(reason);
//             }
//             catch
//             {
//             }
//
//             try
//             {
//                 _snapshotStore?.Dispose();
//             }
//             catch
//             {
//             }
//
//             Environment.FailFast(reason);
//         }
//
//         private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             if (cfg == null)
//                 return;
//
//             bool anyEnabled =
//                 cfg.enable_cpu_usage ||
//                 cfg.enable_physical_memory ||
//                 cfg.enable_virtual_memory ||
//                 cfg.enable_cpu_temperature ||
//                 cfg.enable_motherboard_temperature ||
//                 cfg.enable_nvidia_temperature ||
//                 cfg.enable_nvidia_vram ||
//                 cfg.enable_disk_io_speed ||
//                 cfg.enable_network_reachability_monitor ||
//                 cfg.enable_process_monitor;
//
//             if (!anyEnabled)
//                 return;
//
//             var metricText = BuildMetricText(s, cfg);
//             var pingText = BuildPingText(s, cfg);
//             var processText = BuildProcessText(s, cfg);
//             var missingText = BuildMissingText(s, cfg);
//             var hasMissing = !string.IsNullOrWhiteSpace(missingText);
//             var diskJson = BuildDiskJson(s, cfg);
//             var pingJson = BuildPingJson(s, cfg);
//             var processJson = BuildProcessJson(s, cfg);
//
//             SnapshotSqliteStore store;
//             lock (_storeLock)
//             {
//                 store = _snapshotStore;
//             }
//
//             if (cfg.enable_sqlite_output && store != null)
//             {
//                 store.InsertSnapshot(
//                     s.Timestamp,
//                     cfg.interval_ms,
//                     s,
//                     metricText,
//                     diskJson,
//                     pingJson,
//                     processJson,
//                     hasMissing,
//                     missingText);
//             }
//
//             if (cfg.enable_monitor_log_output)
//             {
//                 if (!string.IsNullOrWhiteSpace(metricText))
//                     TkLog.Info(metricText, "metric");
//
//                 if (!string.IsNullOrWhiteSpace(pingText))
//                     TkLog.Info(pingText, "ping");
//
//                 if (!string.IsNullOrWhiteSpace(processText))
//                     TkLog.Info(processText, "process");
//
//                 if (hasMissing && Interlocked.CompareExchange(ref _warnOnce, 1, 0) == 0)
//                 {
//                     TkLog.Warn("Some requested metrics are unavailable on this machine. Null values are preserved; no fallback values are fabricated.");
//                 }
//             }
//         }
//
//         private static string BuildDiskText(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             if (!cfg.enable_disk_io_speed)
//                 return null;
//
//             if (s.DiskIoReadings == null || s.DiskIoReadings.Count == 0)
//                 return "DISK=N/A";
//
//             return string.Join("; ",
//                 s.DiskIoReadings.Select(d =>
//                     $"{d.Name}:R={FmtSpeed(d.ReadMBps)} W={FmtSpeed(d.WriteMBps)}"));
//         }
//
//         private static string BuildDiskJson(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             if (!cfg.enable_disk_io_speed)
//                 return null;
//
//             if (s.DiskIoReadings == null || s.DiskIoReadings.Count == 0)
//                 return "[]";
//
//             var payload = s.DiskIoReadings.Select(d => new
//             {
//                 name = d.Name,
//                 read_mbps = d.ReadMBps,
//                 write_mbps = d.WriteMBps
//             });
//
//             return JsonConvert.SerializeObject(payload, Formatting.None);
//         }
//
//         private static string BuildPingJson(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             if (!cfg.enable_network_reachability_monitor)
//                 return null;
//
//             if (s.NetworkReachabilityReadings == null || s.NetworkReachabilityReadings.Count == 0)
//                 return "[]";
//
//             var payload = s.NetworkReachabilityReadings.Select(n => new
//             {
//                 target = n.Target,
//                 is_reachable = n.IsReachable,
//                 roundtrip_ms = n.RoundTripTimeMs,
//                 status = n.Status
//             });
//
//             return JsonConvert.SerializeObject(payload, Formatting.None);
//         }
//
//         private static string BuildProcessJson(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             if (!cfg.enable_process_monitor)
//                 return null;
//
//             if (s.ProcessUsages == null || s.ProcessUsages.Count == 0)
//                 return "[]";
//
//             var payload = s.ProcessUsages.Select(p => new
//             {
//                 process_name = p.ProcessName,
//                 display_name = p.DisplayName,
//                 is_running = p.IsRunning,
//                 instance_count = p.InstanceCount,
//                 pids = p.Pids,
//                 cpu_usage_percent = p.CpuUsagePercent,
//                 working_set_mb = p.WorkingSetMB,
//                 // working_set_bytes = p.WorkingSetBytes
//             });
//
//             return JsonConvert.SerializeObject(payload, Formatting.None);
//         }
//
//         private static string BuildMetricText(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             var metricParts = new System.Collections.Generic.List<string>();
//
//             if (cfg.enable_cpu_usage)
//                 metricParts.Add($"CPU={FmtPct(s.CpuUsagePercent)}");
//
//             if (cfg.enable_cpu_temperature)
//                 metricParts.Add($"CPU_T={FmtTemp(s.SelectedCpuTemperatureC)}");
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
//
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
//             return metricParts.Count > 0 ? string.Join(" | ", metricParts) : null;
//         }
//
//         private static string BuildPingText(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             if (!cfg.enable_network_reachability_monitor)
//                 return null;
//
//             if (s.NetworkReachabilityReadings.Count == 0)
//                 return "PING=N/A";
//
//             var pings = string.Join("; ",
//                 s.NetworkReachabilityReadings.Select(n =>
//                     n.IsReachable
//                         ? $"{n.Target}:OK:{(n.RoundTripTimeMs.HasValue ? n.RoundTripTimeMs.Value.ToString(CultureInfo.InvariantCulture) + "ms" : "NA")}"
//                         : $"{n.Target}:DOWN:{n.Status}"));
//
//             return $"PING=[{pings}]";
//         }
//
//         private static string BuildProcessText(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             if (!cfg.enable_process_monitor)
//                 return null;
//
//             if (s.ProcessUsages.Count == 0)
//                 return "PROC=N/A";
//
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
//             return $"PROC=[{procs}]";
//         }
//
//         private static string BuildMissingText(MonitorSnapshot s, MonitorConfig cfg)
//         {
//             var missing = new System.Collections.Generic.List<string>();
//
//             if (cfg.enable_cpu_usage && !s.CpuUsagePercent.HasValue)
//                 missing.Add("CPU_LOAD");
//
//             if (cfg.enable_cpu_temperature && !s.SelectedCpuTemperatureC.HasValue)
//                 missing.Add("CPU_TEMP");
//
//             if (cfg.enable_physical_memory && !s.PhysicalMemoryUsagePercent.HasValue)
//                 missing.Add("PMEM");
//
//             if (cfg.enable_virtual_memory && !s.VirtualMemoryUsagePercent.HasValue)
//                 missing.Add("VMEM");
//
//             if (cfg.enable_motherboard_temperature && !s.MotherboardTemperatureC.HasValue)
//                 missing.Add("MB_T");
//
//             if (cfg.enable_nvidia_temperature && !s.NvidiaTemperatureC.HasValue)
//                 missing.Add("NVIDIA_T");
//
//             if (cfg.enable_nvidia_vram && !s.NvidiaVramUsagePercent.HasValue)
//                 missing.Add("NVIDIA_VRAM");
//
//             if (cfg.enable_disk_io_speed && s.DiskIoReadings.Count == 0)
//                 missing.Add("DISK_IO");
//
//             if (cfg.enable_network_reachability_monitor && s.NetworkReachabilityReadings.Count == 0)
//                 missing.Add("PING");
//
//             if (cfg.enable_process_monitor && s.ProcessUsages.Count == 0)
//                 missing.Add("PROC");
//
//             return missing.Count > 0 ? string.Join(",", missing) : null;
//         }
//
//         private static string FmtPct(double? value)
//         {
//             return value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "%" : "N/A";
//         }
//
//         private static string FmtTemp(double? value)
//         {
//             return value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "C" : "N/A";
//         }
//
//         private static string FmtSpeed(double? value)
//         {
//             return value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "MB/s" : "N/A";
//         }
//
//         private static string FmtMem(double? percent, double? usedGB, double? totalGB)
//         {
//             if (!percent.HasValue || !usedGB.HasValue || !totalGB.HasValue)
//                 return "N/A";
//
//             return $"{percent.Value:0.##}% ({usedGB.Value:0.##}/{totalGB.Value:0.##}GB)";
//         }
//
//         private static string FmtProcMem(double? mb)
//         {
//             return mb.HasValue ? mb.Value.ToString("0.##", CultureInfo.InvariantCulture) + "MB" : "N/A";
//         }
//
//         private void MarkHeartbeat()
//         {
//             Interlocked.Exchange(ref _lastHeartbeatTicksUtc, DateTime.UtcNow.Ticks);
//         }
//
//         private void MarkSuccessfulSnapshot()
//         {
//             Interlocked.Exchange(ref _lastSuccessfulSnapshotTicksUtc, DateTime.UtcNow.Ticks);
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
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using static HardwareMonitorService.Providers.NvidiaHardwareProvider;

namespace HardwareMonitorService.Core
{
    /// <summary>按配置调度硬件采样、快照输出、数据清理和健康检查。</summary>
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
        // private readonly NvidiaTemperatureProvider _nvidiaTemperatureProvider = new NvidiaTemperatureProvider();
        // private readonly NvidiaVramProvider _nvidiaVramProvider = new NvidiaVramProvider();
        private readonly NvidiaHardwareProvider _nvidiaHardwareProvider = new NvidiaHardwareProvider();
        private readonly ProcessMonitorProvider _processMonitorProvider = new ProcessMonitorProvider();

        private readonly object _motherboardLock = new object();
        private readonly object _storeLock = new object();

        private MotherboardTemperatureProvider _motherboardProvider;
        private SnapshotSqliteStore _snapshotStore;
        private string _sqliteDatabasePath;

        private Thread _workerThread;
        private Thread _watchdogThread;
        private Thread _retentionThread;

        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);

        private volatile MonitorConfig _config = new MonitorConfig();

        private int _warnOnce;
        private int _maintenanceRunning;

        private long _lastHeartbeatTicksUtc = DateTime.UtcNow.Ticks;
        private long _lastSuccessfulSnapshotTicksUtc = DateTime.UtcNow.Ticks;
        private int _consecutiveFailures;
        private int _watchdogStrikes;

        /// <summary>根据程序所在目录确定监控配置路径并创建配置管理器。</summary>
        public HardwareMonitorWorker()
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _configPath = Path.Combine(_baseDir, "conf", "HMS.config.json");
            _configManager = new ConfigManager(_configPath);
        }

        /// <summary>加载并监听配置，初始化采集器并启动采样及相关后台线程。</summary>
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
            // _nvidiaTemperatureProvider.Initialize();
            // _nvidiaVramProvider.Initialize();
            _nvidiaHardwareProvider.Initialize();
            _processMonitorProvider.Initialize();

            RebuildMotherboardProvider(_config.motherboard_temperature);
            RebuildSnapshotStore(_config.sqlite_output);

            if (_config.sqlite_output?.cleanup_on_startup ?? true)
            {
                QueueRetentionCleanup(startupMode: true);
            }

            StartRetentionThreadIfNeeded();

            _workerThread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "HardwareMonitorWorker"
            };
            _workerThread.Start();

            if ((_config.watchdog?.enabled ?? true))
            {
                _watchdogThread = new Thread(WatchdogLoop)
                {
                    IsBackground = true,
                    Name = "HardwareMonitorWatchdog"
                };
                _watchdogThread.Start();
            }

            TkLog.Info("HardwareMonitorWorker started.");
        }

        /// <summary>通知后台线程退出，等待线程结束并释放采集和存储资源。</summary>
        public void Stop()
        {
            try
            {
                _stopEvent.Set();

                if (_workerThread != null && _workerThread.IsAlive)
                    _workerThread.Join(TimeSpan.FromSeconds(5));

                if (_watchdogThread != null && _watchdogThread.IsAlive)
                    _watchdogThread.Join(TimeSpan.FromSeconds(3));

                if (_retentionThread != null && _retentionThread.IsAlive)
                    _retentionThread.Join(TimeSpan.FromSeconds(3));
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
                // _nvidiaTemperatureProvider.Dispose();
                // _nvidiaVramProvider.Dispose();
                _nvidiaHardwareProvider.Dispose();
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
                    _sqliteDatabasePath = null;
                }

                _stopEvent.Reset();
                _workerThread = null;
                _watchdogThread = null;
                _retentionThread = null;
            }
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

                _motherboardProvider = new MotherboardTemperatureProvider(
                    config ?? new MotherboardTemperatureConfig());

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
                        _sqliteDatabasePath = null;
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
        }

        private void RetentionLoop()
        {
            while (true)
            {
                if (_stopEvent.WaitOne(TimeSpan.FromSeconds(1)))
                    break;

                try
                {
                    var cfg = _config?.sqlite_output ?? new SqliteOutputConfig();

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

                    RunRetentionCleanupCore(vacuumAfterCleanupOverride: cfg.vacuum_after_cleanup);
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
                nowLocal.Year,
                nowLocal.Month,
                nowLocal.Day,
                hour,
                minute,
                0,
                DateTimeKind.Local);

            if (nowLocal <= todayRun)
                return todayRun;

            return todayRun.AddDays(1);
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
                        RunRetentionCleanupCore(vacuumAfterCleanupOverride: startupMode ? false : sqliteCfg.vacuum_after_cleanup);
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

        private void RunRetentionCleanupCore(bool vacuumAfterCleanupOverride)
        {
            if (Interlocked.CompareExchange(ref _maintenanceRunning, 1, 0) != 0)
                return;

            try
            {
                if (_config?.enable_monitor_log_output ?? true)
                    TkLog.Info("正在执行过期监控信息清理。");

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

                using (var maintenanceStore = new SqliteRetentionMaintenance(dbPath))
                {
                    if (!maintenanceStore.DatabaseExists())
                        return;

                    RetentionCleanupResult result;
                    try
                    {
                        result = maintenanceStore.CleanupRetention(
                            cutoffUtc,
                            Math.Max(100, cfg.cleanup_batch_size),
                            vacuumAfterCleanupOverride,
                            cfg.vacuum_pages_per_cycle);
                    }
                    catch (System.Data.SQLite.SQLiteException ex) when (SqliteRetentionMaintenance.IsCorrupt(ex))
                    {
                        TkLog.Warn($"SQLite 历史清理发现损坏页，尝试重建保留范围内的快照。cutoffUtc={cutoffUtc:O}, {ex.Message}");
                        lock (_storeLock)
                        {
                            if (_snapshotStore == null || _stopEvent.WaitOne(0))
                                throw;

                            _snapshotStore.RecoverRetention(maintenanceStore, cutoffUtc);
                        }
                        TkLog.Info($"SQLite 历史库重建校验通过，过期监控信息清理完成。cutoffUtc={cutoffUtc:O}");
                        return;
                    }

                    if (_config?.enable_monitor_log_output ?? true)
                    {
                        TkLog.Info(
                            $"过期监控信息清理完成。SQLite retention cleanup finished. cutoffUtc={cutoffUtc:O}, " +
                            $"deletedMetric={result.MetricDeletedRows}, deletedPing={result.PingDeletedRows}, " +
                            $"deletedProcess={result.ProcessDeletedRows}, vacuum={result.VacuumExecuted}");
                    }
                }
            }
            catch (Exception ex)
            {
                TkLog.Error($"Retention cleanup failed: {ex}");
            }
            finally
            {
                Interlocked.Exchange(ref _maintenanceRunning, 0);
            }
        }

        // private void Loop()
        // {
        //     while (true)
        //     {
        //         try
        //         {
        //             TouchHeartbeat();
        //
        //             var cfg = _config ?? new MonitorConfig();
        //             var snapshot = new MonitorSnapshot
        //             {
        //                 Timestamp = DateTime.Now
        //             };
        //
        //             TimedStep("cpu_usage", () =>
        //             {
        //                 if (cfg.enable_cpu_usage)
        //                     snapshot.CpuUsagePercent = _cpuUsageProvider.ReadCpuUsagePercent();
        //             });
        //
        //             TimedStep("memory", () =>
        //             {
        //                 if (cfg.enable_physical_memory || cfg.enable_virtual_memory)
        //                 {
        //                     var mem = _memoryUsageProvider.ReadCurrent();
        //
        //                     if (cfg.enable_physical_memory)
        //                     {
        //                         snapshot.PhysicalMemoryUsagePercent = mem.PhysicalUsagePercent;
        //                         snapshot.PhysicalMemoryUsedGB = mem.PhysicalUsedGB;
        //                         snapshot.PhysicalMemoryTotalGB = mem.PhysicalTotalGB;
        //                     }
        //
        //                     if (cfg.enable_virtual_memory)
        //                     {
        //                         snapshot.VirtualMemoryUsagePercent = mem.VirtualUsagePercent;
        //                         snapshot.VirtualMemoryUsedGB = mem.VirtualUsedGB;
        //                         snapshot.VirtualMemoryTotalGB = mem.VirtualTotalGB;
        //                     }
        //                 }
        //             });
        //
        //             TimedStep("cpu_temperature", () =>
        //             {
        //                 if (cfg.enable_cpu_temperature)
        //                 {
        //                     var cpu = _cpuTemperatureProvider.ReadCurrent();
        //                     snapshot.CpuPackageTemperatureC = cpu.PackageC;
        //                     snapshot.CpuCoreMaxTemperatureC = cpu.CoreMaxC;
        //                 }
        //             });
        //
        //             TimedStep("motherboard_temperature", () =>
        //             {
        //                 if (cfg.enable_motherboard_temperature)
        //                 {
        //                     MotherboardTemperatureProvider mbProvider;
        //                     lock (_motherboardLock)
        //                     {
        //                         mbProvider = _motherboardProvider;
        //                     }
        //
        //                     // snapshot.MotherboardTemperatureC = mbProvider?.ReadTemperatureC();
        //                     string[] preferredZones = cfg.motherboard_temperature.preferred_thermal_zone_names;
        //                     string preferredNamesArg = preferredZones != null && preferredZones.Length > 0
        //                         ? string.Join("|", preferredZones)
        //                         : string.Empty;
        //                     // snapshot.MotherboardTemperatureC = mbProvider?.GetMotherboardTemperature(preferredNamesArg);
        //                     snapshot.MotherboardTemperatureC = mbProvider?.ReadTemperatureC();
        //                 }
        //             });
        //
        //             // TimedStep("nvidia_temperature", () =>
        //             // {
        //             //     if (cfg.enable_nvidia_temperature)
        //             //         snapshot.NvidiaTemperatureC = _nvidiaTemperatureProvider.ReadTemperatureC();
        //             // });
        //             //
        //             // TimedStep("nvidia_vram", () =>
        //             // {
        //             //     if (cfg.enable_nvidia_vram)
        //             //     {
        //             //         var vram = _nvidiaVramProvider.ReadCurrent();
        //             //         snapshot.NvidiaVramUsagePercent = vram.UsagePercent;
        //             //         snapshot.NvidiaVramUsedGB = vram.UsedGB;
        //             //         snapshot.NvidiaVramTotalGB = vram.TotalGB;
        //             //     }
        //             // });
        //             TimedStep("nvidia_hardware", () =>
        //             {
        //                 if (cfg.enable_nvidia_temperature || cfg.enable_nvidia_vram)
        //                 {
        //                     // var nvidia = _nvidiaHardwareProvider.ReadCurrent();
        //                     //
        //                     // if (cfg.enable_nvidia_temperature)
        //                     //     snapshot.NvidiaTemperatureC = nvidia.TemperatureC;
        //                     //
        //                     // if (cfg.enable_nvidia_vram)
        //                     // {
        //                     //     snapshot.NvidiaVramUsagePercent = nvidia.VramUsagePercent;
        //                     //     snapshot.NvidiaVramUsedGB = nvidia.VramUsedGB;
        //                     //     snapshot.NvidiaVramTotalGB = nvidia.VramTotalGB;
        //                     // }
        //                     // 1. 获取最新全量 NVIDIA 显卡数据
        //                     var nvidiaList = _nvidiaHardwareProvider.ReadCurrent();
        //
        //                     // 2. 清空上一次的快照缓存（防止列表数据无限追加导致内存泄漏）
        //                     snapshot.NvidiaHardwareReadings.Clear();
        //
        //                     if (nvidiaList != null && nvidiaList.Count > 0)
        //                     {
        //                         snapshot.NvidiaTemperatureC = nvidiaList[0].TemperatureC;
        //                         snapshot.NvidiaVramUsagePercent = nvidiaList[0].VramUsagePercent;
        //                         snapshot.NvidiaVramUsedGB = nvidiaList[0].VramUsedGB;
        //                         snapshot.NvidiaVramTotalGB = nvidiaList[0].VramTotalGB;
        //
        //                         // 3. 将所有检测到的显卡读取数据完整填充进快照列表
        //                         snapshot.NvidiaHardwareReadings.AddRange(nvidiaList);
        //
        //                         // 【可选优化】为了保持向上兼容或方便单卡逻辑直接读取，你也可以顺便保留单体字段赋值
        //                         // 比如默认把主卡（GPU 0）的数据或者聚合数据挂在外面，不冲突：
        //                         if (cfg.enable_nvidia_temperature)
        //                         {
        //                             snapshot.NvidiaTemperatureC = nvidiaList.Max(g => g.TemperatureC);
        //                         }
        //
        //                         if (cfg.enable_nvidia_vram)
        //                         {
        //                             var primaryGpu = nvidiaList[0];
        //                             snapshot.NvidiaVramUsagePercent = primaryGpu.VramUsagePercent;
        //                             snapshot.NvidiaVramUsedGB = primaryGpu.VramUsedGB;
        //                             snapshot.NvidiaVramTotalGB = primaryGpu.VramTotalGB;
        //                         }
        //                     }
        //                     else
        //                     {
        //                         // 如果未检测到显卡，单体老字段也进行重置兜底
        //                         if (cfg.enable_nvidia_temperature) snapshot.NvidiaTemperatureC = null;
        //                         if (cfg.enable_nvidia_vram)
        //                         {
        //                             snapshot.NvidiaVramUsagePercent = null;
        //                             snapshot.NvidiaVramUsedGB = null;
        //                             snapshot.NvidiaVramTotalGB = null;
        //                         }
        //                     }
        //                 }
        //             });
        //
        //             TimedStep("disk_io", () =>
        //             {
        //                 if (cfg.enable_disk_io_speed)
        //                     snapshot.DiskIoReadings.AddRange(_diskIoProvider.ReadCurrent());
        //             });
        //
        //             TimedStep("network_reachability", () =>
        //             {
        //                 if (cfg.enable_network_reachability_monitor)
        //                 {
        //                     var netCfg = cfg.network_reachability ?? new NetworkReachabilityConfig();
        //                     snapshot.NetworkReachabilityReadings.AddRange(
        //                         _networkReachabilityProvider.ReadCurrent(
        //                             netCfg.targets,
        //                             Math.Max(100, netCfg.ping_timeout_ms)));
        //                 }
        //             });
        //
        //             TimedStep("process_monitor", () =>
        //             {
        //                 if (cfg.enable_process_monitor)
        //                 {
        //                     var procCfg = cfg.process_monitor ?? new ProcessMonitorConfig();
        //                     snapshot.ProcessUsages.AddRange(
        //                         _processMonitorProvider.ReadCurrent(procCfg.targets));
        //                 }
        //             });
        //
        //             TimedStep("log_snapshot", () =>
        //             {
        //                 LogSnapshot(snapshot, cfg);
        //             });
        //
        //             Interlocked.Exchange(ref _consecutiveFailures, 0);
        //             MarkSuccessfulSnapshot();
        //         }
        //         catch (Exception ex)
        //         {
        //             var failures = Interlocked.Increment(ref _consecutiveFailures);
        //             TkLog.Error($"Monitor loop exception: {ex}");
        //
        //             var wd = _config?.watchdog ?? new WatchdogConfig();
        //             if (failures >= Math.Max(1, wd.consecutive_failure_threshold))
        //                 TriggerFailFast($"Consecutive snapshot failures reached {failures}. Process will terminate for service recovery.");
        //         }
        //
        //         var intervalMs = Math.Max(1000, (_config?.interval_ms ?? 5000));
        //         if (_stopEvent.WaitOne(intervalMs))
        //             break;
        //     }
        // }

        private void Loop()
        {
            while (true)
            {
                TimedStep("loop", () =>
                {
                    try
                    {
                        TouchHeartbeat();

                        var cfg = _config ?? new MonitorConfig();
                        var snapshot = new MonitorSnapshot
                        {
                            Timestamp = DateTime.Now
                        };

                        // [并行优化] 先准备本轮的局部结果容器，避免多线程同时写 snapshot
                        double? cpuUsagePercent = null;

                        double? physicalMemoryUsagePercent = null;
                        double? physicalMemoryUsedGB = null;
                        double? physicalMemoryTotalGB = null;
                        double? virtualMemoryUsagePercent = null;
                        double? virtualMemoryUsedGB = null;
                        double? virtualMemoryTotalGB = null;

                        double? cpuPackageTemperatureC = null;
                        double? cpuCoreMaxTemperatureC = null;

                        double? motherboardTemperatureC = null;

                        double? nvidiaTemperatureC = null;
                        double? nvidiaVramUsagePercent = null;
                        double? nvidiaVramUsedGB = null;
                        double? nvidiaVramTotalGB = null;
                        List<NvidiaHardwareReading> nvidiaReadings = new List<NvidiaHardwareReading>();

                        List<DiskIoReading> diskReadings = new List<DiskIoReading>();
                        List<NetworkReachabilityReading> networkReadings = new List<NetworkReachabilityReading>();
                        List<ProcessUsageReading> processReadings = new List<ProcessUsageReading>();

                        // [并行优化] 各 provider 独立采集
                        var tasks = new List<System.Threading.Tasks.Task>();

                        if (cfg.enable_cpu_usage)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    cpuUsagePercent = _cpuUsageProvider.ReadCpuUsagePercent();
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"cpu_usage failed: {ex}");
                                }
                            }));
                        }

                        if (cfg.enable_physical_memory || cfg.enable_virtual_memory)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    var mem = _memoryUsageProvider.ReadCurrent();

                                    if (cfg.enable_physical_memory)
                                    {
                                        physicalMemoryUsagePercent = mem.PhysicalUsagePercent;
                                        physicalMemoryUsedGB = mem.PhysicalUsedGB;
                                        physicalMemoryTotalGB = mem.PhysicalTotalGB;
                                    }

                                    if (cfg.enable_virtual_memory)
                                    {
                                        virtualMemoryUsagePercent = mem.VirtualUsagePercent;
                                        virtualMemoryUsedGB = mem.VirtualUsedGB;
                                        virtualMemoryTotalGB = mem.VirtualTotalGB;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"memory failed: {ex}");
                                }
                            }));
                        }

                        if (cfg.enable_cpu_temperature)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    var cpu = _cpuTemperatureProvider.ReadCurrent();
                                    cpuPackageTemperatureC = cpu.PackageC;
                                    cpuCoreMaxTemperatureC = cpu.CoreMaxC;
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"cpu_temperature failed: {ex}");
                                }
                            }));
                        }

                        if (cfg.enable_motherboard_temperature)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    MotherboardTemperatureProvider mbProvider;
                                    lock (_motherboardLock)
                                    {
                                        mbProvider = _motherboardProvider;
                                    }

                                    motherboardTemperatureC = mbProvider?.ReadTemperatureC();
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"motherboard_temperature failed: {ex}");
                                }
                            }));
                        }

                        if (cfg.enable_nvidia_temperature || cfg.enable_nvidia_vram)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    var nvidiaList = _nvidiaHardwareProvider.ReadCurrent();
                                    if (nvidiaList != null && nvidiaList.Count > 0)
                                    {
                                        nvidiaReadings = nvidiaList.ToList();

                                        if (cfg.enable_nvidia_temperature)
                                            nvidiaTemperatureC = nvidiaList.Max(g => g.TemperatureC);

                                        if (cfg.enable_nvidia_vram)
                                        {
                                            var primaryGpu = nvidiaList[0];
                                            nvidiaVramUsagePercent = primaryGpu.VramUsagePercent;
                                            nvidiaVramUsedGB = primaryGpu.VramUsedGB;
                                            nvidiaVramTotalGB = primaryGpu.VramTotalGB;
                                        }
                                    }
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"nvidia_hardware failed: {ex}");
                                }
                            }));
                        }

                        if (cfg.enable_disk_io_speed)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    diskReadings = _diskIoProvider.ReadCurrent()?.ToList() ?? new List<DiskIoReading>();
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"disk_io failed: {ex}");
                                }
                            }));
                        }

                        if (cfg.enable_network_reachability_monitor)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    var netCfg = cfg.network_reachability ?? new NetworkReachabilityConfig();
                                    networkReadings = _networkReachabilityProvider.ReadCurrent(
                                            netCfg.targets,
                                            Math.Max(100, netCfg.ping_timeout_ms))
                                        ?.ToList() ?? new List<NetworkReachabilityReading>();
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"network_reachability failed: {ex}");
                                }
                            }));
                        }

                        if (cfg.enable_process_monitor)
                        {
                            tasks.Add(System.Threading.Tasks.Task.Run(() =>
                            {
                                try
                                {
                                    var procCfg = cfg.process_monitor ?? new ProcessMonitorConfig();
                                    processReadings = _processMonitorProvider.ReadCurrent(procCfg.targets)
                                        ?.ToList() ?? new List<ProcessUsageReading>();
                                }
                                catch (Exception ex)
                                {
                                    TkLog.Error($"process_monitor failed: {ex}");
                                }
                            }));
                        }

                        // [并行优化] 等待全部 provider 完成
                        if (tasks.Count > 0)
                        {
                            System.Threading.Tasks.Task.WaitAll(tasks.ToArray());
                        }

                        // [汇总] 把并行采集结果写回 snapshot
                        snapshot.CpuUsagePercent = cpuUsagePercent;

                        snapshot.PhysicalMemoryUsagePercent = physicalMemoryUsagePercent;
                        snapshot.PhysicalMemoryUsedGB = physicalMemoryUsedGB;
                        snapshot.PhysicalMemoryTotalGB = physicalMemoryTotalGB;

                        snapshot.VirtualMemoryUsagePercent = virtualMemoryUsagePercent;
                        snapshot.VirtualMemoryUsedGB = virtualMemoryUsedGB;
                        snapshot.VirtualMemoryTotalGB = virtualMemoryTotalGB;

                        snapshot.CpuPackageTemperatureC = cpuPackageTemperatureC;
                        snapshot.CpuCoreMaxTemperatureC = cpuCoreMaxTemperatureC;

                        snapshot.MotherboardTemperatureC = motherboardTemperatureC;

                        snapshot.NvidiaTemperatureC = nvidiaTemperatureC;
                        snapshot.NvidiaVramUsagePercent = nvidiaVramUsagePercent;
                        snapshot.NvidiaVramUsedGB = nvidiaVramUsedGB;
                        snapshot.NvidiaVramTotalGB = nvidiaVramTotalGB;

                        snapshot.NvidiaHardwareReadings.Clear();
                        snapshot.NvidiaHardwareReadings.AddRange(nvidiaReadings);

                        snapshot.DiskIoReadings.Clear();
                        snapshot.DiskIoReadings.AddRange(diskReadings);

                        snapshot.NetworkReachabilityReadings.Clear();
                        snapshot.NetworkReachabilityReadings.AddRange(networkReadings);

                        snapshot.ProcessUsages.Clear();
                        snapshot.ProcessUsages.AddRange(processReadings);

                        // [统一输出] 全部完成后再写日志/数据库
                        TimedStep("log_snapshot", () =>
                        {
                            LogSnapshot(snapshot, cfg);
                        });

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
                });
                

                var intervalMs = Math.Max(1000, (_config?.interval_ms ?? 5000));
                if (_stopEvent.WaitOne(intervalMs))
                    break;

                GC.Collect();
            }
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

                    if (Interlocked.CompareExchange(ref _maintenanceRunning, 0, 0) == 1)
                        continue;

                    if (_workerThread == null || !_workerThread.IsAlive)
                        TriggerFailFast("Worker thread is not alive. Process will terminate for service recovery.");

                    var now = DateTime.UtcNow;
                    var heartbeatAge = now - new DateTime(Interlocked.Read(ref _lastHeartbeatTicksUtc), DateTimeKind.Utc);
                    var successAge = now - new DateTime(Interlocked.Read(ref _lastSuccessfulSnapshotTicksUtc), DateTimeKind.Utc);

                    var intervalBase = Math.Max(1000, _config?.interval_ms ?? 5000);
                    var staleThresholdMs = Math.Max(wd.stale_threshold_ms, intervalBase * 12);
                    var staleThreshold = TimeSpan.FromMilliseconds(staleThresholdMs);

                    if (heartbeatAge > staleThreshold || successAge > staleThreshold)
                    {
                        var strikes = Interlocked.Increment(ref _watchdogStrikes);

                        TkLog.Warn(
                            $"Watchdog stale detected. heartbeatAge={heartbeatAge.TotalSeconds:0.0}s, " +
                            $"successAge={successAge.TotalSeconds:0.0}s, strike={strikes}/{Math.Max(1, wd.strike_threshold)}");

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

        private void TouchHeartbeat()
        {
            Interlocked.Exchange(ref _lastHeartbeatTicksUtc, DateTime.UtcNow.Ticks);
        }

        private void MarkSuccessfulSnapshot()
        {
            Interlocked.Exchange(ref _lastSuccessfulSnapshotTicksUtc, DateTime.UtcNow.Ticks);
        }

        private void TimedStep(string stepName, Action action)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                action();
            }
            finally
            {
                sw.Stop();

                if ((_config?.enable_monitor_log_output ?? true) && sw.ElapsedMilliseconds >= 5000)
                {
                    TkLog.Warn($"{stepName} took {sw.ElapsedMilliseconds} ms");
                }

                TouchHeartbeat();
            }
        }

        private T TimedStep<T>(string stepName, Func<T> func)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                return func();
            }
            finally
            {
                sw.Stop();

                if ((_config?.enable_monitor_log_output ?? true) && sw.ElapsedMilliseconds >= 1000)
                {
                    TkLog.Warn($"{stepName} took {sw.ElapsedMilliseconds} ms");
                }

                TouchHeartbeat();
            }
        }

        // private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
        // {
        //     if (cfg == null)
        //         return;
        //
        //     bool anyEnabled =
        //         cfg.enable_cpu_usage ||
        //         cfg.enable_physical_memory ||
        //         cfg.enable_virtual_memory ||
        //         cfg.enable_cpu_temperature ||
        //         cfg.enable_motherboard_temperature ||
        //         cfg.enable_nvidia_temperature ||
        //         cfg.enable_nvidia_vram ||
        //         cfg.enable_disk_io_speed ||
        //         cfg.enable_network_reachability_monitor ||
        //         cfg.enable_process_monitor;
        //
        //     if (!anyEnabled)
        //         return;
        //
        //     var metricText = BuildMetricText(s, cfg);
        //     var nvidiaJson = BuildNvidiaHardwareJson(s, cfg);
        //     var diskJson = BuildDiskJson(s, cfg);
        //     var pingJson = BuildPingJson(s, cfg);
        //     var processJson = BuildProcessJson(s, cfg);
        //     var pingText = BuildPingText(s, cfg);
        //     var processText = BuildProcessText(s, cfg);
        //     var missingText = BuildMissingText(s, cfg);
        //     var hasMissing = !string.IsNullOrWhiteSpace(missingText);
        //
        //     SnapshotSqliteStore store;
        //     lock (_storeLock)
        //     {
        //         store = _snapshotStore;
        //     }
        //
        //     if (cfg.enable_sqlite_output && store != null)
        //     {
        //         store.InsertSnapshot(
        //             s.Timestamp,
        //             cfg.interval_ms,
        //             s,
        //             metricText,
        //             diskJson,
        //             nvidiaJson,
        //             pingJson,
        //             processJson,
        //             hasMissing,
        //             missingText);
        //     }
        //
        //     if (cfg.enable_monitor_log_output)
        //     {
        //         if (!string.IsNullOrWhiteSpace(metricText))
        //             TkLog.Info(metricText, "metric");
        //
        //         if (!string.IsNullOrWhiteSpace(pingText))
        //             TkLog.Info(pingText, "ping");
        //
        //         if (!string.IsNullOrWhiteSpace(processText))
        //             TkLog.Info(processText, "process");
        //
        //         if (hasMissing && Interlocked.CompareExchange(ref _warnOnce, 1, 0) == 0)
        //         {
        //             TkLog.Warn("Some requested metrics are unavailable on this machine. Null values are preserved; no fallback values are fabricated.");
        //         }
        //     }
        // }

        private void LogSnapshot(MonitorSnapshot s, MonitorConfig cfg)
        {
            if (cfg == null)
                return;

            bool writeDb = cfg.enable_sqlite_output && _snapshotStore != null;
            bool writeLog = cfg.enable_monitor_log_output;

            // [关键优化] 两种输出都关掉时，不要再做任何序列化/拼接
            if (!writeDb && !writeLog)
                return;

            string metricText = null;
            string nvidiaJson = null;
            string diskJson = null;
            string pingJson = null;
            string processJson = null;
            string pingText = null;
            string processText = null;
            string missingText = null;
            bool hasMissing = false;

            // [关键优化] 日志关闭时，不构造日志文本
            if (writeLog)
            {
                metricText = BuildMetricText(s, cfg);
                pingText = BuildPingText(s, cfg);
                processText = BuildProcessText(s, cfg);
                missingText = BuildMissingText(s, cfg);
                hasMissing = !string.IsNullOrWhiteSpace(missingText);
            }

            // [关键优化] 只有写库时才构造 JSON
            if (writeDb)
            {
                nvidiaJson = BuildNvidiaHardwareJson(s, cfg);
                diskJson = BuildDiskJson(s, cfg);
                pingJson = BuildPingJson(s, cfg);
                processJson = BuildProcessJson(s, cfg);
            }

            if (writeDb)
            {
                _snapshotStore.InsertSnapshot(
                    s.Timestamp,
                    cfg.interval_ms,
                    s,
                    metricText,
                    diskJson,
                    nvidiaJson,
                    pingJson,
                    processJson,
                    hasMissing,
                    missingText);
            }

            if (writeLog)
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
        private static string BuildNvidiaHardwareJson(MonitorSnapshot s, MonitorConfig cfg)
        {
            // 如果温度和显存都没有开启监控，直接返回 null，数据库中该字段将存为 NULL
            if (!cfg.enable_nvidia_temperature && !cfg.enable_nvidia_vram)
                return null;

            if (s.NvidiaHardwareReadings == null || s.NvidiaHardwareReadings.Count == 0)
                return "[]";

            // 映射为匿名对象，采用与盘符一致的蛇形命名法 (snake_case) 规范 JSON 的 Key
            var payload = s.NvidiaHardwareReadings.Select(g => new
            {
                name = g.Name, // 假设你的 reading 包含显卡名称或标识符（如 "RTX 4090" 或 "GPU-0"）

                // 配合开关：如果未开启某项监控，JSON 中对应字段输出 null，保持数据体积紧凑且逻辑严密
                temp_c = cfg.enable_nvidia_temperature ? g.TemperatureC : null,

                vram_usage_percent = cfg.enable_nvidia_vram ? g.VramUsagePercent : null,
                vram_used_gb = cfg.enable_nvidia_vram ? g.VramUsedGB : null,
                vram_total_gb = cfg.enable_nvidia_vram ? g.VramTotalGB : null
            });

            return JsonConvert.SerializeObject(payload, Formatting.None);
        }

        private static string BuildMetricText(MonitorSnapshot s, MonitorConfig cfg)
        {
            var metricParts = new List<string>();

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
                working_set_bytes = p.WorkingSetBytes,
                private_mb = p.PrivateMemoryMB,
                private_bytes = p.PrivateMemoryBytes
            });

            return JsonConvert.SerializeObject(payload, Formatting.None);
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
            var missing = new List<string>();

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
            return value.HasValue
                ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "%"
                : "N/A";
        }

        private static string FmtTemp(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "C"
                : "N/A";
        }

        private static string FmtSpeed(double? value)
        {
            return value.HasValue
                ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + "MB/s"
                : "N/A";
        }

        private static string FmtMem(double? percent, double? usedGB, double? totalGB)
        {
            if (!percent.HasValue || !usedGB.HasValue || !totalGB.HasValue)
                return "N/A";

            return $"{percent.Value:0.##}% ({usedGB.Value:0.##}/{totalGB.Value:0.##}GB)";
        }

        private static string FmtProcMem(double? mb)
        {
            return mb.HasValue
                ? mb.Value.ToString("0.##", CultureInfo.InvariantCulture) + "MB"
                : "N/A";
        }

        /// <summary>调用停止流程，释放配置监听器、采集器和快照存储资源。</summary>
        public void Dispose()
        {
            Stop();
        }
    }
}