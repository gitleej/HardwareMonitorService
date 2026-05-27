using Com.Tk.Logger.Client;
using Newtonsoft.Json;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace HardwareMonitorService.Providers
{
    internal sealed class SubprocessResult
    {
        public int ExitCode { get; set; }
        public string Stdout { get; set; }
        public string Stderr { get; set; }
    }

    internal static class SubprocessOneShotRunner
    {
        // public static SubprocessResult Run(string exeName, string arguments, string requestJson, TimeSpan timeout)
        // {
        //     var exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, exeName);
        //     if (!File.Exists(exePath))
        //         throw new FileNotFoundException($"找不到子进程程序: {exePath}");
        //
        //     var psi = new ProcessStartInfo
        //     {
        //         FileName = exePath,
        //         Arguments = arguments ?? string.Empty,
        //         WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
        //         UseShellExecute = false,
        //         CreateNoWindow = true,
        //         RedirectStandardInput = true,
        //         RedirectStandardOutput = true,
        //         RedirectStandardError = true,
        //         StandardOutputEncoding = new UTF8Encoding(false),
        //         StandardErrorEncoding = new UTF8Encoding(false)
        //     };
        //
        //     using (var process = new Process { StartInfo = psi })
        //     {
        //         if (!process.Start())
        //             throw new InvalidOperationException($"无法启动子进程: {exePath}");
        //
        //         var stdoutTask = process.StandardOutput.ReadToEndAsync();
        //         var stderrTask = process.StandardError.ReadToEndAsync();
        //
        //         try
        //         {
        //             if (!string.IsNullOrEmpty(requestJson))
        //             {
        //                 process.StandardInput.Write(requestJson);
        //             }
        //         }
        //         finally
        //         {
        //             try { process.StandardInput.Close(); } catch { }
        //         }
        //
        //         if (!process.WaitForExit((int)timeout.TotalMilliseconds))
        //         {
        //             try { process.Kill(); } catch { }
        //             throw new TimeoutException($"子进程超时: {exeName}");
        //         }
        //
        //         return new SubprocessResult
        //         {
        //             ExitCode = process.ExitCode,
        //             Stdout = stdoutTask.GetAwaiter().GetResult(),
        //             Stderr = stderrTask.GetAwaiter().GetResult()
        //         };
        //     }
        // }

        public static SubprocessResult Run(string exeName, string arguments, string requestJson, TimeSpan timeout)
        {
            var exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, exeName);
            if (!File.Exists(exePath))
                throw new FileNotFoundException($"找不到子进程程序: {exePath}");

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments ?? string.Empty,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            };

            using (var process = new Process { StartInfo = psi })
            {
                if (!process.Start())
                    throw new InvalidOperationException($"无法启动子进程: {exePath}");

                if (!string.IsNullOrEmpty(requestJson))
                {
                    process.StandardInput.Write(requestJson);
                }
                try { process.StandardInput.Close(); } catch { }

                if (!process.WaitForExit((int)timeout.TotalMilliseconds))
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException($"子进程超时: {exeName}");
                }

                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();

                return new SubprocessResult
                {
                    ExitCode = process.ExitCode,
                    Stdout = stdout,
                    Stderr = stderr
                };
            }
        }

        public static TResponse RunJson<TResponse>(string exeName, string arguments, object request, TimeSpan timeout)
            where TResponse : class
        {
            var requestJson = request == null
                ? string.Empty
                : JsonConvert.SerializeObject(request, Newtonsoft.Json.Formatting.None);

            var result = Run(exeName, arguments, requestJson, timeout);

            if (!string.IsNullOrWhiteSpace(result.Stderr))
                TkLog.Warn($"[{exeName}] {result.Stderr.Trim()}");

            if (string.IsNullOrWhiteSpace(result.Stdout))
                return null;

            return JsonConvert.DeserializeObject<TResponse>(result.Stdout);
        }
    }
}