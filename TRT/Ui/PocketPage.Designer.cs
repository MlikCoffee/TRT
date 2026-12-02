namespace TRT
{
    partial class PocketPage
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
            this.dgvPockets = new System.Windows.Forms.DataGridView();
            this.colPocketNo = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colCapacity = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colNote = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.statusLabel = new System.Windows.Forms.Label();
            this.toolBar.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dgvPockets)).BeginInit();
            this.SuspendLayout();
            // 
            // toolBar
            // 
            this.toolBar.Controls.Add(this.btnAdd);
            this.toolBar.Controls.Add(this.btnDelete);
            this.toolBar.Controls.Add(this.btnSave);
            this.toolBar.Controls.Add(this.btnReload);
            this.toolBar.Dock = System.Windows.Forms.DockStyle.Top;
            this.toolBar.Location = new System.Drawing.Point(0, 0);
            this.toolBar.Name = "toolBar";
            this.toolBar.Padding = new System.Windows.Forms.Padding(10, 9, 10, 9);
            this.toolBar.Size = new System.Drawing.Size(800, 52);
            this.toolBar.TabIndex = 0;
            this.toolBar.WrapContents = false;
            // 
            // btnAdd
            // 
            this.btnAdd.Location = new System.Drawing.Point(13, 12);
            this.btnAdd.Name = "btnAdd";
            this.btnAdd.Size = new System.Drawing.Size(96, 32);
            this.btnAdd.TabIndex = 0;
            this.btnAdd.Text = "新增刀槽";
            this.btnAdd.UseVisualStyleBackColor = true;
            // 
            // btnDelete
            // 
            this.btnDelete.Location = new System.Drawing.Point(115, 12);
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
            this.btnSave.Location = new System.Drawing.Point(191, 12);
            this.btnSave.Name = "btnSave";
            this.btnSave.Size = new System.Drawing.Size(120, 32);
            this.btnSave.TabIndex = 2;
            this.btnSave.Text = "保存到数据库";
            this.btnSave.UseVisualStyleBackColor = false;
            // 
            // btnReload
            // 
            this.btnReload.Location = new System.Drawing.Point(317, 12);
            this.btnReload.Name = "btnReload";
            this.btnReload.Size = new System.Drawing.Size(70, 32);
            this.btnReload.TabIndex = 3;
            this.btnReload.Text = "重载";
            this.btnReload.UseVisualStyleBackColor = true;
            // 
            // dgvPockets
            // 
            this.dgvPockets.AllowUserToAddRows = false;
            this.dgvPockets.AllowUserToDeleteRows = false;
            this.dgvPockets.AutoGenerateColumns = false;
            this.dgvPockets.BackgroundColor = System.Drawing.Color.White;
            this.dgvPockets.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.dgvPockets.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colPocketNo,
            this.colName,
            this.colCapacity,
            this.colNote});
            this.dgvPockets.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dgvPockets.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnEnter;
            this.dgvPockets.Location = new System.Drawing.Point(0, 52);
            this.dgvPockets.MultiSelect = true;
            this.dgvPockets.Name = "dgvPockets";
            this.dgvPockets.RowHeadersVisible = false;
            this.dgvPockets.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvPockets.Size = new System.Drawing.Size(800, 326);
            this.dgvPockets.TabIndex = 1;
            // 
            // colPocketNo
            // 
            this.colPocketNo.DataPropertyName = "PocketNo";
            this.colPocketNo.HeaderText = "刀槽号";
            this.colPocketNo.Name = "colPocketNo";
            this.colPocketNo.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colPocketNo.Width = 90;
            // 
            // colName
            // 
            this.colName.DataPropertyName = "Name";
            this.colName.HeaderText = "刀槽名称";
            this.colName.Name = "colName";
            this.colName.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colName.Width = 160;
            // 
            // colCapacity
            // 
            this.colCapacity.DataPropertyName = "Capacity";
            this.colCapacity.HeaderText = "容量";
            this.colCapacity.Name = "colCapacity";
            this.colCapacity.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colCapacity.Width = 90;
            // 
            // colNote
            // 
            this.colNote.DataPropertyName = "Note";
            this.colNote.HeaderText = "备注";
            this.colNote.Name = "colNote";
            this.colNote.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colNote.Width = 320;
            // 
            // statusLabel
            // 
            this.statusLabel.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.statusLabel.ForeColor = System.Drawing.Color.DimGray;
            this.statusLabel.Location = new System.Drawing.Point(0, 378);
            this.statusLabel.Name = "statusLabel";
            this.statusLabel.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this.statusLabel.Size = new System.Drawing.Size(800, 28);
            this.statusLabel.TabIndex = 2;
            this.statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // PocketPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.dgvPockets);
            this.Controls.Add(this.statusLabel);
            this.Controls.Add(this.toolBar);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.Name = "PocketPage";
            this.Size = new System.Drawing.Size(800, 406);
            this.toolBar.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dgvPockets)).EndInit();
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.FlowLayoutPanel toolBar;
        private System.Windows.Forms.Button btnAdd;
        private System.Windows.Forms.Button btnDelete;
        private System.Windows.Forms.Button btnSave;
        private System.Windows.Forms.Button btnReload;
        private System.Windows.Forms.DataGridView dgvPockets;
        private System.Windows.Forms.DataGridViewTextBoxColumn colPocketNo;
        private System.Windows.Forms.DataGridViewTextBoxColumn colName;
        private System.Windows.Forms.DataGridViewTextBoxColumn colCapacity;
        private System.Windows.Forms.DataGridViewTextBoxColumn colNote;
        private System.Windows.Forms.Label statusLabel;
    }
}
