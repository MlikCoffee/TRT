namespace TRT
{
    partial class ToolpathDialog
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

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.toolpathPanel = new TRT.ToolpathPanel();
            this.bottomBar = new System.Windows.Forms.FlowLayoutPanel();
            this.btnOk = new System.Windows.Forms.Button();
            this.btnCancel = new System.Windows.Forms.Button();
            this.bottomBar.SuspendLayout();
            this.SuspendLayout();
            // 
            // toolpathPanel
            // 
            this.toolpathPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.toolpathPanel.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.toolpathPanel.Location = new System.Drawing.Point(0, 0);
            this.toolpathPanel.Name = "toolpathPanel";
            this.toolpathPanel.Padding = new System.Windows.Forms.Padding(10, 8, 10, 8);
            this.toolpathPanel.Size = new System.Drawing.Size(470, 364);
            this.toolpathPanel.TabIndex = 0;
            this.toolpathPanel.Load += new System.EventHandler(this.toolpathPanel_Load);
            // 
            // bottomBar
            // 
            this.bottomBar.Controls.Add(this.btnOk);
            this.bottomBar.Controls.Add(this.btnCancel);
            this.bottomBar.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.bottomBar.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft;
            this.bottomBar.Location = new System.Drawing.Point(0, 364);
            this.bottomBar.Name = "bottomBar";
            this.bottomBar.Padding = new System.Windows.Forms.Padding(0, 6, 14, 6);
            this.bottomBar.Size = new System.Drawing.Size(470, 46);
            this.bottomBar.TabIndex = 1;
            // 
            // btnOk
            // 
            this.btnOk.Location = new System.Drawing.Point(363, 9);
            this.btnOk.Name = "btnOk";
            this.btnOk.Size = new System.Drawing.Size(90, 30);
            this.btnOk.TabIndex = 0;
            this.btnOk.Text = "确定";
            this.btnOk.UseVisualStyleBackColor = true;
            // 
            // btnCancel
            // 
            this.btnCancel.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            this.btnCancel.Location = new System.Drawing.Point(267, 9);
            this.btnCancel.Name = "btnCancel";
            this.btnCancel.Size = new System.Drawing.Size(90, 30);
            this.btnCancel.TabIndex = 1;
            this.btnCancel.Text = "取消";
            this.btnCancel.UseVisualStyleBackColor = true;
            // 
            // ToolpathDialog
            // 
            this.AcceptButton = this.btnOk;
            this.AutoScaleDimensions = new System.Drawing.SizeF(11F, 24F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.CancelButton = this.btnCancel;
            this.ClientSize = new System.Drawing.Size(470, 410);
            this.Controls.Add(this.toolpathPanel);
            this.Controls.Add(this.bottomBar);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "ToolpathDialog";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "TRT 刀路参数";
            this.bottomBar.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        #endregion

        private TRT.ToolpathPanel toolpathPanel;
        private System.Windows.Forms.FlowLayoutPanel bottomBar;
        private System.Windows.Forms.Button btnOk;
        private System.Windows.Forms.Button btnCancel;
    }
}
