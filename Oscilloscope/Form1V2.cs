using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Oscilloscope.Core;
using Oscilloscope.Core.Acquire;
using Oscilloscope.Core.Gpu;
using Oscilloscope.Gpu;

namespace Oscilloscope
{
    public partial class Form1V2 : Form
    {
        // ── 配置 ────────────────────────────────────
        private readonly AcquireConfig _config = new();

        // ── 通道管理 ────────────────────────────────
        private readonly List<ChannelEntry> _channels = new();
        private int _channelCounter;

        // ── 渲染 ────────────────────────────────────
        private Bitmap? _backBuffer;
        private GpuRendererV2? _gpuRenderer;
        private bool _useGpu;
        private bool _isRecording;
        private System.Windows.Forms.Timer? _refreshTimer;

        // ── 视窗状态 ────────────────────────────────
        private long _centerTime;
        private long _timeRange;
        private long _voltPerDiv = 500;
        private long _verticalOffset;
        private AxisConfig? _xAxisConfig;
        private AxisConfig? _yAxisConfig;
        private FormBorderStyle _originalBorderStyle;

        // ── 交互 ────────────────────────────────────
        private Point _lastMousePos;
        private bool _isDragging;
        private bool _updatingResolution;

        // ── 通道颜色 ────────────────────────────────
        private static readonly uint[] ChannelColors =
        {
            0xFF00FF00, 0xFFFFFF00, 0xFF00FFFF,
            0xFFFF00FF, 0xFFFF8800, 0xFF88FF00,
        };

        public Form1V2()
        {
            InitializeComponent();
            _originalBorderStyle = this.FormBorderStyle;
            InitAxisConfig();
            InitCanvas();
            InitGpu();
            InitInteraction();

            btnAddChannel.Click += (s, e) => AddChannel();
            btnStart.Click += (s, e) => StartRecording();
            btnStop.Click += (s, e) => StopRecording();
            btnApplyResolution.Click += ApplyResolution;

            // 窗口大小变化时更新分辨率显示
            this.Resize += (s, e) => UpdateResolutionDisplay();
            this.Load += (s, e) => UpdateResolutionDisplay();
        }

        private void UpdateResolutionDisplay()
        {
            if (_updatingResolution) return;
            _updatingResolution = true;
            if (pictureBox.Width > 0 && pictureBox.Height > 0)
            {
                numCanvasWidth.Value = Math.Clamp(pictureBox.Width, numCanvasWidth.Minimum, numCanvasWidth.Maximum);
                numCanvasHeight.Value = Math.Clamp(pictureBox.Height, numCanvasHeight.Minimum, numCanvasHeight.Maximum);
            }
            _updatingResolution = false;
        }

        private void ApplyResolution(object? sender, EventArgs e)
        {
            int w = (int)numCanvasWidth.Value;
            int h = (int)numCanvasHeight.Value;
            // 计算当前 Form 总尺寸与 PictureBox 实际尺寸的差值（包含边框、标题栏、左侧面板、分隔条等）
            int dw = this.Width - pictureBox.Width;
            int dh = this.Height - pictureBox.Height;
            _updatingResolution = true;
            this.Size = new Size(w + dw, h + dh);
            _updatingResolution = false;
            // 回读实际大小（屏幕可能限制了窗口）
            UpdateResolutionDisplay();
        }

        // ── 初始化 ──────────────────────────────────

        private void InitAxisConfig()
        {
            _xAxisConfig = new AxisConfig
            {
                Digits = 3, Min = 1, Max = 500_000_000,
                Scales = new List<UnitScale>
                {
                    new() { Symbol = "ns", Factor = 1 },
                    new() { Symbol = "μs", Factor = 1000 },
                    new() { Symbol = "ms", Factor = 1000000 },
                    new() { Symbol = "s",  Factor = 1000000000 }
                }
            };
            _yAxisConfig = new AxisConfig
            {
                Digits = 2, Min = 10, Max = 5000,
                Scales = new List<UnitScale>
                {
                    new() { Symbol = "mV", Factor = 1 },
                    new() { Symbol = "V",  Factor = 1000 }
                }
            };
            _timeRange = (long)Math.Sqrt((double)_xAxisConfig.Min * _xAxisConfig.Max) * 10;
        }

