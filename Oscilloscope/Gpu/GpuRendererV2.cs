using ComputeSharp;
using Oscilloscope.Core;
using Oscilloscope.Core.Acquire;
using Oscilloscope.Core.Gpu;
using Oscilloscope.Gpu.Shaders;

namespace Oscilloscope.Gpu
{
    /// <summary>
    /// V2 GPU 渲染器 — 多通道，每帧更新 staging buffer。
    ///
    /// 每帧流程：
    ///   1. CPU 已完成二分查找，_slices 包含每通道的视窗切片
    ///   2. 每通道：上传切片到 VRAM staging buffer
    ///   3. 每通道：运行 Pass1(aggregate) + Pass2(interpolate)
    ///   4. 返回每通道的 column results，供 CPU Pass3 画线
    /// </summary>
    public class GpuRendererV2 : IDisposable
    {
        private GraphicsDevice? _device;
        private int _maxWidth;
        private bool _isDisposed;

        // 每通道的 GPU 资源（延迟分配）
        private ReadOnlyBuffer<GpuSamplePoint>? _gpuChannelData;
        private ReadWriteBuffer<GpuColumnResult>? _gpuResults;

        // 临时 CPU → GPU 转换缓冲
        private GpuSamplePoint[]? _stagingBuffer;

        public bool IsAvailable => _device != null;

        /// <summary>
        /// 初始化 GPU 设备。
        /// </summary>
        public bool Initialize(int maxWidth = 4096)
        {
            try
            {
                _device = GraphicsDevice.GetDefault();
                _maxWidth = maxWidth;
                _gpuResults = _device.AllocateReadWriteBuffer<GpuColumnResult>(_maxWidth);
                return true;
            }
            catch
            {
                _device = null;
                return false;
            }
        }

        /// <summary>
        /// 渲染单通道：上传切片 → Pass1 + Pass2 → 返回 column results。
        /// 每帧对每个通道调用一次。
        /// </summary>
        public GpuColumnResult[]? RenderChannel(
            ChannelSlice slice, int width, int height,
            long minT, long maxT, long minV, long maxV)
        {
            if (_device == null || _gpuResults == null) return null;
            if (width <= 0 || height <= 0 || width > _maxWidth) return null;
            if (!slice.HasData) return null;

            // ── 1. CPU: 转换切片为 GPU 格式并上传 ────
            int dataCount = slice.Length;
            EnsureStagingBuffer(dataCount);

            var samples = slice.Buffer.Samples;
            for (int i = 0; i < dataCount; i++)
            {
                var sp = samples[slice.StartIdx + i];
                _stagingBuffer![i].TimeLow = (uint)(sp.Time & 0xFFFFFFFF);
                _stagingBuffer[i].TimeHigh = (uint)(sp.Time >> 32);
                _stagingBuffer[i].Value = (int)sp.Value;
            }

            // 分配/重新分配 GPU 数据缓冲区
            AllocateGpuDataIfNeeded(dataCount);
            _gpuChannelData!.CopyFrom(_stagingBuffer!, 0, 0, dataCount);

            // ── 2. CPU: 预计算列边界 ────────────────
            long rangeT = maxT - minT;
            uint[] colStartLow = new uint[width];
            uint[] colStartHigh = new uint[width];
            uint[] colEndLow = new uint[width];
            uint[] colEndHigh = new uint[width];

            for (int i = 0; i < width; i++)
            {
                long start = minT + rangeT * i / width;
                long end = minT + rangeT * (i + 1) / width;
                colStartLow[i] = (uint)(start & 0xFFFFFFFF);
                colStartHigh[i] = (uint)(start >> 32);
                colEndLow[i] = (uint)(end & 0xFFFFFFFF);
                colEndHigh[i] = (uint)(end >> 32);
            }

            using var gpuColStartLow = _device.AllocateReadOnlyBuffer(colStartLow);
            using var gpuColStartHigh = _device.AllocateReadOnlyBuffer(colStartHigh);
            using var gpuColEndLow = _device.AllocateReadOnlyBuffer(colEndLow);
            using var gpuColEndHigh = _device.AllocateReadOnlyBuffer(colEndHigh);

            // ── 3. Pass 1: Aggregate ─────────────────
            long vRange = maxV - minV;
            float vRangeInv = vRange != 0 ? 1.0f / vRange : 0.0f;

            _device.For(width, new Pass1Aggregate(
                _gpuChannelData, _gpuResults,
                gpuColStartLow, gpuColStartHigh,
                gpuColEndLow, gpuColEndHigh,
                width, height,
                (int)minV, vRangeInv,
                dataCount));

            // ── 4. Pass 2: Interpolate ──────────────
            _device.For(width, new Pass2Interpolate(_gpuResults, width));

            // ── 5. 读回结果 ─────────────────────────
            GpuColumnResult[] results = new GpuColumnResult[width];
            _gpuResults.CopyTo(results);

            return results;
        }

        private void EnsureStagingBuffer(int minSize)
        {
            if (_stagingBuffer == null || _stagingBuffer.Length < minSize)
            {
                _stagingBuffer = new GpuSamplePoint[minSize];
            }
        }

        private void AllocateGpuDataIfNeeded(int size)
        {
            if (_gpuChannelData == null || _gpuChannelData.Length < size)
            {
                _gpuChannelData?.Dispose();
                _gpuChannelData = _device!.AllocateReadOnlyBuffer<GpuSamplePoint>(size);
            }
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _gpuChannelData?.Dispose();
                _gpuResults?.Dispose();
                _device?.Dispose();
                _isDisposed = true;
            }
        }
    }
}
