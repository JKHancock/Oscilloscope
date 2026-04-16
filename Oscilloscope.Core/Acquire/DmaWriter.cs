using System;
using System.Threading;

namespace Oscilloscope.Core.Acquire
{
    /// <summary>
    /// DMA 写入器 — 将数据写入通道的线性数组。
    ///
    /// 职责：
    ///   1. 顺序写入 SamplePoint（timestamp 绝对时间，不假设匀速）
    ///   2. 原子更新 TotalBytesWritten（只增不减）
    ///   3. 录满即停
    ///
    /// 读取侧通过 ValidCount = TotalBytesWritten / SamplePoint.Size
    /// 自然获得完整采样点数（整数截断 = torn read 保护）。
    /// </summary>
    public sealed class DmaWriter
    {
        private readonly ChannelBuffer _buffer;
        private int _writeIndex; // 下一个写入位置

        public DmaWriter(ChannelBuffer buffer)
        {
            _buffer = buffer;
            _writeIndex = 0;
        }

        /// <summary>是否已录满</summary>
        public bool IsFull => _buffer.IsFull;

        /// <summary>
        /// 写入单个采样点。
        /// 返回 true 表示写入成功，false 表示已满。
        /// </summary>
        public bool Write(long timestamp, long value)
        {
            if (_writeIndex >= _buffer.Capacity)
                return false;

            _buffer.Samples[_writeIndex] = new SamplePoint(timestamp, value);

            // 先写数据，再更新 TotalBytesWritten（release 语义）
            // 读取侧看到新的 TotalBytesWritten 时，数据一定已经就位
            Interlocked.Exchange(ref _buffer.TotalBytesWritten, (_writeIndex + 1) * SamplePoint.Size);

            _writeIndex++;
            return true;
        }

        /// <summary>
        /// 批量写入（DMA burst 模式）。
        /// 返回实际写入的点数（可能 < count，如果接近录满）。
        /// </summary>
        public int WriteBatch(ReadOnlySpan<SamplePoint> samples)
        {
            int count = samples.Length;
            int remaining = _buffer.Capacity - _writeIndex;
            int toWrite = Math.Min(count, remaining);

            for (int i = 0; i < toWrite; i++)
            {
                _buffer.Samples[_writeIndex + i] = samples[i];
            }

            _writeIndex += toWrite;

            // 一次性更新 TotalBytesWritten
            Interlocked.Exchange(ref _buffer.TotalBytesWritten, _writeIndex * SamplePoint.Size);

            return toWrite;
        }
    }
}
