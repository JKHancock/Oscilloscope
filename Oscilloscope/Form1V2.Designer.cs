namespace Oscilloscope
{
    partial class Form1V2
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
                components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            splitContainer1 = new SplitContainer();
            pictureBox = new PictureBox();
            panelLeft = new Panel();
            panelSettings = new Panel();
            panelChannels = new FlowLayoutPanel();
            btnAddChannel = new Button();
            lblFrameRate = new Label();
            numFrameRate = new NumericUpDown();
            lblPcieBw = new Label();
            numPcieBw = new NumericUpDown();
            lblPcieUnit = new Label();
            lblVram = new Label();
            numVramBudget = new NumericUpDown();
            lblVramUnit = new Label();
            lblCanvas = new Label();
            numCanvasWidth = new NumericUpDown();
            lblX = new Label();
            numCanvasHeight = new NumericUpDown();
            btnApplyResolution = new Button();
            btnStart = new Button();
            btnStop = new Button();
            lblStatus = new Label();

            ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();
            splitContainer1.Panel1.SuspendLayout();
            splitContainer1.Panel2.SuspendLayout();
            splitContainer1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureBox).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numFrameRate).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numPcieBw).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numVramBudget).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numCanvasWidth).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numCanvasHeight).BeginInit();
            SuspendLayout();

            // splitContainer1
            splitContainer1.Dock = DockStyle.Fill;
            splitContainer1.FixedPanel = FixedPanel.Panel1;
            splitContainer1.SplitterDistance = 470;
            splitContainer1.Panel1.Controls.Add(panelLeft);
            splitContainer1.Panel2.Controls.Add(pictureBox);

            // panelLeft — 左侧容器
            panelLeft.Dock = DockStyle.Fill;
            panelLeft.Controls.Add(panelChannels);
            panelLeft.Controls.Add(btnAddChannel);
            panelLeft.Controls.Add(panelSettings);

            // btnAddChannel
            btnAddChannel.Dock = DockStyle.Top;
            btnAddChannel.Height = 35;
            btnAddChannel.Text = "+ 添加通道";
            btnAddChannel.BackColor = SystemColors.ControlLight;

            // panelChannels — 通道列表，自动占满剩余空间
            panelChannels.Dock = DockStyle.Fill;
            panelChannels.AutoScroll = true;
            panelChannels.FlowDirection = FlowDirection.TopDown;
            panelChannels.WrapContents = false;

            // panelSettings — 底部参数区，始终固定在左下角
            panelSettings.Dock = DockStyle.Bottom;
            panelSettings.Height = 130;
            panelSettings.Controls.Add(lblStatus);
            panelSettings.Controls.Add(btnStop);
            panelSettings.Controls.Add(btnStart);
            panelSettings.Controls.Add(btnApplyResolution);
            panelSettings.Controls.Add(numCanvasHeight);
            panelSettings.Controls.Add(lblX);
            panelSettings.Controls.Add(numCanvasWidth);
            panelSettings.Controls.Add(lblCanvas);
            panelSettings.Controls.Add(lblVramUnit);
            panelSettings.Controls.Add(numVramBudget);
            panelSettings.Controls.Add(lblVram);
            panelSettings.Controls.Add(lblPcieUnit);
            panelSettings.Controls.Add(numPcieBw);
            panelSettings.Controls.Add(lblPcieBw);
            panelSettings.Controls.Add(numFrameRate);
            panelSettings.Controls.Add(lblFrameRate);

            // ── Row 1 (Y=8): 帧率 + PCIe + VRAM ──
            lblFrameRate.Text = "帧率:";
            lblFrameRate.Location = new Point(10, 10);
            lblFrameRate.AutoSize = true;

            numFrameRate.Location = new Point(50, 7);
            numFrameRate.Width = 50;
            numFrameRate.Minimum = 1;
            numFrameRate.Maximum = 240;
            numFrameRate.Value = 60;

            lblPcieBw.Text = "PCIe:";
            lblPcieBw.Location = new Point(115, 10);
            lblPcieBw.AutoSize = true;

            numPcieBw.Location = new Point(155, 7);
            numPcieBw.Width = 50;
            numPcieBw.Minimum = 0.1M;
            numPcieBw.Maximum = 128M;
            numPcieBw.Value = 8.0M;
            numPcieBw.DecimalPlaces = 1;
            numPcieBw.Increment = 0.5M;

            lblPcieUnit.Text = "GB/s";
            lblPcieUnit.Location = new Point(207, 10);
            lblPcieUnit.AutoSize = true;

            lblVram.Text = "VRAM:";
            lblVram.Location = new Point(245, 10);
            lblVram.AutoSize = true;

            numVramBudget.Location = new Point(293, 7);
            numVramBudget.Width = 50;
            numVramBudget.Minimum = 1M;
            numVramBudget.Maximum = 65536M;
            numVramBudget.Value = 512M;
            numVramBudget.Increment = 64M;

            lblVramUnit.Text = "MB";
            lblVramUnit.Location = new Point(345, 10);
            lblVramUnit.AutoSize = true;

            // ── Row 2 (Y=33): 画布分辨率 + 应用按钮 ──
            lblCanvas.Text = "画布:";
            lblCanvas.Location = new Point(10, 35);
            lblCanvas.AutoSize = true;

            numCanvasWidth.Location = new Point(50, 32);
            numCanvasWidth.Width = 60;
            numCanvasWidth.Minimum = 100;
            numCanvasWidth.Maximum = 7680;
            numCanvasWidth.Value = 730;

            lblX.Text = "×";
            lblX.Location = new Point(112, 35);
            lblX.AutoSize = true;

            numCanvasHeight.Location = new Point(125, 32);
            numCanvasHeight.Width = 60;
            numCanvasHeight.Minimum = 100;
            numCanvasHeight.Maximum = 4320;
            numCanvasHeight.Value = 800;

            btnApplyResolution.Text = "应用";
            btnApplyResolution.Location = new Point(190, 30);
            btnApplyResolution.Size = new Size(50, 24);

            // ── Row 3 (Y=60): 开始 / 停止 ──
            btnStart.Text = "▶ 开始";
            btnStart.Location = new Point(10, 65);
            btnStart.Size = new Size(110, 30);
            btnStart.BackColor = Color.LightGreen;

            btnStop.Text = "■ 停止";
            btnStop.Location = new Point(130, 65);
            btnStop.Size = new Size(110, 30);
            btnStop.BackColor = Color.LightPink;
            btnStop.Enabled = false;

            // ── Row 4 (Y=100): 状态 ──
            lblStatus.Location = new Point(10, 105);
            lblStatus.AutoSize = true;
            lblStatus.Text = "就绪";

            // pictureBox
            pictureBox.Dock = DockStyle.Fill;
            pictureBox.BackColor = Color.Black;

            // Form1V2
            AutoScaleDimensions = new SizeF(9F, 20F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1200, 800);
            Controls.Add(splitContainer1);
            Text = "Oscilloscope V2";
            KeyPreview = true;

            splitContainer1.Panel1.ResumeLayout(false);
            splitContainer1.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)splitContainer1).EndInit();
            ((System.ComponentModel.ISupportInitialize)pictureBox).EndInit();
            ((System.ComponentModel.ISupportInitialize)numFrameRate).EndInit();
            ((System.ComponentModel.ISupportInitialize)numPcieBw).EndInit();
            ((System.ComponentModel.ISupportInitialize)numVramBudget).EndInit();
            ((System.ComponentModel.ISupportInitialize)numCanvasWidth).EndInit();
            ((System.ComponentModel.ISupportInitialize)numCanvasHeight).EndInit();
            ResumeLayout(false);
        }

        private SplitContainer splitContainer1;
        private PictureBox pictureBox;
        private Panel panelLeft;
        private Panel panelSettings;
        public FlowLayoutPanel panelChannels;
        public Button btnAddChannel;
        private Label lblFrameRate;
        public NumericUpDown numFrameRate;
        private Label lblPcieBw;
        public NumericUpDown numPcieBw;
        private Label lblPcieUnit;
        private Label lblVram;
        public NumericUpDown numVramBudget;
        private Label lblVramUnit;
        private Label lblCanvas;
        public NumericUpDown numCanvasWidth;
        private Label lblX;
        public NumericUpDown numCanvasHeight;
        public Button btnApplyResolution;
        public Button btnStart;
        public Button btnStop;
        public Label lblStatus;
    }
}
