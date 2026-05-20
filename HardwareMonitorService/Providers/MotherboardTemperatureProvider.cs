using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace HardwareMonitorService.Providers
{
    public sealed class MotherboardTemperatureProvider : IDisposable
    {
        private readonly MotherboardTemperatureConfig _config;
        private readonly AcpiThermalZoneProvider _acpi = new AcpiThermalZoneProvider();

        public MotherboardTemperatureProvider(MotherboardTemperatureConfig config)
        {
            _config = config ?? new MotherboardTemperatureConfig();
        }

        public void Initialize()
        {
            if (_config.dump_all_zones_on_start)
            {
                _acpi.DumpAllZones();
            }
        }

        public double? ReadTemperatureC()
        {
            try
            {
                var zone = _acpi.ReadByPreferredNames(_config.preferred_thermal_zone_names);

                if (zone != null && zone.TemperatureC.HasValue)
                    return zone.TemperatureC.Value;

                return null;
            }
            catch (Exception ex)
            {
                TkLog.Error($"Motherboard temperature read failed: {ex}");
                return null;
            }
        }

        public void Dispose()
        {
        }
    }
}
