// using Com.Tk.Logger.Client;
// using System;
// using System.Collections.Generic;
// using System.IO;
// using System.Linq;
// using System.Text;
// using System.Threading;
// using System.Threading.Tasks;
// using Newtonsoft.Json;
//
// namespace HardwareMonitorService.Core
// {
//     public sealed class ConfigManager : IDisposable
//     {
//         private readonly string _configPath;
//         private FileSystemWatcher _watcher;
//         private Timer _debounceTimer;
//         private readonly object _sync = new object();
//
//         public MonitorConfig Current { get; private set; } = new MonitorConfig();
//
//         public event EventHandler ConfigChanged;
//
//         public ConfigManager(string configPath)
//         {
//             _configPath = configPath;
//         }
//
//         public void LoadOrCreate()
//         {
//             if (!File.Exists(_configPath))
//             {
//                 Current = new MonitorConfig();
//                 Save(Current);
//                 TkLog.Warn($"Config not found. Created default: {_configPath}");
//                 return;
//             }
//
//             try
//             {
//                 var json = File.ReadAllText(_configPath, Encoding.UTF8);
//                 var cfg = JsonConvert.DeserializeObject<MonitorConfig>(json) ?? new MonitorConfig();
//                 Validate(cfg);
//                 Current = cfg;
//             }
//             catch (Exception ex)
//             {
//                 Current = new MonitorConfig();
//                 TkLog.Error($"Load config failed, using default. {ex}");
//             }
//         }
//
//         public void Save(MonitorConfig config)
//         {
//             Validate(config);
//
//             var dir = Path.GetDirectoryName(_configPath);
//             if (!string.IsNullOrEmpty(dir))
//                 Directory.CreateDirectory(dir);
//
//             var json = JsonConvert.SerializeObject(config, Formatting.Indented);
//             File.WriteAllText(_configPath, json, Encoding.UTF8);
//         }
//
//         public void StartWatch()
//         {
//             var dir = Path.GetDirectoryName(_configPath);
//             if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
//                 return;
//
//             _watcher = new FileSystemWatcher(dir, Path.GetFileName(_configPath))
//             {
//                 NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.FileName
//             };
//
//             _watcher.Changed += OnChanged;
//             _watcher.Created += OnChanged;
//             _watcher.Renamed += OnChanged;
//             _watcher.EnableRaisingEvents = true;
//         }
//
//         public void StopWatch()
//         {
//             if (_watcher == null)
//                 return;
//
//             _watcher.EnableRaisingEvents = false;
//             _watcher.Changed -= OnChanged;
//             _watcher.Created -= OnChanged;
//             _watcher.Renamed -= OnChanged;
//             _watcher.Dispose();
//             _watcher = null;
//         }
//
//         private void OnChanged(object sender, FileSystemEventArgs e)
//         {
//             lock (_sync)
//             {
//                 _debounceTimer?.Dispose();
//                 _debounceTimer = new Timer(_ =>
//                 {
//                     try
//                     {
//                         LoadOrCreate();
//                         ConfigChanged?.Invoke(this, EventArgs.Empty);
//                         TkLog.Info("Config reloaded.");
//                     }
//                     catch (Exception ex)
//                     {
//                         TkLog.Error($"Config reload failed: {ex}");
//                     }
//                 }, null, 150, Timeout.Infinite);
//             }
//         }
//
//         private static void Validate(MonitorConfig cfg)
//         {
//             if (cfg == null)
//                 throw new ArgumentNullException(nameof(cfg));
//
//             if (cfg.interval_ms < 1000)
//                 cfg.interval_ms = 1000;
//         }
//
//         public void Dispose()
//         {
//             StopWatch();
//             _debounceTimer?.Dispose();
//             _debounceTimer = null;
//         }
//     }
// }
using Com.Tk.Logger.Client;
using Newtonsoft.Json;
using System;
using System.IO;
using System.Text;
using System.Threading;

namespace HardwareMonitorService.Core
{
    /// <summary>负责读写监控配置，并在文件变化后重新加载。</summary>
    public sealed class ConfigManager : IDisposable
    {
        private readonly string _configPath;
        private FileSystemWatcher _watcher;
        private Timer _debounceTimer;
        private readonly object _sync = new object();

        /// <summary>当前生效的监控配置，读取已有文件失败时使用默认值。</summary>
        public MonitorConfig Current { get; private set; } = new MonitorConfig();

