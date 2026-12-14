namespace TRT
{
    partial class ToolLibraryPage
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
            this.toolBar = new System.Windows.Forms.FlowLayoutPanel();
            this.btnAdd = new System.Windows.Forms.Button();
            this.btnDelete = new System.Windows.Forms.Button();
            this.btnSave = new System.Windows.Forms.Button();
            this.btnImport = new System.Windows.Forms.Button();
            this.btnReload = new System.Windows.Forms.Button();
            this.btnInfo = new System.Windows.Forms.Button();
            this.btnImportNx = new System.Windows.Forms.Button();
            this.dgvTools = new System.Windows.Forms.DataGridView();
            this.colName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colType = new System.Windows.Forms.DataGridViewComboBoxColumn();
            this.colDiameter = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colNeckDia = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colCorner = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colFlute = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colFlutes = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colEffective = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colSpeed = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colFeed = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colDepthPerCut = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colPitch = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colMaterial = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colPocketNo = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colPocketName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colHolderName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colNote = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.statusLabel = new System.Windows.Forms.Label();
            this.toolBar.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dgvTools)).BeginInit();
            this.SuspendLayout();
            // 
            // toolBar
            // 
            this.toolBar.Controls.Add(this.btnAdd);
            this.toolBar.Controls.Add(this.btnDelete);
            this.toolBar.Controls.Add(this.btnSave);
            this.toolBar.Controls.Add(this.btnImport);
            this.toolBar.Controls.Add(this.btnReload);
            this.toolBar.Controls.Add(this.btnInfo);
            this.toolBar.Controls.Add(this.btnImportNx);
            this.toolBar.Dock = System.Windows.Forms.DockStyle.Top;
            this.toolBar.FlowDirection = System.Windows.Forms.FlowDirection.LeftToRight;
            this.toolBar.Location = new System.Drawing.Point(0, 0);
            this.toolBar.Name = "toolBar";
            this.toolBar.Padding = new System.Windows.Forms.Padding(10, 9, 10, 9);
            this.toolBar.Size = new System.Drawing.Size(700, 52);
            this.toolBar.TabIndex = 0;
            this.toolBar.WrapContents = false;
            // 
            // btnAdd
            // 
            this.btnAdd.Location = new System.Drawing.Point(13, 12);
            this.btnAdd.Name = "btnAdd";
            this.btnAdd.Size = new System.Drawing.Size(90, 32);
            this.btnAdd.TabIndex = 0;
            this.btnAdd.Text = "新增刀具";
            this.btnAdd.UseVisualStyleBackColor = true;
            // 
            // btnDelete
            // 
            this.btnDelete.Location = new System.Drawing.Point(109, 12);
            this.btnDelete.Name = "btnDelete";
            this.btnDelete.Size = new System.Drawing.Size(70, 32);
            this.btnDelete.TabIndex = 1;
            this.btnDelete.Text = "删除";
            this.btnDelete.UseVisualStyleBackColor = true;
            // 
            // btnSave
            // 
            this.btnSave.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(0)))), ((int)(((byte)(120)))), ((int)(((byte)(215)))));
            this.btnSave.ForeColor = System.Drawing.Color.White;
            this.btnSave.Location = new System.Drawing.Point(185, 12);
            this.btnSave.Name = "btnSave";
            this.btnSave.Size = new System.Drawing.Size(120, 32);
            this.btnSave.TabIndex = 2;
            this.btnSave.Text = "保存到数据库";
            this.btnSave.UseVisualStyleBackColor = false;
            // 
            // btnImport
            // 
            this.btnImport.Location = new System.Drawing.Point(311, 12);
            this.btnImport.Name = "btnImport";
            this.btnImport.Size = new System.Drawing.Size(110, 32);
            this.btnImport.TabIndex = 3;
            this.btnImport.Text = "从部件导入";
            this.btnImport.UseVisualStyleBackColor = true;
            // 
            // btnReload
            // 
            this.btnReload.Location = new System.Drawing.Point(427, 12);
            this.btnReload.Name = "btnReload";
            this.btnReload.Size = new System.Drawing.Size(70, 32);
            this.btnReload.TabIndex = 4;
            this.btnReload.Text = "重载";
            this.btnReload.UseVisualStyleBackColor = true;
            // 
            // btnInfo
            // 
            this.btnInfo.Location = new System.Drawing.Point(503, 12);
            this.btnInfo.Name = "btnInfo";
            this.btnInfo.Size = new System.Drawing.Size(80, 32);
            this.btnInfo.TabIndex = 5;
            this.btnInfo.Text = "库信息";
            this.btnInfo.UseVisualStyleBackColor = true;
            // 
            // btnImportNx
            // 
            this.btnImportNx.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(0)))), ((int)(((byte)(120)))), ((int)(((byte)(215)))));
            this.btnImportNx.ForeColor = System.Drawing.Color.White;
            this.btnImportNx.Location = new System.Drawing.Point(589, 12);
            this.btnImportNx.Name = "btnImportNx";
            this.btnImportNx.Size = new System.Drawing.Size(120, 32);
            this.btnImportNx.TabIndex = 6;
            this.btnImportNx.Text = "导入到 NX";
            this.btnImportNx.UseVisualStyleBackColor = false;
            // 
            // dgvTools
            // 
            this.dgvTools.AllowUserToAddRows = false;
            this.dgvTools.AllowUserToDeleteRows = false;
            this.dgvTools.AutoGenerateColumns = false;
            this.dgvTools.BackgroundColor = System.Drawing.Color.White;
            this.dgvTools.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.dgvTools.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colName,
            this.colType,
            this.colDiameter,
            this.colNeckDia,
            this.colCorner,
            this.colFlute,
            this.colFlutes,
            this.colEffective,
            this.colSpeed,
            this.colFeed,
            this.colDepthPerCut,
            this.colPitch,
            this.colMaterial,
            this.colPocketNo,
            this.colPocketName,
            this.colHolderName,
            this.colNote});
            this.dgvTools.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dgvTools.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnEnter;
            this.dgvTools.Location = new System.Drawing.Point(0, 52);
            this.dgvTools.MultiSelect = true;
            this.dgvTools.Name = "dgvTools";
            this.dgvTools.RowHeadersVisible = false;
            this.dgvTools.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvTools.Size = new System.Drawing.Size(700, 326);
            this.dgvTools.TabIndex = 1;
            // 
            // colName
            // 
            this.colName.DataPropertyName = "Name";
            this.colName.HeaderText = "名称";
            this.colName.Name = "colName";
            this.colName.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colName.Width = 96;
            // 
            // colType
            // 
            this.colType.DataPropertyName = "Type";
            this.colType.FlatStyle = System.Windows.Forms.FlatStyle.Flat;
            this.colType.HeaderText = "类型";
            this.colType.Items.AddRange(new object[] {
            "平底",
            "球头",
            "圆鼻",
            "钻头",
            "丝锥",
            "T型刀"});
            this.colType.Name = "colType";
            this.colType.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colType.Width = 70;
            // 
            // colDiameter
            // 
            this.colDiameter.DataPropertyName = "Diameter";
            this.colDiameter.HeaderText = "直径";
            this.colDiameter.Name = "colDiameter";
            this.colDiameter.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colDiameter.Width = 80;
            // 
            // colNeckDia
            // 
            this.colNeckDia.DataPropertyName = "NeckDia";
            this.colNeckDia.HeaderText = "颈径(T型刀)";
            this.colNeckDia.Name = "colNeckDia";
            this.colNeckDia.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colNeckDia.Width = 84;
            // 
            // colCorner
            // 
            this.colCorner.DataPropertyName = "Corner";
            this.colCorner.HeaderText = "圆角";
            this.colCorner.Name = "colCorner";
            this.colCorner.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colCorner.Width = 56;
            // 
            // colFlute
            // 
            this.colFlute.DataPropertyName = "FluteLength";
            this.colFlute.HeaderText = "刃长";
            this.colFlute.Name = "colFlute";
            this.colFlute.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colFlute.Width = 56;
            // 
            // colFlutes
            // 
            this.colFlutes.DataPropertyName = "Flutes";
            this.colFlutes.HeaderText = "刃数";
            this.colFlutes.Name = "colFlutes";
            this.colFlutes.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colFlutes.Width = 46;
            // 
            // colEffective
            // 
            this.colEffective.DataPropertyName = "EffectiveLength";
            this.colEffective.HeaderText = "有效长";
            this.colEffective.Name = "colEffective";
            this.colEffective.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colEffective.Width = 66;
            // 
            // colSpeed
            // 
            this.colSpeed.DataPropertyName = "Speed";
            this.colSpeed.HeaderText = "转速";
            this.colSpeed.Name = "colSpeed";
            this.colSpeed.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colSpeed.Width = 64;
            // 
            // colFeed
            // 
            this.colFeed.DataPropertyName = "Feed";
            this.colFeed.HeaderText = "进给";
            this.colFeed.Name = "colFeed";
            this.colFeed.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colFeed.Width = 64;
            // 
            // colDepthPerCut
            // 
            this.colDepthPerCut.DataPropertyName = "DepthPerCut";
            this.colDepthPerCut.HeaderText = "每刀深";
            this.colDepthPerCut.Name = "colDepthPerCut";
            this.colDepthPerCut.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colDepthPerCut.Width = 64;
            // 
            // colPitch
            // 
            this.colPitch.DataPropertyName = "Pitch";
            this.colPitch.HeaderText = "螺距";
            this.colPitch.Name = "colPitch";
            this.colPitch.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colPitch.Width = 60;
            // 
            // colMaterial
            // 
            this.colMaterial.DataPropertyName = "Material";
            this.colMaterial.HeaderText = "材料";
            this.colMaterial.Name = "colMaterial";
            this.colMaterial.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colMaterial.Width = 58;
            // 
            // colPocketNo
            // 
            this.colPocketNo.DataPropertyName = "PocketNo";
            this.colPocketNo.HeaderText = "刀槽号";
            this.colPocketNo.Name = "colPocketNo";
            this.colPocketNo.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colPocketNo.Width = 60;
            // 
            // colPocketName
            // 
            this.colPocketName.DataPropertyName = "PocketName";
            this.colPocketName.HeaderText = "刀槽名";
            this.colPocketName.Name = "colPocketName";
            this.colPocketName.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colPocketName.Width = 70;
            // 
            // colHolderName
            // 
            this.colHolderName.DataPropertyName = "HolderName";
            this.colHolderName.HeaderText = "夹持系统";
            this.colHolderName.Name = "colHolderName";
            this.colHolderName.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colHolderName.Width = 90;
            // 
            // colNote
            // 
            this.colNote.DataPropertyName = "Note";
            this.colNote.HeaderText = "备注";
            this.colNote.Name = "colNote";
            this.colNote.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colNote.Width = 70;
            // 
            // statusLabel
            // 
            this.statusLabel.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.statusLabel.ForeColor = System.Drawing.Color.DimGray;
            this.statusLabel.Location = new System.Drawing.Point(0, 378);
            this.statusLabel.Name = "statusLabel";
            this.statusLabel.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this.statusLabel.Size = new System.Drawing.Size(700, 28);
            this.statusLabel.TabIndex = 2;
            this.statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // ToolLibraryPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.dgvTools);
            this.Controls.Add(this.statusLabel);
            this.Controls.Add(this.toolBar);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.Name = "ToolLibraryPage";
            this.Size = new System.Drawing.Size(700, 406);
            this.toolBar.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dgvTools)).EndInit();
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.FlowLayoutPanel toolBar;
        private System.Windows.Forms.Button btnAdd;
        private System.Windows.Forms.Button btnDelete;
        private System.Windows.Forms.Button btnSave;
        private System.Windows.Forms.Button btnImport;
        private System.Windows.Forms.Button btnReload;
        private System.Windows.Forms.Button btnInfo;
        private System.Windows.Forms.Button btnImportNx;
        private System.Windows.Forms.DataGridView dgvTools;
        private System.Windows.Forms.DataGridViewTextBoxColumn colName;
        private System.Windows.Forms.DataGridViewComboBoxColumn colType;
        private System.Windows.Forms.DataGridViewTextBoxColumn colDiameter;
        private System.Windows.Forms.DataGridViewTextBoxColumn colNeckDia;
        private System.Windows.Forms.DataGridViewTextBoxColumn colCorner;
        private System.Windows.Forms.DataGridViewTextBoxColumn colFlute;
        private System.Windows.Forms.DataGridViewTextBoxColumn colFlutes;
        private System.Windows.Forms.DataGridViewTextBoxColumn colEffective;
        private System.Windows.Forms.DataGridViewTextBoxColumn colSpeed;
        private System.Windows.Forms.DataGridViewTextBoxColumn colFeed;
        private System.Windows.Forms.DataGridViewTextBoxColumn colDepthPerCut;
        private System.Windows.Forms.DataGridViewTextBoxColumn colPitch;
        private System.Windows.Forms.DataGridViewTextBoxColumn colMaterial;
        private System.Windows.Forms.DataGridViewTextBoxColumn colPocketNo;
        private System.Windows.Forms.DataGridViewTextBoxColumn colPocketName;
        private System.Windows.Forms.DataGridViewTextBoxColumn colHolderName;
        private System.Windows.Forms.DataGridViewTextBoxColumn colNote;
        private System.Windows.Forms.Label statusLabel;
    }
}
