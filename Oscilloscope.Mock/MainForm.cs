using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Oscilloscope.Mock
{
    public class MainForm : Form
    {
        private readonly SynchronizationContext? _uiContext;

        // 控件
        private ComboBox _signalTypeCombo = null!;
        private NumericUpDown _freqNumeric = null!;
        private NumericUpDown _amplitudeNumeric = null!;
        private NumericUpDown _noiseNumeric = null!;
        private NumericUpDown _sampleRateNumeric = null!;
        private TextBox _hostTextBox = null!;
        private NumericUpDown _portNumeric = null!;
        private Button _startButton = null!;
        private Button _stopButton = null!;
        private Label _statusLabel = null!;
        private Label _sentLabel = null!;
        private System.Windows.Forms.Timer _statsTimer = null!;

        private SignalGenerator? _generator;
        private CancellationTokenSource? _cts;

        public MainForm()
        {
            _uiContext = SynchronizationContext.Current;
            InitializeComponents();
        }

        private void InitializeComponents()
        {
            this.Text = "Mock Signal Generator";
            this.Size = new Size(400, 480);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;

            int y = 15;
            int labelX = 15;
            int controlX = 140;
            int rowH = 32;

            // 信号类型
            AddLabel("信号类型:", labelX, y);
            _signalTypeCombo = new ComboBox { Left = controlX, Top = y, Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
            _signalTypeCombo.Items.AddRange(new object[] { "Sine", "Square", "Sawtooth", "Triangle", "Noise" });
            _signalTypeCombo.SelectedIndex = 0;
            this.Controls.Add(_signalTypeCombo);
            y += rowH;

            // 频率
            AddLabel("频率 (Hz):", labelX, y);
            _freqNumeric = new NumericUpDown { Left = controlX, Top = y, Width = 220, Minimum = 1, Maximum = 100000000, Value = 1000 };
            this.Controls.Add(_freqNumeric);
            y += rowH;

            // 幅度
            AddLabel("幅度:", labelX, y);
            _amplitudeNumeric = new NumericUpDown { Left = controlX, Top = y, Width = 220, Minimum = 1, Maximum = 100000, Value = 500 };
            this.Controls.Add(_amplitudeNumeric);
            y += rowH;

            // 噪声
            AddLabel("噪声:", labelX, y);
            _noiseNumeric = new NumericUpDown { Left = controlX, Top = y, Width = 220, Minimum = 0, Maximum = 10000, Value = 20 };
            this.Controls.Add(_noiseNumeric);
            y += rowH;

            // 采样率
            AddLabel("采样率 (S/s):", labelX, y);
            _sampleRateNumeric = new NumericUpDown { Left = controlX, Top = y, Width = 220, Minimum = 1, Maximum = 10000000000, Value = 1000000000 };
            this.Controls.Add(_sampleRateNumeric);
            y += rowH;

            // 分隔线
            y += 5;
            var sep = new Label { Left = 10, Top = y, Width = 370, Height = 2, BackColor = SystemColors.ControlDark };
            this.Controls.Add(sep);
            y += 10;

            // 目标地址
            AddLabel("目标地址:", labelX, y);
            _hostTextBox = new TextBox { Left = controlX, Top = y, Width = 135, Text = "127.0.0.1" };
            this.Controls.Add(_hostTextBox);

            var portLabel = new Label { Left = 280, Top = y + 5, Text = ":" };
            this.Controls.Add(portLabel);

            _portNumeric = new NumericUpDown { Left = 295, Top = y, Width = 65, Minimum = 1, Maximum = 65535, Value = 9001 };
            this.Controls.Add(_portNumeric);
            y += rowH + 5;

            // 按钮
            _startButton = new Button { Left = controlX, Top = y, Width = 105, Height = 30, Text = "▶ 开始发送", BackColor = Color.LightGreen };
            _startButton.Click += StartButton_Click;
            this.Controls.Add(_startButton);

            _stopButton = new Button { Left = controlX + 115, Top = y, Width = 105, Height = 30, Text = "■ 停止", Enabled = false, BackColor = Color.LightPink };
            _stopButton.Click += StopButton_Click;
            this.Controls.Add(_stopButton);
            y += 40;

            // 状态
            _statusLabel = new Label { Left = 15, Top = y, Width = 360, Text = "状态: 未连接", ForeColor = Color.Gray };
            this.Controls.Add(_statusLabel);
            y += 22;

            _sentLabel = new Label { Left = 15, Top = y, Width = 360, Text = "已发送: 0 points" };
            this.Controls.Add(_sentLabel);

            // 统计定时器
            _statsTimer = new System.Windows.Forms.Timer { Interval = 200 };
            _statsTimer.Tick += (s, e) => UpdateStats();
        }

        private void AddLabel(string text, int x, int y)
        {
            var lbl = new Label { Left = x, Top = y + 5, Width = 120, Text = text };
            this.Controls.Add(lbl);
        }

        private async void StartButton_Click(object? sender, EventArgs e)
        {
            _startButton.Enabled = false;
            _stopButton.Enabled = true;
            SetStatus("连接中...", Color.Orange);

            _generator = new SignalGenerator(_hostTextBox.Text, (int)_portNumeric.Value)
            {
                SignalType = (SignalType)_signalTypeCombo.SelectedIndex,
                FrequencyHz = (double)_freqNumeric.Value,
                Amplitude = (long)_amplitudeNumeric.Value,
                NoiseAmplitude = (long)_noiseNumeric.Value,
                SampleRate = (long)_sampleRateNumeric.Value
            };

            _cts = new CancellationTokenSource();

            try
            {
                await _generator.ConnectAsync(_cts.Token);
                SetStatus("已连接 - 发送中", Color.Green);
                _statsTimer.Start();

                // 在后台线程运行发送
                _ = Task.Run(() => _generator.RunAsync(_cts.Token), _cts.Token);
            }
            catch (Exception ex)
            {
                SetStatus($"连接失败: {ex.Message}", Color.Red);
                _startButton.Enabled = true;
                _stopButton.Enabled = false;
            }
        }

        private void StopButton_Click(object? sender, EventArgs e)
        {
            _cts?.Cancel();
            _generator?.Disconnect();
            _statsTimer.Stop();
            _startButton.Enabled = true;
            _stopButton.Enabled = false;
            SetStatus("已停止", Color.Gray);
        }

        private void UpdateStats()
        {
            if (_generator != null)
            {
                _sentLabel.Text = $"已发送: {_generator.SentPoints:N0} points";
                if (!_generator.IsConnected)
                {
                    SetStatus("连接断开", Color.Red);
                    _statsTimer.Stop();
                    _startButton.Enabled = true;
                    _stopButton.Enabled = false;
                }
            }
        }

        private void SetStatus(string text, Color color)
        {
            _statusLabel.Text = $"状态: {text}";
            _statusLabel.ForeColor = color;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cts?.Cancel();
            _generator?.Disconnect();
            base.OnFormClosing(e);
        }
    }
}
