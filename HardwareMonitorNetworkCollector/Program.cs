using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;

namespace HardwareMonitorNetworkCollector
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
                    ? new NetworkCollectorRequest()
                    : JsonConvert.DeserializeObject<NetworkCollectorRequest>(requestJson) ?? new NetworkCollectorRequest();

                var collector = new NetworkCollector();
                var items = collector.ReadCurrent(request.Targets ?? new List<string>(), request.TimeoutMs);

                var resp = new NetworkCollectorResponse
                {
                    Ok = true,
                    Items = items?.ToList() ?? new List<NetworkReachabilityReading>()
                };

                Console.WriteLine(JsonConvert.SerializeObject(resp, Newtonsoft.Json.Formatting.None));
                Console.Out.Flush();
                return 0;
            }
            catch (Exception ex)
            {
                var resp = new NetworkCollectorResponse
                {
                    Ok = false,
                    Error = ex.ToString(),
                    Items = new List<NetworkReachabilityReading>()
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

    internal sealed class NetworkCollector
    {
        public IReadOnlyList<NetworkReachabilityReading> ReadCurrent(IEnumerable<string> targets, int timeoutMs)
        {
            var result = new List<NetworkReachabilityReading>();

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

            return result;
        }
    }

    internal sealed class NetworkCollectorRequest
    {
        public int TimeoutMs { get; set; } = 1000;
        public List<string> Targets { get; set; } = new List<string>();
    }

    internal sealed class NetworkCollectorResponse
    {
        public bool Ok { get; set; }
        public List<NetworkReachabilityReading> Items { get; set; } = new List<NetworkReachabilityReading>();
        public string Error { get; set; }
    }

    internal sealed class NetworkReachabilityReading
    {
        public string Target { get; set; }
        public bool IsReachable { get; set; }
        public long? RoundTripTimeMs { get; set; }
        public string Status { get; set; }
    }
}