using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace HardwareMonitorService.Providers
{
    public sealed class ProcessMonitorProvider : IDisposable
    {
        private sealed class ProcessSample
        {
            public int Pid { get; set; }
            public string ProcessName { get; set; }
            public DateTime SampleTimeUtc { get; set; }
            public TimeSpan TotalProcessorTime { get; set; }
            public long WorkingSetBytes { get; set; }
        }

        private readonly object _sync = new object();
        private Dictionary<int, ProcessSample> _previousSamples = new Dictionary<int, ProcessSample>();

        public void Initialize()
        {
            lock (_sync)
            {
                _previousSamples = CaptureAllProcessSamples();
            }
            TkLog.Info("ProcessMonitorProvider initialized.");
        }

        public IReadOnlyList<ProcessUsageReading> ReadCurrent(IEnumerable<ProcessTargetConfig> targets)
        {
            lock (_sync)
            {
                var currentSamples = CaptureAllProcessSamples();
                var result = new List<ProcessUsageReading>();

                var targetList = (targets ?? Array.Empty<ProcessTargetConfig>())
                    .Where(t => t != null && !string.IsNullOrWhiteSpace(t.process_name))
                    .ToList();

                foreach (var target in targetList)
                {
                    result.Add(CollectTargetReading(target, currentSamples));
                }

                _previousSamples = currentSamples;
                return result;
            }
        }

        private ProcessUsageReading CollectTargetReading(
            ProcessTargetConfig target,
            Dictionary<int, ProcessSample> currentSamples)
        {
            var normalizedTarget = NormalizeProcessName(target.process_name);
            var displayName = string.IsNullOrWhiteSpace(target.display_name)
                ? target.process_name
                : target.display_name;

            var matchedPids = new List<int>();
            long workingSetBytes = 0;

            double cpuSum = 0.0;
            bool cpuAny = false;

            foreach (var proc in GetProcessesByNameSafe(normalizedTarget))
            {
                try
                {
                    var pid = proc.Id;
                    matchedPids.Add(pid);

                    if (currentSamples.TryGetValue(pid, out var current))
                    {
                        workingSetBytes += current.WorkingSetBytes;

                        if (_previousSamples.TryGetValue(pid, out var previous))
                        {
                            var elapsedMs = (current.SampleTimeUtc - previous.SampleTimeUtc).TotalMilliseconds;
                            if (elapsedMs > 0 && current.TotalProcessorTime >= previous.TotalProcessorTime)
                            {
                                var deltaCpuMs = (current.TotalProcessorTime - previous.TotalProcessorTime).TotalMilliseconds;
                                var cpu = deltaCpuMs / elapsedMs / Environment.ProcessorCount * 100.0;

                                if (!double.IsNaN(cpu) && !double.IsInfinity(cpu) && cpu >= 0)
                                {
                                    cpuSum += cpu;
                                    cpuAny = true;
                                }
                            }
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    proc.Dispose();
                }
            }

            return new ProcessUsageReading
            {
                ProcessName = normalizedTarget,
                DisplayName = displayName,
                IsRunning = matchedPids.Count > 0,
                InstanceCount = matchedPids.Count,
                Pids = matchedPids,
                CpuUsagePercent = cpuAny ? (double?)Math.Round(cpuSum, 2) : null,
                WorkingSetBytes = matchedPids.Count > 0 ? (long?)workingSetBytes : null,
                WorkingSetMB = matchedPids.Count > 0 ? (double?)Math.Round(workingSetBytes / 1024d / 1024d, 2) : null
            };
        }

        private Dictionary<int, ProcessSample> CaptureAllProcessSamples()
        {
            var dict = new Dictionary<int, ProcessSample>();

            Process[] processes = null;

            try
            {
                processes = Process.GetProcesses();

                foreach (var proc in processes)
                {
                    try
                    {
                        proc.Refresh();

                        dict[proc.Id] = new ProcessSample
                        {
                            Pid = proc.Id,
                            ProcessName = proc.ProcessName,
                            SampleTimeUtc = DateTime.UtcNow,
                            TotalProcessorTime = proc.TotalProcessorTime,
                            WorkingSetBytes = proc.WorkingSet64
                        };
                    }
                    catch
                    {
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                TkLog.Error($"CaptureAllProcessSamples failed: {ex}");
            }
            finally
            {
                if (processes != null)
                {
                    foreach (var p in processes)
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }

            return dict;
        }

        // private static IEnumerable<Process> GetProcessesByNameSafe(string processName)
        // {
        //     Process[] processes = null;
        //
        //     try
        //     {
        //         processes = Process.GetProcessesByName(processName);
        //
        //         foreach (var p in processes)
        //             yield return p;
        //     }
        //     catch
        //     {
        //         if (processes != null)
        //         {
        //             foreach (var p in processes)
        //             {
        //                 try { p.Dispose(); } catch { }
        //             }
        //         }
        //     }
        // }
        private static List<Process> GetProcessesByNameSafe(string processName)
        {
            try
            {
                // 成功直接转成 List 返回
                return Process.GetProcessesByName(processName).ToList();
            }
            catch
            {
                // 失败返回空列表，避免上层调用报空指针
                return new List<Process>();
            }
        }

        private static string NormalizeProcessName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            var fileName = Path.GetFileNameWithoutExtension(name.Trim());
            return fileName;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _previousSamples.Clear();
            }
        }
    }
}