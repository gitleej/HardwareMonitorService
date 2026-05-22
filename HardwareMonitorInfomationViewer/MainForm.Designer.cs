namespace HardwareMonitorInfomationViewer
{
    partial class MainForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.Windows.Forms.DataVisualization.Charting.ChartArea chartArea7 = new System.Windows.Forms.DataVisualization.Charting.ChartArea();
            System.Windows.Forms.DataVisualization.Charting.Legend legend7 = new System.Windows.Forms.DataVisualization.Charting.Legend();
            System.Windows.Forms.DataVisualization.Charting.Title title7 = new System.Windows.Forms.DataVisualization.Charting.Title();
            System.Windows.Forms.DataVisualization.Charting.ChartArea chartArea8 = new System.Windows.Forms.DataVisualization.Charting.ChartArea();
            System.Windows.Forms.DataVisualization.Charting.Legend legend8 = new System.Windows.Forms.DataVisualization.Charting.Legend();
            System.Windows.Forms.DataVisualization.Charting.Title title8 = new System.Windows.Forms.DataVisualization.Charting.Title();
            System.Windows.Forms.DataVisualization.Charting.ChartArea chartArea9 = new System.Windows.Forms.DataVisualization.Charting.ChartArea();
            System.Windows.Forms.DataVisualization.Charting.Legend legend9 = new System.Windows.Forms.DataVisualization.Charting.Legend();
            System.Windows.Forms.DataVisualization.Charting.Title title9 = new System.Windows.Forms.DataVisualization.Charting.Title();
            System.Windows.Forms.DataVisualization.Charting.ChartArea chartArea10 = new System.Windows.Forms.DataVisualization.Charting.ChartArea();
            System.Windows.Forms.DataVisualization.Charting.Legend legend10 = new System.Windows.Forms.DataVisualization.Charting.Legend();
            System.Windows.Forms.DataVisualization.Charting.Title title10 = new System.Windows.Forms.DataVisualization.Charting.Title();
            System.Windows.Forms.DataVisualization.Charting.ChartArea chartArea11 = new System.Windows.Forms.DataVisualization.Charting.ChartArea();
            System.Windows.Forms.DataVisualization.Charting.Legend legend11 = new System.Windows.Forms.DataVisualization.Charting.Legend();
            System.Windows.Forms.DataVisualization.Charting.Title title11 = new System.Windows.Forms.DataVisualization.Charting.Title();
            System.Windows.Forms.DataVisualization.Charting.ChartArea chartArea12 = new System.Windows.Forms.DataVisualization.Charting.ChartArea();
            System.Windows.Forms.DataVisualization.Charting.Legend legend12 = new System.Windows.Forms.DataVisualization.Charting.Legend();
            System.Windows.Forms.DataVisualization.Charting.Title title12 = new System.Windows.Forms.DataVisualization.Charting.Title();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
            this.tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
            this.tabControl1 = new System.Windows.Forms.TabControl();
            this.tpSystem = new System.Windows.Forms.TabPage();
            this.tableLayoutPanel3 = new System.Windows.Forms.TableLayoutPanel();
            this.chartDisk = new System.Windows.Forms.DataVisualization.Charting.Chart();
            this.chartGPU = new System.Windows.Forms.DataVisualization.Charting.Chart();
            this.chartMemory = new System.Windows.Forms.DataVisualization.Charting.Chart();
            this.chartCPU = new System.Windows.Forms.DataVisualization.Charting.Chart();
            this.tpPing = new System.Windows.Forms.TabPage();
            this.chartPing = new System.Windows.Forms.DataVisualization.Charting.Chart();
            this.tpProcess = new System.Windows.Forms.TabPage();
            this.tableLayoutPanel2 = new System.Windows.Forms.TableLayoutPanel();
            this.btnLoadData = new System.Windows.Forms.Button();
            this.label1 = new System.Windows.Forms.Label();
            this.label2 = new System.Windows.Forms.Label();
            this.dtpStartDatatime = new System.Windows.Forms.DateTimePicker();
            this.dtpEndDatetime = new System.Windows.Forms.DateTimePicker();
            this.btnFilter = new System.Windows.Forms.Button();
            this.chartProcess = new System.Windows.Forms.DataVisualization.Charting.Chart();
            this.tableLayoutPanel1.SuspendLayout();
            this.tabControl1.SuspendLayout();
            this.tpSystem.SuspendLayout();
            this.tableLayoutPanel3.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.chartDisk)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.chartGPU)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.chartMemory)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.chartCPU)).BeginInit();
            this.tpPing.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.chartPing)).BeginInit();
            this.tpProcess.SuspendLayout();
            this.tableLayoutPanel2.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.chartProcess)).BeginInit();
            this.SuspendLayout();
            // 
            // tableLayoutPanel1
            // 
            this.tableLayoutPanel1.ColumnCount = 1;
            this.tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel1.Controls.Add(this.tabControl1, 0, 1);
            this.tableLayoutPanel1.Controls.Add(this.tableLayoutPanel2, 0, 0);
            this.tableLayoutPanel1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tableLayoutPanel1.Location = new System.Drawing.Point(0, 0);
            this.tableLayoutPanel1.Name = "tableLayoutPanel1";
            this.tableLayoutPanel1.RowCount = 2;
            this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel1.Size = new System.Drawing.Size(800, 450);
            this.tableLayoutPanel1.TabIndex = 0;
            // 
            // tabControl1
            // 
            this.tabControl1.Controls.Add(this.tpSystem);
            this.tabControl1.Controls.Add(this.tpPing);
            this.tabControl1.Controls.Add(this.tpProcess);
            this.tabControl1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tabControl1.Location = new System.Drawing.Point(3, 33);
            this.tabControl1.Name = "tabControl1";
            this.tabControl1.SelectedIndex = 0;
            this.tabControl1.Size = new System.Drawing.Size(794, 414);
            this.tabControl1.TabIndex = 0;
            // 
            // tpSystem
            // 
            this.tpSystem.Controls.Add(this.tableLayoutPanel3);
            this.tpSystem.Location = new System.Drawing.Point(4, 22);
            this.tpSystem.Name = "tpSystem";
            this.tpSystem.Padding = new System.Windows.Forms.Padding(3);
            this.tpSystem.Size = new System.Drawing.Size(786, 388);
            this.tpSystem.TabIndex = 0;
            this.tpSystem.Text = "系统硬件监控";
            this.tpSystem.UseVisualStyleBackColor = true;
            // 
            // tableLayoutPanel3
            // 
            this.tableLayoutPanel3.CellBorderStyle = System.Windows.Forms.TableLayoutPanelCellBorderStyle.Single;
            this.tableLayoutPanel3.ColumnCount = 2;
            this.tableLayoutPanel3.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tableLayoutPanel3.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tableLayoutPanel3.Controls.Add(this.chartDisk, 1, 1);
            this.tableLayoutPanel3.Controls.Add(this.chartGPU, 0, 1);
            this.tableLayoutPanel3.Controls.Add(this.chartMemory, 1, 0);
            this.tableLayoutPanel3.Controls.Add(this.chartCPU, 0, 0);
            this.tableLayoutPanel3.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tableLayoutPanel3.Location = new System.Drawing.Point(3, 3);
            this.tableLayoutPanel3.Name = "tableLayoutPanel3";
            this.tableLayoutPanel3.RowCount = 2;
            this.tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tableLayoutPanel3.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tableLayoutPanel3.Size = new System.Drawing.Size(780, 382);
            this.tableLayoutPanel3.TabIndex = 0;
            // 
            // chartDisk
            // 
            chartArea7.AxisX.LabelStyle.Format = "HH:mm:ss";
            chartArea7.Name = "ChartArea1";
            this.chartDisk.ChartAreas.Add(chartArea7);
            this.chartDisk.Dock = System.Windows.Forms.DockStyle.Fill;
            legend7.Docking = System.Windows.Forms.DataVisualization.Charting.Docking.Top;
            legend7.Name = "Legend1";
            this.chartDisk.Legends.Add(legend7);
            this.chartDisk.Location = new System.Drawing.Point(393, 194);
            this.chartDisk.Name = "chartDisk";
            this.chartDisk.Size = new System.Drawing.Size(383, 184);
            this.chartDisk.TabIndex = 3;
            this.chartDisk.Text = "CPU";
            title7.Name = "Disk";
            title7.Text = "硬盘";
            this.chartDisk.Titles.Add(title7);
            // 
            // chartGPU
            // 
            chartArea8.AxisX.LabelStyle.Format = "HH:mm:ss";
            chartArea8.Name = "ChartArea1";
            this.chartGPU.ChartAreas.Add(chartArea8);
            this.chartGPU.Dock = System.Windows.Forms.DockStyle.Fill;
            legend8.Docking = System.Windows.Forms.DataVisualization.Charting.Docking.Top;
            legend8.Name = "Legend1";
            this.chartGPU.Legends.Add(legend8);
            this.chartGPU.Location = new System.Drawing.Point(4, 194);
            this.chartGPU.Name = "chartGPU";
            this.chartGPU.Size = new System.Drawing.Size(382, 184);
            this.chartGPU.TabIndex = 2;
            this.chartGPU.Text = "CPU";
            title8.Name = "CPU";
            title8.Text = "显卡";
            this.chartGPU.Titles.Add(title8);
            // 
            // chartMemory
            // 
            chartArea9.AxisX.LabelStyle.Format = "HH:mm:ss";
            chartArea9.Name = "ChartArea1";
            this.chartMemory.ChartAreas.Add(chartArea9);
            this.chartMemory.Dock = System.Windows.Forms.DockStyle.Fill;
            legend9.Docking = System.Windows.Forms.DataVisualization.Charting.Docking.Top;
            legend9.Name = "Legend1";
            this.chartMemory.Legends.Add(legend9);
            this.chartMemory.Location = new System.Drawing.Point(393, 4);
            this.chartMemory.Name = "chartMemory";
            this.chartMemory.Size = new System.Drawing.Size(383, 183);
            this.chartMemory.TabIndex = 1;
            this.chartMemory.Text = "CPU";
            title9.Name = "Memory";
            title9.Text = "内存";
            this.chartMemory.Titles.Add(title9);
            // 
            // chartCPU
            // 
            chartArea10.AxisX.LabelStyle.Format = "HH:mm:ss";
            chartArea10.Name = "ChartArea1";
            this.chartCPU.ChartAreas.Add(chartArea10);
            this.chartCPU.Dock = System.Windows.Forms.DockStyle.Fill;
            legend10.Docking = System.Windows.Forms.DataVisualization.Charting.Docking.Top;
            legend10.Name = "Legend1";
            this.chartCPU.Legends.Add(legend10);
            this.chartCPU.Location = new System.Drawing.Point(4, 4);
            this.chartCPU.Name = "chartCPU";
            this.chartCPU.Size = new System.Drawing.Size(382, 183);
            this.chartCPU.TabIndex = 0;
            this.chartCPU.Text = "CPU";
            title10.Name = "CPU";
            title10.Text = "CPU";
            this.chartCPU.Titles.Add(title10);
            // 
            // tpPing
            // 
            this.tpPing.Controls.Add(this.chartPing);
            this.tpPing.Location = new System.Drawing.Point(4, 22);
            this.tpPing.Name = "tpPing";
            this.tpPing.Padding = new System.Windows.Forms.Padding(3);
            this.tpPing.Size = new System.Drawing.Size(786, 388);
            this.tpPing.TabIndex = 1;
            this.tpPing.Text = "网络监控（Ping）";
            this.tpPing.UseVisualStyleBackColor = true;
            // 
            // chartPing
            // 
            chartArea11.AxisX.LabelStyle.Format = "HH:mm:ss";
            chartArea11.Name = "ChartArea1";
            this.chartPing.ChartAreas.Add(chartArea11);
            this.chartPing.Dock = System.Windows.Forms.DockStyle.Fill;
            legend11.Name = "Legend1";
            this.chartPing.Legends.Add(legend11);
            this.chartPing.Location = new System.Drawing.Point(3, 3);
            this.chartPing.Name = "chartPing";
            this.chartPing.Size = new System.Drawing.Size(780, 382);
            this.chartPing.TabIndex = 1;
            this.chartPing.Text = "CPU";
            title11.Name = "Ping";
            title11.Text = "Ping";
            this.chartPing.Titles.Add(title11);
            // 
            // tpProcess
            // 
            this.tpProcess.Controls.Add(this.chartProcess);
            this.tpProcess.Location = new System.Drawing.Point(4, 22);
            this.tpProcess.Name = "tpProcess";
            this.tpProcess.Size = new System.Drawing.Size(786, 388);
            this.tpProcess.TabIndex = 2;
            this.tpProcess.Text = "进程监控";
            this.tpProcess.UseVisualStyleBackColor = true;
            // 
            // tableLayoutPanel2
            // 
            this.tableLayoutPanel2.ColumnCount = 7;
            this.tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 100F));
            this.tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 75F));
            this.tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 175F));
            this.tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 75F));
            this.tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 175F));
            this.tableLayoutPanel2.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 100F));
            this.tableLayoutPanel2.Controls.Add(this.btnLoadData, 0, 0);
            this.tableLayoutPanel2.Controls.Add(this.label1, 2, 0);
            this.tableLayoutPanel2.Controls.Add(this.label2, 4, 0);
            this.tableLayoutPanel2.Controls.Add(this.dtpStartDatatime, 3, 0);
            this.tableLayoutPanel2.Controls.Add(this.dtpEndDatetime, 5, 0);
            this.tableLayoutPanel2.Controls.Add(this.btnFilter, 6, 0);
            this.tableLayoutPanel2.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tableLayoutPanel2.Location = new System.Drawing.Point(3, 0);
            this.tableLayoutPanel2.Margin = new System.Windows.Forms.Padding(3, 0, 3, 0);
            this.tableLayoutPanel2.Name = "tableLayoutPanel2";
            this.tableLayoutPanel2.RowCount = 1;
            this.tableLayoutPanel2.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel2.Size = new System.Drawing.Size(794, 30);
            this.tableLayoutPanel2.TabIndex = 1;
            // 
            // btnLoadData
            // 
            this.btnLoadData.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnLoadData.Location = new System.Drawing.Point(3, 3);
            this.btnLoadData.Name = "btnLoadData";
            this.btnLoadData.Size = new System.Drawing.Size(94, 24);
            this.btnLoadData.TabIndex = 0;
            this.btnLoadData.Text = "加载";
            this.btnLoadData.UseVisualStyleBackColor = true;
            this.btnLoadData.Click += new System.EventHandler(this.btnLoadData_Click);
            // 
            // label1
            // 
            this.label1.AutoSize = true;
            this.label1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.label1.Location = new System.Drawing.Point(197, 0);
            this.label1.Name = "label1";
            this.label1.Size = new System.Drawing.Size(69, 30);
            this.label1.TabIndex = 2;
            this.label1.Text = "开始时间：";
            this.label1.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // label2
            // 
            this.label2.AutoSize = true;
            this.label2.Dock = System.Windows.Forms.DockStyle.Fill;
            this.label2.Location = new System.Drawing.Point(447, 0);
            this.label2.Name = "label2";
            this.label2.Size = new System.Drawing.Size(69, 30);
            this.label2.TabIndex = 3;
            this.label2.Text = "结束时间：";
            this.label2.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // dtpStartDatatime
            // 
            this.dtpStartDatatime.CustomFormat = "yyyy-MM-dd HH:mm:ss";
            this.dtpStartDatatime.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dtpStartDatatime.Format = System.Windows.Forms.DateTimePickerFormat.Custom;
            this.dtpStartDatatime.Location = new System.Drawing.Point(272, 3);
            this.dtpStartDatatime.Name = "dtpStartDatatime";
            this.dtpStartDatatime.Size = new System.Drawing.Size(169, 21);
            this.dtpStartDatatime.TabIndex = 1;
            // 
            // dtpEndDatetime
            // 
            this.dtpEndDatetime.CustomFormat = "yyyy-MM-dd HH:mm:ss";
            this.dtpEndDatetime.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dtpEndDatetime.Format = System.Windows.Forms.DateTimePickerFormat.Custom;
            this.dtpEndDatetime.Location = new System.Drawing.Point(522, 3);
            this.dtpEndDatetime.Name = "dtpEndDatetime";
            this.dtpEndDatetime.Size = new System.Drawing.Size(169, 21);
            this.dtpEndDatetime.TabIndex = 4;
            // 
            // btnFilter
            // 
            this.btnFilter.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnFilter.Location = new System.Drawing.Point(697, 3);
            this.btnFilter.Name = "btnFilter";
            this.btnFilter.Size = new System.Drawing.Size(94, 24);
            this.btnFilter.TabIndex = 5;
            this.btnFilter.Text = "过滤";
            this.btnFilter.UseVisualStyleBackColor = true;
            this.btnFilter.Click += new System.EventHandler(this.btnFilter_Click);
            // 
            // chartProcess
            // 
            chartArea12.AxisX.LabelStyle.Format = "HH:mm:ss";
            chartArea12.Name = "ChartArea1";
            this.chartProcess.ChartAreas.Add(chartArea12);
            this.chartProcess.Dock = System.Windows.Forms.DockStyle.Fill;
            legend12.Name = "Legend1";
            this.chartProcess.Legends.Add(legend12);
            this.chartProcess.Location = new System.Drawing.Point(0, 0);
            this.chartProcess.Name = "chartProcess";
            this.chartProcess.Size = new System.Drawing.Size(786, 388);
            this.chartProcess.TabIndex = 2;
            this.chartProcess.Text = "CPU";
            title12.Name = "Process";
            title12.Text = "Process";
            this.chartProcess.Titles.Add(title12);
            // 
            // MainForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(800, 450);
            this.Controls.Add(this.tableLayoutPanel1);
            this.Icon = ((System.Drawing.Icon)(resources.GetObject("$this.Icon")));
            this.Name = "MainForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "硬件监控信息查看工具";
            this.tableLayoutPanel1.ResumeLayout(false);
            this.tabControl1.ResumeLayout(false);
            this.tpSystem.ResumeLayout(false);
            this.tableLayoutPanel3.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.chartDisk)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.chartGPU)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.chartMemory)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.chartCPU)).EndInit();
            this.tpPing.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.chartPing)).EndInit();
            this.tpProcess.ResumeLayout(false);
            this.tableLayoutPanel2.ResumeLayout(false);
            this.tableLayoutPanel2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.chartProcess)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel1;
        private System.Windows.Forms.TabControl tabControl1;
        private System.Windows.Forms.TabPage tpSystem;
        private System.Windows.Forms.TabPage tpPing;
        private System.Windows.Forms.TabPage tpProcess;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel2;
        private System.Windows.Forms.Button btnLoadData;
        private System.Windows.Forms.Label label1;
        private System.Windows.Forms.Label label2;
        private System.Windows.Forms.DateTimePicker dtpStartDatatime;
        private System.Windows.Forms.DateTimePicker dtpEndDatetime;
        private System.Windows.Forms.Button btnFilter;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel3;
        private System.Windows.Forms.DataVisualization.Charting.Chart chartCPU;
        private System.Windows.Forms.DataVisualization.Charting.Chart chartDisk;
        private System.Windows.Forms.DataVisualization.Charting.Chart chartGPU;
        private System.Windows.Forms.DataVisualization.Charting.Chart chartMemory;
        private System.Windows.Forms.DataVisualization.Charting.Chart chartPing;
        private System.Windows.Forms.DataVisualization.Charting.Chart chartProcess;
    }
}

