using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Oscilloscope.Core.Acquire
{
    /// <summary>
    /// 通道视窗切片 — 二分查找的结果，描述一个通道在当前视窗中的可见数据范围。
    /// </summary>
    public struct ChannelSlice
    {
        public ChannelBuffer Buffer;
        public int StartIdx;
        public int Length; // endIdx - startIdx，可能为 0（无数据）

        public bool HasData => Length > 0;
    }

    /// <summary>
    /// 帧循环 — 以目标帧率驱动 二分查找→GPU上传→渲染→Present。
    ///
    /// 帧节拍：快了等（对齐下一个帧边界），慢了丢（跳过已过去的帧，对齐最近的未来帧）。
    /// 通道并行：min(通道数, 可用核心数-1) 个 worker，超出部分顺序处理。
    /// </summary>
    public class FrameLoop
    {
        private readonly AcquireConfig _config;
        private readonly ChannelBuffer[] _buffers;
        private readonly ChannelSlice[] _slices; // 每帧复用，避免分配
        private readonly Action<ChannelSlice[], long, long, int> _renderFrame;

        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private long _frameIndex;
        private long _centerTime; // 当前视窗中心时间 (ns)
        private long _timeRange;  // 当前视窗总时间范围 (ns)

        private volatile bool _running;

        // 帧间隔 (ticks)
        private readonly long _frameIntervalTicks;

        public FrameLoop(
            AcquireConfig config,
            ChannelBuffer[] buffers,
            Action<ChannelSlice[], long, long, int> renderFrame)
        {
            _config = config;
            _buffers = buffers;
            _slices = new ChannelSlice[buffers.Length];
            _renderFrame = renderFrame;
            _frameIntervalTicks = Stopwatch.Frequency / (long)config.TargetFrameRate;
        }

        /// <summary>设置视窗：中心时间 + 总范围</summary>
        public void SetViewport(long centerTime, long timeRange)
        {
            _centerTime = centerTime;
            _timeRange = timeRange;
        }

        /// <summary>启动帧循环（阻塞调用线程）</summary>
        public void Run(CancellationToken ct)
        {
            _running = true;

            long nextFrameTick = _clock.ElapsedTicks + _frameIntervalTicks;

            while (_running && !ct.IsCancellationRequested)
            {
                // ── 1. 对齐帧边界 ──────────────────────
                long now = _clock.ElapsedTicks;
                if (nextFrameTick > now)
                {
                    int waitMs = (int)((nextFrameTick - now) * 1000 / Stopwatch.Frequency);
                    if (waitMs > 1)
                        Thread.Sleep(waitMs - 1);
                    while (_clock.ElapsedTicks < nextFrameTick)
                        Thread.SpinWait(10);
                }
                else if (now - nextFrameTick > _frameIntervalTicks)
                {
                    long skipped = (now - nextFrameTick) / _frameIntervalTicks;
                    nextFrameTick += (skipped + 1) * _frameIntervalTicks;
                    continue;
                }

                // ── 2. 快照视窗 ─────────────────────────
                long halfRange = _timeRange / 2;
                long minT = _centerTime - halfRange;
                long maxT = _centerTime + halfRange;

                // ── 3. 并行：每通道二分查找 ─────────────
                ParallelSearch(minT, maxT);

                // ── 4. GPU 渲染 + Present ───────────────
                _renderFrame(_slices, minT, maxT, (int)_frameIndex);

                // ── 5. 推进帧计数 ──────────────────────
                _frameIndex++;
                nextFrameTick += _frameIntervalTicks;
            }
        }

        public void Stop() => _running = false;

        // ── 通道并行 ────────────────────────────────

        private void ParallelSearch(long minT, long maxT)
        {
            int count = _buffers.Length;
            if (count == 0) return;

            int maxWorkers = Math.Max(1, Environment.ProcessorCount - 1);
            int workerCount = Math.Min(count, maxWorkers);

            if (workerCount == 1)
            {
                for (int i = 0; i < count; i++)
                    SearchChannel(i, minT, maxT);
            }
            else
            {
                Parallel.For(0, count, new ParallelOptions
                {
                    MaxDegreeOfParallelism = workerCount
                }, i => SearchChannel(i, minT, maxT));
            }
        }

        /// <summary>
        /// 单通道：二分查找 → 写入 _slices[i]。
        /// </summary>
        private void SearchChannel(int channelIndex, long minT, long maxT)
        {
            var buf = _buffers[channelIndex];
            var (startIdx, endIdx) = buf.FindViewportRange(minT, maxT);

            _slices[channelIndex] = new ChannelSlice
            {
                Buffer = buf,
                StartIdx = startIdx,
                Length = endIdx - startIdx
            };
        }
    }
}
