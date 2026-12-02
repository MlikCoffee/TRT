namespace TRT
{
    partial class CustomPathPage
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region 组件设计器生成的代码

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.scrollPanel = new System.Windows.Forms.Panel();
            this.tableLayout = new System.Windows.Forms.TableLayoutPanel();
            this.lblMode = new System.Windows.Forms.Label();
            this.cmbMode = new System.Windows.Forms.ComboBox();
            this.lblSx = new System.Windows.Forms.Label();
            this.numStartX = new System.Windows.Forms.NumericUpDown();
            this.lblSy = new System.Windows.Forms.Label();
            this.numStartY = new System.Windows.Forms.NumericUpDown();
            this.lblSz = new System.Windows.Forms.Label();
            this.numStartZ = new System.Windows.Forms.NumericUpDown();
            this.lblLen = new System.Windows.Forms.Label();
            this.numLength = new System.Windows.Forms.NumericUpDown();
            this.lblWid = new System.Windows.Forms.Label();
            this.numWidth = new System.Windows.Forms.NumericUpDown();
            this.lblPitch = new System.Windows.Forms.Label();
            this.numPitch = new System.Windows.Forms.NumericUpDown();
            this.lblAng = new System.Windows.Forms.Label();
            this.numAngle = new System.Windows.Forms.NumericUpDown();
            this.lblEx = new System.Windows.Forms.Label();
            this.numEndX = new System.Windows.Forms.NumericUpDown();
            this.lblEy = new System.Windows.Forms.Label();
            this.numEndY = new System.Windows.Forms.NumericUpDown();
            this.lblEz = new System.Windows.Forms.Label();
            this.numEndZ = new System.Windows.Forms.NumericUpDown();
            this.lblLayers = new System.Windows.Forms.Label();
            this.numLayers = new System.Windows.Forms.NumericUpDown();
            this.lblLayerH = new System.Windows.Forms.Label();
            this.numLayerH = new System.Windows.Forms.NumericUpDown();
            this.lblFeed = new System.Windows.Forms.Label();
            this.numFeed = new System.Windows.Forms.NumericUpDown();
            this.lblRpm = new System.Windows.Forms.Label();
            this.numRpm = new System.Windows.Forms.NumericUpDown();
            this.bottomBar = new System.Windows.Forms.Panel();
            this.buttonBar = new System.Windows.Forms.FlowLayoutPanel();
            this.btnGenerate = new System.Windows.Forms.Button();
            this.btnImport = new System.Windows.Forms.Button();
            this.btnFolder = new System.Windows.Forms.Button();
            this.lblStatus = new System.Windows.Forms.Label();
            this.scrollPanel.SuspendLayout();
            this.tableLayout.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numStartX)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStartY)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStartZ)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLength)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numWidth)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numPitch)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numAngle)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndX)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndY)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndZ)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLayers)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLayerH)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numFeed)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numRpm)).BeginInit();
            this.bottomBar.SuspendLayout();
            this.buttonBar.SuspendLayout();
            this.SuspendLayout();
            // 
            // scrollPanel
            // 
            this.scrollPanel.AutoScroll = true;
            this.scrollPanel.Controls.Add(this.tableLayout);
            this.scrollPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.scrollPanel.Location = new System.Drawing.Point(0, 0);
            this.scrollPanel.Name = "scrollPanel";
            this.scrollPanel.Size = new System.Drawing.Size(600, 428);
            this.scrollPanel.TabIndex = 0;
            // 
            // tableLayout
            // 
            this.tableLayout.ColumnCount = 2;
            this.tableLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 118F));
            this.tableLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayout.Controls.Add(this.lblMode, 0, 0);
            this.tableLayout.Controls.Add(this.cmbMode, 1, 0);
            this.tableLayout.Controls.Add(this.lblSx, 0, 1);
            this.tableLayout.Controls.Add(this.numStartX, 1, 1);
            this.tableLayout.Controls.Add(this.lblSy, 0, 2);
            this.tableLayout.Controls.Add(this.numStartY, 1, 2);
            this.tableLayout.Controls.Add(this.lblSz, 0, 3);
            this.tableLayout.Controls.Add(this.numStartZ, 1, 3);
            this.tableLayout.Controls.Add(this.lblLen, 0, 4);
            this.tableLayout.Controls.Add(this.numLength, 1, 4);
            this.tableLayout.Controls.Add(this.lblWid, 0, 5);
            this.tableLayout.Controls.Add(this.numWidth, 1, 5);
            this.tableLayout.Controls.Add(this.lblPitch, 0, 6);
            this.tableLayout.Controls.Add(this.numPitch, 1, 6);
            this.tableLayout.Controls.Add(this.lblAng, 0, 7);
            this.tableLayout.Controls.Add(this.numAngle, 1, 7);
            this.tableLayout.Controls.Add(this.lblEx, 0, 8);
            this.tableLayout.Controls.Add(this.numEndX, 1, 8);
            this.tableLayout.Controls.Add(this.lblEy, 0, 9);
            this.tableLayout.Controls.Add(this.numEndY, 1, 9);
            this.tableLayout.Controls.Add(this.lblEz, 0, 10);
            this.tableLayout.Controls.Add(this.numEndZ, 1, 10);
            this.tableLayout.Controls.Add(this.lblLayers, 0, 11);
            this.tableLayout.Controls.Add(this.numLayers, 1, 11);
            this.tableLayout.Controls.Add(this.lblLayerH, 0, 12);
            this.tableLayout.Controls.Add(this.numLayerH, 1, 12);
            this.tableLayout.Controls.Add(this.lblFeed, 0, 13);
            this.tableLayout.Controls.Add(this.numFeed, 1, 13);
            this.tableLayout.Controls.Add(this.lblRpm, 0, 14);
            this.tableLayout.Controls.Add(this.numRpm, 1, 14);
            this.tableLayout.Dock = System.Windows.Forms.DockStyle.Top;
            this.tableLayout.Location = new System.Drawing.Point(0, 0);
            this.tableLayout.Name = "tableLayout";
            this.tableLayout.Padding = new System.Windows.Forms.Padding(8, 6, 8, 6);
            this.tableLayout.RowCount = 15;
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayout.Size = new System.Drawing.Size(600, 500);
            this.tableLayout.TabIndex = 0;
            // 
            // lblMode
            // 
            this.lblMode.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblMode.Name = "lblMode";
            this.lblMode.TabIndex = 0;
            this.lblMode.Text = "路径模式";
            this.lblMode.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // cmbMode
            // 
            this.cmbMode.Dock = System.Windows.Forms.DockStyle.Fill;
            this.cmbMode.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbMode.Items.AddRange(new object[] {
            "平面往复扫描（堆焊）",
            "直线焊缝（搅拌摩擦焊）"});
            this.cmbMode.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.cmbMode.Name = "cmbMode";
            this.cmbMode.TabIndex = 1;
            // 
            // lblSx
            // 
            this.lblSx.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblSx.Name = "lblSx";
            this.lblSx.TabIndex = 2;
            this.lblSx.Text = "起点 X (mm)";
            this.lblSx.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numStartX
            // 
            this.numStartX.DecimalPlaces = 2;
            this.numStartX.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numStartX.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numStartX.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numStartX.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numStartX.Minimum = new decimal(new int[] { 100000, 0, 0, -2147483648 });
            this.numStartX.Name = "numStartX";
            this.numStartX.TabIndex = 3;
            this.numStartX.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblSy
            // 
            this.lblSy.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblSy.Name = "lblSy";
            this.lblSy.TabIndex = 4;
            this.lblSy.Text = "起点 Y (mm)";
            this.lblSy.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numStartY
            // 
            this.numStartY.DecimalPlaces = 2;
            this.numStartY.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numStartY.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numStartY.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numStartY.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numStartY.Minimum = new decimal(new int[] { 100000, 0, 0, -2147483648 });
            this.numStartY.Name = "numStartY";
            this.numStartY.TabIndex = 5;
            this.numStartY.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblSz
            // 
            this.lblSz.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblSz.Name = "lblSz";
            this.lblSz.TabIndex = 6;
            this.lblSz.Text = "起始 Z (mm)";
            this.lblSz.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numStartZ
            // 
            this.numStartZ.DecimalPlaces = 2;
            this.numStartZ.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numStartZ.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numStartZ.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numStartZ.Maximum = new decimal(new int[] { 10000, 0, 0, 0 });
            this.numStartZ.Minimum = new decimal(new int[] { 10000, 0, 0, -2147483648 });
            this.numStartZ.Name = "numStartZ";
            this.numStartZ.TabIndex = 7;
            this.numStartZ.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblLen
            // 
            this.lblLen.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblLen.Name = "lblLen";
            this.lblLen.TabIndex = 8;
            this.lblLen.Text = "长度 X (mm)";
            this.lblLen.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numLength
            // 
            this.numLength.DecimalPlaces = 2;
            this.numLength.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numLength.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numLength.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numLength.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numLength.Minimum = new decimal(new int[] { 1, 0, 0, 131072 });
            this.numLength.Name = "numLength";
            this.numLength.TabIndex = 9;
            this.numLength.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numLength.Value = new decimal(new int[] { 200, 0, 0, 0 });
            // 
            // lblWid
            // 
            this.lblWid.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblWid.Name = "lblWid";
            this.lblWid.TabIndex = 10;
            this.lblWid.Text = "宽度 Y (mm)";
            this.lblWid.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numWidth
            // 
            this.numWidth.DecimalPlaces = 2;
            this.numWidth.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numWidth.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numWidth.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numWidth.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numWidth.Minimum = new decimal(new int[] { 1, 0, 0, 131072 });
            this.numWidth.Name = "numWidth";
            this.numWidth.TabIndex = 11;
            this.numWidth.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numWidth.Value = new decimal(new int[] { 150, 0, 0, 0 });
            // 
            // lblPitch
            // 
            this.lblPitch.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblPitch.Name = "lblPitch";
            this.lblPitch.TabIndex = 12;
            this.lblPitch.Text = "道间距 (mm)";
            this.lblPitch.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numPitch
            // 
            this.numPitch.DecimalPlaces = 2;
            this.numPitch.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numPitch.Increment = new decimal(new int[] { 5, 0, 0, 65536 });
            this.numPitch.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numPitch.Maximum = new decimal(new int[] { 1000, 0, 0, 0 });
            this.numPitch.Minimum = new decimal(new int[] { 1, 0, 0, 131072 });
            this.numPitch.Name = "numPitch";
            this.numPitch.TabIndex = 13;
            this.numPitch.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numPitch.Value = new decimal(new int[] { 300, 0, 0, 131072 });
            // 
            // lblAng
            // 
            this.lblAng.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblAng.Name = "lblAng";
            this.lblAng.TabIndex = 14;
            this.lblAng.Text = "扫描角度 (°)";
            this.lblAng.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numAngle
            // 
            this.numAngle.DecimalPlaces = 1;
            this.numAngle.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numAngle.Increment = new decimal(new int[] { 15, 0, 0, 0 });
            this.numAngle.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numAngle.Maximum = new decimal(new int[] { 360, 0, 0, 0 });
            this.numAngle.Minimum = new decimal(new int[] { 360, 0, 0, -2147483648 });
            this.numAngle.Name = "numAngle";
            this.numAngle.TabIndex = 15;
            this.numAngle.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblEx
            // 
            this.lblEx.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblEx.Name = "lblEx";
            this.lblEx.TabIndex = 16;
            this.lblEx.Text = "终点 X (mm)";
            this.lblEx.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numEndX
            // 
            this.numEndX.DecimalPlaces = 2;
            this.numEndX.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numEndX.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numEndX.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numEndX.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numEndX.Minimum = new decimal(new int[] { 100000, 0, 0, -2147483648 });
            this.numEndX.Name = "numEndX";
            this.numEndX.TabIndex = 17;
            this.numEndX.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numEndX.Value = new decimal(new int[] { 200, 0, 0, 0 });
            // 
            // lblEy
            // 
            this.lblEy.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblEy.Name = "lblEy";
            this.lblEy.TabIndex = 18;
            this.lblEy.Text = "终点 Y (mm)";
            this.lblEy.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numEndY
            // 
            this.numEndY.DecimalPlaces = 2;
            this.numEndY.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numEndY.Increment = new decimal(new int[] { 10, 0, 0, 0 });
            this.numEndY.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numEndY.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numEndY.Minimum = new decimal(new int[] { 100000, 0, 0, -2147483648 });
            this.numEndY.Name = "numEndY";
            this.numEndY.TabIndex = 19;
            this.numEndY.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblEz
            // 
            this.lblEz.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblEz.Name = "lblEz";
            this.lblEz.TabIndex = 20;
            this.lblEz.Text = "终点 Z (mm)";
            this.lblEz.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numEndZ
            // 
            this.numEndZ.DecimalPlaces = 2;
            this.numEndZ.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numEndZ.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numEndZ.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numEndZ.Maximum = new decimal(new int[] { 10000, 0, 0, 0 });
            this.numEndZ.Minimum = new decimal(new int[] { 10000, 0, 0, -2147483648 });
            this.numEndZ.Name = "numEndZ";
            this.numEndZ.TabIndex = 21;
            this.numEndZ.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblLayers
            // 
            this.lblLayers.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblLayers.Name = "lblLayers";
            this.lblLayers.TabIndex = 22;
            this.lblLayers.Text = "层数";
            this.lblLayers.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numLayers
            // 
            this.numLayers.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numLayers.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numLayers.Maximum = new decimal(new int[] { 1000, 0, 0, 0 });
            this.numLayers.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            this.numLayers.Name = "numLayers";
            this.numLayers.TabIndex = 23;
            this.numLayers.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numLayers.Value = new decimal(new int[] { 1, 0, 0, 0 });
            // 
            // lblLayerH
            // 
            this.lblLayerH.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblLayerH.Name = "lblLayerH";
            this.lblLayerH.TabIndex = 24;
            this.lblLayerH.Text = "层高 (mm)";
            this.lblLayerH.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numLayerH
            // 
            this.numLayerH.DecimalPlaces = 2;
            this.numLayerH.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numLayerH.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numLayerH.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numLayerH.Maximum = new decimal(new int[] { 100, 0, 0, 0 });
            this.numLayerH.Minimum = new decimal(new int[] { 100, 0, 0, -2147483648 });
            this.numLayerH.Name = "numLayerH";
            this.numLayerH.TabIndex = 25;
            this.numLayerH.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numLayerH.Value = new decimal(new int[] { 100, 0, 0, 131072 });
            // 
            // lblFeed
            // 
            this.lblFeed.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblFeed.Name = "lblFeed";
            this.lblFeed.TabIndex = 26;
            this.lblFeed.Text = "行走速度 (mm/min)";
            this.lblFeed.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numFeed
            // 
            this.numFeed.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numFeed.Increment = new decimal(new int[] { 100, 0, 0, 0 });
            this.numFeed.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numFeed.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numFeed.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            this.numFeed.Name = "numFeed";
            this.numFeed.TabIndex = 27;
            this.numFeed.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numFeed.Value = new decimal(new int[] { 800, 0, 0, 0 });
            // 
            // lblRpm
            // 
            this.lblRpm.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblRpm.Name = "lblRpm";
            this.lblRpm.TabIndex = 28;
            this.lblRpm.Text = "主轴转速 (rpm)";
            this.lblRpm.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numRpm
            // 
            this.numRpm.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numRpm.Increment = new decimal(new int[] { 100, 0, 0, 0 });
            this.numRpm.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numRpm.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numRpm.Name = "numRpm";
            this.numRpm.TabIndex = 29;
            this.numRpm.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numRpm.Value = new decimal(new int[] { 1500, 0, 0, 0 });
            // 
            // bottomBar
            // 
            this.bottomBar.Controls.Add(this.lblStatus);
            this.bottomBar.Controls.Add(this.buttonBar);
            this.bottomBar.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.bottomBar.Location = new System.Drawing.Point(0, 428);
            this.bottomBar.Name = "bottomBar";
            this.bottomBar.Size = new System.Drawing.Size(600, 52);
            this.bottomBar.TabIndex = 1;
            // 
            // buttonBar
            // 
            this.buttonBar.Controls.Add(this.btnGenerate);
            this.buttonBar.Controls.Add(this.btnImport);
            this.buttonBar.Controls.Add(this.btnFolder);
            this.buttonBar.Dock = System.Windows.Forms.DockStyle.Left;
            this.buttonBar.Location = new System.Drawing.Point(0, 0);
            this.buttonBar.Name = "buttonBar";
            this.buttonBar.Padding = new System.Windows.Forms.Padding(8, 8, 8, 8);
            this.buttonBar.Size = new System.Drawing.Size(380, 52);
            this.buttonBar.TabIndex = 0;
            this.buttonBar.WrapContents = false;
            // 
            // btnGenerate
            // 
            this.btnGenerate.Location = new System.Drawing.Point(11, 11);
            this.btnGenerate.Name = "btnGenerate";
            this.btnGenerate.Size = new System.Drawing.Size(110, 32);
            this.btnGenerate.TabIndex = 0;
            this.btnGenerate.Text = "生成 CLSF";
            this.btnGenerate.UseVisualStyleBackColor = true;
            // 
            // btnImport
            // 
            this.btnImport.Location = new System.Drawing.Point(127, 11);
            this.btnImport.Name = "btnImport";
            this.btnImport.Size = new System.Drawing.Size(110, 32);
            this.btnImport.TabIndex = 1;
            this.btnImport.Text = "导入 NX";
            this.btnImport.UseVisualStyleBackColor = true;
            // 
            // btnFolder
            // 
            this.btnFolder.Location = new System.Drawing.Point(243, 11);
            this.btnFolder.Name = "btnFolder";
            this.btnFolder.Size = new System.Drawing.Size(108, 32);
            this.btnFolder.TabIndex = 2;
            this.btnFolder.Text = "打开目录";
            this.btnFolder.UseVisualStyleBackColor = true;
            // 
            // lblStatus
            // 
            this.lblStatus.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblStatus.ForeColor = System.Drawing.Color.DimGray;
            this.lblStatus.Location = new System.Drawing.Point(380, 0);
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Padding = new System.Windows.Forms.Padding(6, 0, 8, 0);
            this.lblStatus.Size = new System.Drawing.Size(220, 52);
            this.lblStatus.TabIndex = 1;
            this.lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // CustomPathPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.scrollPanel);
            this.Controls.Add(this.bottomBar);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.Name = "CustomPathPage";
            this.Size = new System.Drawing.Size(600, 480);
            this.scrollPanel.ResumeLayout(false);
            this.tableLayout.ResumeLayout(false);
            this.tableLayout.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numStartX)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStartY)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStartZ)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLength)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numWidth)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numPitch)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numAngle)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndX)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndY)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numEndZ)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLayers)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numLayerH)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numFeed)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numRpm)).EndInit();
            this.bottomBar.ResumeLayout(false);
            this.buttonBar.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.Panel scrollPanel;
        private System.Windows.Forms.TableLayoutPanel tableLayout;
        private System.Windows.Forms.Label lblMode;
        private System.Windows.Forms.ComboBox cmbMode;
        private System.Windows.Forms.Label lblSx;
        private System.Windows.Forms.NumericUpDown numStartX;
        private System.Windows.Forms.Label lblSy;
        private System.Windows.Forms.NumericUpDown numStartY;
        private System.Windows.Forms.Label lblSz;
        private System.Windows.Forms.NumericUpDown numStartZ;
        private System.Windows.Forms.Label lblLen;
        private System.Windows.Forms.NumericUpDown numLength;
        private System.Windows.Forms.Label lblWid;
        private System.Windows.Forms.NumericUpDown numWidth;
        private System.Windows.Forms.Label lblPitch;
        private System.Windows.Forms.NumericUpDown numPitch;
        private System.Windows.Forms.Label lblAng;
        private System.Windows.Forms.NumericUpDown numAngle;
        private System.Windows.Forms.Label lblEx;
        private System.Windows.Forms.NumericUpDown numEndX;
        private System.Windows.Forms.Label lblEy;
        private System.Windows.Forms.NumericUpDown numEndY;
        private System.Windows.Forms.Label lblEz;
        private System.Windows.Forms.NumericUpDown numEndZ;
        private System.Windows.Forms.Label lblLayers;
        private System.Windows.Forms.NumericUpDown numLayers;
        private System.Windows.Forms.Label lblLayerH;
        private System.Windows.Forms.NumericUpDown numLayerH;
        private System.Windows.Forms.Label lblFeed;
        private System.Windows.Forms.NumericUpDown numFeed;
        private System.Windows.Forms.Label lblRpm;
        private System.Windows.Forms.NumericUpDown numRpm;
        private System.Windows.Forms.Panel bottomBar;
        private System.Windows.Forms.FlowLayoutPanel buttonBar;
        private System.Windows.Forms.Button btnGenerate;
        private System.Windows.Forms.Button btnImport;
        private System.Windows.Forms.Button btnFolder;
        private System.Windows.Forms.Label lblStatus;
    }
}
