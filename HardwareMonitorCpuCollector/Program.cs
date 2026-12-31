// using Newtonsoft.Json;
// using System;
// using System.Diagnostics;
// using System.IO;
// using System.Threading;
//
// namespace HardwareMonitorCpuCollector
// {
//     internal static class Program
//     {
//         [STAThread]
//         private static int Main()
//         {
//             try
//             {
//                 Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
//
//                 var collector = new CpuCollector();
//                 var value = collector.ReadCpuUsagePercent();
//
//                 var resp = new CpuCollectorResponse
//                 {
//                     Ok = true,
//                     CpuUsagePercent = value
//                 };
//
//                 Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
//                 Console.Out.Flush();
//                 return 0;
//             }
//             catch (Exception ex)
//             {
//                 var resp = new CpuCollectorResponse
//                 {
//                     Ok = false,
//                     Error = ex.ToString()
//                 };
//
//                 try
//                 {
//                     Console.Error.WriteLine(ex);
//                     Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
//                     Console.Out.Flush();
//                 }
//                 catch
//                 {
//                 }
//
//                 return 1;
//             }
//         }
//     }
//
//     internal sealed class CpuCollector
//     {
//         public double? ReadCpuUsagePercent()
//         {
//             using (var counter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true))
//             {
//                 _ = counter.NextValue();
//                 Thread.Sleep(500);
//                 return Math.Round(counter.NextValue(), 2);
//             }
//         }
//     }
//
//     internal sealed class CpuCollectorResponse
//     {
//         public bool Ok { get; set; }
//         public double? CpuUsagePercent { get; set; }
//         public string Error { get; set; }
//     }
// }
using Newtonsoft.Json;
using System;
using System.IO;
using System.Runtime.InteropServices;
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
                Console.OutputEncoding = new System.Text.UTF8Encoding(false);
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
                    CpuUsagePercent = null,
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
            if (!NativeMethods.GetSystemTimes(out var idle1, out var kernel1, out var user1))
                return null;

            Thread.Sleep(500);

            if (!NativeMethods.GetSystemTimes(out var idle2, out var kernel2, out var user2))
                return null;

            var idleDiff = FileTimeToUInt64(idle2) - FileTimeToUInt64(idle1);
            var kernelDiff = FileTimeToUInt64(kernel2) - FileTimeToUInt64(kernel1);
            var userDiff = FileTimeToUInt64(user2) - FileTimeToUInt64(user1);

            // kernel time includes idle time
            var system = kernelDiff + userDiff;
            if (system == 0)
                return null;

            var busy = system - idleDiff;
            var usage = busy * 100.0 / system;

            if (double.IsNaN(usage) || double.IsInfinity(usage))
                return null;

            if (usage < 0)
                usage = 0;
            if (usage > 100)
                usage = 100;

            return Math.Round(usage, 2);
        }

        private static ulong FileTimeToUInt64(FILETIME ft)
        {
            return ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
        }
    }

    internal sealed class CpuCollectorResponse
    {
        public bool Ok { get; set; }
        public double? CpuUsagePercent { get; set; }
        public string Error { get; set; }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    internal static class NativeMethods
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);
    }
}