using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Data.SQLite;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;
using Newtonsoft.Json;

namespace HardwareMonitorInfomationViewer
{
    public partial class MainForm : Form
    {
        private readonly string _dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "monitor.db");
        private string _connectionString;

        // 用于保存上一次高亮的线，防止 MouseMove 频繁重绘导致卡顿
        private Series _lastHoveredSeries = null;

        // 仅保留属于 Chart 的高级暗黑主题配色
        private static class ChartThemeColors
        {
            public static readonly Color ChartBackColor = Color.FromArgb(24, 24, 28);   // 图表外围背景
            public static readonly Color PlotAreaColor = Color.FromArgb(32, 32, 38);   // 图表折线区背景
            public static readonly Color GridLineColor = Color.FromArgb(55, 55, 62);   // 精致网格线颜色
            public static readonly Color TextColor = Color.FromArgb(220, 220, 225);   // 图表文字颜色
        }

        public MainForm()
        {
            InitializeComponent();

            _connectionString = $"Data Source={_dbPath};Version=3;Read Only=True;Pooling=True;";

            InitializeDateTimePicker(dtpStartDatatime);
            InitializeDateTimePicker(dtpEndDatetime);

            btnFilter.Enabled = false;

            // 仅对 Chart 组件内部进行深色皮肤渲染，其他位置保持系统默认颜色
            ConfigureAndStyleChart(chartCPU);
            ConfigureAndStyleChart(chartMemory);
            ConfigureAndStyleChart(chartDisk);
            ConfigureAndStyleChart(chartGPU);
            ConfigureAndStyleChart(chartPing);
            ConfigureAndStyleChart(chartProcess);
        }

        private void InitializeDateTimePicker(DateTimePicker dtp)
        {
            dtp.Format = DateTimePickerFormat.Custom;
            dtp.CustomFormat = "yyyy-MM-dd HH:mm:ss";
            dtp.Value = DateTime.Now;

            dtp.BackColor = SystemColors.Window;
            dtp.ForeColor = SystemColors.WindowText;
        }

        private void ConfigureAndStyleChart(Chart chart)
        {
            chart.BackColor = ChartThemeColors.ChartBackColor;
            chart.BorderlineColor = Color.Transparent;

            ChartArea area = chart.ChartAreas[0];
            area.BackColor = ChartThemeColors.PlotAreaColor;

            ConfigureAxis(area.AxisX, true);
            ConfigureAxis(area.AxisY, false);
            ConfigureAxis(area.AxisY2, false);

            if (chart.Legends.Count > 0)
            {
                Legend leg = chart.Legends[0];
                leg.BackColor = Color.Transparent;
                leg.ForeColor = ChartThemeColors.TextColor;
                leg.Docking = Docking.Top;
                leg.Alignment = StringAlignment.Center;
                leg.Font = new Font("Microsoft YaHei", 9f);
            }

            InitializeChartInteraction(chart);
        }

        private void ConfigureAxis(Axis axis, bool isXAxis)
        {
            axis.LabelStyle.ForeColor = ChartThemeColors.TextColor;
            axis.TitleFont = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            axis.TitleForeColor = ChartThemeColors.TextColor;
            axis.LineColor = ChartThemeColors.GridLineColor;

            axis.MajorGrid.Enabled = true;
            axis.MajorGrid.LineColor = ChartThemeColors.GridLineColor;
            axis.MajorGrid.LineDashStyle = ChartDashStyle.Dash;
            axis.MinorGrid.Enabled = false;

            if (isXAxis)
            {
                axis.LabelStyle.Format = "MM-dd\nHH:mm:ss";
                axis.IntervalType = DateTimeIntervalType.Auto;
            }
        }

