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
    public sealed class NetworkReachabilityProvider : IDisposable
    {
        private readonly object _sync = new object();
        private bool _initialized;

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