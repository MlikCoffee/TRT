namespace TRT
{
    partial class ToolpathPage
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
            this.scrollPanel = new System.Windows.Forms.Panel();
            this.toolpathPanel = new TRT.ToolpathPanel();
            this.bottomBar = new System.Windows.Forms.Panel();
            this.btnCreate = new System.Windows.Forms.Button();
            this.scrollPanel.SuspendLayout();
            this.bottomBar.SuspendLayout();
            this.SuspendLayout();
            // 
            // scrollPanel
            // 
            this.scrollPanel.AutoScroll = true;
            this.scrollPanel.Controls.Add(this.toolpathPanel);
            this.scrollPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.scrollPanel.Location = new System.Drawing.Point(0, 0);
            this.scrollPanel.Name = "scrollPanel";
            this.scrollPanel.Size = new System.Drawing.Size(600, 457);
            this.scrollPanel.TabIndex = 0;
            // 
            // toolpathPanel
            // 
            this.toolpathPanel.BackColor = System.Drawing.Color.White;
            this.toolpathPanel.Dock = System.Windows.Forms.DockStyle.Top;
            this.toolpathPanel.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.toolpathPanel.Location = new System.Drawing.Point(0, 0);
            this.toolpathPanel.Name = "toolpathPanel";
            this.toolpathPanel.Padding = new System.Windows.Forms.Padding(10, 8, 10, 8);
            this.toolpathPanel.Size = new System.Drawing.Size(574, 500);
            this.toolpathPanel.TabIndex = 0;
            // 
            // bottomBar
            // 
            this.bottomBar.Controls.Add(this.btnCreate);
            this.bottomBar.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.bottomBar.Location = new System.Drawing.Point(0, 457);
            this.bottomBar.Name = "bottomBar";
            this.bottomBar.Padding = new System.Windows.Forms.Padding(10, 8, 10, 8);
            this.bottomBar.Size = new System.Drawing.Size(600, 60);
            this.bottomBar.TabIndex = 1;
            // 
            // btnCreate
            // 
            this.btnCreate.Dock = System.Windows.Forms.DockStyle.Right;
            this.btnCreate.Location = new System.Drawing.Point(470, 8);
            this.btnCreate.Name = "btnCreate";
            this.btnCreate.Size = new System.Drawing.Size(120, 44);
            this.btnCreate.TabIndex = 0;
            this.btnCreate.Text = "创建刀路";
            this.btnCreate.UseVisualStyleBackColor = true;
            // 
            // ToolpathPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(11F, 24F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.scrollPanel);
            this.Controls.Add(this.bottomBar);
            this.Font = new System.Drawing.Font("Microsoft YaHei UI", 9F);
            this.Name = "ToolpathPage";
            this.Size = new System.Drawing.Size(600, 517);
            this.scrollPanel.ResumeLayout(false);
            this.bottomBar.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.Panel scrollPanel;
        private TRT.ToolpathPanel toolpathPanel;
        private System.Windows.Forms.Panel bottomBar;
        private System.Windows.Forms.Button btnCreate;
    }
}
