using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace HardwareMonitorProcessCollector
{
    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            try
            {
                Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

                var requestJson = Console.In.ReadToEnd();
                var request = string.IsNullOrWhiteSpace(requestJson)
                    ? new ProcessCollectorRequest()
                    : JsonConvert.DeserializeObject<ProcessCollectorRequest>(requestJson) ?? new ProcessCollectorRequest();

                var collector = new ProcessCollector();
                var items = collector.ReadCurrent(request.ProcessTargets ?? new List<ProcessTargetRequest>(), request.SampleIntervalMs);

                var resp = new ProcessCollectorResponse
                {
                    Ok = true,
                    Items = items?.ToList() ?? new List<ProcessUsageReading>()
                };

                Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                Console.Out.Flush();
                return 0;
            }
            catch (Exception ex)
            {
                var resp = new ProcessCollectorResponse
                {
                    Ok = false,
                    Error = ex.ToString(),
                    Items = new List<ProcessUsageReading>()
                };

                try
                {
                    Console.Error.WriteLine(ex);
                    Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                    Console.Out.Flush();
                }
                catch
                {
                }

                return 1;
            }
        }
    }

    internal sealed class ProcessCollector
    {
        private sealed class ProcessSample
        {
            public int Pid { get; set; }
            public DateTime SampleTimeUtc { get; set; }
            public TimeSpan TotalProcessorTime { get; set; }
            public long WorkingSetBytes { get; set; }
            public long PrivateMemoryBytes { get; set; }
        }

        public IReadOnlyList<ProcessUsageReading> ReadCurrent(IEnumerable<ProcessTargetRequest> targets, int sampleIntervalMs)
        {
            var targetList = (targets ?? Array.Empty<ProcessTargetRequest>())
                .Where(t => t != null && !string.IsNullOrWhiteSpace(t.process_name))
                .ToList();

            var firstSamples = CaptureAllProcessSamples();

            if (sampleIntervalMs < 100)
                sampleIntervalMs = 100;

            Thread.Sleep(sampleIntervalMs);

            var secondSamples = CaptureAllProcessSamples();

            var result = new List<ProcessUsageReading>();
            foreach (var target in targetList)
            {
                result.Add(CollectTargetReading(target, firstSamples, secondSamples));
            }

            return result;
        }

        private ProcessUsageReading CollectTargetReading(
            ProcessTargetRequest target,
            Dictionary<int, ProcessSample> previousSamples,
            Dictionary<int, ProcessSample> currentSamples)
        {
            var normalizedTarget = NormalizeProcessName(target.process_name);
            var displayName = string.IsNullOrWhiteSpace(target.display_name)
                ? target.process_name
                : target.display_name;

            var matchedPids = new List<int>();
            long workingSetBytes = 0;
            long privateMemoryBytes = 0;

            double cpuSum = 0.0;
            bool cpuAny = false;

            Process[] processes = null;
            try
            {
                processes = Process.GetProcessesByName(normalizedTarget);

                foreach (var proc in processes)
                {
                    try
                    {
                        var pid = proc.Id;
                        matchedPids.Add(pid);

                        if (currentSamples.TryGetValue(pid, out var current))
                        {
                            workingSetBytes += current.WorkingSetBytes;
                            privateMemoryBytes += current.PrivateMemoryBytes;

                            if (previousSamples.TryGetValue(pid, out var previous))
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
                        try { proc.Dispose(); } catch { }
                    }
                }
            }
            catch
            {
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

            return new ProcessUsageReading
            {
                ProcessName = normalizedTarget,
                DisplayName = displayName,
                IsRunning = matchedPids.Count > 0,
                InstanceCount = matchedPids.Count,
                Pids = matchedPids,
                CpuUsagePercent = cpuAny ? (double?)Math.Round(cpuSum, 2) : null,
                WorkingSetBytes = matchedPids.Count > 0 ? (long?)workingSetBytes : null,
                WorkingSetMB = matchedPids.Count > 0 ? (double?)Math.Round(workingSetBytes / 1024d / 1024d, 2) : null,
                PrivateMemoryBytes = matchedPids.Count > 0 ? (long?)privateMemoryBytes : null,
                PrivateMemoryMB = matchedPids.Count > 0 ? (double?)Math.Round(privateMemoryBytes / 1024d / 1024d, 2) : null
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
                            SampleTimeUtc = DateTime.UtcNow,
                            TotalProcessorTime = proc.TotalProcessorTime,
                            WorkingSetBytes = proc.WorkingSet64,
                            PrivateMemoryBytes = proc.PrivateMemorySize64
                        };
                    }
                    catch
                    {
                    }
                    finally
                    {
                        try { proc.Dispose(); } catch { }
                    }
                }
            }
            catch
            {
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

        private static string NormalizeProcessName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            return Path.GetFileNameWithoutExtension(name.Trim());
        }
    }

    internal sealed class ProcessCollectorRequest
    {
        public int SampleIntervalMs { get; set; } = 500;
        public List<ProcessTargetRequest> ProcessTargets { get; set; } = new List<ProcessTargetRequest>();
    }

    internal sealed class ProcessTargetRequest
    {
        public string process_name { get; set; }
        public string display_name { get; set; }
    }

    internal sealed class ProcessCollectorResponse
    {
        public bool Ok { get; set; }
        public List<ProcessUsageReading> Items { get; set; } = new List<ProcessUsageReading>();
        public string Error { get; set; }
    }

    internal sealed class ProcessUsageReading
    {
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }
        public bool IsRunning { get; set; }
        public int InstanceCount { get; set; }
        public List<int> Pids { get; set; } = new List<int>();
        public double? CpuUsagePercent { get; set; }
        public long? WorkingSetBytes { get; set; }
        public double? WorkingSetMB { get; set; }
        public long? PrivateMemoryBytes { get; set; }
        public double? PrivateMemoryMB { get; set; }
    }
}