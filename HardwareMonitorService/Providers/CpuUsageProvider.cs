using Com.Tk.Logger.Client;
using System;
using System.Diagnostics;

namespace HardwareMonitorService.Providers
{
    public sealed class CpuUsageProvider : IDisposable
    {
        private PerformanceCounter _cpuCounter;

        public void Initialize()
        {
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
                _ = _cpuCounter.NextValue();
                TkLog.Info("CpuUsageProvider initialized.");
            }
            catch (Exception ex)
            {
                _cpuCounter = null;
                TkLog.Error($"CPU usage provider init failed: {ex}");
            }
        }

        public double? ReadCpuUsagePercent()
        {
            try
            {
                if (_cpuCounter == null)
                    return null;

                return Math.Round(_cpuCounter.NextValue(), 2);
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            _cpuCounter?.Dispose();
            _cpuCounter = null;
        }
    }
}