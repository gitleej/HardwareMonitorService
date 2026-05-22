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

        public MainForm()
        {
            InitializeComponent();

            // 构造连接字符串 (只读模式，避免锁死后台正在写入的监控服务)
            _connectionString = $"Data Source={_dbPath};Version=3;Read Only=True;Pooling=True;";

            // 初始化 DateTimePicker 格式为完整的"日期+时间"
            InitializeDateTimePicker(dtpStartDatatime);
            InitializeDateTimePicker(dtpEndDatetime);

            // 禁用过滤按钮，直到连接成功
            btnFilter.Enabled = false;
            InitializeChartInteraction(chartCPU);
            InitializeChartInteraction(chartMemory);
            InitializeChartInteraction(chartDisk);
            InitializeChartInteraction(chartGPU);
            InitializeChartInteraction(chartPing);
            InitializeChartInteraction(chartProcess);
        }

        private void InitializeDateTimePicker(DateTimePicker dtp)
        {
            dtp.Format = DateTimePickerFormat.Custom;
            dtp.CustomFormat = "yyyy-MM-dd HH:mm:ss";
            // 默认显示为今天
            dtp.Value = DateTime.Now;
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

                    // 读 UTC 范围，不要再读 snapshot_local
                    string sql = "SELECT MIN(snapshot_utc), MAX(snapshot_utc) FROM metric;";
                    using (var cmd = new SQLiteCommand(sql, con))
                    using (var reader = cmd.ExecuteReader())
                    {
                        if (reader.Read() && !reader.IsDBNull(0) && !reader.IsDBNull(1))
                        {
                            string minUtcStr = reader.GetString(0);
                            string maxUtcStr = reader.GetString(1);

                            DateTime minUtc = DateTime.ParseExact(
                                minUtcStr,
                                "O",
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.RoundtripKind);

                            DateTime maxUtc = DateTime.ParseExact(
                                maxUtcStr,
                                "O",
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.RoundtripKind);

                            // DateTimePicker 显示本地时间
                            dtpStartDatatime.Value = minUtc.ToLocalTime();
                            dtpEndDatetime.Value = maxUtc.ToLocalTime();

                            MessageBox.Show(
                                $"成功获取时间范围：\n起: {dtpStartDatatime.Value}\n止: {dtpEndDatetime.Value}",
                                "连接成功",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);

                            btnFilter.Enabled = true;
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

        private void btnFilter_Click(object sender, EventArgs e)
        {
            if (dtpStartDatatime.Value > dtpEndDatetime.Value)
            {
                MessageBox.Show("起始时间不能晚于结束时间！", "时间选择错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string startUtc = dtpStartDatatime.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
            string endUtc = dtpEndDatetime.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

            try
            {
                using (var con = new SQLiteConnection(_connectionString))
                {
                    con.Open();

                    // 1. 获取三个表的数据
                    DataTable dtMetric = GetTableData(con, "metric", startUtc, endUtc);
                    DataTable dtPing = GetTableData(con, "ping", startUtc, endUtc);
                    DataTable dtProcess = GetTableData(con, "process", startUtc, endUtc);

                    // 2. 分别可视化
                    VisualizeCpu(chartCPU, dtMetric);
                    VisualizeMemory(chartMemory, dtMetric);
                    VisualizeGpu(chartGPU, dtMetric);
                    VisualizeDisk(chartDisk, dtMetric);
                    VisualizePing(chartPing, dtPing);
                    VisualizeProcess(chartProcess, dtProcess);
                }

                MessageBox.Show("数据加载完成！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载数据失败:\n{ex.Message}", "异常", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // 1. 数据获取层：只负责查，返回 DataTable
        private DataTable GetTableData(SQLiteConnection con, string tableName, string startUtc, string endUtc)
        {
            // 这里使用直接拼接参数，确保路径匹配的稳健性
            string sql = $@"
        SELECT * FROM {tableName} 
        WHERE snapshot_utc >= '{startUtc}' 
          AND snapshot_utc <= '{endUtc}' 
        ORDER BY snapshot_utc ASC;";

            DataTable dt = new DataTable();
            using (var cmd = new SQLiteCommand(sql, con))
            {
                using (var adapter = new SQLiteDataAdapter(cmd))
                {
                    adapter.Fill(dt);
                }
            }
            return dt;
        }

        // 2. 视图层：负责可视化
        private void VisualizeCpu(Chart chart, DataTable dt)
        {
            chart.Series.Clear();
            // 设置双轴
            chart.ChartAreas[0].AxisY.Title = "占用率 (%)";
            chart.ChartAreas[0].AxisY2.Title = "温度 (°C)";
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;
            DisableGridLines(chart);

            // 辅助方法：添加 Series
            void AddSeries(string col, string name, bool isSecondary)
            {
                var s = chart.Series.Add(name);
                s.ChartType = SeriesChartType.Line;
                if (isSecondary) s.YAxisType = AxisType.Secondary;
                foreach (DataRow row in dt.Rows) s.Points.AddXY(DateTime.Parse(row["snapshot_utc"].ToString()), row[col]);
            }

            AddSeries("cpu_usage_percent", "CPU", false);
            AddSeries("motherboard_temp_c", "主板温度", true);
            AddSeries("cpu_selected_temp_c", "CPU温度", true);

            // 2. 最终应用对比色
            ApplyHighContrastStyle(chart);

            // 强制刷新
            chart.Invalidate();
        }

        private void VisualizeMemory(Chart chart, DataTable dt)
        {
            chart.Series.Clear();
            chart.ChartAreas[0].AxisY.Title = "占用率 (%)";
            chart.ChartAreas[0].AxisY2.Title = "已用内存 (GB)";
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;
            DisableGridLines(chart);

            void AddSeries(string col, string name, bool isSecondary)
            {
                var s = chart.Series.Add(name);
                s.ChartType = SeriesChartType.Line;
                if (isSecondary) s.YAxisType = AxisType.Secondary;
                foreach (DataRow row in dt.Rows) s.Points.AddXY(DateTime.Parse(row["snapshot_utc"].ToString()), row[col]);
            }

            AddSeries("physical_memory_usage_percent", "物理 %", false);
            AddSeries("virtual_memory_usage_percent", "虚拟 %", false);
            AddSeries("physical_memory_used_gb", "物理 GB", true);
            AddSeries("virtual_memory_used_gb", "虚拟 GB", true);

            // 2. 最终应用对比色
            ApplyHighContrastStyle(chart);

            // 强制刷新
            chart.Invalidate();
        }

        private void VisualizeGpu(Chart chart, DataTable dt)
        {
            chart.Series.Clear();
            chart.ChartAreas[0].AxisY.Title = "温度 (°C)";
            chart.ChartAreas[0].AxisY2.Title = "显存 (%)";
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True;
            DisableGridLines(chart);

            // Temp 使用主轴 (AxisY)
            var sTemp = chart.Series.Add("GPU温度");
            sTemp.ChartType = SeriesChartType.Line;

            // Percent 使用次轴 (AxisY2)
            var sVram = chart.Series.Add("显存 %");
            sVram.ChartType = SeriesChartType.Line;
            sVram.YAxisType = AxisType.Secondary;

            foreach (DataRow row in dt.Rows)
            {
                sTemp.Points.AddXY(DateTime.Parse(row["snapshot_utc"].ToString()), row["nvidia_temp_c"]);
                sVram.Points.AddXY(DateTime.Parse(row["snapshot_utc"].ToString()), row["nvidia_vram_usage_percent"]);
            }

            // 2. 最终应用对比色
            ApplyHighContrastStyle(chart);

            // 强制刷新
            chart.Invalidate();
        }

        private void VisualizeDisk(Chart chart, DataTable dt)
        {
            chart.Series.Clear();

            // 设置基础轴属性
            chart.ChartAreas[0].AxisY.Title = "MB/s";
            DisableGridLines(chart);

            foreach (DataRow row in dt.Rows)
            {
                string json = row["disk_json"]?.ToString();
                if (string.IsNullOrEmpty(json)) continue;

                // 使用 Newtonsoft.Json 反序列化
                var disks = JsonConvert.DeserializeObject<List<DiskInfo>>(json);
                DateTime time = DateTime.Parse(row["snapshot_utc"].ToString());

                foreach (var disk in disks)
                {
                    string rName = $"{disk.name} Read";
                    string wName = $"{disk.name} Write";

                    // 初始化系列
                    if (chart.Series.FindByName(rName) == null)
                    {
                        var s = chart.Series.Add(rName);
                        s.ChartType = SeriesChartType.Line;
                        s.BorderWidth = 2;
                    }
                    if (chart.Series.FindByName(wName) == null)
                    {
                        var s = chart.Series.Add(wName);
                        s.ChartType = SeriesChartType.Line;
                        s.BorderDashStyle = ChartDashStyle.Dash; // 写数据用虚线区分
                    }

                    chart.Series[rName].Points.AddXY(time, disk.read_mbps);
                    chart.Series[wName].Points.AddXY(time, disk.write_mbps);
                }
            }

            // 2. 最终应用对比色
            ApplyHighContrastStyle(chart);

            // 强制刷新
            chart.Invalidate();
        }

        private void VisualizePing(Chart chart, DataTable dt)
        {
            chart.Series.Clear();

            chart.ChartAreas[0].AxisY.Title = "可达性";
            chart.ChartAreas[0].AxisY2.Title= "延迟 (ms)";
            chart.ChartAreas[0].AxisY.Minimum = -0.1; // 稍微向下偏移，避免 0 被裁切
            chart.ChartAreas[0].AxisY.Maximum = 1.1;  // 锁定高度，确保 0 和 1 总是清晰可见
            chart.ChartAreas[0].AxisY.Interval = 1;   // 强制间隔为 1
            chart.ChartAreas[0].AxisY2.Enabled = AxisEnabled.True; // 确保启用次轴
            DisableGridLines(chart);

            foreach (DataRow row in dt.Rows)
            {
                string json = row["ping_json"]?.ToString();
                if (string.IsNullOrEmpty(json)) continue;

                var pings = JsonConvert.DeserializeObject<List<PingInfo>>(json);
                DateTime time = DateTime.Parse(row["snapshot_utc"].ToString());

                foreach (var ping in pings)
                {
                    string rName = $"{ping.target} 可达性";
                    string tName = $"{ping.target} 延迟";

                    // 初始化系列
                    if (chart.Series.FindByName(rName) == null)
                    {
                        var s = chart.Series.Add(rName);
                        s.ChartType = SeriesChartType.StepLine; // "可达性"更适合用阶梯图展示，体现状态切换
                        s.BorderWidth = 2;
                    }
                    if (chart.Series.FindByName(tName) == null)
                    {
                        var s = chart.Series.Add(tName);
                        s.ChartType = SeriesChartType.Line;
                        s.YAxisType = AxisType.Secondary;
                        s.BorderDashStyle = ChartDashStyle.Dash;
                    }

                    // 数据处理：可达性直接添加
                    chart.Series[rName].Points.AddXY(time, ping.is_reachable ? 1 : 0);

                    // 数据处理：延迟（处理可能的 Null 值）
                    if (ping.roundtrip_ms.HasValue)
                    {
                        chart.Series[tName].Points.AddXY(time, ping.roundtrip_ms.Value);
                    }
                    else
                    {
                        // 如果没有延迟（例如不通时），添加一个空数据点或跳过，避免画出归零的错误曲线
                        chart.Series[tName].Points.AddXY(time, double.NaN);
                    }
                }
            }
            // 2. 最终应用对比色
            ApplyHighContrastStyle(chart);

            // 强制刷新
            chart.Invalidate();
        }

        private void VisualizeProcess(Chart chart, DataTable dt)
        {
            chart.Series.Clear();

            chart.ChartAreas[0].AxisY.Title = "CPU占用率(%)";
            chart.ChartAreas[0].AxisY2.Title = "内存 (MB)";
            DisableGridLines(chart);

            foreach (DataRow row in dt.Rows)
            {
                string json = row["process_json"]?.ToString();
                if (string.IsNullOrEmpty(json)) continue;

                var processes = JsonConvert.DeserializeObject<List<ProcessInfo>>(json);
                DateTime time = DateTime.Parse(row["snapshot_utc"].ToString());
                foreach (var proc in processes)
                {
                    string cName = $"{proc.display_name} CPU";
                    string mName = $"{proc.display_name} 内存";
                    // 初始化系列
                    if (chart.Series.FindByName(cName) == null)
                    {
                        var s = chart.Series.Add(cName);
                        s.ChartType = SeriesChartType.Line;
                        s.BorderWidth = 2;
                    }
                    if (chart.Series.FindByName(mName) == null)
                    {
                        var s = chart.Series.Add(mName);
                        s.ChartType = SeriesChartType.Line;
                        s.YAxisType = AxisType.Secondary;
                        s.BorderDashStyle = ChartDashStyle.Dash;
                    }
                    chart.Series[cName].Points.AddXY(time, proc.cpu_usage_percent);
                    chart.Series[mName].Points.AddXY(time, proc.working_set_mb);
                }
            }
            // 2. 最终应用对比色
            ApplyHighContrastStyle(chart);
            // 强制刷新
            chart.Invalidate();
        }

        private void DisableGridLines(Chart chart)
        {
            chart.ChartAreas[0].AxisX.MajorGrid.Enabled = false;
            chart.ChartAreas[0].AxisX.MinorGrid.Enabled = false;
            chart.ChartAreas[0].AxisY.MajorGrid.Enabled = false;
            chart.ChartAreas[0].AxisY.MinorGrid.Enabled = false;
            chart.ChartAreas[0].AxisY2.MajorGrid.Enabled = false;
            chart.ChartAreas[0].AxisY2.MinorGrid.Enabled = false;
        }

        // 对应 JSON 结构的实体类
        /// <summary>
        /// 硬盘 IO 信息类，对应 disk_json 字段的 JSON 结构
        /// </summary>
        public class DiskInfo
        {
            [JsonProperty("name")]
            public string name { get; set; }
            [JsonProperty("read_mbps")]
            public double read_mbps { get; set; }
            [JsonProperty("write_mbps")]
            public double write_mbps { get; set; }
        }

        /// <summary>
        /// Ping 信息类，对应 ping 表中的 ping_json 字段的 JSON 结构
        /// </summary>
        public class PingInfo
        {
            [JsonProperty("target")]
            public string target { get; set; }
            [JsonProperty("roundtrip_ms")]
            public double ? roundtrip_ms { get; set; }
            [JsonProperty("is_reachable")]
            public bool is_reachable { get; set; }
            [JsonProperty("status")]
            public string status { get; set; }
        }

        /// <summary>
        /// 进程信息类，对应 process 表中的 process_json 字段的 JSON 结构
        /// </summary>
        public class ProcessInfo
        {
            /// <summary>
            /// 进程名称
            /// </summary>
            [JsonProperty("process_name")]
            public string process_name { get; set; }
            /// <summary>
            /// 显示名称
            /// </summary>
            [JsonProperty("display_name")]
            public string display_name { get; set; }
            /// <summary>
            /// CPU 占用率百分比
            /// </summary>
            [JsonProperty("cpu_usage_percent")]
            public double ?cpu_usage_percent { get; set; }
            /// <summary>
            /// 进程是否正在运行（即至少有一个实例在运行）
            /// </summary>
            [JsonProperty("is_running")]
            public bool is_running { get; set; }
            /// <summary>
            /// 进程实例数量（如果正在运行，则至少为 1）
            /// </summary>
            [JsonProperty("instance_count")]
            public int instance_count { get; set; }
            /// <summary>
            /// 内存占用 MB
            /// </summary>
            [JsonProperty("working_set_mb")]
            public double? working_set_mb { get; set; }
            /// <summary>
            /// 进程对应的 PID 列表（可能有多个实例，因此是列表）
            /// </summary>
            [JsonProperty("pids")]
            public List<int> pids { get; set; }
        }

        /// <summary>
        /// 根据需要的数量，自动生成高对比度的颜色集合
        /// </summary>
        /// <param name="count">需要的颜色数量</param>
        /// <returns>颜色数组</returns>
        private Color[] GenerateHighContrastColors(int count)
        {
            Color[] colors = new Color[count];
            // 黄金分割率共轭值，用于在色环上均匀且不重复地跳跃
            double goldenRatioConjugate = 0.618033988749895;
            double currentHue = 0.0; // 从 0（红色）开始

            for (int i = 0; i < count; i++)
            {
                // 累加色相并取小数部分
                currentHue += goldenRatioConjugate;
                currentHue %= 1.0;

                // 饱和度 0.85 保证鲜艳，亮度 0.5 保证对比度最强（不发白也不发黑）
                colors[i] = HslToRgb(currentHue, 0.85, 0.5);
            }

            return colors;
        }

        /// <summary>
        /// 内部辅助方法：将 HSL 转换为 .NET 的 Color 对象
        /// </summary>
        private Color HslToRgb(double h, double s, double l)
        {
            double r, g, b;

            if (s == 0)
            {
                r = g = b = l; // 饱和度为0时是纯灰色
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

            // 动态生成恰好满足 Series 数量的强对比颜色
            Color[] dynamicColors = GenerateHighContrastColors(seriesCount);

            int colorIdx = 0;
            foreach (var series in chart.Series)
            {
                series.Color = series.Color = dynamicColors[colorIdx];
                series.BorderWidth = 2; // 加粗线条更清晰
                series.MarkerStyle = MarkerStyle.None; // 如果点太多，去掉点标记更流畅
                colorIdx++;
            }
        }

        private void InitializeChartInteraction(Chart chart)
        {
            // 1. 设置点击图例隐藏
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

            // 2. 设置右键恢复菜单
            ContextMenuStrip cms = new ContextMenuStrip();
            var resetItem = new ToolStripMenuItem("恢复所有线条显示");
            resetItem.Click += (s, e) =>
            {
                foreach (var series in chart.Series) series.Enabled = true;
            };
            cms.Items.Add(resetItem);
            chart.ContextMenuStrip = cms;
        }
    }
}
