using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace HardwareMonitorDiskCollector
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
                    ? new DiskCollectorRequest()
                    : JsonConvert.DeserializeObject<DiskCollectorRequest>(requestJson) ?? new DiskCollectorRequest();

                var collector = new DiskCollector();
                var items = collector.ReadCurrent(Math.Max(100, request.SampleIntervalMs), out string warning);
                if (warning != null)
                    Console.Error.WriteLine(warning);

                var resp = new DiskCollectorResponse
                {
                    Ok = items.Count > 0,
                    Error = warning,
                    Items = items.ToList()
                };

                Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                Console.Out.Flush();
                return 0;
            }
            catch (Exception ex)
            {
                var resp = new DiskCollectorResponse
                {
                    Ok = false,
                    Error = ex.ToString(),
                    Items = new List<DiskIoReading>()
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

    internal sealed class DiskCollector
    {
        private sealed class DiskCounterSet : IDisposable
        {
            public string Name { get; set; }
            public PerformanceCounter ReadCounter { get; set; }
            public PerformanceCounter WriteCounter { get; set; }

            public void Dispose()
            {
                try { ReadCounter?.Dispose(); } catch { }
                try { WriteCounter?.Dispose(); } catch { }
                ReadCounter = null;
                WriteCounter = null;
            }
        }

        private static bool IsCounterError(Exception ex)
        {
            return ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception ||
                   ex is UnauthorizedAccessException || ex is System.Security.SecurityException ||
                   ex is ArgumentException || ex is IOException || ex is FormatException;
        }

        public IReadOnlyList<DiskIoReading> ReadCurrent(int sampleIntervalMs, out string warning)
        {
            warning = null;
            var sets = new List<DiskCounterSet>();

            try
            {
                string[] instances;
                try
                {
                    instances = new PerformanceCounterCategory("PhysicalDisk").GetInstanceNames() ?? Array.Empty<string>();
                }
                catch (Exception ex) when (IsCounterError(ex))
                {
                    warning = $"磁盘性能计数器 PhysicalDisk 枚举失败，跳过本次采集。{ex.GetType().Name}: {ex.Message}";
                    return Array.Empty<DiskIoReading>();
                }

                var diskInstances = instances
                    .Where(x => !string.Equals(x, "_Total", StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (diskInstances.Length == 0 && instances.Contains("_Total"))
                    diskInstances = new[] { "_Total" };

                foreach (var instance in diskInstances)
                {
                    var set = new DiskCounterSet { Name = instance };
                    try
                    {
                        set.ReadCounter = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", instance, true);
                        set.WriteCounter = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", instance, true);
                        set.ReadCounter.NextValue();
                        set.WriteCounter.NextValue();
                        sets.Add(set);
                    }
                    catch (Exception ex) when (IsCounterError(ex))
                    {
                        set.Dispose();
                        warning = warning ?? $"磁盘 {instance} 性能计数器初始化失败。{ex.Message}";
                    }
                }

                if (sets.Count == 0)
                {
                    warning = warning ?? "PhysicalDisk 未找到可用的磁盘实例，跳过本次采集。";
                    return Array.Empty<DiskIoReading>();
                }
                Thread.Sleep(sampleIntervalMs);

                var result = new List<DiskIoReading>();
                foreach (var set in sets)
                {
                    try
                    {
                        var readMBps = set.ReadCounter.NextValue() / 1024.0 / 1024.0;
                        var writeMBps = set.WriteCounter.NextValue() / 1024.0 / 1024.0;

                        result.Add(new DiskIoReading
                        {
                            Name = set.Name,
                            ReadMBps = Math.Round(readMBps, 3),
                            WriteMBps = Math.Round(writeMBps, 3)
                        });
                    }
                    catch (Exception ex) when (IsCounterError(ex))
                    {
                        warning = warning ?? $"磁盘 {set.Name} 性能计数器读取失败。{ex.Message}";
                    }
                }

                return result;
            }
            finally
            {
                foreach (var s in sets)
                {
                    try { s.Dispose(); } catch { }
                }
            }
        }
    }

    internal sealed class DiskCollectorRequest
    {
        public int SampleIntervalMs { get; set; } = 500;
    }

    internal sealed class DiskCollectorResponse
    {
        public bool Ok { get; set; }
        public List<DiskIoReading> Items { get; set; } = new List<DiskIoReading>();
        public string Error { get; set; }
    }

    internal sealed class DiskIoReading
    {
        public string Name { get; set; }
        public double? ReadMBps { get; set; }
        public double? WriteMBps { get; set; }
    }
}