        private void InitCanvas()
        {
            pictureBox.SizeChanged += (s, e) =>
            {
                if (_isRecording) return; // 录制中不允许改变大小
                _backBuffer?.Dispose();
                if (pictureBox.Width > 0 && pictureBox.Height > 0)
                    _backBuffer = new Bitmap(pictureBox.Width, pictureBox.Height, PixelFormat.Format32bppPArgb);
                pictureBox.Invalidate();
            };
        }

        private void InitGpu()
        {
            _gpuRenderer = new GpuRendererV2();
            _useGpu = _gpuRenderer.Initialize();
        }

        private void InitInteraction()
        {
            pictureBox.Paint += PictureBox_Paint;
            pictureBox.MouseEnter += (s, e) => pictureBox.Focus();

            this.MouseWheel += (s, e) =>
            {
                bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
                double factor = e.Delta > 0 ? 0.8 : 1.25;

                if (ctrl)
                {
                    long newVal = (long)(_voltPerDiv * factor);
                    if (newVal == _voltPerDiv) newVal += (factor > 1.0) ? 1 : -1;
                    _voltPerDiv = Math.Clamp(newVal, _yAxisConfig!.Min, _yAxisConfig.Max);
                }
                else
                {
                    long newRange = (long)(_timeRange * factor);
                    if (newRange == _timeRange) newRange += (long)(factor > 1.0 ? 1 : -1);
                    _timeRange = Math.Clamp(newRange, _xAxisConfig!.Min * 10, _xAxisConfig.Max * 10);
                }
                pictureBox.Invalidate();
            };

            pictureBox.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) { _isDragging = true; _lastMousePos = e.Location; }
            };

            pictureBox.MouseMove += (s, e) =>
            {
                if (!_isDragging) return;
                int dx = e.X - _lastMousePos.X;
                int dy = e.Y - _lastMousePos.Y;

                long nsPerPixel = Math.Max(1, _timeRange / pictureBox.Width);
                _centerTime -= dx * nsPerPixel;

                long yPerPixel = Math.Max(1, (_voltPerDiv * 8) / pictureBox.Height);
                _verticalOffset += dy * yPerPixel;

                _lastMousePos = e.Location;
                pictureBox.Invalidate();
            };

