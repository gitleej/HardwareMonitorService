using Com.Tk.Logger.Client;
using HardwareMonitorService.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;

namespace HardwareMonitorService.Providers
{
    public sealed class NetworkReachabilityProvider:IDisposable
    {
        public IReadOnlyList<NetworkReachabilityReading> ReadCurrent(
            IEnumerable<string> targets,
            int timeoutMs)
        {
            var result = new List<NetworkReachabilityReading>();

            try
            {
                foreach (var target in (targets ?? Array.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)))
                {
                    var reading = new NetworkReachabilityReading
                    {
                        Target = target.Trim(),
                        IsReachable = false,
                        RoundTripTimeMs = null,
                        Status = "Unknown"
                    };

                    try
                    {
                        using (var ping = new Ping())
                        {
                            var reply = ping.Send(reading.Target, timeoutMs);

                            if (reply != null)
                            {
                                reading.Status = reply.Status.ToString();
                                reading.IsReachable = reply.Status == IPStatus.Success;
                                if (reading.IsReachable)
                                    reading.RoundTripTimeMs = reply.RoundtripTime;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        reading.Status = ex.GetType().Name;
                    }

                    result.Add(reading);
                }
            }
            catch (Exception ex)
            {
                TkLog.Error($"Network reachability read failed: {ex}");
            }

            return result;
        }

        public void Dispose()
        {
            
        }
    }
}