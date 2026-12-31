using LibreHardwareMonitor.Hardware;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HardwareMonitorNvidiaCollector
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

                var collector = new NvidiaCollector();
                var items = collector.ReadCurrent();

                var resp = new NvidiaCollectorResponse
                {
                    Ok = true,
                    Items = items.ToList()
                };

                Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                Console.Out.Flush();
                return 0;
            }
            catch (Exception ex)
            {
                var resp = new NvidiaCollectorResponse
                {
                    Ok = false,
                    Error = ex.ToString(),
                    Items = new List<NvidiaHardwareReading>()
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

    internal sealed class NvidiaCollector : IDisposable
    {
        private readonly object _sync = new object();
        private readonly Computer _computer;
        private bool _initialized;

        public NvidiaCollector()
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

        public bool Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return true;

                try
                {
                    _computer.Open();
                    _computer.Accept(new UpdateVisitor());
                    _initialized = true;
                    return true;
                }
                catch
                {
                    _initialized = false;
                    return false;
                }
            }
        }

        public IReadOnlyList<NvidiaHardwareReading> ReadCurrent()
        {
            lock (_sync)
            {
                if (!_initialized && !Initialize())
                    return Array.Empty<NvidiaHardwareReading>();

                _computer.Accept(new UpdateVisitor());

                var resultList = new List<NvidiaHardwareReading>();

                foreach (var hw in EnumerateHardware())
                {
                    if (hw.HardwareType != HardwareType.GpuNvidia)
                        continue;

                    var temperatures = new List<double>();
                    double? usedMb = null;
                    double? totalMb = null;
                    double? loadPercent = null;
                    bool hasNvapiUsed = false;
                    bool hasNvapiTotal = false;

                    foreach (var sensor in hw.Sensors)
                    {
                        if (!sensor.Value.HasValue)
                            continue;

                        var sensorName = sensor.Name ?? string.Empty;

                        if (sensor.SensorType == SensorType.Temperature)
                        {
                            if (sensorName.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                sensorName.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                sensorName.IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                sensorName.IndexOf("Temperature", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                temperatures.Add(sensor.Value.Value);
                            }
                        }

                        if (sensor.SensorType == SensorType.SmallData)
                        {
                            if (sensorName.IndexOf("GPU Memory Used", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                usedMb = sensor.Value.Value;
                                hasNvapiUsed = true;
                            }
                            else if (sensorName.IndexOf("GPU Memory Total", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                totalMb = sensor.Value.Value;
                                hasNvapiTotal = true;
                            }
                            else if (!hasNvapiUsed && sensorName.IndexOf("D3D Dedicated Memory Used", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                usedMb = sensor.Value.Value;
                            }
                            else if (!hasNvapiTotal && sensorName.IndexOf("D3D Dedicated Memory Total", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                totalMb = sensor.Value.Value;
                            }
                        }

                        if (sensor.SensorType == SensorType.Load)
                        {
                            if (sensorName.IndexOf("GPU Memory", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                sensorName.IndexOf("Controller", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                loadPercent = sensor.Value.Value;
                            }
                        }
                    }

                    double? temperatureC = temperatures.Count > 0
                        ? (double?)Math.Round(temperatures.Max(), 1)
                        : null;

                    double? vramUsagePercent = null;
                    double? vramUsedGB = null;
                    double? vramTotalGB = null;

                    if (usedMb.HasValue && totalMb.HasValue && totalMb.Value > 0)
                    {
                        vramUsedGB = Math.Round(usedMb.Value / 1024.0, 2);
                        vramTotalGB = Math.Round(totalMb.Value / 1024.0, 2);
                        vramUsagePercent = Math.Round(usedMb.Value / totalMb.Value * 100.0, 2);
                    }
                    else if (loadPercent.HasValue)
                    {
                        vramUsagePercent = Math.Round(loadPercent.Value, 2);
                    }

                    resultList.Add(new NvidiaHardwareReading
                    {
                        Name = hw.Name,
                        Identifier = hw.Identifier?.ToString(),
                        TemperatureC = temperatureC,
                        VramUsagePercent = vramUsagePercent,
                        VramUsedGB = vramUsedGB,
                        VramTotalGB = vramTotalGB
                    });
                }

                return resultList;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (!_initialized)
                    return;

                try { _computer.Close(); } catch { }
                _initialized = false;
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

    internal sealed class NvidiaCollectorResponse
    {
        public bool Ok { get; set; }
        public List<NvidiaHardwareReading> Items { get; set; } = new List<NvidiaHardwareReading>();
        public string Error { get; set; }
    }

    internal sealed class NvidiaHardwareReading
    {
        public string Name { get; set; }
        public string Identifier { get; set; }
        public double? TemperatureC { get; set; }
        public double? VramUsagePercent { get; set; }
        public double? VramUsedGB { get; set; }
        public double? VramTotalGB { get; set; }
    }
}