            pictureBox.MouseUp += (s, e) => _isDragging = false;

            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.R)
                {
                    _centerTime = 0;
                    _verticalOffset = 0;
                    _timeRange = (long)Math.Sqrt((double)_xAxisConfig!.Min * _xAxisConfig.Max) * 10;
                    _voltPerDiv = (long)Math.Sqrt((double)_yAxisConfig!.Min * _yAxisConfig.Max);
                    pictureBox.Invalidate();
                }
            };
        }

        // ── 通道管理 ────────────────────────────────

        private void AddChannel()
        {
            _channelCounter++;
            string name = $"CH{_channelCounter}";

            var descriptor = new ChannelDescriptor
            {
                Name = name,
                Transport = Core.Acquire.Transport.TcpSocket,
                TransportBandwidth = 1_000_000_000,
                SampleBytes = 16,
                DeclaredSampleRate = 1_000_000_000
            };

            // 录制前不分配 buffer，只记录描述符
            var entry = new ChannelEntry(descriptor, 9001 + _channels.Count)
            {
                Color = ChannelColors[_channels.Count % ChannelColors.Length]
            };

            _channels.Add(entry);
            _config.Channels.Add(descriptor);
            AddChannelPanel(entry);
            lblStatus.Text = $"已添加 {name}";
        }

        private void AddChannelPanel(ChannelEntry entry)
        {
            var panel = new Panel
            {
                Width = 445,
                Height = 100,
                BorderStyle = BorderStyle.FixedSingle,
                Tag = entry
            };
            entry.Panel = panel;

            // ── Row 0 (y=2): 色块 + 名称 + 删除 ──
            var colorBox = new Panel
            {
                Width = 12, Height = 12,
                BackColor = Color.FromArgb((int)(entry.Color | 0xFF000000)),
                Location = new Point(5, 3)
            };

            var lblName = new Label
            {
                Text = entry.Descriptor.Name,
                Location = new Point(22, 2),
                AutoSize = true,
                Font = new Font("Consolas", 9, FontStyle.Bold)
            };

            var btnDelete = new Button
            {
                Text = "×",
                Location = new Point(panel.Width - 26, 1),
                Size = new Size(22, 20),
                Font = new Font("Consolas", 9, FontStyle.Bold),
                Tag = entry
            };
            btnDelete.Click += (s, _) =>
            {
                var ch = (ChannelEntry)((Button)s!).Tag!;
                panelChannels.Controls.Remove(ch.Panel!);
                _channels.Remove(ch);
                _config.Channels.Remove(ch.Descriptor);
            };

            // ── Row 1 (y=24): 传输类型 + 端口 ──
            var lblType = new Label
            {
                Text = "Type:", Location = new Point(5, 25),
                AutoSize = true, Font = new Font("Consolas", 8)
            };

            var cmbType = new ComboBox
            {
                Location = new Point(45, 22), Width = 100,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Consolas", 8),
                Tag = entry
            };
            cmbType.Items.AddRange(Enum.GetNames<Core.Acquire.Transport>());
            cmbType.SelectedItem = entry.Descriptor.Transport.ToString();
            cmbType.SelectedIndexChanged += (s, _) =>
            {
                var ch = (ChannelEntry)((ComboBox)s!).Tag!;
                ch.Descriptor.Transport = Enum.Parse<Core.Acquire.Transport>((string)((ComboBox)s).SelectedItem!);
            };

            var lblPort = new Label
            {
                Text = "Port:", Location = new Point(230, 25),
                AutoSize = true, Font = new Font("Consolas", 8)
            };

            var numPort = new NumericUpDown
            {
                Location = new Point(270, 22), Width = 60,
                Minimum = 1, Maximum = 65535, Value = entry.Port,
                Font = new Font("Consolas", 8),
                Tag = entry
            };
            numPort.ValueChanged += (s, _) =>
            {
                var ch = (ChannelEntry)((NumericUpDown)s!).Tag!;
                ch.Port = (int)((NumericUpDown)s).Value;
            };

            // ── Row 2 (y=48): 采样率 + 传输带宽 ──
            var lblRate = new Label
            {
                Text = "Rate:", Location = new Point(5, 49),
                AutoSize = true, Font = new Font("Consolas", 8)
            };

            var numRate = new NumericUpDown
            {
                Location = new Point(45, 46), Width = 65,
                Minimum = 1, Maximum = 100000,
                Value = entry.Descriptor.DeclaredSampleRate / 1_000_000,
                Font = new Font("Consolas", 8),
                Tag = entry
            };

            var lblRateU = new Label
            {
                Text = "MS/s", Location = new Point(112, 49),
                AutoSize = true, Font = new Font("Consolas", 8)
            };
            numRate.ValueChanged += (s, _) =>
            {
                var ch = (ChannelEntry)((NumericUpDown)s!).Tag!;
                ch.Descriptor.DeclaredSampleRate = (long)(decimal)((NumericUpDown)s).Value * 1_000_000;
            };

            var lblBw = new Label
            {
                Text = "BW:", Location = new Point(230, 49),
                AutoSize = true, Font = new Font("Consolas", 8)
            };

            var numBw = new NumericUpDown
            {
                Location = new Point(260, 46), Width = 65,
                Minimum = 1, Maximum = 100000,
                Value = entry.Descriptor.TransportBandwidth / 1_000_000,
                Font = new Font("Consolas", 8),
                Tag = entry
            };

            var lblBwU = new Label
            {
                Text = "MS/s", Location = new Point(327, 49),
                AutoSize = true, Font = new Font("Consolas", 8)
            };
            numBw.ValueChanged += (s, _) =>
            {
                var ch = (ChannelEntry)((NumericUpDown)s!).Tag!;
                ch.Descriptor.TransportBandwidth = (long)(decimal)((NumericUpDown)s).Value * 1_000_000;
            };

            // ── Row 3 (y=72): 采样大小 + 录制时间 ──
            var lblSize = new Label
            {
                Text = "Size:", Location = new Point(5, 73),
                AutoSize = true, Font = new Font("Consolas", 8)
            };

            var numSize = new NumericUpDown
            {
                Location = new Point(45, 70), Width = 50,
                Minimum = 1, Maximum = 1024,
                Value = entry.Descriptor.SampleBytes,
                Font = new Font("Consolas", 8),
                Tag = entry
            };

            var lblSizeU = new Label
            {
                Text = "B", Location = new Point(97, 73),
                AutoSize = true, Font = new Font("Consolas", 8)
            };
            numSize.ValueChanged += (s, _) =>
            {
                var ch = (ChannelEntry)((NumericUpDown)s!).Tag!;
                ch.Descriptor.SampleBytes = (int)((NumericUpDown)s).Value;
            };

            var lblRec = new Label
            {
                Text = "Rec:", Location = new Point(230, 73),
                AutoSize = true, Font = new Font("Consolas", 8)
            };

            var numRec = new NumericUpDown
            {
                Location = new Point(265, 70), Width = 60,
                Minimum = 1, Maximum = 3600000, Value = 10000,
                Font = new Font("Consolas", 8),
                Tag = entry
            };

            var lblRecU = new Label
            {
                Text = "ms", Location = new Point(327, 73),
                AutoSize = true, Font = new Font("Consolas", 8)
            };
            numRec.ValueChanged += (s, _) =>
            {
                var ch = (ChannelEntry)((NumericUpDown)s!).Tag!;
                ch.RecordingTimeMs = (double)((NumericUpDown)s).Value;
            };
            entry.RecordingTimeMs = 10000.0;

            panel.Controls.AddRange(new Control[]
            {
                colorBox, lblName, btnDelete,
                lblType, cmbType, lblPort, numPort,
                lblRate, numRate, lblRateU, lblSize, numSize, lblSizeU,
                lblBw, numBw, lblBwU, lblRec, numRec, lblRecU
            });
            panelChannels.Controls.Add(panel);
        }

        // ── 录制控制 ────────────────────────────────

        private void StartRecording()
        {
            if (_isRecording) return;
            if (_channels.Count == 0)
            {
                MessageBox.Show("请先添加通道。");
                return;
            }

            // ── 0. 同步硬件参数 ─────────────────────
            _config.TargetFrameRate = (double)numFrameRate.Value;
            _config.RenderPipe.PcieEffectiveBandwidthBps =
                (long)((double)numPcieBw.Value * 1024 * 1024 * 1024);
            _config.RenderPipe.TotalVramBudgetBytes =
                (long)numVramBudget.Value * 1024 * 1024;

            // ── 1. 计算内存占用 ─────────────────────
            var reportLines = new List<string>
            {
                $"目标帧率: {_config.TargetFrameRate} fps",
                $"PCIe 带宽: {FormatBytes(_config.RenderPipe.PcieEffectiveBandwidthBps)}/s",
                $"VRAM 预算: {FormatBytes(_config.RenderPipe.TotalVramBudgetBytes)}",
                $"最大可观测: {_config.SystemMaxObservableSeconds * 1000:F2} ms",
                ""
            };

            long totalRam = 0;
            long totalVram = 0;

            foreach (var ch in _channels)
            {
                double recSeconds = ch.RecordingTimeMs / 1000.0;
                long sampleCount = (long)(ch.Descriptor.EffectiveRate * recSeconds);
                long ram = sampleCount * ch.Descriptor.SampleBytes;
                long vram = _config.ChannelVramBytes(ch.Descriptor);
                totalRam += ram;
                totalVram += vram;

                reportLines.Add($"{ch.Descriptor.Name}: {FormatCount(sampleCount)} pts × {ch.Descriptor.SampleBytes}B");
                reportLines.Add($"  RAM 线性数组 : {FormatBytes(ram)}");
                reportLines.Add($"  VRAM Staging  : {FormatBytes(vram)}");
            }

            reportLines.Add("");
            reportLines.Add($"总 RAM  : {FormatBytes(totalRam)}");
            reportLines.Add($"总 VRAM : {FormatBytes(totalVram)}");

            // ── 2. 弹窗确认 ──────────────────────────
            string report = string.Join("\n", reportLines);
            var result = MessageBox.Show(
                report + "\n\n确认分配以上内存并开始录制？",
                "录制前确认",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (result != DialogResult.Yes) return;

            // ── 3. 分配 buffer ────────────────────────
            foreach (var ch in _channels)
            {
                double recSeconds = ch.RecordingTimeMs / 1000.0;
                long sampleCount = (long)(ch.Descriptor.EffectiveRate * recSeconds);
                ch.Buffer = new ChannelBuffer(ch.Descriptor, sampleCount);
            }

            // ── 4. 锁定窗口 + 启动 ───────────────────
            _isRecording = true;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;

            _backBuffer?.Dispose();
            _backBuffer = new Bitmap(pictureBox.Width, pictureBox.Height, PixelFormat.Format32bppPArgb);

            btnStart.Enabled = false;
            btnStop.Enabled = true;
            btnAddChannel.Enabled = false;
            lblStatus.Text = "录制中 — 通过 Mock App 发送数据";

            _refreshTimer = new System.Windows.Forms.Timer
            {
                Interval = (int)(1000.0 / _config.TargetFrameRate)
            };
            _refreshTimer.Tick += (s, e) => pictureBox.Invalidate();
            _refreshTimer.Start();

            // TODO: 启动各通道的 TcpReceiver 监听
        }

        private void StopRecording()
        {
            _isRecording = false;
            _refreshTimer?.Stop();
            _refreshTimer?.Dispose();
            _refreshTimer = null;
            this.FormBorderStyle = _originalBorderStyle;
            btnStart.Enabled = true;
            btnStop.Enabled = false;
            btnAddChannel.Enabled = true;
            lblStatus.Text = "已停止";
        }

        // ── 格式化工具 ──────────────────────────────

        private static string FormatBytes(long bytes) => bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
            < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
            _ => $"{bytes / (1024.0 * 1024 * 1024):F2} GB"
        };

        private static string FormatCount(long count) => count switch
        {
            < 1_000 => $"{count}",
            < 1_000_000 => $"{count / 1_000.0:F1}K",
            < 1_000_000_000 => $"{count / 1_000_000.0:F1}M",
            < 1_000_000_000_000 => $"{count / 1_000_000_000.0:F2}G",
            _ => $"{count / 1_000_000_000_000.0:F2}T"
        };

        // ── 被动渲染（Paint 驱动）────────────────────

        private void PictureBox_Paint(object? sender, PaintEventArgs e)
        {
            if (_backBuffer == null || _xAxisConfig == null) return;

            int w = pictureBox.Width;
            int h = pictureBox.Height;

            long halfRange = _timeRange / 2;
            long minT = _centerTime - halfRange;
            long maxT = _centerTime + halfRange;
            long vRange = _voltPerDiv * 8;
            long minV = _verticalOffset - vRange / 2;
            long maxV = _verticalOffset + vRange / 2;

            // ── GPU + 画布 ──
            BitmapData bmpData = _backBuffer.LockBits(
                new Rectangle(0, 0, w, h),
                ImageLockMode.WriteOnly, _backBuffer.PixelFormat);

            try
            {
                unsafe
                {
                    byte* pBase = (byte*)bmpData.Scan0;
                    int stride = bmpData.Stride;

                    // 清屏
                    for (int y = 0; y < h; y++)
                    {
                        uint* pRow = (uint*)(pBase + y * stride);
                        for (int x = 0; x < w; x++)
                            pRow[x] = 0xFF111111;
                    }

                    // 网格
                    DrawGrid(pBase, stride, w, h);

                    // 每通道：二分查找 → GPU → 画线
                    foreach (var ch in _channels)
                    {
                        if (ch.Buffer == null || ch.Buffer.ValidCount == 0) continue;

                        var (startIdx, endIdx) = ch.Buffer.FindViewportRange(minT, maxT);
                        int length = endIdx - startIdx;
                        if (length <= 0) continue;

                        var slice = new ChannelSlice
                        {
                            Buffer = ch.Buffer,
                            StartIdx = startIdx,
                            Length = length
                        };

                        if (_useGpu)
                        {
                            var cols = _gpuRenderer?.RenderChannel(slice, w, h, minT, maxT, minV, maxV);
                            if (cols != null)
                                DrawWaveform(pBase, stride, w, h, cols, ch.Color);
                        }
                    }
                }
            }
            finally
            {
                _backBuffer.UnlockBits(bmpData);
            }

            e.Graphics.DrawImage(_backBuffer, 0, 0);

            // ── 标签叠加 ──
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using Brush brush = new SolidBrush(Color.FromArgb(220, Color.Yellow));
            using Font font = new Font("Consolas", 10, FontStyle.Bold);

            long nsPerDiv = _timeRange / 10;
            e.Graphics.DrawString($"Y: {_yAxisConfig!.Format(_voltPerDiv)}/div", font, brush, 15, 15);
            e.Graphics.DrawString($"X: {_xAxisConfig.Format(nsPerDiv)}/div", font, brush, 15, h - 35);
            e.Graphics.DrawString($"Center: {_xAxisConfig.Format(_centerTime, nsPerDiv)}", font, brush, 15, h - 55);

            for (int i = 0; i < _channels.Count; i++)
            {
                var ch = _channels[i];
                using Brush chBrush = new SolidBrush(Color.FromArgb((int)(ch.Color | 0xFF000000)));
                e.Graphics.DrawString($"{ch.Descriptor.Name}: {ch.Buffer?.ValidCount ?? 0:N0} pts",
                    font, chBrush, w - 250, 15 + i * 20);
            }
        }

        // ── 绘图工具 ────────────────────────────────

        private unsafe void DrawGrid(byte* pBase, int stride, int w, int h)
        {
            uint c = 0xFF222222;
            for (int i = 0; i <= 10; i++)
            {
                int x = Math.Min(w * i / 10, w - 1);
                for (int y = 0; y < h; y++)
                    *(uint*)(pBase + y * stride + x * 4) = c;
            }
            for (int i = 0; i <= 8; i++)
            {
                int y = Math.Min(h * i / 8, h - 1);
                uint* pRow = (uint*)(pBase + y * stride);
                for (int x = 0; x < w; x++)
                    pRow[x] = c;
            }
        }

        private unsafe void DrawWaveform(byte* pBase, int stride, int width, int height,
            GpuColumnResult[] columns, uint color)
        {
            for (int i = 0; i < width; i++)
            {
                var col = columns[i];
                if (col.HasData == 0) continue;

                int sMin = col.MinY, sMax = col.MaxY;
                if (i > 0 && columns[i - 1].HasData != 0)
                {
                    int prev = columns[i - 1].RightY;
                    if (sMax < prev) sMax = prev;
                    if (sMin > prev) sMin = prev;
                }
                sMin = Math.Max(0, sMin);
                sMax = Math.Min(height - 1, sMax);
                if (sMax < 0 || sMin >= height) continue;

                for (int y = sMin; y <= sMax; y++)
                    *(uint*)(pBase + y * stride + i * 4) = color;
            }
        }

        // ── 内部类 ──────────────────────────────────

        private class ChannelEntry
        {
            public ChannelDescriptor Descriptor { get; }
            public ChannelBuffer? Buffer { get; set; }
            public int Port { get; set; }
            public uint Color { get; set; }
            public double RecordingTimeMs { get; set; } = 10000.0;
            public Panel? Panel { get; set; }

            public ChannelEntry(ChannelDescriptor descriptor, int port)
            {
                Descriptor = descriptor;
                Port = port;
            }
        }
    }
}
