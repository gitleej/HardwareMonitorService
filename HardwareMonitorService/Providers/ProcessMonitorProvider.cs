// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Core;
// using System;
// using System.Collections.Generic;
// using System.Diagnostics;
// using System.IO;
// using System.Linq;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class ProcessMonitorProvider : IDisposable
//     {
//         private sealed class ProcessSample
//         {
//             public int Pid { get; set; }
//             public string ProcessName { get; set; }
//             public DateTime SampleTimeUtc { get; set; }
//             public TimeSpan TotalProcessorTime { get; set; }
//             public long WorkingSetBytes { get; set; }
//             public long PrivateMemoryBytes { get; set; }
//         }
//
//         private readonly object _sync = new object();
//         private Dictionary<int, ProcessSample> _previousSamples = new Dictionary<int, ProcessSample>();
//
//         public void Initialize()
//         {
//             lock (_sync)
//             {
//                 _previousSamples = CaptureAllProcessSamples();
//             }
//             TkLog.Info("ProcessMonitorProvider initialized.");
//         }
//
//         public IReadOnlyList<ProcessUsageReading> ReadCurrent(IEnumerable<ProcessTargetConfig> targets)
//         {
//             lock (_sync)
//             {
//                 var currentSamples = CaptureAllProcessSamples();
//                 var result = new List<ProcessUsageReading>();
//
//                 var targetList = (targets ?? Array.Empty<ProcessTargetConfig>())
//                     .Where(t => t != null && !string.IsNullOrWhiteSpace(t.process_name))
//                     .ToList();
//
//                 foreach (var target in targetList)
//                 {
//                     result.Add(CollectTargetReading(target, currentSamples));
//                 }
//
//                 _previousSamples = currentSamples;
//                 return result;
//             }
//         }
//
//         private ProcessUsageReading CollectTargetReading(
//             ProcessTargetConfig target,
//             Dictionary<int, ProcessSample> currentSamples)
//         {
//             var normalizedTarget = NormalizeProcessName(target.process_name);
//             var displayName = string.IsNullOrWhiteSpace(target.display_name)
//                 ? target.process_name
//                 : target.display_name;
//
//             var matchedPids = new List<int>();
//             long workingSetBytes = 0;
//             long privateMemoryBytes = 0;
//
//             double cpuSum = 0.0;
//             bool cpuAny = false;
//
//             foreach (var proc in GetProcessesByNameSafe(normalizedTarget))
//             {
//                 try
//                 {
//                     var pid = proc.Id;
//                     matchedPids.Add(pid);
//
//                     if (currentSamples.TryGetValue(pid, out var current))
//                     {
//                         workingSetBytes += current.WorkingSetBytes;
//                         privateMemoryBytes += current.PrivateMemoryBytes;
//
//                         if (_previousSamples.TryGetValue(pid, out var previous))
//                         {
//                             var elapsedMs = (current.SampleTimeUtc - previous.SampleTimeUtc).TotalMilliseconds;
//                             if (elapsedMs > 0 && current.TotalProcessorTime >= previous.TotalProcessorTime)
//                             {
//                                 var deltaCpuMs = (current.TotalProcessorTime - previous.TotalProcessorTime).TotalMilliseconds;
//                                 var cpu = deltaCpuMs / elapsedMs / Environment.ProcessorCount * 100.0;
//
//                                 if (!double.IsNaN(cpu) && !double.IsInfinity(cpu) && cpu >= 0)
//                                 {
//                                     cpuSum += cpu;
//                                     cpuAny = true;
//                                 }
//                             }
//                         }
//                     }
//                 }
//                 catch
//                 {
//                 }
//                 finally
//                 {
//                     proc.Dispose();
//                 }
//             }
//
//             return new ProcessUsageReading
//             {
//                 ProcessName = normalizedTarget,
//                 DisplayName = displayName,
//                 IsRunning = matchedPids.Count > 0,
//                 InstanceCount = matchedPids.Count,
//                 Pids = matchedPids,
//                 CpuUsagePercent = cpuAny ? (double?)Math.Round(cpuSum, 2) : null,
//                 WorkingSetBytes = matchedPids.Count > 0 ? (long?)workingSetBytes : null,
//                 WorkingSetMB = matchedPids.Count > 0 ? (double?)Math.Round(workingSetBytes / 1024d / 1024d, 2) : null,
//                 PrivateMemoryBytes = matchedPids.Count > 0? (long?)privateMemoryBytes : null,
//                 PrivateMemoryMB = matchedPids.Count > 0 ? (double?)Math.Round(privateMemoryBytes / 1024d / 1024d, 2) : null
//             };
//         }
//
//         private Dictionary<int, ProcessSample> CaptureAllProcessSamples()
//         {
//             var dict = new Dictionary<int, ProcessSample>();
//
//             Process[] processes = null;
//
//             try
//             {
//                 processes = Process.GetProcesses();
//
//                 foreach (var proc in processes)
//                 {
//                     try
//                     {
//                         proc.Refresh();
//
//                         dict[proc.Id] = new ProcessSample
//                         {
//                             Pid = proc.Id,
//                             ProcessName = proc.ProcessName,
//                             SampleTimeUtc = DateTime.UtcNow,
//                             TotalProcessorTime = proc.TotalProcessorTime,
//                             WorkingSetBytes = proc.WorkingSet64,
//                             PrivateMemoryBytes = proc.PrivateMemorySize64
//                         };
//                     }
//                     catch
//                     {
//                     }
//                     finally
//                     {
//                         proc.Dispose();
//                     }
//                 }
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"CaptureAllProcessSamples failed: {ex}");
//             }
//             finally
//             {
//                 if (processes != null)
//                 {
//                     foreach (var p in processes)
//                     {
//                         try { p.Dispose(); } catch { }
//                     }
//                 }
//             }
//
//             return dict;
//         }
//
//         // private static IEnumerable<Process> GetProcessesByNameSafe(string processName)
//         // {
//         //     Process[] processes = null;
//         //
//         //     try
//         //     {
//         //         processes = Process.GetProcessesByName(processName);
//         //
//         //         foreach (var p in processes)
//         //             yield return p;
//         //     }
//         //     catch
//         //     {
//         //         if (processes != null)
//         //         {
//         //             foreach (var p in processes)
//         //             {
//         //                 try { p.Dispose(); } catch { }
//         //             }
//         //         }
//         //     }
//         // }
//         private static List<Process> GetProcessesByNameSafe(string processName)
//         {
//             try
//             {
//                 // 成功直接转成 List 返回
//                 return Process.GetProcessesByName(processName).ToList();
//             }
//             catch
//             {
//                 // 失败返回空列表，避免上层调用报空指针
//                 return new List<Process>();
//             }
//         }
//
//         private static string NormalizeProcessName(string name)
//         {
//             if (string.IsNullOrWhiteSpace(name))
//                 return string.Empty;
//
//             var fileName = Path.GetFileNameWithoutExtension(name.Trim());
//             return fileName;
//         }
//
//         public void Dispose()
//         {
//             lock (_sync)
//             {
//                 _previousSamples.Clear();
//             }
//         }
//     }
// }

