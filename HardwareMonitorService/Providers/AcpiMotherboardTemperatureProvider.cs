// using Com.Tk.Logger.Client;
// using System;
// using System.Collections.Generic;
// using System.Globalization;
// using System.Linq;
// using System.Management;
// using System.Text;
// using System.Threading.Tasks;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class AcpiThermalZoneProvider
//     {
//         public sealed class ThermalZoneReading
//         {
//             public string InstanceName { get; set; }
//             public string Name { get; set; }
//             public double? TemperatureC { get; set; }
//             public int? CriticalTripPoint { get; set; }
//             public int? PassiveTripPoint { get; set; }
//         }
//
//         public IReadOnlyList<ThermalZoneReading> ReadAllZones()
//         {
//             var result = new List<ThermalZoneReading>();
//
//             try
//             {
//                 using (var searcher = new ManagementObjectSearcher(
//                            @"root\wmi",
//                            "SELECT * FROM MSAcpi_ThermalZoneTemperature"))
//                 {
//                     foreach (ManagementObject obj in searcher.Get())
//                     {
//                         var reading = new ThermalZoneReading();
//
//                         reading.InstanceName = TryGetString(obj, "InstanceName");
//                         reading.Name = TryGetString(obj, "Name");
//
//                         var currentTemp = TryGetUInt(obj, "CurrentTemperature");
//
//                         if (currentTemp.HasValue)
//                         {
//                             var celsius = currentTemp.Value / 10.0 - 273.15;
//
//                             if (celsius >= -50 && celsius <= 150)
//                             {
//                                 reading.TemperatureC = Math.Round(celsius, 1);
//                             }
//                         }
//
//                         reading.CriticalTripPoint =
//                             (int?)TryGetUInt(obj, "CriticalTripPoint");
//
//                         reading.PassiveTripPoint =
//                             (int?)TryGetUInt(obj, "PassiveTripPoint");
//
//                         result.Add(reading);
//                     }
//                 }
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"ReadAllZones failed: {ex}");
//             }
//
//             return result;
//         }
//         private static bool HasProperty(
//             ManagementBaseObject obj,
//             string propertyName)
//         {
//             try
//             {
//                 return obj.Properties
//                     .Cast<PropertyData>()
//                     .Any(p =>
//                         p.Name.Equals(
//                             propertyName,
//                             StringComparison.OrdinalIgnoreCase));
//             }
//             catch
//             {
//                 return false;
//             }
//         }
//         private static string TryGetString(
//             ManagementBaseObject obj,
//             string propertyName)
//         {
//             try
//             {
//                 if (!HasProperty(obj, propertyName))
//                     return null;
//
//                 var value = obj[propertyName];
//
//                 return value?.ToString();
//             }
//             catch
//             {
//                 return null;
//             }
//         }
//         private static uint? TryGetUInt(
//             ManagementBaseObject obj,
//             string propertyName)
//         {
//             try
//             {
//                 if (!HasProperty(obj, propertyName))
//                     return null;
//
//                 var value = obj[propertyName];
//
//                 if (value == null)
//                     return null;
//
//                 return Convert.ToUInt32(value);
//             }
//             catch
//             {
//                 return null;
//             }
//         }
//
//         public ThermalZoneReading ReadByPreferredNames(IEnumerable<string> preferredNames)
//         {
//             var all = ReadAllZones();
//             var preferred = (preferredNames ?? Array.Empty<string>())
//                 .Where(s => !string.IsNullOrWhiteSpace(s))
//                 .ToArray();
//
//             if (preferred.Length == 0)
//                 return null;
//
//             foreach (var zone in all)
//             {
//                 var text = $"{zone.InstanceName} {zone.Name}";
//                 foreach (var p in preferred)
//                 {
//                     if (text.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)
//                         return zone;
//                 }
//             }
//
//             return null;
//         }
//
//         public void DumpAllZones()
//         {
//             foreach (var z in ReadAllZones())
//             {
//                 TkLog.Info(
//                     $"ACPI_ZONE | Instance={z.InstanceName ?? "N/A"} | Name={z.Name ?? "N/A"} | " +
//                     $"Temp={(z.TemperatureC.HasValue ? z.TemperatureC.Value.ToString("0.##", CultureInfo.InvariantCulture) + "C" : "N/A")} | " +
//                     $"Critical={(z.CriticalTripPoint.HasValue ? z.CriticalTripPoint.Value.ToString(CultureInfo.InvariantCulture) : "N/A")} | " +
//                     $"Passive={(z.PassiveTripPoint.HasValue ? z.PassiveTripPoint.Value.ToString(CultureInfo.InvariantCulture) : "N/A")}");
//             }
//         }
//     }
// }
using Com.Tk.Logger.Client;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;