        private void btnLoadData_Click(object sender, EventArgs e)
        {
            if (!File.Exists(_dbPath))
            {
                MessageBox.Show($"找不到数据库文件: {_dbPath}\n请确保数据采集服务已运行并生成了数据。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            try
            {
                using (var con = new SQLiteConnection(_connectionString))
                {
                    con.Open();

                    string sql = "SELECT MIN(snapshot_utc), MAX(snapshot_utc) FROM metric;";
                    using (var cmd = new SQLiteCommand(sql, con))
                    using (var reader = cmd.ExecuteReader())
                    {
                        if (reader.Read() && !reader.IsDBNull(0) && !reader.IsDBNull(1))
                        {
                            string minUtcStr = reader.GetString(0);
                            string maxUtcStr = reader.GetString(1);

                            DateTime minUtc = DateTime.ParseExact(minUtcStr, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                            DateTime maxUtc = DateTime.ParseExact(maxUtcStr, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

                            dtpStartDatatime.Value = minUtc.ToLocalTime();
                            dtpEndDatetime.Value = maxUtc.ToLocalTime();

                            btnFilter.Enabled = true;
                            MessageBox.Show("数据库已连接，时间范围已更新。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            MessageBox.Show("数据库已连接，但 metric 表中暂无数据。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"连接数据库失败:\n{ex.Message}", "异常", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // private void btnFilter_Click(object sender, EventArgs e)
        // {
        //     if (dtpStartDatatime.Value > dtpEndDatetime.Value)
        //     {
        //         MessageBox.Show("起始时间不能晚于结束时间！", "时间选择错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        //         return;
        //     }
        //
        //     string startUtc = dtpStartDatatime.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        //     string endUtc = dtpEndDatetime.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        //
        //     try
        //     {
        //         using (var con = new SQLiteConnection(_connectionString))
        //         {
        //             con.Open();
        //
        //             DataTable dtMetric = GetTableData(con, "metric", startUtc, endUtc);
        //             DataTable dtPing = GetTableData(con, "ping", startUtc, endUtc);
        //             DataTable dtProcess = GetTableData(con, "process", startUtc, endUtc);
        //
        //             // 批量加载时挂起整个控制台的布局和绘制
        //             VisualizeCpu(chartCPU, dtMetric);
        //             VisualizeMemory(chartMemory, dtMetric);
        //             VisualizeGpu(chartGPU, dtMetric);
        //             VisualizeDisk(chartDisk, dtMetric);
        //             VisualizePing(chartPing, dtPing);
        //             VisualizeProcess(chartProcess, dtProcess);
        //
        //             MessageBox.Show("加载完成。");
        //         }
        //     }
        //     catch (Exception ex)
        //     {
        //         MessageBox.Show($"加载数据失败:\n{ex.Message}", "异常", MessageBoxButtons.OK, MessageBoxIcon.Error);
        //     }
        // }
        private async void btnFilter_Click(object sender, EventArgs e)
        {
            if (dtpStartDatatime.Value > dtpEndDatetime.Value)
            {
                MessageBox.Show("起始时间不能晚于结束时间！", "时间选择错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string startUtc = dtpStartDatatime.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
            string endUtc = dtpEndDatetime.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

            // 禁用按钮，防止用户在加载期间重复点击
            btnFilter.Enabled = false;

            try
            {
                DataTable dtMetric = null;
                DataTable dtPing = null;
                DataTable dtProcess = null;

                // 1. 将数据库查询移至后台线程，彻底释放 UI 线程，防止界面卡死
                await Task.Run(() =>
                {
                    using (var con = new SQLiteConnection(_connectionString))
                    {
                        con.Open();
                        // 注意：SQLite 同一连接不支持并发查询，因此在这里保持顺序查询是最安全的
                        dtMetric = GetTableData(con, "metric", startUtc, endUtc);
                        dtPing = GetTableData(con, "ping", startUtc, endUtc);
                        dtProcess = GetTableData(con, "process", startUtc, endUtc);
                    }
                });

                // 2. 并行执行图表渲染
                // 注意：由于 UI 控件必须在主线程更新，如果你的 Visualize 方法内部有大量的数据循环计算，
                // 建议在 Visualize 内部将“数据计算”和“图表赋值”分开。
                // 下面的代码使用 Task.WhenAll 并行发起任务，并利用 Invoke 确保 UI 操作安全。
                await Task.WhenAll(
                    Task.Run(() => SafeInvoke(() => VisualizeCpu(chartCPU, dtMetric))),
                    Task.Run(() => SafeInvoke(() => VisualizeMemory(chartMemory, dtMetric))),
                    Task.Run(() => SafeInvoke(() => VisualizeGpu(chartGPU, dtMetric))),
                    Task.Run(() => SafeInvoke(() => VisualizeDisk(chartDisk, dtMetric))),
                    Task.Run(() => SafeInvoke(() => VisualizePing(chartPing, dtPing))),
                    Task.Run(() => SafeInvoke(() => VisualizeProcess(chartProcess, dtProcess)))
                );

                MessageBox.Show("加载完成。");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载数据失败:\n{ex.Message}", "异常", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                // 恢复按钮状态
                btnFilter.Enabled = true;
            }
        }

        // 辅助方法：确保所有的 UI 更新被封送到主线程
        private void SafeInvoke(Action action)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(action);
            }
            else
            {
                action();
            }
        }

        private DataTable GetTableData(SQLiteConnection con, string tableName, string startUtc, string endUtc)
        {
            string sql = $@"
                SELECT * FROM {tableName} 
                WHERE snapshot_utc >= '{startUtc}' 
                  AND snapshot_utc <= '{endUtc}' 
                ORDER BY snapshot_utc ASC;";

            DataTable dt = new DataTable();
            using (var cmd = new SQLiteCommand(sql, con))
            using (var adapter = new SQLiteDataAdapter(cmd))
            {
                adapter.Fill(dt);
            }
            return dt;
        }

        private void VisualizeCpu(Chart chart, DataTable dt)
        {
            chart.SuspendLayout(); // 阻止渲染卡顿关键点 1
            chart.Series.Clear();
            chart.ChartAreas[0].AxisY.Title = "占用率 (%)";
            chart.ChartAreas[0].AxisY2.Title = "温度 (°C)";
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;

            void AddSeries(string col, string name, bool isSecondary)
            {
                var s = chart.Series.Add(name);
                s.ChartType = SeriesChartType.Line; // 去除平滑曲线，改回高性能直线
                s.XValueType = ChartValueType.DateTime;
                if (isSecondary) s.YAxisType = AxisType.Secondary;

                foreach (DataRow row in dt.Rows)
                {
                    DateTime localTime = DateTime.Parse(row["snapshot_utc"].ToString()).ToLocalTime();
                    s.Points.AddXY(localTime, row[col]);
                }
            }

            AddSeries("cpu_usage_percent", "CPU 占用率", false);
            AddSeries("motherboard_temp_c", "主板温度", true);
            AddSeries("cpu_selected_temp_c", "CPU 温度", true);

            ApplyHighContrastStyle(chart);
            chart.ResumeLayout(); // 阻止渲染卡顿关键点 2
            chart.Invalidate();
        }

        private void VisualizeMemory(Chart chart, DataTable dt)
        {
            chart.SuspendLayout();
            chart.Series.Clear();
            chart.ChartAreas[0].AxisY.Title = "占用率 (%)";
            chart.ChartAreas[0].AxisY2.Title = "已用内存 (GB)";
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;

            void AddSeries(string col, string name, bool isSecondary)
            {
                var s = chart.Series.Add(name);
                s.ChartType = SeriesChartType.Line;
                s.XValueType = ChartValueType.DateTime;
                if (isSecondary) s.YAxisType = AxisType.Secondary;

                foreach (DataRow row in dt.Rows)
                {
                    DateTime localTime = DateTime.Parse(row["snapshot_utc"].ToString()).ToLocalTime();
                    s.Points.AddXY(localTime, row[col]);
                }
            }

            AddSeries("physical_memory_usage_percent", "物理内存 %", false);
            AddSeries("virtual_memory_usage_percent", "虚拟内存 %", false);
            AddSeries("physical_memory_used_gb", "物理已用 GB", true);
            AddSeries("virtual_memory_used_gb", "虚拟已用 GB", true);

            ApplyHighContrastStyle(chart);
            chart.ResumeLayout();
            chart.Invalidate();
        }

        // private void VisualizeGpu(Chart chart, DataTable dt)
        // {
        //     chart.SuspendLayout();
        //     chart.Series.Clear();
        //     chart.ChartAreas[0].AxisY.Title = "温度 (°C)";
        //     chart.ChartAreas[0].AxisY2.Title = "显存 (%)";
        //     chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;
        //
        //     var sTemp = chart.Series.Add("GPU 温度");
        //     sTemp.ChartType = SeriesChartType.Line;
        //     sTemp.XValueType = ChartValueType.DateTime;
        //
        //     var sVram = chart.Series.Add("显存使用 %");
        //     sVram.ChartType = SeriesChartType.Line;
        //     sVram.XValueType = ChartValueType.DateTime;
        //     sVram.YAxisType = AxisType.Secondary;
        //
        //     foreach (DataRow row in dt.Rows)
        //     {
        //         DateTime localTime = DateTime.Parse(row["snapshot_utc"].ToString()).ToLocalTime();
        //         sTemp.Points.AddXY(localTime, row["nvidia_temp_c"]);
        //         sVram.Points.AddXY(localTime, row["nvidia_vram_usage_percent"]);
        //     }
        //
        //     ApplyHighContrastStyle(chart);
        //     chart.ResumeLayout();
        //     chart.Invalidate();
        // }
        private void VisualizeGpu(Chart chart, DataTable dt)
        {
            chart.SuspendLayout();
            chart.Series.Clear();

            // 初始化主副 Y 轴
            chart.ChartAreas[0].AxisY.Title = "温度 (°C)";
            chart.ChartAreas[0].AxisY2.Title = "显存 (%)";
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;

            foreach (DataRow row in dt.Rows)
            {
                DateTime localTime = DateTime.Parse(row["snapshot_utc"].ToString()).ToLocalTime();
                string json = row["nvidia_json"]?.ToString();

                // 核心逻辑：优先尝试解析新版多显卡 JSON 结构
                if (!string.IsNullOrEmpty(json) && json != "[]")
                {
                    var gpus = JsonConvert.DeserializeObject<List<NvidiaInfo>>(json);
                    if (gpus == null) continue;

                    int index = 0;
                    foreach (var gpu in gpus)
                    {
                        string tName = $"[{gpu.name} {index}] 温度";
                        string vName = $"[{gpu.name} {index}] 显存 %";

                        // 动态创建或绑定温度 Series (主 Y 轴)
                        if (gpu.temp_c.HasValue)
                        {
                            if (chart.Series.FindByName(tName) == null)
                            {
                                var s = chart.Series.Add(tName);
                                s.ChartType = SeriesChartType.Line;
                                s.XValueType = ChartValueType.DateTime;
                                s.YAxisType = AxisType.Primary;
                            }
                            chart.Series[tName].Points.AddXY(localTime, gpu.temp_c.Value);
                        }

                        // 动态创建或绑定显存 Series (副 Y 轴，使用虚线区分)
                        if (gpu.vram_usage_percent.HasValue)
                        {
                            if (chart.Series.FindByName(vName) == null)
                            {
                                var s = chart.Series.Add(vName);
                                s.ChartType = SeriesChartType.Line;
                                s.XValueType = ChartValueType.DateTime;
                                s.YAxisType = AxisType.Secondary;
                                s.BorderDashStyle = ChartDashStyle.Dash;
                            }
                            chart.Series[vName].Points.AddXY(localTime, gpu.vram_usage_percent.Value);
                        }

                        index++;
                    }
                }
                else
                {
                    // 向下兼容逻辑：如果没有 JSON 数据，则尝试读取旧版表结构的标量列
                    if (row["nvidia_temp_c"] != DBNull.Value || row["nvidia_vram_usage_percent"] != DBNull.Value)
                    {
                        string oldTempName = "GPU 温度 (旧数据)";
                        string oldVramName = "显存使用 % (旧数据)";

                        if (row["nvidia_temp_c"] != DBNull.Value)
                        {
                            if (chart.Series.FindByName(oldTempName) == null)
                            {
                                var s = chart.Series.Add(oldTempName);
                                s.ChartType = SeriesChartType.Line;
                                s.XValueType = ChartValueType.DateTime;
                                s.YAxisType = AxisType.Primary;
                            }
                            chart.Series[oldTempName].Points.AddXY(localTime, Convert.ToDouble(row["nvidia_temp_c"]));
                        }

                        if (row["nvidia_vram_usage_percent"] != DBNull.Value)
                        {
                            if (chart.Series.FindByName(oldVramName) == null)
                            {
                                var s = chart.Series.Add(oldVramName);
                                s.ChartType = SeriesChartType.Line;
                                s.XValueType = ChartValueType.DateTime;
                                s.YAxisType = AxisType.Secondary;
                                s.BorderDashStyle = ChartDashStyle.Dash;
                            }
                            chart.Series[oldVramName].Points.AddXY(localTime, Convert.ToDouble(row["nvidia_vram_usage_percent"]));
                        }
                    }
                }
            }

            ApplyHighContrastStyle(chart);
            chart.ResumeLayout();
            chart.Invalidate();
        }

        private void VisualizeDisk(Chart chart, DataTable dt)
        {
            chart.SuspendLayout();
            chart.Series.Clear();
            chart.ChartAreas[0].AxisY.Title = "吞吐量 (MB/s)";

            foreach (DataRow row in dt.Rows)
            {
                string json = row["disk_json"]?.ToString();
                if (string.IsNullOrEmpty(json)) continue;

                var disks = JsonConvert.DeserializeObject<List<DiskInfo>>(json);
                DateTime localTime = DateTime.Parse(row["snapshot_utc"].ToString()).ToLocalTime();

                foreach (var disk in disks)
                {
                    string rName = $"[盘符 {disk.name}] 读取";
                    string wName = $"[盘符 {disk.name}] 写入";

                    if (chart.Series.FindByName(rName) == null)
                    {
                        var s = chart.Series.Add(rName);
                        s.ChartType = SeriesChartType.Line;
                        s.XValueType = ChartValueType.DateTime;
                    }
                    if (chart.Series.FindByName(wName) == null)
                    {
                        var s = chart.Series.Add(wName);
                        s.ChartType = SeriesChartType.Line;
                        s.XValueType = ChartValueType.DateTime;
                        s.BorderDashStyle = ChartDashStyle.Dash;
                    }

                    chart.Series[rName].Points.AddXY(localTime, disk.read_mbps);
                    chart.Series[wName].Points.AddXY(localTime, disk.write_mbps);
                }
            }

            ApplyHighContrastStyle(chart);
            chart.ResumeLayout();
            chart.Invalidate();
        }

        private void VisualizePing(Chart chart, DataTable dt)
        {
            chart.SuspendLayout();
            chart.Series.Clear();
            chart.ChartAreas[0].AxisY.Title = "状态网络可达";
            chart.ChartAreas[0].AxisY2.Title = "网络延迟 (ms)";
            chart.ChartAreas[0].AxisY.Minimum = -0.1;
            chart.ChartAreas[0].AxisY.Maximum = 1.1;
            chart.ChartAreas[0].AxisY.Interval = 1;
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;

            foreach (DataRow row in dt.Rows)
            {
                string json = row["ping_json"]?.ToString();
                if (string.IsNullOrEmpty(json)) continue;

                var pings = JsonConvert.DeserializeObject<List<PingInfo>>(json);
                DateTime localTime = DateTime.Parse(row["snapshot_utc"].ToString()).ToLocalTime();

                foreach (var ping in pings)
                {
                    string rName = $"{ping.target} 可达性";
                    string tName = $"{ping.target} 延迟";

                    if (chart.Series.FindByName(rName) == null)
                    {
                        var s = chart.Series.Add(rName);
                        s.ChartType = SeriesChartType.StepLine; // 状态切换保持 StepLine 表达最精准
                        s.XValueType = ChartValueType.DateTime;
                    }
                    if (chart.Series.FindByName(tName) == null)
                    {
                        var s = chart.Series.Add(tName);
                        s.ChartType = SeriesChartType.Line;
                        s.XValueType = ChartValueType.DateTime;
                        s.YAxisType = AxisType.Secondary;
                        s.BorderDashStyle = ChartDashStyle.Dash;
                    }

                    chart.Series[rName].Points.AddXY(localTime, ping.is_reachable ? 1 : 0);

                    if (ping.roundtrip_ms.HasValue)
                        chart.Series[tName].Points.AddXY(localTime, ping.roundtrip_ms.Value);
                    else
                        chart.Series[tName].Points.AddXY(localTime, double.NaN);
                }
            }

            ApplyHighContrastStyle(chart);
            chart.ResumeLayout();
            chart.Invalidate();
        }

        private void VisualizeProcess(Chart chart, DataTable dt)
        {
            chart.SuspendLayout();
            chart.Series.Clear();
            chart.ChartAreas[0].AxisY.Title = "CPU 占用 (%)";
            chart.ChartAreas[0].AxisY2.Title = "内存分配 (MB)";
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;

            foreach (DataRow row in dt.Rows)
            {
                string json = row["process_json"]?.ToString();
                if (string.IsNullOrEmpty(json)) continue;

                var processes = JsonConvert.DeserializeObject<List<ProcessInfo>>(json);
                DateTime localTime = DateTime.Parse(row["snapshot_utc"].ToString()).ToLocalTime();

                foreach (var proc in processes)
                {
                    string cName = $"{proc.display_name} CPU";
                    string mName = $"{proc.display_name} 物理内存";
                    string pName = $"{proc.display_name} 虚拟内存";

                    if (chart.Series.FindByName(cName) == null)
                    {
                        var s = chart.Series.Add(cName);
                        s.ChartType = SeriesChartType.Line;
                        s.XValueType = ChartValueType.DateTime;
                    }
                    if (chart.Series.FindByName(mName) == null)
                    {
                        var s = chart.Series.Add(mName);
                        s.ChartType = SeriesChartType.Line;
                        s.XValueType = ChartValueType.DateTime;
                        s.YAxisType = AxisType.Secondary;
                        s.BorderDashStyle = ChartDashStyle.Dash;
                    }
                    if (chart.Series.FindByName(pName) == null)
                    {
                        var s = chart.Series.Add(pName);
                        s.ChartType = SeriesChartType.Line;
                        s.XValueType = ChartValueType.DateTime;
                        s.YAxisType = AxisType.Secondary;
                        s.BorderDashStyle = ChartDashStyle.Dot;
                    }

                    chart.Series[cName].Points.AddXY(localTime, proc.cpu_usage_percent);
                    chart.Series[mName].Points.AddXY(localTime, proc.working_set_mb);
                    chart.Series[pName].Points.AddXY(localTime, proc.private_mb);
                }
            }

            ApplyHighContrastStyle(chart);
            chart.ResumeLayout();
            chart.Invalidate();
        }

        private Color[] GenerateHighContrastColors(int count)
        {
            Color[] colors = new Color[count];
            double goldenRatioConjugate = 0.618033988749895;
            double currentHue = 0.4;

            for (int i = 0; i < count; i++)
            {
                currentHue += goldenRatioConjugate;
                currentHue %= 1.0;
                colors[i] = HslToRgb(currentHue, 0.90, 0.60);
            }
            return colors;
        }

        private Color HslToRgb(double h, double s, double l)
        {
            double r, g, b;
            if (s == 0)
            {
                r = g = b = l;
            }
            else
            {
                Func<double, double, double, double> hue2rgb = (p, q, t) =>
                {
                    if (t < 0) t += 1;
                    if (t > 1) t -= 1;
                    if (t < 1.0 / 6.0) return p + (q - p) * 6 * t;
                    if (t < 1.0 / 2.0) return q;
                    if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6;
                    return p;
                };

                double q2 = l < 0.5 ? l * (1 + s) : l + s - l * s;
                double p2 = 2 * l - q2;
                r = hue2rgb(p2, q2, h + 1.0 / 3.0);
                g = hue2rgb(p2, q2, h);
                b = hue2rgb(p2, q2, h - 1.0 / 3.0);
            }
            return Color.FromArgb(255, (int)(r * 255), (int)(g * 255), (int)(b * 255));
        }

        private void ApplyHighContrastStyle(Chart chart)
        {
            int seriesCount = chart.Series.Count;
            if (seriesCount == 0) return;

            Color[] dynamicColors = GenerateHighContrastColors(seriesCount);

            int colorIdx = 0;
            foreach (var series in chart.Series)
            {
                series.Color = dynamicColors[colorIdx];
                series.BorderWidth = 2; // 直线类型下，粗细为 2 像素视觉质感最好、最凌厉
                series.MarkerStyle = MarkerStyle.None;
                series.ToolTip = "#SERIESNAME\n时间: #VALX{yyyy-MM-dd HH:mm:ss}\n数值: #VALY";
                colorIdx++;
            }
        }

        private void InitializeChartInteraction(Chart chart)
        {
            // 防抖加速：只有当鼠标进入另一条全然不同的线条时，才进行全局 Border 重置
            chart.MouseMove += (s, e) =>
            {
                HitTestResult hit = chart.HitTest(e.X, e.Y);

                if (hit.Series == _lastHoveredSeries) return; // 命中相同，直接截断，杜绝 UI 线程反复刷图

                foreach (var series in chart.Series)
                {
                    series.BorderWidth = 2;
                }

                if (hit.Series != null)
                {
                    hit.Series.BorderWidth = 4; // 触碰加粗
                }

                _lastHoveredSeries = hit.Series;
            };

            chart.MouseClick += (s, e) =>
            {
                HitTestResult result = chart.HitTest(e.X, e.Y);
                if (result.ChartElementType == ChartElementType.LegendItem)
                {
                    string seriesName = result.Series.Name;
                    var series = chart.Series.FindByName(seriesName);
                    if (series != null) series.Enabled = !series.Enabled;
                }
            };

            ContextMenuStrip cms = new ContextMenuStrip();
            var resetItem = new ToolStripMenuItem("恢复所有线条显示");
            resetItem.Click += (s, e) =>
            {
                foreach (var series in chart.Series) series.Enabled = true;
            };
            cms.Items.Add(resetItem);
            chart.ContextMenuStrip = cms;
        }

        // 内部实体数据结构保持不变
        public class DiskInfo
        {
            [JsonProperty("name")] public string name { get; set; }
            [JsonProperty("read_mbps")] public double read_mbps { get; set; }
            [JsonProperty("write_mbps")] public double write_mbps { get; set; }
        }

        public class NvidiaInfo
        {
            [JsonProperty("name")]
            public string name { get; set; }

            // 使用可空类型 (double?)，兼容由于配置开关关闭导致对应 JSON 字段为 null 的情况
            [JsonProperty("temp_c")]
            public double? temp_c { get; set; }

            [JsonProperty("vram_usage_percent")]
            public double? vram_usage_percent { get; set; }

            [JsonProperty("vram_used_gb")]
            public double? vram_used_gb { get; set; }

            [JsonProperty("vram_total_gb")]
            public double? vram_total_gb { get; set; }
        }

        public class PingInfo
        {
            [JsonProperty("target")] public string target { get; set; }
            [JsonProperty("roundtrip_ms")] public double? roundtrip_ms { get; set; }
            [JsonProperty("is_reachable")] public bool is_reachable { get; set; }
            [JsonProperty("status")] public string status { get; set; }
        }

        public class ProcessInfo
        {
            [JsonProperty("process_name")] public string process_name { get; set; }
            [JsonProperty("display_name")] public string display_name { get; set; }
            [JsonProperty("cpu_usage_percent")] public double? cpu_usage_percent { get; set; }
            [JsonProperty("is_running")] public bool is_running { get; set; }
            [JsonProperty("instance_count")] public int instance_count { get; set; }
            [JsonProperty("working_set_mb")] public double? working_set_mb { get; set; }
            [JsonProperty("private_mb")] public double? private_mb { get; set; }
            [JsonProperty("pids")] public List<int> pids { get; set; }
        }
    }
}