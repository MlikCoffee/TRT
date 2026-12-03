namespace TRT
{
    partial class TapStandardPage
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
            this.treeHost = new System.Windows.Forms.Panel();
            this.tree = new System.Windows.Forms.TreeView();
            this.dgvItems = new System.Windows.Forms.DataGridView();
            this.colName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colNominalDia = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colPitch = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colPilotDia = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colNote = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.statusLabel = new System.Windows.Forms.Label();
            this.toolBar.SuspendLayout();
            this.treeHost.SuspendLayout();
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
            this.toolBar.Size = new System.Drawing.Size(1000, 56);
            this.toolBar.TabIndex = 0;
            this.toolBar.WrapContents = false;
            // 
            // btnAdd
            // 
            this.btnAdd.Location = new System.Drawing.Point(13, 15);
            this.btnAdd.Name = "btnAdd";
            this.btnAdd.Size = new System.Drawing.Size(96, 32);
            this.btnAdd.TabIndex = 0;
            this.btnAdd.Text = "新增规格";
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
            this.btnRestore.Text = "恢复默认标准";
            this.btnRestore.UseVisualStyleBackColor = true;
            // 
            // treeHost
            // 
            this.treeHost.Controls.Add(this.tree);
            this.treeHost.Dock = System.Windows.Forms.DockStyle.Left;
            this.treeHost.Location = new System.Drawing.Point(0, 56);
            this.treeHost.Name = "treeHost";
            this.treeHost.Padding = new System.Windows.Forms.Padding(10, 8, 0, 30);
            this.treeHost.Size = new System.Drawing.Size(230, 322);
            this.treeHost.TabIndex = 1;
            // 
            // tree
            // 
            this.tree.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.tree.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tree.FullRowSelect = true;
            this.tree.HideSelection = false;
            this.tree.ItemHeight = 26;
            this.tree.Location = new System.Drawing.Point(10, 8);
            this.tree.Name = "tree";
            this.tree.Size = new System.Drawing.Size(220, 284);
            this.tree.TabIndex = 0;
            // 
            // dgvItems
            // 
            this.dgvItems.AllowUserToAddRows = false;
            this.dgvItems.AllowUserToDeleteRows = false;
            this.dgvItems.AutoGenerateColumns = false;
            this.dgvItems.BackgroundColor = System.Drawing.Color.White;
            this.dgvItems.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.dgvItems.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colName,
            this.colNominalDia,
            this.colPitch,
            this.colPilotDia,
            this.colNote});
            this.dgvItems.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dgvItems.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnEnter;
            this.dgvItems.Location = new System.Drawing.Point(230, 56);
            this.dgvItems.MultiSelect = true;
            this.dgvItems.Name = "dgvItems";
            this.dgvItems.RowHeadersVisible = false;
            this.dgvItems.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvItems.Size = new System.Drawing.Size(770, 322);
            this.dgvItems.TabIndex = 2;
            // 
            // colName
            // 
            this.colName.DataPropertyName = "Name";
            this.colName.HeaderText = "规格";
            this.colName.Name = "colName";
            this.colName.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colName.Width = 120;
            // 
            // colNominalDia
            // 
            this.colNominalDia.DataPropertyName = "NominalDia";
            this.colNominalDia.HeaderText = "公称直径";
            this.colNominalDia.Name = "colNominalDia";
            this.colNominalDia.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colNominalDia.Width = 100;
            // 
            // colPitch
            // 
            this.colPitch.DataPropertyName = "Pitch";
            this.colPitch.HeaderText = "螺距";
            this.colPitch.Name = "colPitch";
            this.colPitch.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colPitch.Width = 90;
            // 
            // colPilotDia
            // 
            this.colPilotDia.DataPropertyName = "PilotDia";
            this.colPilotDia.HeaderText = "底孔";
            this.colPilotDia.Name = "colPilotDia";
            this.colPilotDia.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colPilotDia.Width = 90;
            // 
            // colNote
            // 
            this.colNote.DataPropertyName = "Note";
            this.colNote.HeaderText = "备注";
            this.colNote.Name = "colNote";
            this.colNote.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colNote.Width = 240;
            // 
            // statusLabel
            // 
            this.statusLabel.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.statusLabel.ForeColor = System.Drawing.Color.DimGray;
            this.statusLabel.Location = new System.Drawing.Point(0, 378);
            this.statusLabel.Name = "statusLabel";
            this.statusLabel.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this.statusLabel.Size = new System.Drawing.Size(1000, 28);
            this.statusLabel.TabIndex = 3;
            this.statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // TapStandardPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.dgvItems);
            this.Controls.Add(this.treeHost);
            this.Controls.Add(this.statusLabel);
            this.Controls.Add(this.toolBar);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.Name = "TapStandardPage";
            this.Size = new System.Drawing.Size(1000, 406);
            this.toolBar.ResumeLayout(false);
            this.treeHost.ResumeLayout(false);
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
        private System.Windows.Forms.Panel treeHost;
        private System.Windows.Forms.TreeView tree;
        private System.Windows.Forms.DataGridView dgvItems;
        private System.Windows.Forms.DataGridViewTextBoxColumn colName;
        private System.Windows.Forms.DataGridViewTextBoxColumn colNominalDia;
        private System.Windows.Forms.DataGridViewTextBoxColumn colPitch;
        private System.Windows.Forms.DataGridViewTextBoxColumn colPilotDia;
        private System.Windows.Forms.DataGridViewTextBoxColumn colNote;
        private System.Windows.Forms.Label statusLabel;
    }
}
