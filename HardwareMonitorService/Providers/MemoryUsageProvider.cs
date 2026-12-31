// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Core;
// using System;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class MemoryUsageProvider : IDisposable
//     {
//         public MemoryUsageReading ReadCurrent()
//         {
//             try
//             {
//                 var mem = new NativeMethods.MEMORYSTATUSEX
//                 {
//                     dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX))
//                 };
//
//                 if (!NativeMethods.GlobalMemoryStatusEx(ref mem))
//                     return new MemoryUsageReading();
//
//                 double totalPhysGB = ToGB(mem.ullTotalPhys);
//                 double availPhysGB = ToGB(mem.ullAvailPhys);
//                 double usedPhysGB = totalPhysGB - availPhysGB;
//
//                 double totalPageGB = ToGB(mem.ullTotalPageFile);
//                 double availPageGB = ToGB(mem.ullAvailPageFile);
//                 double usedPageGB = totalPageGB - availPageGB;
//
//                 return new MemoryUsageReading
//                 {
//                     PhysicalUsagePercent = totalPhysGB > 0 ? (usedPhysGB / totalPhysGB) * 100.0 : (double?)null,
//                     PhysicalUsedGB = Round2(usedPhysGB),
//                     PhysicalTotalGB = Round2(totalPhysGB),
//
//                     VirtualUsagePercent = totalPageGB > 0 ? (usedPageGB / totalPageGB) * 100.0 : (double?)null,
//                     VirtualUsedGB = Round2(usedPageGB),
//                     VirtualTotalGB = Round2(totalPageGB)
//                 };
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"Memory usage read failed: {ex}");
//                 return new MemoryUsageReading();
//             }
//         }
//
//         private static double ToGB(ulong bytes)
//         {
//             return bytes / 1024d / 1024d / 1024d;
//         }
//
//         private static double Round2(double value)
//         {
//             return Math.Round(value, 2);
//         }
//
//         public void Dispose()
//         {
//         }
//     }
// }

using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过内存采集进程获取物理内存和虚拟内存的使用情况。</summary>
    public sealed class MemoryUsageProvider : IDisposable
    {
        private readonly object _sync = new object();
        private bool _initialized;

        /// <summary>初始化内存采集状态。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                _initialized = true;
                TkLog.Info("MemoryUsageProvider initialized.");
            }
        }

        /// <summary>请求一次物理内存和虚拟内存采样。</summary>
        /// <returns>内存容量及使用率，采集失败时返回各项均为空的读数。</returns>
        public MemoryUsageReading ReadCurrent()
        {
            lock (_sync)
            {
                if (!_initialized)
                    Initialize();

                try
                {
                    var resp = SubprocessOneShotRunner.RunJson<MemoryCollectorResponse>(
                        "HardwareMonitorMemoryCollector.exe",
                        "--once",
                        null,
                        TimeSpan.FromSeconds(10));

                    if (resp == null || !resp.Ok || resp.Reading == null)
                        return new MemoryUsageReading();

                    return resp.Reading;
                }
                catch (Exception ex)
                {
                    TkLog.Error($"MemoryUsageProvider read failed: {ex}");
                    return new MemoryUsageReading();
                }
            }
        }

        /// <summary>重置内存采集器的初始化状态。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }

        private sealed class MemoryCollectorResponse
        {
            public bool Ok { get; set; }
            public MemoryUsageReading Reading { get; set; }
            public string Error { get; set; }
        }
    }
}