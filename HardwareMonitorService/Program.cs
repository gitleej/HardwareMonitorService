using Com.Tk.Logger.Client;
using HardwareMonitorService;
using System;
using System.IO;
using System.ServiceProcess;

namespace HardwareMonitorService
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            try
            {
                // 1. 核心修复：强制切换当前工作目录为程序所在目录
                // 这样能确保后续所有使用相对路径的代码（包括 WinRing0 加载 Dll）都不会因为 System32 目录而崩掉
                string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                Directory.SetCurrentDirectory(baseDirectory);

                // 2. 核心修复：拼出配置文件的绝对路径
                string configPath = Path.Combine(baseDirectory, "conf", "Tklog.config.json");

                // 3. 安全防线：如果文件真的不存在，优雅记录或抛出清晰说明，而不是让第三方库暴毙
                if (!File.Exists(configPath))
                {
                    throw new FileNotFoundException($"找不到 TkLog 配置文件，期望路径: {configPath}");
                }

                // 4. 初始化日志
                TkLog.ConfigureFromFile(configPath);
                TkLog.AppStart();

                if (Environment.UserInteractive)
                {
                    using (var service = new Service())
                    {
                        service.DebugRun();
                    }
                }
                else
                {
                    ServiceBase.Run(new ServiceBase[]
                    {
                        new Service()
                    });
                }
            }
            catch (Exception ex)
            {
                // 注意：如果是在 TkLog.AppStart() 之前崩溃，TkLog 可能无法正常写出日志
                // 建议这里同时输出到 Windows 事件查看器（EventLog）或者写一个临时应急文本
                File.WriteAllText(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fatal_init_error.txt"),
                    $"[{DateTime.Now}] Program.Main 发生致命崩溃: {ex}"
                );

                throw;
            }
            finally
            {
                // 确保只有在日志启动成功后才去关闭它
                try { TkLog.AppStop(TimeSpan.FromSeconds(2)); } catch { }
            }
        }
    }
}