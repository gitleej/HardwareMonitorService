using Com.Tk.Logger.Client;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Linq;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HardwareMonitorService.Core;

namespace HardwareMonitorService
{
    /// <summary>将硬件监控任务托管为 Windows 服务。</summary>
    public partial class Service : ServiceBase
    {
        private HardwareMonitorWorker _worker;

        /// <summary>初始化 Windows 服务组件。</summary>
        public Service()
        {
            InitializeComponent();
        }

        /// <summary>响应服务启动请求并启动监控任务。</summary>
        /// <param name="args">服务控制管理器传入的启动参数。</param>
        protected override void OnStart(string[] args)
        {
            try
            {
                _worker = new HardwareMonitorWorker();
                _worker.Start();
                TkLog.Info("HardwareMonitorService started.");
            }
            catch (Exception ex)
            {
                TkLog.Fatal($"Service start failed: {ex}");
                throw;
            }
        }

        /// <summary>响应服务停止请求，停止并释放监控任务。</summary>
        protected override void OnStop()
        {
            try
            {
                TkLog.Info("HardwareMonitorService stopping...");
                _worker?.Stop();
                _worker?.Dispose();
                _worker = null;
                TkLog.Info("HardwareMonitorService stopped.");
            }
            catch (Exception ex)
            {
                TkLog.Error($"Service stop failed: {ex}");
            }
        }

        /// <summary>在操作系统关机时执行服务停止流程。</summary>
        protected override void OnShutdown()
        {
            OnStop();
            base.OnShutdown();
        }

        /// <summary>以控制台调试方式启动监控，等待按下回车键后停止。</summary>
        public void DebugRun()
        {
            OnStart(Array.Empty<string>());
            Console.WriteLine("Debug mode running. Press ENTER to stop...");
            Console.ReadLine();
            OnStop();
        }
    }
}
