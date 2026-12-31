using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;

namespace HardwareMonitorMotherboardCollector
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

                var requestJson = Console.In.ReadToEnd();
                var request = string.IsNullOrWhiteSpace(requestJson)
                    ? new MotherboardCollectorRequest()
                    : JsonConvert.DeserializeObject<MotherboardCollectorRequest>(requestJson) ?? new MotherboardCollectorRequest();

                var collector = new MotherboardCollector();

                if (request.DumpAllZonesOnStart)
                    collector.DumpAllZones();

                var temp = collector.ReadTemperature(request.PreferredThermalZoneNames ?? Array.Empty<string>());

                var resp = new MotherboardCollectorResponse
                {
                    Ok = true,
                    TemperatureC = temp
                };

                Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                Console.Out.Flush();
                return 0;
            }
            catch (Exception ex)
            {
                var resp = new MotherboardCollectorResponse
                {
                    Ok = false,
                    Error = ex.ToString(),
                    TemperatureC = null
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

    internal sealed class MotherboardCollector
    {
        internal sealed class ThermalZoneReading
        {
            public string InstanceName { get; set; }
            public string Name { get; set; }
            public double? TemperatureC { get; set; }
            public int? CriticalTripPoint { get; set; }
            public int? PassiveTripPoint { get; set; }
        }

        public IReadOnlyList<ThermalZoneReading> ReadAllZones()
        {
            var result = new List<ThermalZoneReading>();

            using (var searcher = new ManagementObjectSearcher(
                @"root\wmi",
                "SELECT * FROM MSAcpi_ThermalZoneTemperature"))
            using (var collection = searcher.Get())
            {
                foreach (ManagementObject obj in collection)
                {
                    using (obj)
                    {
                        var reading = new ThermalZoneReading
                        {
                            InstanceName = TryGetString(obj, "InstanceName"),
                            Name = TryGetString(obj, "Name")
                        };

                        var currentTemp = TryGetUInt(obj, "CurrentTemperature");
                        if (currentTemp.HasValue)
                        {
                            var celsius = currentTemp.Value / 10.0 - 273.15;
                            if (celsius >= -50 && celsius <= 150)
                                reading.TemperatureC = Math.Round(celsius, 1);
                        }

                        reading.CriticalTripPoint = (int?)TryGetUInt(obj, "CriticalTripPoint");
                        reading.PassiveTripPoint = (int?)TryGetUInt(obj, "PassiveTripPoint");

                        result.Add(reading);
                    }
                }
            }

            return result;
        }

        public double? ReadTemperature(IEnumerable<string> preferredNames)
        {
            var all = ReadAllZones();
            var preferred = (preferredNames ?? Array.Empty<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();

            if (preferred.Length == 0)
                return all.FirstOrDefault(x => x.TemperatureC.HasValue)?.TemperatureC;

            foreach (var zone in all)
            {
                var text = $"{zone.InstanceName} {zone.Name}";
                foreach (var p in preferred)
                {
                    if (text.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0 && zone.TemperatureC.HasValue)
                        return zone.TemperatureC.Value;
                }
            }

            return all.FirstOrDefault(x => x.TemperatureC.HasValue)?.TemperatureC;
        }

        public void DumpAllZones()
        {
            foreach (var z in ReadAllZones())
            {
                Console.Error.WriteLine(
                    $"ACPI_ZONE | Instance={z.InstanceName ?? "N/A"} | Name={z.Name ?? "N/A"} | " +
                    $"Temp={(z.TemperatureC.HasValue ? z.TemperatureC.Value.ToString("0.##", CultureInfo.InvariantCulture) + "C" : "N/A")} | " +
                    $"Critical={(z.CriticalTripPoint.HasValue ? z.CriticalTripPoint.Value.ToString(CultureInfo.InvariantCulture) : "N/A")} | " +
                    $"Passive={(z.PassiveTripPoint.HasValue ? z.PassiveTripPoint.Value.ToString(CultureInfo.InvariantCulture) : "N/A")}");
            }
        }

        private static string TryGetString(ManagementBaseObject obj, string propertyName)
        {
            try
            {
                var value = obj[propertyName];
                return value == null ? null : value.ToString();
            }
            catch
            {
                return null;
            }
        }

        private static uint? TryGetUInt(ManagementBaseObject obj, string propertyName)
        {
            try
            {
                var value = obj[propertyName];
                if (value == null)
                    return null;

                return Convert.ToUInt32(value);
            }
            catch
            {
                return null;
            }
        }
    }

    internal sealed class MotherboardCollectorRequest
    {
        public string[] PreferredThermalZoneNames { get; set; } = Array.Empty<string>();
        public bool DumpAllZonesOnStart { get; set; }
    }

    internal sealed class MotherboardCollectorResponse
    {
        public bool Ok { get; set; }
        public double? TemperatureC { get; set; }
        public string Error { get; set; }
    }
}