using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过进程采集器按目标进程名汇总运行状态和资源用量。</summary>
    public sealed class ProcessMonitorProvider : IDisposable
    {
        private readonly object _sync = new object();
        private bool _initialized;

        /// <summary>初始化进程监控状态。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                _initialized = true;
                TkLog.Info("ProcessMonitorProvider initialized.");
            }
        }

        /// <summary>按进程名匹配实例并采集 CPU 和内存用量。</summary>
        /// <param name="targets">待监控的进程配置，忽略空项和未指定进程名的目标。</param>
        /// <returns>按目标汇总的进程读数，无有效目标或采集失败时返回空列表。</returns>
        public IReadOnlyList<ProcessUsageReading> ReadCurrent(IEnumerable<ProcessTargetConfig> targets)
        {
            lock (_sync)
            {
                if (!_initialized)
                    Initialize();

                var targetList = (targets ?? Array.Empty<ProcessTargetConfig>())
                    .Where(t => t != null && !string.IsNullOrWhiteSpace(t.process_name))
                    .ToList();

                if (targetList.Count == 0)
                    return new List<ProcessUsageReading>();

                try
                {
                    var request = new ProcessCollectorRequest
                    {
                        SampleIntervalMs = 500,
                        ProcessTargets = targetList.Select(t => new ProcessTargetRequest
                        {
                            process_name = t.process_name,
                            display_name = t.display_name
                        }).ToList()
                    };

                    var resp = SubprocessOneShotRunner.RunJson<ProcessCollectorResponse>(
                        "HardwareMonitorProcessCollector.exe",
                        "--once",
                        request,
                        TimeSpan.FromSeconds(12));

                    if (resp == null || !resp.Ok)
                        return new List<ProcessUsageReading>();

                    return resp.Items ?? new List<ProcessUsageReading>();
                }
                catch (Exception ex)
                {
                    TkLog.Error($"ProcessMonitorProvider read failed: {ex}");
                    return new List<ProcessUsageReading>();
                }
            }
        }

        /// <summary>重置进程采集器的初始化状态。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }

        private sealed class ProcessCollectorRequest
        {
            public int SampleIntervalMs { get; set; } = 500;
            public List<ProcessTargetRequest> ProcessTargets { get; set; } = new List<ProcessTargetRequest>();
        }

        private sealed class ProcessTargetRequest
        {
            public string process_name { get; set; }
            public string display_name { get; set; }
        }

        private sealed class ProcessCollectorResponse
        {
            public bool Ok { get; set; }
            public List<ProcessUsageReading> Items { get; set; } = new List<ProcessUsageReading>();
            public string Error { get; set; }
        }
    }
}