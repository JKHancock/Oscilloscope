using System;
using System.Threading;
using System.Threading.Tasks;
using Oscilloscope.Core;
using Oscilloscope.Transport;

namespace Oscilloscope.Mock
{
    /// <summary>
    /// 信号发生器 — 生成各种波形的 SamplePoint 流并通过 TCP 发送。
    /// 模拟外部硬件以声明采样率向示波器推送数据。
    /// </summary>
    public enum SignalType
    {
        Sine,
        Square,
        Sawtooth,
        Triangle,
        Noise
    }

    public sealed class SignalGenerator
    {
        private readonly TcpSender _sender;
        private readonly Random _rng;

        // 信号参数
        public SignalType SignalType { get; set; } = SignalType.Sine;
        public double FrequencyHz { get; set; } = 1000.0;
        public long Amplitude { get; set; } = 500;
        public long NoiseAmplitude { get; set; } = 20;
        public long SampleRate { get; set; } = 1_000_000_000; // 1 GS/s

        public long SentPoints => _sender.SentPoints;
        public bool IsConnected => _sender.IsConnected;

        public SignalGenerator(string host, int port)
        {
            _sender = new TcpSender(host, port);
            _rng = new Random();
        }

        public async Task ConnectAsync(CancellationToken ct = default)
        {
            await _sender.ConnectAsync(ct);
        }

        /// <summary>
        /// 开始发送数据流。阻塞直到取消。
        /// </summary>
        public async Task RunAsync(CancellationToken ct)
        {
            double nominalIntervalNs = 1e9 / SampleRate;
            long currentTime = 0;

            // 批量缓冲，减少系统调用
            int batchSize = 4096;
            SamplePoint[] batch = new SamplePoint[batchSize];

            while (!ct.IsCancellationRequested)
            {
                for (int i = 0; i < batchSize; i++)
                {
                    // ±20% 抖动模拟真实 DMA
                    double jitter = 1.0 + (_rng.NextDouble() * 0.4 - 0.2);
                    currentTime += (long)(nominalIntervalNs * jitter);

                    long value = GenerateValue(currentTime);
                    batch[i] = new SamplePoint(currentTime, value);
                }

                _sender.SendBatch(batch.AsSpan(0, batchSize));

                // 让出线程，避免占满 CPU
                await Task.Delay(1, ct);
            }
        }

        private long GenerateValue(long timeNs)
        {
            double t = timeNs / 1e9; // 转秒
            double phase = 2.0 * Math.PI * FrequencyHz * t;
            long noise = _rng.NextInt64(-NoiseAmplitude, NoiseAmplitude + 1);

            long value = SignalType switch
            {
                SignalType.Sine => (long)(Amplitude * Math.Sin(phase)),
                SignalType.Square => Math.Sin(phase) >= 0 ? Amplitude : -Amplitude,
                SignalType.Sawtooth => (long)(Amplitude * (2.0 * (FrequencyHz * t % 1.0) - 1.0)),
                SignalType.Triangle => (long)(Amplitude * (2.0 * Math.Abs(2.0 * (FrequencyHz * t % 1.0) - 1.0) - 1.0)),
                SignalType.Noise => _rng.NextInt64(-Amplitude, Amplitude + 1),
                _ => 0
            };

            return value + noise;
        }

        public void Disconnect() => _sender.Disconnect();
    }
}
