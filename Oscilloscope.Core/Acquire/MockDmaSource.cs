using System;

namespace Oscilloscope.Core.Acquire
{
    /// <summary>
    /// Mock DMA 数据源 — 生成测试数据写入通道缓冲区。
    /// 支持两种模式：
    ///   - BurstFill：立即填满缓冲区（用于回放测试）
    ///   - RealTime：按配置采样率实时写入（用于录制测试）
    /// 时间戳带有 ±20% 抖动，模拟真实 DMA 的非匀速特性。
    /// </summary>
    public static class MockDmaSource
    {
        /// <summary>
        /// 立即填充缓冲区到指定点数。
        /// 用于测试回放：数据已全部就绪，可自由缩放/平移。
        /// </summary>
        public static void BurstFill(ChannelBuffer buffer, long? baseTimeNs = null)
        {
            long t = baseTimeNs ?? 0;
            double nominalIntervalNs = 1e9 / buffer.Descriptor.EffectiveRate;
            var rng = new Random(buffer.Descriptor.Name?.GetHashCode() ?? 0);
            int capacity = buffer.Capacity;

            for (int i = 0; i < capacity; i++)
            {
                // ±20% 抖动
                double jitter = 1.0 + (rng.NextDouble() * 0.4 - 0.2);
                t += (long)(nominalIntervalNs * jitter);

                // 正弦波 + 噪声
                long value = (long)(500 * Math.Sin(t * 0.00001))
                           + rng.Next(-20, 21);

                buffer.Samples[i] = new SamplePoint(t, value);
            }

            // 一次性设置 TotalBytesWritten
            buffer.TotalBytesWritten = capacity * SamplePoint.Size;
        }
    }
}
