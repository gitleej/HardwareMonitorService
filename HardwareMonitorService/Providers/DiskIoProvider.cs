// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Core;
// using System;
// using System.Collections.Generic;
// using System.Diagnostics;
// using System.Linq;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class DiskIoProvider : IDisposable
//     {
//         private sealed class DiskCounterSet : IDisposable
//         {
//             public string Name { get; set; }
//             public PerformanceCounter ReadCounter { get; set; }
//             public PerformanceCounter WriteCounter { get; set; }
//
//             public void Dispose()
//             {
//                 // [优化] 先释放读写计数器，再置空
//                 if (ReadCounter != null)
//                 {
//                     try { ReadCounter.Dispose(); } catch { }
//                     ReadCounter = null;
//                 }
//
//                 if (WriteCounter != null)
//                 {
//                     try { WriteCounter.Dispose(); } catch { }
//                     WriteCounter = null;
//                 }
//             }
//         }
//
//         private readonly object _sync = new object();
//         private readonly List<DiskCounterSet> _sets = new List<DiskCounterSet>();
//         private bool _initialized;
//
//         public void Initialize()
//         {
//             lock (_sync)
//             {
//                 if (_initialized)
//                     return;
//
//                 // [优化] 初始化前先释放旧对象，避免重复初始化造成 native 资源残留
//                 DisposeSetsLocked();
//
//                 try
//                 {
//                     var category = new PerformanceCounterCategory("PhysicalDisk");
//                     var instances = category.GetInstanceNames();
//
//                     var diskInstances = instances
//                         .Where(x => !string.Equals(x, "_Total", StringComparison.OrdinalIgnoreCase))
//                         .ToArray();
//
//                     if (diskInstances.Length == 0 && instances.Contains("_Total"))
//                         diskInstances = new[] { "_Total" };
//
//                     foreach (var instance in diskInstances)
//                     {
//                         var read = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", instance, true);
//                         var write = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", instance, true);
//
//                         // [优化] 首次采样预热
//                         _ = read.NextValue();
//                         _ = write.NextValue();
//
//                         _sets.Add(new DiskCounterSet
//                         {
//                             Name = instance,
//                             ReadCounter = read,
//                             WriteCounter = write
//                         });
//                     }
//
//                     _initialized = true;
//                 }
//                 catch (Exception ex)
//                 {
//                     _initialized = false;
//                     DisposeSetsLocked();
//                     TkLog.Error($"Disk IO provider init failed: {ex}");
//                 }
//             }
//         }
//
//         public IReadOnlyList<DiskIoReading> ReadCurrent()
//         {
//             lock (_sync)
//             {
//                 if (!_initialized)
//                     Initialize();
//
//                 var result = new List<DiskIoReading>();
//
//                 try
//                 {
//                     foreach (var set in _sets)
//                     {
//                         if (set.ReadCounter == null || set.WriteCounter == null)
//                             continue;
//
//                         // [优化] 读写值只在本轮使用，不缓存，不持久化对象图
//                         var readMBps = set.ReadCounter.NextValue() / 1024.0 / 1024.0;
//                         var writeMBps = set.WriteCounter.NextValue() / 1024.0 / 1024.0;
//
//                         result.Add(new DiskIoReading
//                         {
//                             Name = set.Name,
//                             ReadMBps = Math.Round(readMBps, 3),
//                             WriteMBps = Math.Round(writeMBps, 3)
//                         });
//                     }
//                 }
//                 catch (Exception ex)
//                 {
//                     TkLog.Error($"Disk IO read failed: {ex}");
//                 }
//
//                 return result;
//             }
//         }
//
//         public void Dispose()
//         {
//             lock (_sync)
//             {
//                 DisposeSetsLocked();
//                 _initialized = false;
//             }
//         }
//
//         private void DisposeSetsLocked()
//         {
//             foreach (var set in _sets)
//             {
//                 try { set.Dispose(); } catch { }
//             }
//
//             _sets.Clear();
//         }
//     }
// }

using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过磁盘采集进程获取各性能计数器实例的读写速率。</summary>
    public sealed class DiskIoProvider : IDisposable
    {
        private readonly object _sync = new object();
        private bool _initialized;

        /// <summary>初始化磁盘吞吐量采集状态。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                _initialized = true;
                TkLog.Info("DiskIoProvider initialized.");
            }
        }

        /// <summary>以 500 毫秒采样间隔读取各磁盘的吞吐量。</summary>
        /// <returns>成功采集的磁盘读数，所有实例均不可用时返回空列表。</returns>
        public IReadOnlyList<DiskIoReading> ReadCurrent()
        {
            lock (_sync)
            {
                if (!_initialized)
                    Initialize();

                try
                {
                    var request = new DiskCollectorRequest
                    {
                        SampleIntervalMs = 500
                    };

                    var resp = SubprocessOneShotRunner.RunJson<DiskCollectorResponse>(
                        "HardwareMonitorDiskCollector.exe",
                        "--once",
                        request,
                        TimeSpan.FromSeconds(12));

                    if (resp == null || !resp.Ok)
                        return new List<DiskIoReading>();

                    return resp.Items ?? new List<DiskIoReading>();
                }
                catch (Exception ex)
                {
                    TkLog.Error($"DiskIoProvider read failed: {ex}");
                    return new List<DiskIoReading>();
                }
            }
        }

        /// <summary>重置磁盘采集器的初始化状态。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }

        private sealed class DiskCollectorRequest
        {
            public int SampleIntervalMs { get; set; } = 500;
        }

        private sealed class DiskCollectorResponse
        {
            public bool Ok { get; set; }
            public List<DiskIoReading> Items { get; set; }
            public string Error { get; set; }
        }
    }
}