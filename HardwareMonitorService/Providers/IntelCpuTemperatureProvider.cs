using Com.Tk.Logger.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过 WinRing0 读取 Intel 处理器的封装与核心温度。</summary>
    public sealed class IntelCpuTemperatureProvider : IDisposable
    {
        private const uint IA32_TEMPERATURE_TARGET = 0x1A2;
        private const uint IA32_THERM_STATUS = 0x19C;
        private const uint IA32_PACKAGE_THERM_STATUS = 0x1B1;

        private bool _initialized;

        /// <summary>同一轮采样取得的 CPU 封装和核心温度，缺失的读数为空。</summary>
        public sealed class CpuTemperatureReading
        {
            /// <summary>各逻辑处理器报告的最高封装温度（摄氏度）。</summary>
            public double? PackageC { get; set; }
            /// <summary>各逻辑处理器报告的最高核心温度（摄氏度）。</summary>
            public double? CoreMaxC { get; set; }
        }

        /// <summary>初始化 WinRing0 并检查处理器是否支持访问型号专用寄存器。</summary>
        /// <returns>驱动已就绪且支持寄存器读取时返回 true。</returns>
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

        /// <summary>读取温度目标值并根据热状态寄存器计算当前温度。</summary>
        /// <returns>封装和核心温度读数，初始化失败时两个温度值均为空。</returns>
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

        /// <summary>释放已初始化的 WinRing0 访问资源。</summary>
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
