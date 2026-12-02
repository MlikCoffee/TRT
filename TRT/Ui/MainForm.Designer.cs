namespace TRT
{
    partial class MainForm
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
            this.topPanel = new System.Windows.Forms.Panel();
            this.lblStatus = new System.Windows.Forms.Label();
            this.btnConnect = new System.Windows.Forms.Button();
            this.btnClearLog = new System.Windows.Forms.Button();
            this.btnOpenLog = new System.Windows.Forms.Button();
            this.btnDatabase = new System.Windows.Forms.Button();
            this.navTree = new System.Windows.Forms.TreeView();
            this.scrollHost = new System.Windows.Forms.Panel();
            this.txtLog = new System.Windows.Forms.TextBox();
            this.topPanel.SuspendLayout();
            this.SuspendLayout();
            // 
            // topPanel
            // 
            this.topPanel.Controls.Add(this.lblStatus);
            this.topPanel.Controls.Add(this.btnConnect);
            this.topPanel.Controls.Add(this.btnClearLog);
            this.topPanel.Controls.Add(this.btnOpenLog);
            this.topPanel.Controls.Add(this.btnDatabase);
            this.topPanel.Dock = System.Windows.Forms.DockStyle.Top;
            this.topPanel.Location = new System.Drawing.Point(0, 0);
            this.topPanel.Name = "topPanel";
            this.topPanel.Padding = new System.Windows.Forms.Padding(12);
            this.topPanel.Size = new System.Drawing.Size(1320, 98);
            this.topPanel.TabIndex = 0;
            // 
            // lblStatus
            // 
            this.lblStatus.AutoSize = true;
            this.lblStatus.ForeColor = System.Drawing.Color.DimGray;
            this.lblStatus.Location = new System.Drawing.Point(14, 14);
            this.lblStatus.Name = "lblStatus";
            this.lblStatus.Size = new System.Drawing.Size(95, 12);
            this.lblStatus.TabIndex = 0;
            this.lblStatus.Text = "NX 状态：未连接";
            // 
            // btnConnect
            // 
            this.btnConnect.Location = new System.Drawing.Point(14, 46);
            this.btnConnect.Name = "btnConnect";
            this.btnConnect.Size = new System.Drawing.Size(120, 34);
            this.btnConnect.TabIndex = 1;
            this.btnConnect.Text = "连接 NX";
            this.btnConnect.UseVisualStyleBackColor = true;
            // 
            // btnClearLog
            // 
            this.btnClearLog.Location = new System.Drawing.Point(142, 46);
            this.btnClearLog.Name = "btnClearLog";
            this.btnClearLog.Size = new System.Drawing.Size(112, 34);
            this.btnClearLog.TabIndex = 2;
            this.btnClearLog.Text = "清空日志";
            this.btnClearLog.UseVisualStyleBackColor = true;
            // 
            // btnOpenLog
            // 
            this.btnOpenLog.Location = new System.Drawing.Point(262, 46);
            this.btnOpenLog.Name = "btnOpenLog";
            this.btnOpenLog.Size = new System.Drawing.Size(112, 34);
            this.btnOpenLog.TabIndex = 3;
            this.btnOpenLog.Text = "日志目录";
            this.btnOpenLog.UseVisualStyleBackColor = true;
            // 
            // btnDatabase
            // 
            this.btnDatabase.Location = new System.Drawing.Point(382, 46);
            this.btnDatabase.Name = "btnDatabase";
            this.btnDatabase.Size = new System.Drawing.Size(100, 34);
            this.btnDatabase.TabIndex = 4;
            this.btnDatabase.Text = "数据库";
            this.btnDatabase.UseVisualStyleBackColor = true;
            // 
            // navTree
            // 
            this.navTree.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.navTree.Dock = System.Windows.Forms.DockStyle.Left;
            this.navTree.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5F);
            this.navTree.HideSelection = false;
            this.navTree.Location = new System.Drawing.Point(0, 98);
            this.navTree.Name = "navTree";
            this.navTree.ShowLines = true;
            this.navTree.Size = new System.Drawing.Size(200, 612);
            this.navTree.TabIndex = 1;
            // 
            // scrollHost
            // 
            this.scrollHost.BackColor = System.Drawing.Color.White;
            this.scrollHost.Dock = System.Windows.Forms.DockStyle.Fill;
            this.scrollHost.Location = new System.Drawing.Point(200, 98);
            this.scrollHost.Name = "scrollHost";
            this.scrollHost.Size = new System.Drawing.Size(1120, 612);
            this.scrollHost.TabIndex = 2;
            // 
            // txtLog
            // 
            this.txtLog.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(30)))), ((int)(((byte)(30)))), ((int)(((byte)(30)))));
            this.txtLog.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.txtLog.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.txtLog.Font = new System.Drawing.Font("Consolas", 9F);
            this.txtLog.ForeColor = System.Drawing.Color.Gainsboro;
            this.txtLog.Location = new System.Drawing.Point(0, 710);
            this.txtLog.Multiline = true;
            this.txtLog.Name = "txtLog";
            this.txtLog.ReadOnly = true;
            this.txtLog.ScrollBars = System.Windows.Forms.ScrollBars.Vertical;
            this.txtLog.Size = new System.Drawing.Size(1320, 130);
            this.txtLog.TabIndex = 3;
            // 
            // MainForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1320, 840);
            this.Controls.Add(this.scrollHost);
            this.Controls.Add(this.navTree);
            this.Controls.Add(this.txtLog);
            this.Controls.Add(this.topPanel);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.MinimumSize = new System.Drawing.Size(620, 480);
            this.Name = "MainForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "TRT 刀路生成";
            this.topPanel.ResumeLayout(false);
            this.topPanel.PerformLayout();
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        #endregion

        private System.Windows.Forms.Panel topPanel;
        private System.Windows.Forms.Label lblStatus;
        private System.Windows.Forms.Button btnConnect;
        private System.Windows.Forms.Button btnClearLog;
        private System.Windows.Forms.Button btnOpenLog;
        private System.Windows.Forms.Button btnDatabase;
        private System.Windows.Forms.TreeView navTree;
        private System.Windows.Forms.Panel scrollHost;
        private System.Windows.Forms.TextBox txtLog;
    }
}
