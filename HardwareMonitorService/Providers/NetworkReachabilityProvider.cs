// using Com.Tk.Logger.Client;
// using HardwareMonitorService.Core;
// using System;
// using System.Collections.Generic;
// using System.Linq;
// using System.Net.NetworkInformation;
//
// namespace HardwareMonitorService.Providers
// {
//     public sealed class NetworkReachabilityProvider:IDisposable
//     {
//         public IReadOnlyList<NetworkReachabilityReading> ReadCurrent(
//             IEnumerable<string> targets,
//             int timeoutMs)
//         {
//             var result = new List<NetworkReachabilityReading>();
//
//             try
//             {
//                 foreach (var target in (targets ?? Array.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)))
//                 {
//                     var reading = new NetworkReachabilityReading
//                     {
//                         Target = target.Trim(),
//                         IsReachable = false,
//                         RoundTripTimeMs = null,
//                         Status = "Unknown"
//                     };
//
//                     try
//                     {
//                         using (var ping = new Ping())
//                         {
//                             var reply = ping.Send(reading.Target, timeoutMs);
//
//                             if (reply != null)
//                             {
//                                 reading.Status = reply.Status.ToString();
//                                 reading.IsReachable = reply.Status == IPStatus.Success;
//                                 if (reading.IsReachable)
//                                     reading.RoundTripTimeMs = reply.RoundtripTime;
//                             }
//                         }
//                     }
//                     catch (Exception ex)
//                     {
//                         reading.Status = ex.GetType().Name;
//                     }
//
//                     result.Add(reading);
//                 }
//             }
//             catch (Exception ex)
//             {
//                 TkLog.Error($"Network reachability read failed: {ex}");
//             }
//
//             return result;
//         }
//
//         public void Dispose()
//         {
//             
//         }
//     }
// }

using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HardwareMonitorService.Providers
{
    /// <summary>通过网络采集进程探测多个目标的可达性和往返延迟。</summary>
    public sealed class NetworkReachabilityProvider : IDisposable
    {
        private readonly object _sync = new object();
        private bool _initialized;

        /// <summary>初始化网络可达性采集状态。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                _initialized = true;
                TkLog.Info("NetworkReachabilityProvider initialized.");
            }
        }

        /// <summary>对有效目标执行一轮 Ping 探测。</summary>
        /// <param name="targets">待探测的主机名或 IP 地址，空白项会被跳过。</param>
        /// <param name="timeoutMs">单个目标的超时时间（毫秒），至少为 100。</param>
        /// <returns>各目标的探测结果，无有效目标或采集进程失败时返回空列表。</returns>
        public IReadOnlyList<NetworkReachabilityReading> ReadCurrent(IEnumerable<string> targets, int timeoutMs)
        {
            lock (_sync)
            {
                if (!_initialized)
                    Initialize();

                var targetList = (targets ?? Array.Empty<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .ToList();

                if (targetList.Count == 0)
                    return new List<NetworkReachabilityReading>();

                try
                {
                    var request = new NetworkCollectorRequest
                    {
                        TimeoutMs = Math.Max(100, timeoutMs),
                        Targets = targetList
                    };

                    var resp = SubprocessOneShotRunner.RunJson<NetworkCollectorResponse>(
                        "HardwareMonitorNetworkCollector.exe",
                        "--once",
                        request,
                        TimeSpan.FromSeconds(12));

                    if (resp == null || !resp.Ok)
                        return new List<NetworkReachabilityReading>();

                    return resp.Items ?? new List<NetworkReachabilityReading>();
                }
                catch (Exception ex)
                {
                    TkLog.Error($"NetworkReachabilityProvider read failed: {ex}");
                    return new List<NetworkReachabilityReading>();
                }
            }
        }

        /// <summary>重置网络探测采集器的初始化状态。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }

        private sealed class NetworkCollectorRequest
        {
            public int TimeoutMs { get; set; } = 1000;
            public List<string> Targets { get; set; } = new List<string>();
        }

        private sealed class NetworkCollectorResponse
        {
            public bool Ok { get; set; }
            public List<NetworkReachabilityReading> Items { get; set; } = new List<NetworkReachabilityReading>();
            public string Error { get; set; }
        }
    }
}