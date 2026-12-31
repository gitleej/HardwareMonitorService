// using Com.Tk.Logger.Client;
// using LibreHardwareMonitor.Hardware;
// using System;
// using System.Collections.Generic;
// using System.Linq;
//
// namespace HardwareMonitorService.Providers
// {
//     /// <summary>
//     /// [优化] 合并原先两个独立的 LibreHardwareMonitor Computer：
//     /// - NvidiaTemperatureProvider
//     /// - NvidiaVramProvider
//     ///
//     /// 统一成一个 Computer，减少长期驻留 native 图谱的数量，
//     /// 避免重复初始化和重复遍历造成的内存增长风险。
//     /// </summary>
//     public sealed class NvidiaHardwareProvider : IDisposable
//     {
//         public sealed class NvidiaHardwareReading
//         {
//             public double? TemperatureC { get; set; }
//             public double? VramUsagePercent { get; set; }
//             public double? VramUsedGB { get; set; }
//             public double? VramTotalGB { get; set; }
//         }
//
//         private readonly object _sync = new object();
//         private readonly Computer _computer;
//         private bool _initialized;
//
//         public NvidiaHardwareProvider()
//         {
//             _computer = new Computer
//             {
//                 IsGpuEnabled = true,
//                 IsCpuEnabled = false,
//                 IsMemoryEnabled = false,
//                 IsMotherboardEnabled = false,
//                 IsStorageEnabled = false,
//                 IsControllerEnabled = false,
//                 IsNetworkEnabled = false,
//                 IsBatteryEnabled = false
//             };
//         }
//
//         public void Initialize()
//         {
//             lock (_sync)
//             {
//                 if (_initialized)
//                     return;
//
//                 try
//                 {
//                     _computer.Open();
//                     _computer.Accept(new UpdateVisitor());
//                     _initialized = true;
//                     TkLog.Info("NvidiaHardwareProvider initialized.");
//                 }
//                 catch (Exception ex)
//                 {
//                     _initialized = false;
//                     TkLog.Error($"NvidiaHardwareProvider init failed: {ex}");
//                 }
//             }
//         }
//
//         public NvidiaHardwareReading ReadCurrent()
//         {
//             lock (_sync)
//             {
//                 if (!_initialized)
//                     Initialize();
//
//                 if (!_initialized)
//                     return new NvidiaHardwareReading();
//
//                 try
//                 {
//                     _computer.Accept(new UpdateVisitor());
//
//                     var temperatures = new List<double>();
//                     double? usedMb = null;
//                     double? totalMb = null;
//                     double? loadPercent = null;
//
//                     foreach (var hw in EnumerateHardware())
//                     {
//                         if (hw.HardwareType != HardwareType.GpuNvidia)
//                             continue;
//
//                         foreach (var sensor in hw.Sensors)
//                         {
//                             if (!sensor.Value.HasValue)
//                                 continue;
//
//                             var sensorName = sensor.Name ?? string.Empty;
//
//                             // [优化] 温度只取 NVIDIA GPU 相关温度，不保留任何额外状态
//                             if (sensor.SensorType == SensorType.Temperature)
//                             {
//                                 if (sensorName.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("Temperature", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     temperatures.Add(sensor.Value.Value);
//                                 }
//                             }
//
//                             // [优化] 显存优先读 Used/Total，避免多个来源叠加持有更多中间对象
//                             if (sensor.SensorType == SensorType.SmallData)
//                             {
//                                 if (sensorName.IndexOf("GPU Memory Used", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("D3D Dedicated Memory Used", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     usedMb = sensor.Value.Value;
//                                 }
//
//                                 if (sensorName.IndexOf("GPU Memory Total", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("D3D Dedicated Memory Total", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     totalMb = sensor.Value.Value;
//                                 }
//                             }
//
//                             // [优化] 如果没有 Used/Total，至少保留 Load 百分比作为兜底
//                             if (sensor.SensorType == SensorType.Load)
//                             {
//                                 if (sensorName.IndexOf("GPU Memory", StringComparison.OrdinalIgnoreCase) >= 0 &&
//                                     sensorName.IndexOf("Controller", StringComparison.OrdinalIgnoreCase) < 0)
//                                 {
//                                     loadPercent = sensor.Value.Value;
//                                 }
//                             }
//                         }
//                     }
//
//                     double? temperatureC = temperatures.Count > 0 ? (double?)Math.Round(temperatures.Max(), 1) : null;
//
//                     double? vramUsagePercent = null;
//                     double? vramUsedGB = null;
//                     double? vramTotalGB = null;
//
//                     if (usedMb.HasValue && totalMb.HasValue && totalMb.Value > 0)
//                     {
//                         vramUsedGB = Math.Round(usedMb.Value / 1024.0, 2);
//                         vramTotalGB = Math.Round(totalMb.Value / 1024.0, 2);
//                         vramUsagePercent = Math.Round(usedMb.Value / totalMb.Value * 100.0, 2);
//                     }
//                     else if (loadPercent.HasValue)
//                     {
//                         // [优化] 只作为兜底，不构造额外对象
//                         vramUsagePercent = Math.Round(loadPercent.Value, 2);
//                     }
//
//                     return new NvidiaHardwareReading
//                     {
//                         TemperatureC = temperatureC,
//                         VramUsagePercent = vramUsagePercent,
//                         VramUsedGB = vramUsedGB,
//                         VramTotalGB = vramTotalGB
//                     };
//                 }
//                 catch (Exception ex)
//                 {
//                     TkLog.Error($"NvidiaHardwareProvider read failed: {ex}");
//                     return new NvidiaHardwareReading();
//                 }
//             }
//         }
//
//         public void Dispose()
//         {
//             lock (_sync)
//             {
//                 if (!_initialized)
//                     return;
//
//                 try
//                 {
//                     _computer.Close();
//                 }
//                 catch
//                 {
//                 }
//                 finally
//                 {
//                     _initialized = false;
//                 }
//             }
//         }
//
//         private IEnumerable<IHardware> EnumerateHardware()
//         {
//             foreach (var root in _computer.Hardware)
//             {
//                 foreach (var hw in EnumerateRecursive(root))
//                     yield return hw;
//             }
//         }
//
//         private IEnumerable<IHardware> EnumerateRecursive(IHardware hw)
//         {
//             if (hw == null)
//                 yield break;
//
//             yield return hw;
//
//             if (hw.SubHardware != null)
//             {
//                 foreach (var sub in hw.SubHardware)
//                 {
//                     foreach (var child in EnumerateRecursive(sub))
//                         yield return child;
//                 }
//             }
//         }
//
//         private sealed class UpdateVisitor : IVisitor
//         {
//             public void VisitComputer(IComputer computer)
//             {
//                 computer.Traverse(this);
//             }
//
//             public void VisitHardware(IHardware hardware)
//             {
//                 hardware.Update();
//
//                 foreach (var subHardware in hardware.SubHardware)
//                     subHardware.Update();
//             }
//
//             public void VisitSensor(ISensor sensor) { }
//             public void VisitParameter(IParameter parameter) { }
//         }
//     }
// }