        /// <summary>合并短时间内的文件变更并重新加载配置后触发。</summary>
        public event EventHandler ConfigChanged;

        /// <summary>指定要加载和监听的配置文件。</summary>
        /// <param name="configPath">监控配置文件的路径。</param>
        public ConfigManager(string configPath)
        {
            _configPath = configPath;
        }

        /// <summary>从 UTF-8 JSON 文件加载配置，文件不存在时创建默认配置。</summary>
        public void LoadOrCreate()
        {
            if (!File.Exists(_configPath))
            {
                Current = new MonitorConfig();
                Save(Current);
                TkLog.Warn($"Config not found. Created default: {_configPath}");
                return;
            }

            try
            {
                var json = File.ReadAllText(_configPath, Encoding.UTF8);
                var cfg = JsonConvert.DeserializeObject<MonitorConfig>(json) ?? new MonitorConfig();
                Validate(cfg);
                Current = cfg;
            }
            catch (Exception ex)
            {
                Current = new MonitorConfig();
                TkLog.Error($"Load config failed, using default. {ex}");
            }
        }

        /// <summary>校正配置范围并以 UTF-8 JSON 格式写入文件。</summary>
        /// <param name="config">待保存的配置，校正结果会直接写回该对象。</param>
        public void Save(MonitorConfig config)
        {
            Validate(config);

            var dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var json = JsonConvert.SerializeObject(config, Formatting.Indented);
            File.WriteAllText(_configPath, json, Encoding.UTF8);
        }

        /// <summary>监听配置文件的写入、创建和重命名事件。</summary>
        public void StartWatch()
        {
            var dir = Path.GetDirectoryName(_configPath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return;

            _watcher = new FileSystemWatcher(dir, Path.GetFileName(_configPath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.FileName
            };

            _watcher.Changed += OnChanged;
            _watcher.Created += OnChanged;
            _watcher.Renamed += OnChanged;
            _watcher.EnableRaisingEvents = true;
        }

        /// <summary>停止监听文件变更并释放文件系统监视器。</summary>
        public void StopWatch()
        {
            if (_watcher == null)
                return;

            _watcher.EnableRaisingEvents = false;
            _watcher.Changed -= OnChanged;
            _watcher.Created -= OnChanged;
            _watcher.Renamed -= OnChanged;
            _watcher.Dispose();
            _watcher = null;
        }

        private void OnChanged(object sender, FileSystemEventArgs e)
        {
            lock (_sync)
            {
                _debounceTimer?.Dispose();
                _debounceTimer = new Timer(_ =>
                {
                    try
                    {
                        LoadOrCreate();
                        ConfigChanged?.Invoke(this, EventArgs.Empty);
                        TkLog.Info("Config reloaded.");
                    }
                    catch (Exception ex)
                    {
                        TkLog.Error($"Config reload failed: {ex}");
                    }
                }, null, 150, Timeout.Infinite);
            }
        }

        private static void Validate(MonitorConfig cfg)
        {
            if (cfg == null)
                throw new ArgumentNullException(nameof(cfg));

            if (cfg.interval_ms < 1000)
                cfg.interval_ms = 1000;

            if (cfg.sqlite_output == null)
                cfg.sqlite_output = new SqliteOutputConfig();

            if (cfg.sqlite_output.retention_days < 0)
                cfg.sqlite_output.retention_days = 0;

            if (cfg.sqlite_output.cleanup_hour < 0)
                cfg.sqlite_output.cleanup_hour = 0;

            if (cfg.sqlite_output.cleanup_hour > 23)
                cfg.sqlite_output.cleanup_hour = 23;

            if (cfg.sqlite_output.cleanup_minute < 0)
                cfg.sqlite_output.cleanup_minute = 0;

            if (cfg.sqlite_output.cleanup_minute > 59)
                cfg.sqlite_output.cleanup_minute = 59;

            if (cfg.sqlite_output.cleanup_batch_size < 100)
                cfg.sqlite_output.cleanup_batch_size = 100;

            if (cfg.sqlite_output.vacuum_pages_per_cycle < 0)
                cfg.sqlite_output.vacuum_pages_per_cycle = 0;
        }

        /// <summary>停止文件监听并释放用于合并变更通知的计时器。</summary>
        public void Dispose()
        {
            StopWatch();
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
    }
}