using Com.Tk.Logger.Client;
using LibreHardwareMonitor.Hardware;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过 LibreHardwareMonitor 汇总 NVIDIA 显卡的显存用量。</summary>
    public sealed class NvidiaVramProvider : IDisposable
    {
        private readonly Computer _computer;
        private bool _initialized;

        /// <summary>多张显卡的显存汇总结果，缺少容量数据时可仅包含使用率。</summary>
        public sealed class NvidiaVramReading
        {
            /// <summary>优先按已用显存与总显存的比值计算的使用率（百分比），缺少容量时取最高负载读数。</summary>
            public double? UsagePercent { get; set; }
            /// <summary>各显卡报告的已用显存之和（GB）。</summary>
            public double? UsedGB { get; set; }
            /// <summary>各显卡报告的显存总容量之和（GB）。</summary>
            public double? TotalGB { get; set; }
        }

        /// <summary>创建仅启用显卡监控的硬件访问对象。</summary>
        public NvidiaVramProvider()
        {
            _computer = new Computer
            {
                IsGpuEnabled = true,
                IsCpuEnabled = false,
                IsMemoryEnabled = false,
                IsMotherboardEnabled = false,
                IsStorageEnabled = false,
                IsControllerEnabled = false,
                IsNetworkEnabled = false,
                IsBatteryEnabled = false
            };
        }

        /// <summary>打开硬件监控接口并首次更新显存传感器。</summary>
        public void Initialize()
        {
            if (_initialized)
                return;

            try
            {
                _computer.Open();
                _computer.Accept(new UpdateVisitor());
                _initialized = true;
                TkLog.Info("NvidiaVramProvider initialized.");
            }
            catch (Exception ex)
            {
                _initialized = false;
                TkLog.Error($"NvidiaVramProvider init failed: {ex}");
            }
        }

        /// <summary>汇总可用的显存容量读数，并计算显存使用率。</summary>
        /// <returns>显存使用情况，无法获取的指标为空。</returns>
        public NvidiaVramReading ReadCurrent()
        {
            if (!_initialized)
                Initialize();

            if (!_initialized)
                return new NvidiaVramReading();

            try
            {
                _computer.Accept(new UpdateVisitor());

                double usedMbSum = 0;
                double totalMbSum = 0;
                bool hasUsed = false;
                bool hasTotal = false;

                double? fallbackLoadPercent = null;

                foreach (var hw in EnumerateHardware())
                {
                    if (hw.HardwareType != HardwareType.GpuNvidia)
                        continue;

                    double? gpuUsedMb = null;
                    double? gpuTotalMb = null;
                    double? gpuLoadPercent = null;

                    foreach (var sensor in hw.Sensors)
                    {
                        if (!sensor.Value.HasValue)
                            continue;

                        var name = sensor.Name ?? string.Empty;

                        if (sensor.SensorType == SensorType.SmallData)
                        {
                            if (ContainsAny(name, "GPU Memory Used", "D3D Dedicated Memory Used"))
                                gpuUsedMb = sensor.Value.Value;

                            if (ContainsAny(name, "GPU Memory Total", "D3D Dedicated Memory Total"))
                                gpuTotalMb = sensor.Value.Value;
                        }
                        else if (sensor.SensorType == SensorType.Load)
                        {
                            if (ContainsAny(name, "GPU Memory") &&
                                !ContainsAny(name, "Controller", "Used", "Free"))
                            {
                                gpuLoadPercent = sensor.Value.Value;
                            }
                        }
                    }

                    if (gpuUsedMb.HasValue)
                    {
                        usedMbSum += gpuUsedMb.Value;
                        hasUsed = true;
                    }

                    if (gpuTotalMb.HasValue)
                    {
                        totalMbSum += gpuTotalMb.Value;
                        hasTotal = true;
                    }

                    if (gpuLoadPercent.HasValue)
                    {
                        fallbackLoadPercent = fallbackLoadPercent.HasValue
                            ? Math.Max(fallbackLoadPercent.Value, gpuLoadPercent.Value)
                            : gpuLoadPercent.Value;
                    }
                }

                if (hasUsed && hasTotal && totalMbSum > 0)
                {
                    return new NvidiaVramReading
                    {
                        UsagePercent = Math.Round(usedMbSum / totalMbSum * 100.0, 2),
                        UsedGB = Math.Round(usedMbSum / 1024.0, 2),
                        TotalGB = Math.Round(totalMbSum / 1024.0, 2)
                    };
                }

                if (fallbackLoadPercent.HasValue)
                {
                    return new NvidiaVramReading
                    {
                        UsagePercent = Math.Round(fallbackLoadPercent.Value, 2),
                        UsedGB = null,
                        TotalGB = null
                    };
                }

                return new NvidiaVramReading();
            }
            catch (Exception ex)
            {
                TkLog.Error($"NvidiaVramProvider read failed: {ex}");
                return new NvidiaVramReading();
            }
        }

        private IEnumerable<IHardware> EnumerateHardware()
        {
            foreach (var root in _computer.Hardware)
            {
                foreach (var hw in EnumerateRecursive(root))
                    yield return hw;
            }
        }

        private IEnumerable<IHardware> EnumerateRecursive(IHardware hw)
        {
            if (hw == null)
                yield break;

            yield return hw;

            if (hw.SubHardware != null)
            {
                foreach (var sub in hw.SubHardware)
                {
                    foreach (var child in EnumerateRecursive(sub))
                        yield return child;
                }
            }
        }

        private static bool ContainsAny(string text, params string[] keywords)
        {
            if (string.IsNullOrEmpty(text) || keywords == null)
                return false;

            foreach (var k in keywords)
            {
                if (text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        /// <summary>关闭已打开的显存监控接口。</summary>
        public void Dispose()
        {
            try
            {
                if (_initialized)
                {
                    _computer.Close();
                    _initialized = false;
                }
            }
            catch
            {
            }
        }

        private sealed class UpdateVisitor : IVisitor
        {
            public void VisitComputer(IComputer computer) => computer.Traverse(this);

            public void VisitHardware(IHardware hardware)
            {
                hardware.Update();
                foreach (var subHardware in hardware.SubHardware)
                    subHardware.Update();
            }

            public void VisitSensor(ISensor sensor) { }
            public void VisitParameter(IParameter parameter) { }
        }
    }
}