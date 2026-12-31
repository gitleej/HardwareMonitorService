using Com.Tk.Logger.Client;
using LibreHardwareMonitor.Hardware;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过 LibreHardwareMonitor 读取 NVIDIA 显卡的温度传感器。</summary>
    public sealed class NvidiaTemperatureProvider : IDisposable
    {
        private readonly Computer _computer;
        private bool _initialized;

        private sealed class TempSample
        {
            public string Name { get; set; }
            public double Value { get; set; }
        }

        /// <summary>创建仅启用显卡监控的硬件访问对象。</summary>
        public NvidiaTemperatureProvider()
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

        /// <summary>打开硬件监控接口并首次更新传感器读数。</summary>
        public void Initialize()
        {
            if (_initialized)
                return;

            try
            {
                _computer.Open();
                _computer.Accept(new UpdateVisitor());
                _initialized = true;
                TkLog.Info("NvidiaTemperatureProvider initialized.");
            }
            catch (Exception ex)
            {
                _initialized = false;
                TkLog.Error($"NvidiaTemperatureProvider init failed: {ex}");
            }
        }

        /// <summary>优先取核心等首选温度传感器的最大值，缺失时取全部显卡温度的最大值。</summary>
        /// <returns>温度（摄氏度），没有有效读数时返回空值。</returns>
        public double? ReadTemperatureC()
        {
            if (!_initialized)
                Initialize();

            if (!_initialized)
                return null;

            try
            {
                _computer.Accept(new UpdateVisitor());

                var samples = new List<TempSample>();

                foreach (var hw in EnumerateHardware())
                {
                    if (hw.HardwareType != HardwareType.GpuNvidia)
                        continue;

                    foreach (var sensor in hw.Sensors)
                    {
                        if (sensor.SensorType != SensorType.Temperature || !sensor.Value.HasValue)
                            continue;

                        samples.Add(new TempSample
                        {
                            Name = $"{hw.Name} {sensor.Name}",
                            Value = sensor.Value.Value
                        });
                    }
                }

                if (samples.Count == 0)
                    return null;

                // 优先 GPU Core / Temperature，再回退所有温度的最大值
                var preferred = samples
                    .Where(x =>
                        x.Name.IndexOf("gpu core", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        x.Name.IndexOf("temperature", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        x.Name.IndexOf("core", StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(x => x.Value)
                    .ToList();

                var selected = preferred.Count > 0 ? preferred : samples.Select(x => x.Value).ToList();

                return Math.Round(selected.Max(), 1);
            }
            catch (Exception ex)
            {
                TkLog.Error($"NvidiaTemperatureProvider read failed: {ex}");
                return null;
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

        /// <summary>关闭已打开的显卡温度监控接口。</summary>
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