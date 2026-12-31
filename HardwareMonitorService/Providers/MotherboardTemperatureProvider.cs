// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Core;
// using System;
// using System.Collections.Generic;
// using System.Linq;
// using System.Text;
// using System.Threading.Tasks;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class MotherboardTemperatureProvider : IDisposable
//     {
//         private readonly MotherboardTemperatureConfig _config;
//         private readonly AcpiThermalZoneProvider _acpi = new AcpiThermalZoneProvider();
//
//         public MotherboardTemperatureProvider(MotherboardTemperatureConfig config)
//         {
//             _config = config ?? new MotherboardTemperatureConfig();
//         }
//
//         public void Initialize()
//         {
//             if (_config.dump_all_zones_on_start)
//             {
//                 _acpi.DumpAllZones();
//             }
//         }
//
//         public double? ReadTemperatureC()
//         {
//             try
//             {
//                 var zone = _acpi.ReadByPreferredNames(_config.preferred_thermal_zone_names);
//
//                 if (zone != null && zone.TemperatureC.HasValue)
//                     return zone.TemperatureC.Value;
//
//                 return null;
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"Motherboard temperature read failed: {ex}");
//                 return null;
//             }
//         }
//
//         public void Dispose()
//         {
//             // _acpi?.Dispose();
//         }
//     }
// }

// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Core;
// using System;
// using System.Collections.Generic;
// using System.Diagnostics;
// using System.Globalization;
// using System.IO;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class MotherboardTemperatureProvider : IDisposable
//     {
//         private readonly MotherboardTemperatureConfig _config;
//
//         // 保留此实例仅用于服务启动时的 Dump 动作（属于一次性行为，不会造成持续泄漏）
//         private readonly AcpiThermalZoneProvider _acpi = new AcpiThermalZoneProvider();
//
//         public MotherboardTemperatureProvider(MotherboardTemperatureConfig config)
//         {
//             _config = config ?? new MotherboardTemperatureConfig();
//         }
//
//         public void Initialize()
//         {
//             if (_config.dump_all_zones_on_start)
//             {
//                 _acpi.DumpAllZones();
//             }
//         }
//
//         public double? ReadTemperatureC()
//         {
//             try
//             {
//                 // 获取当前正在运行的 EXE 的绝对路径
//                 string currentExe = Process.GetCurrentProcess().MainModule.FileName;
//
//                 // 将配置中的 preferred_thermal_zone_names 组合成以 "|" 分隔的字符串传给子进程
//                 string preferredNamesArg = _config.preferred_thermal_zone_names != null
//                     ? string.Join("|", _config.preferred_thermal_zone_names)
//                     : "";
//
//                 var startInfo = new ProcessStartInfo
//                 {
//                     FileName = currentExe,
//                     Arguments = $"--fetch-mb-temp \"{preferredNamesArg}\"",
//                     UseShellExecute = false,
//                     RedirectStandardOutput = true,  // 重定向标准输出以获取温度值
//                     RedirectStandardError = true,   // 重定向标准错误以捕获子进程崩溃
//                     CreateNoWindow = true,          // 隐藏窗口
//                     WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
//                 };
//
//                 using (var process = Process.Start(startInfo))
//                 {
//                     if (process == null) return null;
//
//                     // 读取输出（注意：需要在 WaitForExit 之前读取，防止管道死锁）
//                     string output = process.StandardOutput.ReadToEnd();
//                     string error = process.StandardError.ReadToEnd();
//
//                     // 设置 5 秒超时防死锁（WMI 有时会无限挂起）
//                     if (!process.WaitForExit(5000))
//                     {
//                         try { process.Kill(); } catch { }
//                         TkLog.Error("Motherboard temperature child process timed out.");
//                         return null;
//                     }
//
//                     // 记录子进程抛出的异常日志
//                     if (!string.IsNullOrWhiteSpace(error))
//                     {
//                         TkLog.Error($"Motherboard temperature child process error: {error.Trim()}");
//                     }
//
//                     // 解析结果
//                     if (!string.IsNullOrWhiteSpace(output))
//                     {
//                         string resultStr = output.Trim();
//                         if (resultStr == "NULL") return null;
//
//                         if (double.TryParse(resultStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double temp))
//                         {
//                             return temp;
//                         }
//                     }
//                 }
//
//                 return null;
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"Motherboard temperature read via sub-process failed: {ex}");
//                 return null;
//             }
//         }
//
//         public double? GetMotherboardTemperature(string preferredNamesArg)
//         {
//             // 获取当前服务所在的目录
//             string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
//             // 指向独立的极简子程序
//             string exePath = Path.Combine(baseDirectory, "WmiTempReader.exe");
//
//             if (!File.Exists(exePath))
//             {
//                 TkLog.Error($"找不到独立的 WMI 读取程序: {exePath}");
//                 return null;
//             }
//
//             var startInfo = new ProcessStartInfo
//             {
//                 FileName = exePath,
//                 Arguments = preferredNamesArg, // 例如 "TZ00|TZ01"
//                 UseShellExecute = false,
//                 RedirectStandardOutput = true,
//                 RedirectStandardError = true, // 同时捕获错误流
//                 CreateNoWindow = true
//             };
//
//             using (var process = Process.Start(startInfo))
//             {
//                 // 设置一个超时时间，防止 WMI 死锁导致子进程无限挂起
//                 process.WaitForExit(3000);
//
//                 if (!process.HasExited)
//                 {
//                     process.Kill();
//                     TkLog.Warn("WmiTempReader.exe 执行超时，已强制结束。");
//                     return null;
//                 }
//
//                 string error = process.StandardError.ReadToEnd();
//                 if (!string.IsNullOrWhiteSpace(error))
//                 {
//                     TkLog.Error($"Wmi读取子程序报错: {error}");
//                     return null;
//                 }
//
//                 string output = process.StandardOutput.ReadToEnd().Trim();
//
//                 if (output == "NULL")
//                     return null;
//
//                 if (double.TryParse(output, NumberStyles.Float, CultureInfo.InvariantCulture, out double temp))
//                 {
//                     return temp;
//                 }
//
//                 return null;
//             }
//         }
//
//         public void Dispose()
//         {
//             _acpi?.Dispose();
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
    /// <summary>通过主板采集进程读取指定 ACPI 热区的温度。</summary>
    public sealed class MotherboardTemperatureProvider : IDisposable
    {
        private readonly object _sync = new object();
        private readonly MotherboardTemperatureConfig _config;
        private bool _initialized;

        /// <summary>设置用于选择和记录主板热区的采集选项。</summary>
        /// <param name="config">热区选择与诊断配置，传入空值时采用默认设置。</param>
        public MotherboardTemperatureProvider(MotherboardTemperatureConfig config)
        {
            _config = config ?? new MotherboardTemperatureConfig();
        }

        /// <summary>初始化主板温度采集状态。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                _initialized = true;
                TkLog.Info("MotherboardTemperatureProvider initialized.");
            }
        }

        /// <summary>按热区配置请求一次主板温度采样。</summary>
        /// <returns>主板温度（摄氏度），没有有效读数时返回空值。</returns>
        public double? ReadTemperatureC()
        {
            lock (_sync)
            {
                if (!_initialized)
                    Initialize();

                try
                {
                    var request = new MotherboardCollectorRequest
                    {
                        PreferredThermalZoneNames = _config.preferred_thermal_zone_names ?? Array.Empty<string>(),
                        DumpAllZonesOnStart = _config.dump_all_zones_on_start
                    };

                    var resp = SubprocessOneShotRunner.RunJson<MotherboardCollectorResponse>(
                        "HardwareMonitorMotherboardCollector.exe",
                        "--once",
                        request,
                        TimeSpan.FromSeconds(12));

                    if (resp == null || !resp.Ok)
                        return null;

                    return resp.TemperatureC;
                }
                catch (Exception ex)
                {
                    TkLog.Error($"Motherboard temperature read failed: {ex}");
                    return null;
                }
            }
        }

        /// <summary>重置主板温度采集器的初始化状态。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }

        private sealed class MotherboardCollectorRequest
        {
            public string[] PreferredThermalZoneNames { get; set; } = Array.Empty<string>();
            public bool DumpAllZonesOnStart { get; set; }
        }

        private sealed class MotherboardCollectorResponse
        {
            public bool Ok { get; set; }
            public double? TemperatureC { get; set; }
            public string Error { get; set; }
        }
    }
}