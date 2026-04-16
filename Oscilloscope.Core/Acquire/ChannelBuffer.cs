using System;

namespace Oscilloscope.Core.Acquire
{
    /// <summary>
    /// 单通道数据缓冲区 — 持有线性数组 + 运行时写入状态。
    ///
    /// DMA 顺序写入，TotalBytesWritten 只增不减。
    /// ValidSampleCount = TotalBytesWritten / SampleBytes（整数截断 = torn read 保护）。
    /// 二分查找在 Samples 数组上按 timestamp 定位视窗范围。
    /// </summary>
    public sealed class ChannelBuffer
    {
        /// <summary>通道配置（只读引用）</summary>
        public ChannelDescriptor Descriptor { get; }

        /// <summary>线性数组，录制前一次性分配，录满即停</summary>
        public SamplePoint[] Samples { get; }

        /// <summary>
        /// DMA 已写入的总字节数（只增不减）。
        /// ValidSampleCount = TotalBytesWritten / sizeof(SamplePoint)
        /// </summary>
        public long TotalBytesWritten;

        /// <summary>已完整写入的采样点数</summary>
        public int ValidCount => (int)(TotalBytesWritten / SamplePoint.Size);

        /// <summary>尾部对齐偏移（回退到最近完整点）</summary>
        public int TailOffset => -(int)(TotalBytesWritten % SamplePoint.Size);

        /// <summary>数组总容量（采样点数）</summary>
        public int Capacity => Samples.Length;

        /// <summary>是否已录满</summary>
        public bool IsFull => ValidCount >= Capacity;

        public ChannelBuffer(ChannelDescriptor descriptor, long recordingSampleCount)
        {
            Descriptor = descriptor;
            Samples = new SamplePoint[recordingSampleCount];
            TotalBytesWritten = 0;
        }

        // ── 二分查找 ────────────────────────────────

        /// <summary>
        /// 在 [0, ValidCount) 范围内，找第一个 timestamp >= target 的下标。
        /// 如果所有点都 < target，返回 ValidCount。
        /// </summary>
        public int LowerBound(long targetTime)
        {
            int lo = 0, hi = ValidCount;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (Samples[mid].Time < targetTime)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return lo;
        }

        /// <summary>
        /// 在 [0, ValidCount) 范围内，找第一个 timestamp > target 的下标。
        /// 如果所有点都 <= target，返回 ValidCount。
        /// </summary>
        public int UpperBound(long targetTime)
        {
            int lo = 0, hi = ValidCount;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (Samples[mid].Time <= targetTime)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return lo;
        }

        /// <summary>
        /// 给定视窗时间范围，返回 [startIdx, endIdx)。
        /// 如果无交集，startIdx == endIdx。
        /// </summary>
        public (int startIdx, int endIdx) FindViewportRange(long minT, long maxT)
        {
            int startIdx = LowerBound(minT);
            int endIdx = UpperBound(maxT);
            return (startIdx, endIdx);
        }
    }
}
