namespace TRT
{
    partial class ToolpathPanel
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

        // 三列布局：标签 | 编辑器 | 按钮
        // 只有「几何体」「加工面」两行有右侧按钮，其余行的编辑器跨两列（SetColumnSpan = 2）。
        // 这样按钮直接属于表格，在设计器里可以直接选中修改，不用钻面板。
        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.tableLayout = new System.Windows.Forms.TableLayoutPanel();
            this.lblName = new System.Windows.Forms.Label();
            this.txtName = new System.Windows.Forms.TextBox();
            this.lblType = new System.Windows.Forms.Label();
            this.cmbType = new System.Windows.Forms.ComboBox();
            this.lblTool = new System.Windows.Forms.Label();
            this.cmbTool = new System.Windows.Forms.ComboBox();
            this.lblBody = new System.Windows.Forms.Label();
            this.txtBody = new System.Windows.Forms.TextBox();
            this.btnSelectBody = new System.Windows.Forms.Button();
            this.lblFace = new System.Windows.Forms.Label();
            this.txtFace = new System.Windows.Forms.TextBox();
            this.btnSelectFace = new System.Windows.Forms.Button();
            this.lblCutPattern = new System.Windows.Forms.Label();
            this.cmbCutPattern = new System.Windows.Forms.ComboBox();
            this.lblStepoverType = new System.Windows.Forms.Label();
            this.cmbStepoverType = new System.Windows.Forms.ComboBox();
            this.lblStepover = new System.Windows.Forms.Label();
            this.numStepover = new System.Windows.Forms.NumericUpDown();
            this.lblStockSide = new System.Windows.Forms.Label();
            this.numStockSide = new System.Windows.Forms.NumericUpDown();
            this.lblStockFloor = new System.Windows.Forms.Label();
            this.numStockFloor = new System.Windows.Forms.NumericUpDown();
            this.lblFloorSame = new System.Windows.Forms.Label();
            this.chkFloorSameAsSide = new System.Windows.Forms.CheckBox();
            this.lblCutDepthType = new System.Windows.Forms.Label();
            this.cmbCutDepthType = new System.Windows.Forms.ComboBox();
            this.lblDepth = new System.Windows.Forms.Label();
            this.numDepth = new System.Windows.Forms.NumericUpDown();
            this.lblFeed = new System.Windows.Forms.Label();
            this.numFeed = new System.Windows.Forms.NumericUpDown();
            this.lblRpm = new System.Windows.Forms.Label();
            this.numRpm = new System.Windows.Forms.NumericUpDown();
            this.tableLayout.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numStepover)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStockSide)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStockFloor)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numDepth)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numFeed)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numRpm)).BeginInit();
            this.SuspendLayout();
            // 
            // tableLayout
            // 
            this.tableLayout.ColumnCount = 3;
            this.tableLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 118F));
            this.tableLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 116F));
            this.tableLayout.Controls.Add(this.lblName, 0, 0);
            this.tableLayout.Controls.Add(this.txtName, 1, 0);
            this.tableLayout.Controls.Add(this.lblType, 0, 1);
            this.tableLayout.Controls.Add(this.cmbType, 1, 1);
            this.tableLayout.Controls.Add(this.lblTool, 0, 2);
            this.tableLayout.Controls.Add(this.cmbTool, 1, 2);
            this.tableLayout.Controls.Add(this.lblBody, 0, 3);
            this.tableLayout.Controls.Add(this.txtBody, 1, 3);
            this.tableLayout.Controls.Add(this.btnSelectBody, 2, 3);
            this.tableLayout.Controls.Add(this.lblFace, 0, 4);
            this.tableLayout.Controls.Add(this.txtFace, 1, 4);
            this.tableLayout.Controls.Add(this.btnSelectFace, 2, 4);
            this.tableLayout.Controls.Add(this.lblCutPattern, 0, 5);
            this.tableLayout.Controls.Add(this.cmbCutPattern, 1, 5);
            this.tableLayout.Controls.Add(this.lblStepoverType, 0, 6);
            this.tableLayout.Controls.Add(this.cmbStepoverType, 1, 6);
            this.tableLayout.Controls.Add(this.lblStepover, 0, 7);
            this.tableLayout.Controls.Add(this.numStepover, 1, 7);
            this.tableLayout.Controls.Add(this.lblStockSide, 0, 8);
            this.tableLayout.Controls.Add(this.numStockSide, 1, 8);
            this.tableLayout.Controls.Add(this.lblStockFloor, 0, 9);
            this.tableLayout.Controls.Add(this.numStockFloor, 1, 9);
            this.tableLayout.Controls.Add(this.lblFloorSame, 0, 10);
            this.tableLayout.Controls.Add(this.chkFloorSameAsSide, 1, 10);
            this.tableLayout.Controls.Add(this.lblCutDepthType, 0, 11);
            this.tableLayout.Controls.Add(this.cmbCutDepthType, 1, 11);
            this.tableLayout.Controls.Add(this.lblDepth, 0, 12);
            this.tableLayout.Controls.Add(this.numDepth, 1, 12);
            this.tableLayout.Controls.Add(this.lblFeed, 0, 13);
            this.tableLayout.Controls.Add(this.numFeed, 1, 13);
            this.tableLayout.Controls.Add(this.lblRpm, 0, 14);
            this.tableLayout.Controls.Add(this.numRpm, 1, 14);
            this.tableLayout.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tableLayout.Location = new System.Drawing.Point(10, 8);
            this.tableLayout.Name = "tableLayout";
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
            this.tableLayout.Size = new System.Drawing.Size(580, 484);
            this.tableLayout.TabIndex = 0;
            // 
            // lblName
            // 
            this.lblName.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblName.Location = new System.Drawing.Point(3, 0);
            this.lblName.Name = "lblName";
            this.lblName.Size = new System.Drawing.Size(112, 32);
            this.lblName.TabIndex = 0;
            this.lblName.Text = "工序名称";
            this.lblName.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // txtName
            // 
            this.tableLayout.SetColumnSpan(this.txtName, 2);
            this.txtName.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtName.Location = new System.Drawing.Point(118, 4);
            this.txtName.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.txtName.Name = "txtName";
            this.txtName.Size = new System.Drawing.Size(462, 30);
            this.txtName.TabIndex = 1;
            this.txtName.Text = "TRT_OP";
            // 
            // lblType
            // 
            this.lblType.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblType.Location = new System.Drawing.Point(3, 32);
            this.lblType.Name = "lblType";
            this.lblType.Size = new System.Drawing.Size(112, 32);
            this.lblType.TabIndex = 2;
            this.lblType.Text = "操作类型";
            this.lblType.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // cmbType
            // 
            this.tableLayout.SetColumnSpan(this.cmbType, 2);
            this.cmbType.Dock = System.Windows.Forms.DockStyle.Fill;
            this.cmbType.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbType.Items.AddRange(new object[] { "平面铣", "型腔铣", "等高轮廓铣", "曲面轮廓", "孔铣" });
            this.cmbType.Location = new System.Drawing.Point(118, 36);
            this.cmbType.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.cmbType.Name = "cmbType";
            this.cmbType.Size = new System.Drawing.Size(462, 32);
            this.cmbType.TabIndex = 3;
            // 
            // lblTool
            // 
            this.lblTool.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblTool.Location = new System.Drawing.Point(3, 64);
            this.lblTool.Name = "lblTool";
            this.lblTool.Size = new System.Drawing.Size(112, 32);
            this.lblTool.TabIndex = 4;
            this.lblTool.Text = "刀具";
            this.lblTool.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // cmbTool
            // 
            this.tableLayout.SetColumnSpan(this.cmbTool, 2);
            this.cmbTool.Dock = System.Windows.Forms.DockStyle.Fill;
            this.cmbTool.Location = new System.Drawing.Point(118, 68);
            this.cmbTool.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.cmbTool.Name = "cmbTool";
            this.cmbTool.Size = new System.Drawing.Size(462, 32);
            this.cmbTool.TabIndex = 5;
            // 
            // lblBody
            // 
            this.lblBody.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblBody.Location = new System.Drawing.Point(3, 96);
            this.lblBody.Name = "lblBody";
            this.lblBody.Size = new System.Drawing.Size(112, 32);
            this.lblBody.TabIndex = 6;
            this.lblBody.Text = "几何体";
            this.lblBody.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // txtBody
            // 
            this.txtBody.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtBody.Location = new System.Drawing.Point(118, 100);
            this.txtBody.Margin = new System.Windows.Forms.Padding(0, 4, 3, 4);
            this.txtBody.Name = "txtBody";
            this.txtBody.ReadOnly = true;
            this.txtBody.Size = new System.Drawing.Size(343, 30);
            this.txtBody.TabIndex = 7;
            // 
            // btnSelectBody
            // 
            this.btnSelectBody.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnSelectBody.Location = new System.Drawing.Point(464, 97);
            this.btnSelectBody.Margin = new System.Windows.Forms.Padding(0, 1, 0, 1);
            this.btnSelectBody.Name = "btnSelectBody";
            this.btnSelectBody.Size = new System.Drawing.Size(116, 30);
            this.btnSelectBody.TabIndex = 30;
            this.btnSelectBody.Text = "选择实体";
            this.btnSelectBody.UseVisualStyleBackColor = true;
            // 
            // lblFace
            // 
            this.lblFace.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblFace.Location = new System.Drawing.Point(3, 128);
            this.lblFace.Name = "lblFace";
            this.lblFace.Size = new System.Drawing.Size(112, 32);
            this.lblFace.TabIndex = 8;
            this.lblFace.Text = "加工面";
            this.lblFace.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // txtFace
            // 
            this.txtFace.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtFace.Location = new System.Drawing.Point(118, 132);
            this.txtFace.Margin = new System.Windows.Forms.Padding(0, 4, 3, 4);
            this.txtFace.Name = "txtFace";
            this.txtFace.ReadOnly = true;
            this.txtFace.Size = new System.Drawing.Size(343, 30);
            this.txtFace.TabIndex = 9;
            // 
            // btnSelectFace
            // 
            this.btnSelectFace.Dock = System.Windows.Forms.DockStyle.Fill;
            this.btnSelectFace.Location = new System.Drawing.Point(464, 129);
            this.btnSelectFace.Margin = new System.Windows.Forms.Padding(0, 1, 0, 1);
            this.btnSelectFace.Name = "btnSelectFace";
            this.btnSelectFace.Size = new System.Drawing.Size(116, 30);
            this.btnSelectFace.TabIndex = 31;
            this.btnSelectFace.Text = "选择面";
            this.btnSelectFace.UseVisualStyleBackColor = true;
            // 
            // lblCutPattern
            // 
            this.lblCutPattern.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblCutPattern.Location = new System.Drawing.Point(3, 160);
            this.lblCutPattern.Name = "lblCutPattern";
            this.lblCutPattern.Size = new System.Drawing.Size(112, 32);
            this.lblCutPattern.TabIndex = 10;
            this.lblCutPattern.Text = "切削模式";
            this.lblCutPattern.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // cmbCutPattern
            // 
            this.tableLayout.SetColumnSpan(this.cmbCutPattern, 2);
            this.cmbCutPattern.Dock = System.Windows.Forms.DockStyle.Fill;
            this.cmbCutPattern.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbCutPattern.Items.AddRange(new object[] { "跟随部件", "跟随周边", "轮廓", "往复", "单向", "摆线", "同心往复" });
            this.cmbCutPattern.Location = new System.Drawing.Point(118, 164);
            this.cmbCutPattern.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.cmbCutPattern.Name = "cmbCutPattern";
            this.cmbCutPattern.Size = new System.Drawing.Size(462, 32);
            this.cmbCutPattern.TabIndex = 11;
            // 
            // lblStepoverType
            // 
            this.lblStepoverType.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblStepoverType.Location = new System.Drawing.Point(3, 192);
            this.lblStepoverType.Name = "lblStepoverType";
            this.lblStepoverType.Size = new System.Drawing.Size(112, 32);
            this.lblStepoverType.TabIndex = 12;
            this.lblStepoverType.Text = "步距模式";
            this.lblStepoverType.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // cmbStepoverType
            // 
            this.tableLayout.SetColumnSpan(this.cmbStepoverType, 2);
            this.cmbStepoverType.Dock = System.Windows.Forms.DockStyle.Fill;
            this.cmbStepoverType.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbStepoverType.Items.AddRange(new object[] { "恒定", "刀具百分比", "残余高度" });
            this.cmbStepoverType.Location = new System.Drawing.Point(118, 196);
            this.cmbStepoverType.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.cmbStepoverType.Name = "cmbStepoverType";
            this.cmbStepoverType.Size = new System.Drawing.Size(462, 32);
            this.cmbStepoverType.TabIndex = 13;
            // 
            // lblStepover
            // 
            this.lblStepover.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblStepover.Location = new System.Drawing.Point(3, 224);
            this.lblStepover.Name = "lblStepover";
            this.lblStepover.Size = new System.Drawing.Size(112, 32);
            this.lblStepover.TabIndex = 14;
            this.lblStepover.Text = "步距值";
            this.lblStepover.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numStepover
            // 
            this.tableLayout.SetColumnSpan(this.numStepover, 2);
            this.numStepover.DecimalPlaces = 2;
            this.numStepover.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numStepover.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numStepover.Location = new System.Drawing.Point(118, 228);
            this.numStepover.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numStepover.Maximum = new decimal(new int[] { 10000, 0, 0, 0 });
            this.numStepover.Minimum = new decimal(new int[] { 1, 0, 0, 131072 });
            this.numStepover.Name = "numStepover";
            this.numStepover.Size = new System.Drawing.Size(462, 30);
            this.numStepover.TabIndex = 15;
            this.numStepover.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numStepover.Value = new decimal(new int[] { 10, 0, 0, 0 });   // 默认步距模式=刀具百分比（用户 2027-01-01 定），默认 10 = %刀具直径
            // 
            // lblStockSide
            // 
            this.lblStockSide.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblStockSide.Location = new System.Drawing.Point(3, 256);
            this.lblStockSide.Name = "lblStockSide";
            this.lblStockSide.Size = new System.Drawing.Size(112, 32);
            this.lblStockSide.TabIndex = 16;
            this.lblStockSide.Text = "侧壁余量 (mm)";
            this.lblStockSide.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numStockSide
            // 
            this.tableLayout.SetColumnSpan(this.numStockSide, 2);
            this.numStockSide.DecimalPlaces = 2;
            this.numStockSide.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numStockSide.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numStockSide.Location = new System.Drawing.Point(118, 260);
            this.numStockSide.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numStockSide.Name = "numStockSide";
            this.numStockSide.Size = new System.Drawing.Size(462, 30);
            this.numStockSide.TabIndex = 17;
            this.numStockSide.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblStockFloor
            // 
            this.lblStockFloor.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblStockFloor.Location = new System.Drawing.Point(3, 288);
            this.lblStockFloor.Name = "lblStockFloor";
            this.lblStockFloor.Size = new System.Drawing.Size(112, 32);
            this.lblStockFloor.TabIndex = 18;
            this.lblStockFloor.Text = "底面余量 (mm)";
            this.lblStockFloor.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numStockFloor
            // 
            this.tableLayout.SetColumnSpan(this.numStockFloor, 2);
            this.numStockFloor.DecimalPlaces = 2;
            this.numStockFloor.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numStockFloor.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numStockFloor.Location = new System.Drawing.Point(118, 292);
            this.numStockFloor.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numStockFloor.Name = "numStockFloor";
            this.numStockFloor.Size = new System.Drawing.Size(462, 30);
            this.numStockFloor.TabIndex = 19;
            this.numStockFloor.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            // 
            // lblFloorSame
            // 
            this.lblFloorSame.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblFloorSame.Location = new System.Drawing.Point(3, 320);
            this.lblFloorSame.Name = "lblFloorSame";
            this.lblFloorSame.Size = new System.Drawing.Size(112, 32);
            this.lblFloorSame.TabIndex = 20;
            this.lblFloorSame.Text = "余量联动";
            this.lblFloorSame.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // chkFloorSameAsSide
            // 
            this.tableLayout.SetColumnSpan(this.chkFloorSameAsSide, 2);
            this.chkFloorSameAsSide.Dock = System.Windows.Forms.DockStyle.Fill;
            this.chkFloorSameAsSide.Location = new System.Drawing.Point(118, 324);
            this.chkFloorSameAsSide.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.chkFloorSameAsSide.Name = "chkFloorSameAsSide";
            this.chkFloorSameAsSide.Size = new System.Drawing.Size(462, 24);
            this.chkFloorSameAsSide.TabIndex = 21;
            this.chkFloorSameAsSide.Text = "使底面余量与侧面余量一致";
            this.chkFloorSameAsSide.UseVisualStyleBackColor = true;
            // 
            // lblCutDepthType
            // 
            this.lblCutDepthType.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblCutDepthType.Location = new System.Drawing.Point(3, 352);
            this.lblCutDepthType.Name = "lblCutDepthType";
            this.lblCutDepthType.Size = new System.Drawing.Size(112, 32);
            this.lblCutDepthType.TabIndex = 22;
            this.lblCutDepthType.Text = "切削深度模式";
            this.lblCutDepthType.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // cmbCutDepthType
            // 
            this.tableLayout.SetColumnSpan(this.cmbCutDepthType, 2);
            this.cmbCutDepthType.Dock = System.Windows.Forms.DockStyle.Fill;
            this.cmbCutDepthType.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cmbCutDepthType.Items.AddRange(new object[] { "恒定", "最优化", "仅底面" });
            this.cmbCutDepthType.Location = new System.Drawing.Point(118, 356);
            this.cmbCutDepthType.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.cmbCutDepthType.Name = "cmbCutDepthType";
            this.cmbCutDepthType.Size = new System.Drawing.Size(462, 32);
            this.cmbCutDepthType.TabIndex = 23;
            // 
            // lblDepth
            // 
            this.lblDepth.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblDepth.Location = new System.Drawing.Point(3, 384);
            this.lblDepth.Name = "lblDepth";
            this.lblDepth.Size = new System.Drawing.Size(112, 32);
            this.lblDepth.TabIndex = 24;
            this.lblDepth.Text = "每刀深度 (mm)";
            this.lblDepth.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numDepth
            // 
            this.tableLayout.SetColumnSpan(this.numDepth, 2);
            this.numDepth.DecimalPlaces = 2;
            this.numDepth.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numDepth.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
            this.numDepth.Location = new System.Drawing.Point(118, 388);
            this.numDepth.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numDepth.Maximum = new decimal(new int[] { 1000, 0, 0, 0 });
            this.numDepth.Minimum = new decimal(new int[] { 1, 0, 0, 131072 });
            this.numDepth.Name = "numDepth";
            this.numDepth.Size = new System.Drawing.Size(462, 30);
            this.numDepth.TabIndex = 25;
            this.numDepth.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numDepth.Value = new decimal(new int[] { 100, 0, 0, 131072 });
            // 
            // lblFeed
            // 
            this.lblFeed.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblFeed.Location = new System.Drawing.Point(3, 416);
            this.lblFeed.Name = "lblFeed";
            this.lblFeed.Size = new System.Drawing.Size(112, 32);
            this.lblFeed.TabIndex = 26;
            this.lblFeed.Text = "进给率 (mm/min)";
            this.lblFeed.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numFeed
            // 
            this.tableLayout.SetColumnSpan(this.numFeed, 2);
            this.numFeed.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numFeed.Increment = new decimal(new int[] { 100, 0, 0, 0 });
            this.numFeed.Location = new System.Drawing.Point(118, 420);
            this.numFeed.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numFeed.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numFeed.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
            this.numFeed.Name = "numFeed";
            this.numFeed.Size = new System.Drawing.Size(462, 30);
            this.numFeed.TabIndex = 27;
            this.numFeed.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numFeed.Value = new decimal(new int[] { 1000, 0, 0, 0 });
            // 
            // lblRpm
            // 
            this.lblRpm.Dock = System.Windows.Forms.DockStyle.Fill;
            this.lblRpm.Location = new System.Drawing.Point(3, 448);
            this.lblRpm.Name = "lblRpm";
            this.lblRpm.Size = new System.Drawing.Size(112, 36);
            this.lblRpm.TabIndex = 28;
            this.lblRpm.Text = "主轴转速 (rpm)";
            this.lblRpm.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // numRpm
            // 
            this.tableLayout.SetColumnSpan(this.numRpm, 2);
            this.numRpm.Dock = System.Windows.Forms.DockStyle.Fill;
            this.numRpm.Increment = new decimal(new int[] { 100, 0, 0, 0 });
            this.numRpm.Location = new System.Drawing.Point(118, 452);
            this.numRpm.Margin = new System.Windows.Forms.Padding(0, 4, 0, 4);
            this.numRpm.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
            this.numRpm.Name = "numRpm";
            this.numRpm.Size = new System.Drawing.Size(462, 30);
            this.numRpm.TabIndex = 29;
            this.numRpm.TextAlign = System.Windows.Forms.HorizontalAlignment.Right;
            this.numRpm.Value = new decimal(new int[] { 3000, 0, 0, 0 });
            // 
            // ToolpathPanel
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(11F, 24F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.tableLayout);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.Name = "ToolpathPanel";
            this.Padding = new System.Windows.Forms.Padding(10, 8, 10, 8);
            this.Size = new System.Drawing.Size(600, 500);
            this.tableLayout.ResumeLayout(false);
            this.tableLayout.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numStepover)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStockSide)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numStockFloor)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numDepth)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numFeed)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numRpm)).EndInit();
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.TableLayoutPanel tableLayout;
        private System.Windows.Forms.Label lblName;
        private System.Windows.Forms.Label lblType;
        private System.Windows.Forms.Label lblTool;
        private System.Windows.Forms.Label lblBody;
        private System.Windows.Forms.Label lblFace;
        private System.Windows.Forms.Label lblCutPattern;
        private System.Windows.Forms.Label lblStepoverType;
        private System.Windows.Forms.Label lblStepover;
        private System.Windows.Forms.Label lblStockSide;
        private System.Windows.Forms.Label lblStockFloor;
        private System.Windows.Forms.Label lblFloorSame;
        private System.Windows.Forms.Label lblCutDepthType;
        private System.Windows.Forms.Label lblDepth;
        private System.Windows.Forms.Label lblFeed;
        private System.Windows.Forms.Label lblRpm;
        private System.Windows.Forms.TextBox txtName;
        private System.Windows.Forms.ComboBox cmbType;
        private System.Windows.Forms.ComboBox cmbTool;
        private System.Windows.Forms.TextBox txtBody;
        private System.Windows.Forms.Button btnSelectBody;
        private System.Windows.Forms.TextBox txtFace;
        private System.Windows.Forms.Button btnSelectFace;
        private System.Windows.Forms.ComboBox cmbCutPattern;
        private System.Windows.Forms.ComboBox cmbStepoverType;
        private System.Windows.Forms.NumericUpDown numStepover;
        private System.Windows.Forms.NumericUpDown numStockSide;
        private System.Windows.Forms.NumericUpDown numStockFloor;
        private System.Windows.Forms.CheckBox chkFloorSameAsSide;
        private System.Windows.Forms.ComboBox cmbCutDepthType;
        private System.Windows.Forms.NumericUpDown numDepth;
        private System.Windows.Forms.NumericUpDown numFeed;
        private System.Windows.Forms.NumericUpDown numRpm;
    }
}