namespace HardwareMonitorService.Providers
{
    public sealed class AcpiThermalZoneProvider: IDisposable
    {
        public sealed class ThermalZoneReading
        {
            public string InstanceName { get; set; }
            public string Name { get; set; }
            public double? TemperatureC { get; set; }
            public int? CriticalTripPoint { get; set; }
            public int? PassiveTripPoint { get; set; }
        }

        // public IReadOnlyList<ThermalZoneReading> ReadAllZones()
        // {
        //     var result = new List<ThermalZoneReading>();
        //
        //     try
        //     {
        //         using (var searcher = new ManagementObjectSearcher(
        //                    @"root\wmi",
        //                    "SELECT * FROM MSAcpi_ThermalZoneTemperature"))
        //         {
        //             foreach (ManagementObject obj in searcher.Get())
        //             {
        //                 using (obj)
        //                 {
        //                     var reading = new ThermalZoneReading
        //                     {
        //                         InstanceName = TryGetString(obj, "InstanceName"),
        //                         Name = TryGetString(obj, "Name")
        //                     };
        //
        //                     var currentTemp = TryGetUInt(obj, "CurrentTemperature");
        //
        //                     if (currentTemp.HasValue)
        //                     {
        //                         var celsius = currentTemp.Value / 10.0 - 273.15;
        //                         if (celsius >= -50 && celsius <= 150)
        //                             reading.TemperatureC = celsius;
        //                     }
        //
        //                     reading.CriticalTripPoint = (int?)TryGetUInt(obj, "CriticalTripPoint");
        //                     reading.PassiveTripPoint = (int?)TryGetUInt(obj, "PassiveTripPoint");
        //
        //                     result.Add(reading);
        //                 }
        //             }
        //         }
        //     }
        //     catch (Exception ex)
        //     {
        //         TkLog.Error($"ReadAllZones failed: {ex}");
        //     }
        //
        //     return result;
        // }
        public IReadOnlyList<ThermalZoneReading> ReadAllZones()
        {
            var result = new List<ThermalZoneReading>();

            try
            {
                using (var searcher = new ManagementObjectSearcher(
                           @"root\wmi",
                           "SELECT * FROM MSAcpi_ThermalZoneTemperature"))
                // 【核心修复】将 Get() 返回的 Collection 使用 using 包裹起来
                using (var collection = searcher.Get())
                {
                    foreach (ManagementObject obj in collection)
                    {
                        // 这里的 using (obj) 保留，你写得很对，这也是必须的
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
                                    reading.TemperatureC = celsius;
                            }

                            reading.CriticalTripPoint = (int?)TryGetUInt(obj, "CriticalTripPoint");
                            reading.PassiveTripPoint = (int?)TryGetUInt(obj, "PassiveTripPoint");

                            result.Add(reading);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                TkLog.Error($"ReadAllZones failed: {ex}");
            }

            return result;
        }

        public ThermalZoneReading ReadByPreferredNames(IEnumerable<string> preferredNames)
        {
            var all = ReadAllZones();
            var preferred = (preferredNames ?? Array.Empty<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();

            if (preferred.Length == 0)
                return null;

            foreach (var zone in all)
            {
                var text = $"{zone.InstanceName} {zone.Name}";
                foreach (var p in preferred)
                {
                    if (text.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)
                        return zone;
                }
            }

            return null;
        }

        public void DumpAllZones()
        {
            foreach (var z in ReadAllZones())
            {
                TkLog.Info(
                    $"ACPI_ZONE | Instance={z.InstanceName ?? "N/A"} | Name={z.Name ?? "N/A"} | " +
                    $"Temp={(z.TemperatureC.HasValue ? z.TemperatureC.Value.ToString("0.##", CultureInfo.InvariantCulture) + "C" : "N/A")} | " +
                    $"Critical={(z.CriticalTripPoint.HasValue ? z.CriticalTripPoint.Value.ToString(CultureInfo.InvariantCulture) : "N/A")} | " +
                    $"Passive={(z.PassiveTripPoint.HasValue ? z.PassiveTripPoint.Value.ToString(CultureInfo.InvariantCulture) : "N/A")}");
            }
        }

        private static bool HasProperty(ManagementBaseObject obj, string propertyName)
        {
            try
            {
                return obj.Properties
                    .Cast<PropertyData>()
                    .Any(p => p.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return false;
            }
        }

        private static string TryGetString(ManagementBaseObject obj, string propertyName)
        {
            try
            {
                // 直接尝试获取，如果不存在底层 WMI 会抛出异常，捕获即可
                // 这样避免了每次都通过 LINQ 遍历所有 Properties
                var value = obj[propertyName];
                return value?.ToString();
            }
            catch (ManagementException) // 专门捕获 WMI 异常
            {
                return null;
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
                if (value == null) return null;
                return Convert.ToUInt32(value);
            }
            catch (ManagementException)
            {
                return null;
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            // TODO release managed resources here
        }
    }
}