// using Com.Tk.Logger.Client;
// using LibreHardwareMonitor.Hardware;
// using System;
// using System.Collections.Generic;
// using System.Linq;
//
// namespace HardwareMonitorService.Providers
// {
//     /// <summary>
//     /// [优化] 支持多张 NVIDIA 显卡并发监控的硬件提供者
//     /// </summary>
//     public sealed class NvidiaHardwareProvider : IDisposable
//     {
//         public sealed class NvidiaHardwareReading
//         {
//             // 【新增】用于在多卡环境下辨别具体的硬件
//             public string Name { get; set; }
//             public string Identifier { get; set; }
//
//             public double? TemperatureC { get; set; }
//             public double? VramUsagePercent { get; set; }
//             public double? VramUsedGB { get; set; }
//             public double? VramTotalGB { get; set; }
//         }
//
//         private readonly object _sync = new object();
//         private readonly Computer _computer;
//         private bool _initialized;
//
//         public NvidiaHardwareProvider()
//         {
//             _computer = new Computer
//             {
//                 IsGpuEnabled = true,
//                 IsCpuEnabled = false,
//                 IsMemoryEnabled = false,
//                 IsMotherboardEnabled = false,
//                 IsStorageEnabled = false,
//                 IsControllerEnabled = false,
//                 IsNetworkEnabled = false,
//                 IsBatteryEnabled = false
//             };
//         }
//
//         public void Initialize()
//         {
//             lock (_sync)
//             {
//                 if (_initialized)
//                     return;
//
//                 try
//                 {
//                     _computer.Open();
//                     _computer.Accept(new UpdateVisitor());
//                     _initialized = true;
//                     TkLog.Info("NvidiaHardwareProvider initialized.");
//                 }
//                 catch (Exception ex)
//                 {
//                     _initialized = false;
//                     TkLog.Error($"NvidiaHardwareProvider init failed: {ex}");
//                 }
//             }
//         }
//
//         // 【修改】返回值从单体对象改为只读列表，适配多卡
//         public IReadOnlyList<NvidiaHardwareReading> ReadCurrent()
//         {
//             lock (_sync)
//             {
//                 var resultList = new List<NvidiaHardwareReading>();
//
//                 if (!_initialized)
//                     Initialize();
//
//                 if (!_initialized)
//                     return resultList;
//
//                 try
//                 {
//                     _computer.Accept(new UpdateVisitor());
//
//                     foreach (var hw in EnumerateHardware())
//                     {
//                         if (hw.HardwareType != HardwareType.GpuNvidia)
//                             continue;
//
//                         // 【核心修复】将变量移入循环内部，确保每张卡的数据完全隔离
//                         var temperatures = new List<double>();
//                         double? usedMb = null;
//                         double? totalMb = null;
//                         double? loadPercent = null;
//
//                         // 新增：优先级标记位
//                         bool hasNvapiUsed = false;
//                         bool hasNvapiTotal = false;
//
//                         foreach (var sensor in hw.Sensors)
//                         {
//                             if (!sensor.Value.HasValue)
//                                 continue;
//
//                             var sensorName = sensor.Name ?? string.Empty;
//
//                             // 1. 采集温度 (保持不变)
//                             if (sensor.SensorType == SensorType.Temperature)
//                             {
//                                 if (sensorName.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) >= 0 ||
//                                     sensorName.IndexOf("Temperature", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     temperatures.Add(sensor.Value.Value);
//                                 }
//                             }
//
//                             // 2. 采集显存量 (引入优先级防覆盖机制)
//                             if (sensor.SensorType == SensorType.SmallData)
//                             {
//                                 // --- 优先截获 NVAPI 原生数据 ---
//                                 if (sensorName.IndexOf("GPU Memory Used", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     usedMb = sensor.Value.Value;
//                                     hasNvapiUsed = true; // 锁定准确数据
//                                 }
//                                 else if (sensorName.IndexOf("GPU Memory Total", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     totalMb = sensor.Value.Value;
//                                     hasNvapiTotal = true; // 锁定准确数据
//                                 }
//
//                                 // --- 退而求其次截获 D3D 数据 (仅当没有拿到原生数据时才采用) ---
//                                 else if (!hasNvapiUsed && sensorName.IndexOf("D3D Dedicated Memory Used", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     usedMb = sensor.Value.Value;
//                                 }
//                                 else if (!hasNvapiTotal && sensorName.IndexOf("D3D Dedicated Memory Total", StringComparison.OrdinalIgnoreCase) >= 0)
//                                 {
//                                     totalMb = sensor.Value.Value;
//                                 }
//                             }
//
//                             // 3. 采集显存利用率 (兜底逻辑保持不变)
//                             if (sensor.SensorType == SensorType.Load)
//                             {
//                                 if (sensorName.IndexOf("GPU Memory", StringComparison.OrdinalIgnoreCase) >= 0 &&
//                                     sensorName.IndexOf("Controller", StringComparison.OrdinalIgnoreCase) < 0)
//                                 {
//                                     loadPercent = sensor.Value.Value;
//                                 }
//                             }
//                         }
//
//                         // 计算当前这张显卡的数据快照
//                         double? temperatureC = temperatures.Count > 0 ? (double?)Math.Round(temperatures.Max(), 1) : null;
//                         double? vramUsagePercent = null;
//                         double? vramUsedGB = null;
//                         double? vramTotalGB = null;
//
//                         if (usedMb.HasValue && totalMb.HasValue && totalMb.Value > 0)
//                         {
//                             vramUsedGB = Math.Round(usedMb.Value / 1024.0, 2);
//                             vramTotalGB = Math.Round(totalMb.Value / 1024.0, 2);
//                             vramUsagePercent = Math.Round(usedMb.Value / totalMb.Value * 100.0, 2);
//                         }
//                         else if (loadPercent.HasValue)
//                         {
//                             vramUsagePercent = Math.Round(loadPercent.Value, 2);
//                         }
//
//                         // 将当前显卡的数据打包追加到列表中
//                         resultList.Add(new NvidiaHardwareReading
//                         {
//                             Name = hw.Name,                                 // 例如: "NVIDIA GeForce RTX 4090"
//                             Identifier = hw.Identifier?.ToString(),         // 例如: "/nvidiagpu/0"
//                             TemperatureC = temperatureC,
//                             VramUsagePercent = vramUsagePercent,
//                             VramUsedGB = vramUsedGB,
//                             VramTotalGB = vramTotalGB
//                         });
//                     }
//                 }
//                 catch (Exception ex)
//                 {
//                     TkLog.Error($"NvidiaHardwareProvider read failed: {ex}");
//                 }
//
//                 return resultList;
//             }
//         }
//
//         public void Dispose()
//         {
//             lock (_sync)
//             {
//                 if (!_initialized)
//                     return;
//
//                 try
//                 {
//                     _computer.Close();
//                 }
//                 catch
//                 {
//                 }
//                 finally
//                 {
//                     _initialized = false;
//                 }
//             }
//         }
//
//         private IEnumerable<IHardware> EnumerateHardware()
//         {
//             foreach (var root in _computer.Hardware)
//             {
//                 foreach (var hw in EnumerateRecursive(root))
//                     yield return hw;
//             }
//         }
//
//         private IEnumerable<IHardware> EnumerateRecursive(IHardware hw)
//         {
//             if (hw == null)
//                 yield break;
//
//             yield return hw;
//
//             if (hw.SubHardware != null)
//             {
//                 foreach (var sub in hw.SubHardware)
//                 {
//                     foreach (var child in EnumerateRecursive(sub))
//                         yield return child;
//                 }
//             }
//         }
//
//         private sealed class UpdateVisitor : IVisitor
//         {
//             public void VisitComputer(IComputer computer)
//             {
//                 computer.Traverse(this);
//             }
//
//             public void VisitHardware(IHardware hardware)
//             {
//                 hardware.Update();
//
//                 foreach (var subHardware in hardware.SubHardware)
//                     subHardware.Update();
//             }
//
//             public void VisitSensor(ISensor sensor) { }
//             public void VisitParameter(IParameter parameter) { }
//         }
//     }
// }

