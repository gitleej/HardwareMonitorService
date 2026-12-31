using Newtonsoft.Json;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace HardwareMonitorMemoryCollector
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

                var reading = MemoryCollector.ReadCurrent();
                var resp = new MemoryCollectorResponse
                {
                    Ok = true,
                    Reading = reading
                };

                Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                Console.Out.Flush();
                return 0;
            }
            catch (Exception ex)
            {
                var resp = new MemoryCollectorResponse
                {
                    Ok = false,
                    Error = ex.ToString(),
                    Reading = new MemoryUsageReading()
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

    internal static class MemoryCollector
    {
        public static MemoryUsageReading ReadCurrent()
        {
            var ms = new MEMORYSTATUSEX();
            ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));

            if (!GlobalMemoryStatusEx(ref ms))
                throw new InvalidOperationException("GlobalMemoryStatusEx failed.");

            var totalPhysGB = ms.ullTotalPhys / 1024d / 1024d / 1024d;
            var availPhysGB = ms.ullAvailPhys / 1024d / 1024d / 1024d;
            var usedPhysGB = totalPhysGB - availPhysGB;
            var physPct = ms.dwMemoryLoad;

            var totalVirtualGB = ms.ullTotalVirtual / 1024d / 1024d / 1024d;
            var availVirtualGB = ms.ullAvailVirtual / 1024d / 1024d / 1024d;
            var usedVirtualGB = totalVirtualGB - availVirtualGB;
            var virtualPct = totalVirtualGB > 0 ? usedVirtualGB / totalVirtualGB * 100.0 : (double?)null;

            return new MemoryUsageReading
            {
                PhysicalUsagePercent = Math.Round((double)physPct, 2),
                PhysicalUsedGB = Math.Round(usedPhysGB, 2),
                PhysicalTotalGB = Math.Round(totalPhysGB, 2),
                VirtualUsagePercent = virtualPct.HasValue ? (double?)Math.Round(virtualPct.Value, 2) : null,
                VirtualUsedGB = Math.Round(usedVirtualGB, 2),
                VirtualTotalGB = Math.Round(totalVirtualGB, 2)
            };
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
    }

    internal sealed class MemoryCollectorResponse
    {
        public bool Ok { get; set; }
        public MemoryUsageReading Reading { get; set; } = new MemoryUsageReading();
        public string Error { get; set; }
    }

    internal sealed class MemoryUsageReading
    {
        public double? PhysicalUsagePercent { get; set; }
        public double? PhysicalUsedGB { get; set; }
        public double? PhysicalTotalGB { get; set; }

        public double? VirtualUsagePercent { get; set; }
        public double? VirtualUsedGB { get; set; }
        public double? VirtualTotalGB { get; set; }
    }
}