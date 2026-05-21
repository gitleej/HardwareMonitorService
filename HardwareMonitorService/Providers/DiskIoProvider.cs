using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace HardwareMonitorService.Providers
{
    public sealed class DiskIoProvider : IDisposable
    {
        private sealed class DiskCounterSet : IDisposable
        {
            public string Name { get; set; }
            public PerformanceCounter ReadCounter { get; set; }
            public PerformanceCounter WriteCounter { get; set; }

            public void Dispose()
            {
                ReadCounter?.Dispose();
                WriteCounter?.Dispose();
                ReadCounter = null;
                WriteCounter = null;
            }
        }

        private readonly List<DiskCounterSet> _sets = new List<DiskCounterSet>();

        public void Initialize()
        {
            try
            {
                _sets.Clear();

                var category = new PerformanceCounterCategory("PhysicalDisk");
                var instances = category.GetInstanceNames();

                var diskInstances = instances
                    .Where(x => !string.Equals(x, "_Total", StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (diskInstances.Length == 0 && instances.Contains("_Total"))
                {
                    diskInstances = new[] { "_Total" };
                }

                foreach (var instance in diskInstances)
                {
                    var read = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", instance, true);
                    var write = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", instance, true);

                    _ = read.NextValue();
                    _ = write.NextValue();

                    _sets.Add(new DiskCounterSet
                    {
                        Name = instance,
                        ReadCounter = read,
                        WriteCounter = write
                    });
                }
                TkLog.Info($"Disk IO provider initialized with instances: {string.Join(", ", _sets.Select(s => s.Name))}");
            }
            catch (Exception ex)
            {
                TkLog.Error($"Disk IO provider init failed: {ex}");
                Dispose();
            }
        }

        public IReadOnlyList<DiskIoReading> ReadCurrent()
        {
            var result = new List<DiskIoReading>();

            try
            {
                foreach (var set in _sets)
                {
                    if (set.ReadCounter == null || set.WriteCounter == null)
                        continue;

                    var readMBps = set.ReadCounter.NextValue() / 1024.0 / 1024.0;
                    var writeMBps = set.WriteCounter.NextValue() / 1024.0 / 1024.0;

                    result.Add(new DiskIoReading
                    {
                        Name = set.Name,
                        ReadMBps = Math.Round(readMBps, 3),
                        WriteMBps = Math.Round(writeMBps, 3)
                    });
                }
            }
            catch (Exception ex)
            {
                TkLog.Error($"Disk IO read failed: {ex}");
            }

            return result;
        }

        public void Dispose()
        {
            foreach (var set in _sets)
            {
                set.Dispose();
            }

            _sets.Clear();
        }
    }
}