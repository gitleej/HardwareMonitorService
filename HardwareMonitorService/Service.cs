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
    public partial class Service : ServiceBase
    {
        private HardwareMonitorWorker _worker;

        public Service()
        {
            InitializeComponent();
        }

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

        protected override void OnShutdown()
        {
            OnStop();
            base.OnShutdown();
        }

        public void DebugRun()
        {
            OnStart(Array.Empty<string>());
            Console.WriteLine("Debug mode running. Press ENTER to stop...");
            Console.ReadLine();
            OnStop();
        }
    }
}
