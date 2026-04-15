using Oscilloscope.Core; // 确保引用了你的类库命名空间
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using System.Windows.Forms;

namespace Oscilloscope
{
    public partial class Form1 : Form
    {
        // 1. 核心引擎与数据源
        private WaveformEngine _engine = new WaveformEngine();
        private SamplePoint[] _rawData = new SamplePoint[60_000_000];
        private Bitmap _backBuffer;

        private AxisConfig _xConfig;
        private AxisConfig _yConfig;
        private long _verticalOffset = 0; // 0 居中

        // 3. 当前显示状态
        private int _currentTimebaseIdx;
        private int _currentVoltBaseIdx;
        private long _horizontalOffset = 0;  // 屏幕中心对应的时间戳

        private Point _lastMousePos;
        private bool _isLeftDragging = false;

        public Form1()
        {
            InitializeComponent();

            // --- UI 初始化 ---
            pictureBox1.Dock = DockStyle.Fill;
            pictureBox1.BackColor = Color.Black;

            // --- 数据与画布准备 ---
            InitCanvas();
            GenerateMockData();

            // --- 事件绑定 ---
            pictureBox1.Paint += pictureBox1_Paint;
            pictureBox1.SizeChanged += (s, e) => { InitCanvas(); pictureBox1.Invalidate(); };
            InitPanning();

            LoadPluginConfig();
        }

        private void InitCanvas()
        {
            _backBuffer?.Dispose();
            if (pictureBox1.Width > 0 && pictureBox1.Height > 0)
            {
                _backBuffer = new Bitmap(pictureBox1.Width, pictureBox1.Height, PixelFormat.Format32bppPArgb);
            }
        }

