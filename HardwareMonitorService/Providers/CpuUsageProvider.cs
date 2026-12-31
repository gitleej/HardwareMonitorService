// using Com.Tk.Logger.Client;
// using System;
// using System.Diagnostics;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class CpuUsageProvider : IDisposable
//     {
//         private PerformanceCounter _cpuCounter;
//
//         public void Initialize()
//         {
//             try
//             {
//                 _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
//                 _ = _cpuCounter.NextValue();
//                 TkLog.Info("CpuUsageProvider initialized.");
//             }
//             catch (Exception ex)
//             {
//                 _cpuCounter = null;
//                 TkLog.Error($"CPU usage provider init failed: {ex}");
//             }
//         }
//
//         public double? ReadCpuUsagePercent()
//         {
//             try
//             {
//                 if (_cpuCounter == null)
//                     return null;
//
//                 return Math.Round(_cpuCounter.NextValue(), 2);
//             }
//             catch
//             {
//                 return null;
//             }
//         }
//
//         public void Dispose()
//         {
//             _cpuCounter?.Dispose();
//             _cpuCounter = null;
//         }
//     }
// }

using Com.Tk.Logger.Client;
using System;
using System.Collections.Generic;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过独立采集进程获取整机 CPU 占用率。</summary>
    public sealed class CpuUsageProvider : IDisposable
    {
        private readonly object _sync = new object();
        private bool _initialized;

        /// <summary>初始化 CPU 占用率采集状态。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                _initialized = true;
                TkLog.Info("CpuUsageProvider initialized.");
            }
        }

        /// <summary>请求一次整机 CPU 占用率采样。</summary>
        /// <returns>CPU 占用率（百分比），采集失败时返回空值。</returns>
        public double? ReadCpuUsagePercent()
        {
            lock (_sync)
            {
                if (!_initialized)
                    Initialize();

                try
                {
                    var resp = SubprocessOneShotRunner.RunJson<CpuCollectorResponse>(
                        "HardwareMonitorCpuCollector.exe",
                        "--once",
                        null,
                        TimeSpan.FromSeconds(10));

                    if (resp == null || !resp.Ok)
                        return null;

                    return resp.CpuUsagePercent;
                }
                catch (Exception ex)
                {
                    TkLog.Error($"CpuUsageProvider read failed: {ex}");
                    return null;
                }
            }
        }

        /// <summary>重置 CPU 占用率采集器的初始化状态。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }

        private sealed class CpuCollectorResponse
        {
            public bool Ok { get; set; }
            public double? CpuUsagePercent { get; set; }
            public string Error { get; set; }
        }
    }
}