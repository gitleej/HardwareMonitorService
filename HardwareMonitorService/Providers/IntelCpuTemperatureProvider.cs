using Com.Tk.Logger.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace HardwareMonitorService.Providers
{
    public sealed class IntelCpuTemperatureProvider : IDisposable
    {
        private const uint IA32_TEMPERATURE_TARGET = 0x1A2;
        private const uint IA32_THERM_STATUS = 0x19C;
        private const uint IA32_PACKAGE_THERM_STATUS = 0x1B1;

        private bool _initialized;

        public sealed class CpuTemperatureReading
        {
            public double? PackageC { get; set; }
            public double? CoreMaxC { get; set; }
        }

        public bool Initialize()
        {
            if (_initialized)
                return true;

            try
            {
                if (!InitializeOls())
                {
                    TkLog.Error("WinRing0 InitializeOls failed.");
                    return false;
                }

                if (!IsMsr())
                {
                    TkLog.Error("WinRing0 reports RDMSR/WRMSR not supported.");
                    DeinitializeOls();
                    return false;
                }

                _initialized = true;
                TkLog.Info("IntelCpuTemperatureProvider initialized.");
                return true;
            }
            catch (Exception ex)
            {
                TkLog.Error($"IntelCpuTemperatureProvider init failed: {ex}");
                SafeDeinit();
                return false;
            }
        }

        public CpuTemperatureReading ReadCurrent()
        {
            if (!_initialized && !Initialize())
                return new CpuTemperatureReading();

            try
            {
                int tjMax;
                if (!TryReadTjMax(out tjMax))
                {
                    return new CpuTemperatureReading();
                }

                var packageTemps = new List<double>();
                var coreTemps = new List<double>();

                foreach (var mask in EnumerateLogicalProcessorMasks())
                {
                    double value;

                    if (TryReadTemperatureFromMsr(IA32_PACKAGE_THERM_STATUS, mask, tjMax, out value))
                        packageTemps.Add(value);

                    if (TryReadTemperatureFromMsr(IA32_THERM_STATUS, mask, tjMax, out value))
                        coreTemps.Add(value);
                }

                return new CpuTemperatureReading
                {
                    PackageC = packageTemps.Count > 0 ? packageTemps.Max() : (double?)null,
                    CoreMaxC = coreTemps.Count > 0 ? coreTemps.Max() : (double?)null
                };
            }
            catch (Exception ex)
            {
                TkLog.Error($"IntelCpuTemperatureProvider read failed: {ex}");
                return new CpuTemperatureReading();
            }
        }

        private bool TryReadTjMax(out int tjMax)
        {
            tjMax = 0;

            foreach (var mask in EnumerateLogicalProcessorMasks())
            {
                uint eax, edx;
                if (!RdmsrPx(IA32_TEMPERATURE_TARGET, out eax, out edx, mask))
                    continue;

                tjMax = (int)((eax >> 16) & 0xFF);
                if (tjMax > 0)
                    return true;
            }

            return false;
        }

        private bool TryReadTemperatureFromMsr(uint msr, UIntPtr affinityMask, int tjMax, out double temperatureC)
        {
            temperatureC = 0;

            uint eax, edx;
            if (!RdmsrPx(msr, out eax, out edx, affinityMask))
                return false;

            var distance = (int)((eax >> 16) & 0x7F);
            var value = tjMax - distance;

            if (value < -20 || value > 130)
                return false;

            temperatureC = value;
            return true;
        }

        private IEnumerable<UIntPtr> EnumerateLogicalProcessorMasks()
        {
            UIntPtr processMask;
            UIntPtr systemMask;

            if (!GetProcessAffinityMask(GetCurrentProcess(), out processMask, out systemMask))
                yield break;

            ulong maskValue = processMask.ToUInt64();
            if (maskValue == 0)
                yield break;

            for (int i = 0; i < 64; i++)
            {
                ulong bit = 1UL << i;
                if ((maskValue & bit) != 0)
                    yield return new UIntPtr(bit);
            }
        }

        public void Dispose()
        {
            SafeDeinit();
        }

        private void SafeDeinit()
        {
            if (!_initialized)
                return;

            try
            {
                DeinitializeOls();
            }
            catch
            {
            }
            finally
            {
                _initialized = false;
            }
        }

        [DllImport("WinRing0.dll", EntryPoint = "InitializeOls")]
        private static extern bool InitializeOls();

        [DllImport("WinRing0.dll", EntryPoint = "DeinitializeOls")]
        private static extern void DeinitializeOls();

        [DllImport("WinRing0.dll", EntryPoint = "IsMsr")]
        private static extern bool IsMsr();

        [DllImport("WinRing0.dll", EntryPoint = "RdmsrPx")]
        private static extern bool RdmsrPx(uint index, out uint eax, out uint edx, UIntPtr processAffinityMask);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessAffinityMask(IntPtr hProcess, out UIntPtr processAffinityMask, out UIntPtr systemAffinityMask);
    }
}
