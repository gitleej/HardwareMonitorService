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
                Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

                var requestJson = Console.In.ReadToEnd();
                var request = string.IsNullOrWhiteSpace(requestJson)
                    ? new DiskCollectorRequest()
                    : JsonConvert.DeserializeObject<DiskCollectorRequest>(requestJson) ?? new DiskCollectorRequest();

                var collector = new DiskCollector();
                var items = collector.ReadCurrent(Math.Max(100, request.SampleIntervalMs));

                var resp = new DiskCollectorResponse
                {
                    Ok = true,
                    Items = items?.ToList() ?? new List<DiskIoReading>()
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

        public IReadOnlyList<DiskIoReading> ReadCurrent(int sampleIntervalMs)
        {
            var sets = new List<DiskCounterSet>();

            try
            {
                var category = new PerformanceCounterCategory("PhysicalDisk");
                var instances = category.GetInstanceNames() ?? Array.Empty<string>();

                var diskInstances = instances
                    .Where(x => !string.Equals(x, "_Total", StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (diskInstances.Length == 0 && instances.Contains("_Total"))
                    diskInstances = new[] { "_Total" };

                foreach (var instance in diskInstances)
                {
                    try
                    {
                        var read = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", instance, true);
                        var write = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", instance, true);
                        _ = read.NextValue();
                        _ = write.NextValue();

                        sets.Add(new DiskCounterSet
                        {
                            Name = instance,
                            ReadCounter = read,
                            WriteCounter = write
                        });
                    }
                    catch
                    {
                    }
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
                    catch
                    {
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