        public void LoadPluginConfig()
        {
            string filePath = "config.json";
            if (!File.Exists(filePath)) return;

            // --- 核心配置：允许注释 ---
            var options = new JsonSerializerOptions
            {
                ReadCommentHandling = JsonCommentHandling.Skip, // 自动跳过 // 或 /* */ 注释
                AllowTrailingCommas = true,                    // 允许最后一个元素后面有逗号
                PropertyNameCaseInsensitive = true             // 忽略 JSON 键名的大小写
            };

            try
            {
                string json = File.ReadAllText(filePath);
                var project = JsonSerializer.Deserialize<ScopeProjectConfig>(json, options);

                var current = project?.GetActive();
                if (current != null)
                {
                    _xConfig = current.XAxis;
                    _yConfig = current.YAxis;

                    // 自动对齐索引
                    _currentTimebaseIdx = _xConfig.StepTable.Length / 2;
                    _currentVoltBaseIdx = _yConfig.StepTable.Length / 2;

                    // 窗体标题显示当前激活的插件名
                    this.Text = $"Oscilloscope - [ {project.ActiveProfile} ]";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载配置失败: {ex.Message}");
            }
        }


        private void InitPanning()
        {
            // 鼠标交互
            pictureBox1.MouseEnter += (s, e) => pictureBox1.Focus();
            this.MouseWheel += (s, e) => 
            {

                // 获取当前键盘状态
                bool isCtrlDown = (Control.ModifierKeys & Keys.Control) == Keys.Control;

                if (isCtrlDown)
                {
                    // Ctrl 按下：纵向缩放 (Volt/Div)
                    ChangeIdx(ref _currentVoltBaseIdx, e.Delta, _yConfig.StepTable.Length);
                }
                else
                {
                    // 纯滚轮：横向缩放 (Time/Div)
                    ChangeIdx(ref _currentTimebaseIdx, e.Delta, _xConfig.StepTable.Length);
                }
                pictureBox1.Invalidate();
            };
                

            pictureBox1.MouseDown += (s, e) => {
                if (e.Button == MouseButtons.Left)
                {
                    _isLeftDragging = true;
                    _lastMousePos = e.Location;
                }
            };

            pictureBox1.MouseMove += (s, e) => {
                if (_isLeftDragging)
                {
                    int dx = e.X - _lastMousePos.X;
                    int dy = e.Y - _lastMousePos.Y; // 鼠标纵向位移

                    // --- A. 水平平移 (保持原有逻辑) ---
                    long XPerDiv = _xConfig.StepTable[_currentTimebaseIdx];
                    long XPerPixel = (XPerDiv * 10) / pictureBox1.Width;
                    _horizontalOffset -= dx * XPerPixel;
                    _horizontalOffset = Math.Clamp(_horizontalOffset, 0, 60_000_000_000L);

                    // --- B. 垂直平移 (新增逻辑) ---
                    long YPerDiv = _yConfig.StepTable[_currentVoltBaseIdx];
                    // 像素转电压：1像素 = (每格电压 * 8格) / 屏幕高度
                    long YPerPixel = (YPerDiv * 8) / pictureBox1.Height;

                    // 注意：屏幕坐标 Y 向下是增加，而我们想向上拽波形，所以这里用加法
                    _verticalOffset += dy * YPerPixel;

                    _lastMousePos = e.Location;
                    pictureBox1.Invalidate();

                    _lastMousePos = e.Location;
                    pictureBox1.Invalidate(); // 主动触发绘制
                }
            };

            pictureBox1.MouseUp += (s, e) => _isLeftDragging = false;
        }

        private void GenerateMockData()
        {
            Random rnd = new Random();
            long currentTime = 0;
            for (int i = 0; i < _rawData.Length; i++)
            {
                currentTime += rnd.Next(800, 1201);
                // 模拟正弦波
                _rawData[i] = new SamplePoint(currentTime, (long)(500 * Math.Sin(currentTime * 0.00001)));
            }
        }

        private static void ChangeIdx(ref int idx, int delta, int max)
        {
            if (delta > 0) { if (idx > 0) idx--; }
            else { if (idx < max - 1) idx++; }
        }

        private void pictureBox1_Paint(object? sender, PaintEventArgs e)
        {
            if (_backBuffer == null) return;

            // --- 1. 【信息收集/固化】 ---
            int w = pictureBox1.Width;
            int h = pictureBox1.Height;

            // 横向参数计算 (X轴)
            long nsPerDiv = _xConfig.StepTable[_currentTimebaseIdx];
            long totalNs = nsPerDiv * 10;
            long minT = _horizontalOffset - (totalNs / 2);
            long maxT = _horizontalOffset + (totalNs / 2);

            // 纵向参数计算 (Y轴)
            long vPerDiv = _yConfig.StepTable[_currentVoltBaseIdx];
            long totalV = vPerDiv * 8; // 纵向通常按8格算
            long minV = _verticalOffset - (totalV / 2);
            long maxV = _verticalOffset + (totalV / 2);

            // --- 2. 【单次锁定渲染】 ---
            BitmapData bmpData = _backBuffer.LockBits(
                new Rectangle(0, 0, w, h),
                ImageLockMode.WriteOnly, _backBuffer.PixelFormat);

            try
            {
                IntPtr pScan0 = bmpData.Scan0;
                int stride = bmpData.Stride;

                // 1. 擦除背景
                _engine.Clear(pScan0, stride, h);

                // 2. 画普通 10x8 网格 (深灰色虚线)
                _engine.DrawGrids(pScan0, stride, w, h);

                // 3. 画坐标轴 (亮灰色实线 0xFF555555 或 黄色 0xFFFFFF00)
                _engine.DrawAxes(pScan0, stride, w, h, 0xFF555555);

                // 4. 画波形
                _engine.Render(pScan0, stride, w, h, _rawData, minT, maxT, minV, maxV, 0xFF00FF00);
            }
            finally
            {
                _backBuffer.UnlockBits(bmpData);
            }

            // --- 3. 【显示】 ---
            e.Graphics.DrawImage(_backBuffer, 0, 0);

            // --- 动态标签叠加层 ---
            if (_xConfig == null || _yConfig == null) return;

            // 使用抗锯齿模式让文字更清晰
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // 2. 格式化文本
            string xLabel = $"X_Axis: {_xConfig.Format(nsPerDiv)}/div";
            string yLabel = $"Y_Axis: {_yConfig.Format(vPerDiv)}/div";
            string CenterXInfo = $"CenterX: {_xConfig.Format(_horizontalOffset)}";
            string CenterYInfo = $"CenterY: {_yConfig.Format(_verticalOffset)}";
            string TotalCenterInfo = $"{CenterXInfo}  {CenterYInfo}";

            using Brush brush = new SolidBrush(Color.FromArgb(220, Color.Yellow)); // 使用醒目的黄色
            using Font font = new Font("Consolas", 10, FontStyle.Bold);

            // 左上角显示垂直灵敏度
            e.Graphics.DrawString(yLabel, font, brush, 15, 15);

            // 左下角显示水平时基
            e.Graphics.DrawString(xLabel, font, brush, 15, h - 35);

            SizeF textSize = e.Graphics.MeasureString(TotalCenterInfo, font);

            // 起始点 x = 窗体总宽 - 文字宽 - 边距(20)
            float xPos = w - textSize.Width - 20;
            float yPos = h - textSize.Height - 15;

            e.Graphics.DrawString(TotalCenterInfo, font, brush, xPos, yPos);
        }

    }
}
