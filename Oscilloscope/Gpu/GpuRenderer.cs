using ComputeSharp;
using Oscilloscope.Core;
using Oscilloscope.Core.Gpu;
using Oscilloscope.Gpu.Shaders;

namespace Oscilloscope.Gpu
{
    /// <summary>
    /// GPU rendering pipeline orchestrator.
    /// Uses split-int time format (no long/double in shaders).
    /// Column boundaries are precomputed on CPU (O(width) per frame).
    /// </summary>
    public class GpuRenderer : IDisposable
    {
        private GraphicsDevice? _device;
        private ReadOnlyBuffer<GpuSamplePoint>? _gpuData;
        private ReadWriteBuffer<GpuColumnResult>? _gpuResults;
        private int _maxWidth;
        private bool _isDisposed;

        public bool IsAvailable => _device != null;

        /// <summary>
        /// Initialize GPU device and upload sample data (one-time).
        /// </summary>
        public bool Initialize(SamplePoint[] data, int maxWidth = 4096)
        {
            try
            {
                _device = GraphicsDevice.GetDefault();
                _maxWidth = maxWidth;

                // Convert SamplePoint to GPU format
                GpuSamplePoint[] gpuData = new GpuSamplePoint[data.Length];
                for (int i = 0; i < data.Length; i++)
                {
                    long t = data[i].Time;
                    gpuData[i].TimeLow = (uint)(t & 0xFFFFFFFF);
                    gpuData[i].TimeHigh = (uint)(t >> 32);
                    gpuData[i].Value = (int)data[i].Value;
                }

                _gpuData = _device.AllocateReadOnlyBuffer(gpuData);
                _gpuResults = _device.AllocateReadWriteBuffer<GpuColumnResult>(_maxWidth);

                return true;
            }
            catch (Exception ex)
            {
                string errorLog = $"[{DateTime.Now:HH:mm:ss}] GPU Init Failed\n" +
                                  $"Type: {ex.GetType().FullName}\n" +
                                  $"Message: {ex.Message}\n" +
                                  $"StackTrace:\n{ex.StackTrace}";
                if (ex.InnerException != null)
                    errorLog += $"\n\nInnerException: {ex.InnerException.GetType().FullName}\n{ex.InnerException.Message}\n{ex.InnerException.StackTrace}";

                File.WriteAllText("gpu_error.log", errorLog);
                _device = null;
                return false;
            }
        }

        /// <summary>
        /// Execute GPU pipeline: Pass 1 + Pass 2.
        /// CPU precomputes column boundaries (O(width) long arithmetic).
        /// </summary>
        public GpuColumnResult[]? Render(int width, int height,
            long minT, long maxT, long minV, long maxV)
        {
            if (_device == null || _gpuData == null || _gpuResults == null)
                return null;
            if (width > _maxWidth || width <= 0 || height <= 0)
                return null;

            int dataCount = _gpuData.Length;
            long rangeT = maxT - minT;

            // Precompute column boundaries on CPU (only 1920 iterations)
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

            // Upload column boundaries (4 × 7.5KB per frame — negligible)
            using var gpuColStartLow = _device.AllocateReadOnlyBuffer(colStartLow);
            using var gpuColStartHigh = _device.AllocateReadOnlyBuffer(colStartHigh);
            using var gpuColEndLow = _device.AllocateReadOnlyBuffer(colEndLow);
            using var gpuColEndHigh = _device.AllocateReadOnlyBuffer(colEndHigh);

            // Pass 1: Aggregate
            long vRange = maxV - minV;
            float vRangeInv = vRange != 0 ? 1.0f / vRange : 0.0f;

            _device.For(width, new Pass1Aggregate(
                _gpuData, _gpuResults,
                gpuColStartLow, gpuColStartHigh,
                gpuColEndLow, gpuColEndHigh,
                width, height,
                (int)minV, vRangeInv,
                dataCount));

            // Pass 2: Interpolate
            _device.For(width, new Pass2Interpolate(_gpuResults, width));

            // Copy back
            GpuColumnResult[] results = new GpuColumnResult[width];
            _gpuResults.CopyTo(results);

            return results;
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _gpuData?.Dispose();
                _gpuResults?.Dispose();
                _device?.Dispose();
                _isDisposed = true;
            }
        }
    }
}
