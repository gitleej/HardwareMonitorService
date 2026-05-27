using Newtonsoft.Json;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace HardwareMonitorCpuCollector
{
    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            try
            {
                Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

                var collector = new CpuCollector();
                var value = collector.ReadCpuUsagePercent();

                var resp = new CpuCollectorResponse
                {
                    Ok = true,
                    CpuUsagePercent = value
                };

                Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                Console.Out.Flush();
                return 0;
            }
            catch (Exception ex)
            {
                var resp = new CpuCollectorResponse
                {
                    Ok = false,
                    Error = ex.ToString()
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

    internal sealed class CpuCollector
    {
        public double? ReadCpuUsagePercent()
        {
            using (var counter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true))
            {
                _ = counter.NextValue();
                Thread.Sleep(500);
                return Math.Round(counter.NextValue(), 2);
            }
        }
    }

    internal sealed class CpuCollectorResponse
    {
        public bool Ok { get; set; }
        public double? CpuUsagePercent { get; set; }
        public string Error { get; set; }
    }
}