using Com.Tk.Logger.Client;
using System;
using System.Collections.Generic;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过独立采集进程按显卡读取 NVIDIA 温度和显存数据。</summary>
    public sealed class NvidiaHardwareProvider : IDisposable
    {

        /// <summary>一张 NVIDIA 显卡的设备标识和传感器读数。</summary>
        public sealed class NvidiaHardwareReading
        {
            // 【新增】用于在多卡环境下辨别具体的硬件
            /// <summary>显卡的硬件名称。</summary>
            public string Name { get; set; }
            /// <summary>用于区分不同显卡实例的硬件标识符。</summary>
            public string Identifier { get; set; }
        
            /// <summary>显卡温度（摄氏度）。</summary>
            public double? TemperatureC { get; set; }
            /// <summary>显存使用率（百分比）。</summary>
            public double? VramUsagePercent { get; set; }
            /// <summary>已用显存容量（GB）。</summary>
            public double? VramUsedGB { get; set; }
            /// <summary>显存总容量（GB）。</summary>
            public double? VramTotalGB { get; set; }
        }

        private readonly object _sync = new object();
        private bool _initialized;

        /// <summary>初始化 NVIDIA 多显卡采集状态。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                _initialized = true;
                TkLog.Info("NvidiaHardwareProvider initialized.");
            }
        }

        /// <summary>请求一次 NVIDIA 显卡采样，并保留每张显卡的独立读数。</summary>
        /// <returns>各显卡的采样结果，无可用显卡或采集失败时返回空列表。</returns>
        public IReadOnlyList<NvidiaHardwareReading> ReadCurrent()
        {
            lock (_sync)
            {
                if (!_initialized)
                    Initialize();

                try
                {
                    var resp = SubprocessOneShotRunner.RunJson<NvidiaCollectorResponse>(
                        "HardwareMonitorNvidiaCollector.exe",
                        "--once",
                        null,
                        TimeSpan.FromSeconds(20));

                    if (resp == null || !resp.Ok)
                        return new List<NvidiaHardwareReading>();

                    return resp.Items ?? new List<NvidiaHardwareReading>();
                }
                catch (Exception ex)
                {
                    TkLog.Error($"NvidiaHardwareProvider read failed: {ex}");
                    return new List<NvidiaHardwareReading>();
                }
            }
        }

        /// <summary>重置 NVIDIA 多显卡采集器的初始化状态。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }

        private sealed class NvidiaCollectorResponse
        {
            public bool Ok { get; set; }
            public List<NvidiaHardwareReading> Items { get; set; } = new List<NvidiaHardwareReading>();
            public string Error { get; set; }
        }
    }
}