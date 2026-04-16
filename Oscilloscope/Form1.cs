using Oscilloscope.Core;
using Oscilloscope.Core.Gpu;
using Oscilloscope.Gpu;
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

        // 3. 当前显示状态 — 无极变档，直接用 long 值
        private long _timePerDiv;   // 当前每格时间（原始单位）
        private long _voltPerDiv;   // 当前每格电压（原始单位）
        private long _horizontalOffset = 0;  // 屏幕中心对应的时间戳

        private Point _lastMousePos;
        private bool _isLeftDragging = false;

        // GPU 渲染器
        private GpuRenderer? _gpuRenderer;
        private bool _useGpu;

        public Form1()
        {
            InitializeComponent();

            // --- UI 初始化 ---
            pictureBox1.Dock = DockStyle.Fill;
            pictureBox1.BackColor = Color.Black;
            this.KeyPreview = true;

            // --- 数据与画布准备 ---
            InitCanvas();
            GenerateMockData();

            // --- 初始化 GPU 渲染器 ---
            InitGpu();

            // --- 事件绑定 ---
            pictureBox1.Paint += pictureBox1_Paint;
            pictureBox1.SizeChanged += (s, e) => { InitCanvas(); pictureBox1.Invalidate(); };
            InitPanning();

            // --- 快捷键：R 键一键还原 ---
            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.R)
                {
                    _horizontalOffset = 0;
                    _verticalOffset = 0;
                    if (_xConfig != null)
                        _timePerDiv = (long)Math.Sqrt((double)_xConfig.Min * _xConfig.Max);
                    if (_yConfig != null)
                        _voltPerDiv = (long)Math.Sqrt((double)_yConfig.Min * _yConfig.Max);
                    pictureBox1.Invalidate();
                }
            };

            LoadPluginConfig();
        }

        private void InitGpu()
        {
            _gpuRenderer = new GpuRenderer();
            _useGpu = _gpuRenderer.Initialize(_rawData);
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

            var options = new JsonSerializerOptions
            {
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
                PropertyNameCaseInsensitive = true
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

                    // 初始化为 Min/Max 的几何中值
                    _timePerDiv = (long)Math.Sqrt((double)_xConfig.Min * _xConfig.Max);
                    _voltPerDiv = (long)Math.Sqrt((double)_yConfig.Min * _yConfig.Max);

                    this.Text = $"Oscilloscope - [ {project.ActiveProfile} ]" + (_useGpu ? " [GPU]" : " [CPU]");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载配置失败: {ex.Message}");
            }
        }

        private void InitPanning()
        {
            pictureBox1.MouseEnter += (s, e) => pictureBox1.Focus();
            this.MouseWheel += (s, e) =>
            {
                bool isCtrlDown = (Control.ModifierKeys & Keys.Control) == Keys.Control;

                if (isCtrlDown)
                {
                    // Ctrl + 滚轮：无极缩放 Y 轴
                    double factor = e.Delta > 0 ? 0.8 : 1.25;
                    long newVal = (long)(_voltPerDiv * factor);
                    if (newVal == _voltPerDiv) newVal += (factor > 1.0) ? 1 : -1;
                    _voltPerDiv = Math.Clamp(newVal, _yConfig.Min, _yConfig.Max);
                }
                else
                {
                    // 滚轮：无极缩放 X 轴
                    double factor = e.Delta > 0 ? 0.8 : 1.25;
                    long newVal = (long)(_timePerDiv * factor);
                    if (newVal == _timePerDiv) newVal += (factor > 1.0) ? 1 : -1;
                    _timePerDiv = Math.Clamp(newVal, _xConfig.Min, _xConfig.Max);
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
                    int dy = e.Y - _lastMousePos.Y;

                    long XPerPixel = Math.Max(1, (_timePerDiv * 10) / pictureBox1.Width);
                    _horizontalOffset -= dx * XPerPixel;
                    _horizontalOffset = Math.Clamp(_horizontalOffset, 0, 60_000_000_000L);

                    long YPerPixel = Math.Max(1, (_voltPerDiv * 8) / pictureBox1.Height);
                    _verticalOffset += dy * YPerPixel;

                    _lastMousePos = e.Location;
                    pictureBox1.Invalidate();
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
                _rawData[i] = new SamplePoint(currentTime, (long)(500 * Math.Sin(currentTime * 0.00001)));
            }
        }

        private void pictureBox1_Paint(object? sender, PaintEventArgs e)
        {
            if (_backBuffer == null || _xConfig == null || _yConfig == null) return;

            int w = pictureBox1.Width;
            int h = pictureBox1.Height;

            long nsPerDiv = _timePerDiv;
            long totalNs = nsPerDiv * 10;
            long minT = _horizontalOffset - (totalNs / 2);
            long maxT = _horizontalOffset + (totalNs / 2);

            long vPerDiv = _voltPerDiv;
            long totalV = vPerDiv * 8;
            long minV = _verticalOffset - (totalV / 2);
            long maxV = _verticalOffset + (totalV / 2);

            BitmapData bmpData = _backBuffer.LockBits(
                new Rectangle(0, 0, w, h),
                ImageLockMode.WriteOnly, _backBuffer.PixelFormat);

            try
            {
                IntPtr pScan0 = bmpData.Scan0;
                int stride = bmpData.Stride;

                // 1. 清屏
                _engine.Clear(pScan0, stride, h);

                // 2. 画网格
                _engine.DrawGrids(pScan0, stride, w, h);

                // 3. 画坐标轴
                _engine.DrawAxes(pScan0, stride, w, h, 0xFF555555);

                // 4. 画波形
                if (_useGpu)
                {
                    // GPU 路径: Pass 1 + Pass 2 on GPU, Pass 3 on CPU
                    GpuColumnResult[]? columns = _gpuRenderer?.Render(w, h, minT, maxT, minV, maxV);
                    if (columns != null)
                    {
                        DrawFromColumnResults(pScan0, stride, w, h, columns, 0xFF00FF00);
                    }
                }
                else
                {
                    // CPU 路径: 原有 WaveformEngine
                    _engine.Render(pScan0, stride, w, h, _rawData, minT, maxT, minV, maxV, 0xFF00FF00);
                }
            }
            finally
            {
                _backBuffer.UnlockBits(bmpData);
            }

            // 5. 显示
            e.Graphics.DrawImage(_backBuffer, 0, 0);

            // 6. 标签叠加
            if (_xConfig == null || _yConfig == null) return;

            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            string xLabel = $"X_Axis: {_xConfig.Format(nsPerDiv)}/div";
            string yLabel = $"Y_Axis: {_yConfig.Format(vPerDiv)}/div";
            string CenterXInfo = $"CenterX: {_xConfig.Format(_horizontalOffset, nsPerDiv)}";
            string CenterYInfo = $"CenterY: {_yConfig.Format(_verticalOffset, vPerDiv)}";
            string TotalCenterInfo = $"{CenterXInfo}  {CenterYInfo}";

            using Brush brush = new SolidBrush(Color.FromArgb(220, Color.Yellow));
            using Font font = new Font("Consolas", 10, FontStyle.Bold);

            e.Graphics.DrawString(yLabel, font, brush, 15, 15);
            e.Graphics.DrawString(xLabel, font, brush, 15, h - 35);

            SizeF textSize = e.Graphics.MeasureString(TotalCenterInfo, font);
            float xPos = w - textSize.Width - 20;
            float yPos = h - textSize.Height - 15;
            e.Graphics.DrawString(TotalCenterInfo, font, brush, xPos, yPos);
        }

        /// <summary>
        /// Pass 3 (CPU): Draw waveform from GPU-computed column results.
        /// Unified logic — three rules, zero branching:
        ///   SMin = own minY, SMax = own maxY
        ///   if SMax < prev.rightY → SMax = prev.rightY
        ///   if SMin > prev.rightY → SMin = prev.rightY
        /// </summary>
        private unsafe void DrawFromColumnResults(IntPtr bufferPtr, int stride, int width, int height,
            GpuColumnResult[] columns, uint color)
        {
            byte* pBase = (byte*)bufferPtr;

            for (int i = 0; i < width; i++)
            {
                var col = columns[i];

                // Skip truly empty columns (no data, not interpolated)
                if (col.HasData == 0) continue;

                // Determine own extent
                int sMin = col.MinY;
                int sMax = col.MaxY;

                // Connection with left neighbor (only if previous column is also valid)
                if (i > 0 && columns[i - 1].HasData != 0)
                {
                    int prevRightY = columns[i - 1].RightY;
                    if (sMax < prevRightY) sMax = prevRightY;
                    if (sMin > prevRightY) sMin = prevRightY;
                }

                // Clip to screen bounds
                sMin = Math.Max(0, sMin);
                sMax = Math.Min(height - 1, sMax);

                // Skip if entirely off-screen
                if (sMax < 0 || sMin >= height) continue;

                // Draw vertical line
                uint* pCol = (uint*)(pBase + i * 4);
                for (int y = sMin; y <= sMax; y++)
                {
                    *(uint*)((byte*)pCol + y * stride) = color;
                }
            }
        }
    }
}
