namespace TRT
{
    partial class TapParamPage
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
            this.btnReload = new System.Windows.Forms.Button();
            this.btnRestore = new System.Windows.Forms.Button();
            this.dgvItems = new System.Windows.Forms.DataGridView();
            this.colMaterial = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colHardness = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colToolType = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colSizeRange = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colRpmLow = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colRpmHigh = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colFeedLow = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colFeedHigh = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colNote = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.statusLabel = new System.Windows.Forms.Label();
            this.toolBar.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dgvItems)).BeginInit();
            this.SuspendLayout();
            // 
            // toolBar
            // 
            this.toolBar.Controls.Add(this.btnAdd);
            this.toolBar.Controls.Add(this.btnDelete);
            this.toolBar.Controls.Add(this.btnSave);
            this.toolBar.Controls.Add(this.btnReload);
            this.toolBar.Controls.Add(this.btnRestore);
            this.toolBar.Dock = System.Windows.Forms.DockStyle.Top;
            this.toolBar.Location = new System.Drawing.Point(0, 0);
            this.toolBar.Name = "toolBar";
            this.toolBar.Padding = new System.Windows.Forms.Padding(10, 9, 10, 9);
            this.toolBar.Size = new System.Drawing.Size(1100, 56);
            this.toolBar.TabIndex = 0;
            this.toolBar.WrapContents = false;
            // 
            // btnAdd
            // 
            this.btnAdd.Location = new System.Drawing.Point(13, 15);
            this.btnAdd.Name = "btnAdd";
            this.btnAdd.Size = new System.Drawing.Size(96, 32);
            this.btnAdd.TabIndex = 0;
            this.btnAdd.Text = "新增参数";
            this.btnAdd.UseVisualStyleBackColor = true;
            // 
            // btnDelete
            // 
            this.btnDelete.Location = new System.Drawing.Point(115, 15);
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
            this.btnSave.Location = new System.Drawing.Point(191, 15);
            this.btnSave.Name = "btnSave";
            this.btnSave.Size = new System.Drawing.Size(120, 32);
            this.btnSave.TabIndex = 2;
            this.btnSave.Text = "保存到数据库";
            this.btnSave.UseVisualStyleBackColor = false;
            // 
            // btnReload
            // 
            this.btnReload.Location = new System.Drawing.Point(317, 15);
            this.btnReload.Name = "btnReload";
            this.btnReload.Size = new System.Drawing.Size(70, 32);
            this.btnReload.TabIndex = 3;
            this.btnReload.Text = "重载";
            this.btnReload.UseVisualStyleBackColor = true;
            // 
            // btnRestore
            // 
            this.btnRestore.Location = new System.Drawing.Point(393, 15);
            this.btnRestore.Name = "btnRestore";
            this.btnRestore.Size = new System.Drawing.Size(120, 32);
            this.btnRestore.TabIndex = 4;
            this.btnRestore.Text = "恢复默认数据";
            this.btnRestore.UseVisualStyleBackColor = true;
            // 
            // dgvItems
            // 
            this.dgvItems.AllowUserToAddRows = false;
            this.dgvItems.AllowUserToDeleteRows = false;
            this.dgvItems.AutoGenerateColumns = false;
            this.dgvItems.BackgroundColor = System.Drawing.Color.White;
            this.dgvItems.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.dgvItems.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colMaterial,
            this.colHardness,
            this.colToolType,
            this.colSizeRange,
            this.colRpmLow,
            this.colRpmHigh,
            this.colFeedLow,
            this.colFeedHigh,
            this.colNote});
            this.dgvItems.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dgvItems.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnEnter;
            this.dgvItems.Location = new System.Drawing.Point(0, 56);
            this.dgvItems.MultiSelect = true;
            this.dgvItems.Name = "dgvItems";
            this.dgvItems.RowHeadersVisible = false;
            this.dgvItems.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvItems.Size = new System.Drawing.Size(1100, 322);
            this.dgvItems.TabIndex = 1;
            // 
            // colMaterial
            // 
            this.colMaterial.DataPropertyName = "Material";
            this.colMaterial.HeaderText = "材料";
            this.colMaterial.Name = "colMaterial";
            this.colMaterial.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colMaterial.Width = 130;
            // 
            // colHardness
            // 
            this.colHardness.DataPropertyName = "Hardness";
            this.colHardness.HeaderText = "硬度HRC";
            this.colHardness.Name = "colHardness";
            this.colHardness.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colHardness.Width = 90;
            // 
            // colToolType
            // 
            this.colToolType.DataPropertyName = "ToolType";
            this.colToolType.HeaderText = "丝锥类型";
            this.colToolType.Name = "colToolType";
            this.colToolType.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colToolType.Width = 120;
            // 
            // colSizeRange
            // 
            this.colSizeRange.DataPropertyName = "SizeRange";
            this.colSizeRange.HeaderText = "规格段";
            this.colSizeRange.Name = "colSizeRange";
            this.colSizeRange.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colSizeRange.Width = 90;
            // 
            // colRpmLow
            // 
            this.colRpmLow.DataPropertyName = "RpmLow";
            this.colRpmLow.HeaderText = "转速下限";
            this.colRpmLow.Name = "colRpmLow";
            this.colRpmLow.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colRpmLow.Width = 90;
            // 
            // colRpmHigh
            // 
            this.colRpmHigh.DataPropertyName = "RpmHigh";
            this.colRpmHigh.HeaderText = "转速上限";
            this.colRpmHigh.Name = "colRpmHigh";
            this.colRpmHigh.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colRpmHigh.Width = 90;
            // 
            // colFeedLow
            // 
            this.colFeedLow.DataPropertyName = "FeedLow";
            this.colFeedLow.HeaderText = "进给下限";
            this.colFeedLow.Name = "colFeedLow";
            this.colFeedLow.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colFeedLow.Width = 90;
            // 
            // colFeedHigh
            // 
            this.colFeedHigh.DataPropertyName = "FeedHigh";
            this.colFeedHigh.HeaderText = "进给上限";
            this.colFeedHigh.Name = "colFeedHigh";
            this.colFeedHigh.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colFeedHigh.Width = 90;
            // 
            // colNote
            // 
            this.colNote.DataPropertyName = "Note";
            this.colNote.HeaderText = "备注";
            this.colNote.Name = "colNote";
            this.colNote.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colNote.Width = 200;
            // 
            // statusLabel
            // 
            this.statusLabel.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.statusLabel.ForeColor = System.Drawing.Color.DimGray;
            this.statusLabel.Location = new System.Drawing.Point(0, 378);
            this.statusLabel.Name = "statusLabel";
            this.statusLabel.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this.statusLabel.Size = new System.Drawing.Size(1100, 28);
            this.statusLabel.TabIndex = 2;
            this.statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // TapParamPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.dgvItems);
            this.Controls.Add(this.statusLabel);
            this.Controls.Add(this.toolBar);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.Name = "TapParamPage";
            this.Size = new System.Drawing.Size(1100, 406);
            this.toolBar.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dgvItems)).EndInit();
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.FlowLayoutPanel toolBar;
        private System.Windows.Forms.Button btnAdd;
        private System.Windows.Forms.Button btnDelete;
        private System.Windows.Forms.Button btnSave;
        private System.Windows.Forms.Button btnReload;
        private System.Windows.Forms.Button btnRestore;
        private System.Windows.Forms.DataGridView dgvItems;
        private System.Windows.Forms.DataGridViewTextBoxColumn colMaterial;
        private System.Windows.Forms.DataGridViewTextBoxColumn colHardness;
        private System.Windows.Forms.DataGridViewTextBoxColumn colToolType;
        private System.Windows.Forms.DataGridViewTextBoxColumn colSizeRange;
        private System.Windows.Forms.DataGridViewTextBoxColumn colRpmLow;
        private System.Windows.Forms.DataGridViewTextBoxColumn colRpmHigh;
        private System.Windows.Forms.DataGridViewTextBoxColumn colFeedLow;
        private System.Windows.Forms.DataGridViewTextBoxColumn colFeedHigh;
        private System.Windows.Forms.DataGridViewTextBoxColumn colNote;
        private System.Windows.Forms.Label statusLabel;
    }
}
