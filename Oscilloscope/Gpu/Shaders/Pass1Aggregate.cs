using ComputeSharp;
using Oscilloscope.Core.Gpu;

namespace Oscilloscope.Gpu.Shaders
{
    /// <summary>
    /// Pass 1: Per-column min/max aggregation.
    /// Column time boundaries are precomputed on CPU (avoiding long in shader).
    /// Each thread handles one pixel column.
    /// </summary>
    [ThreadGroupSize(DefaultThreadGroupSizes.X)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct Pass1Aggregate : IComputeShader
    {
        private readonly ReadOnlyBuffer<GpuSamplePoint> data;
        private readonly ReadWriteBuffer<GpuColumnResult> results;

        // Precomputed column start times: colStart[i] = {ColStartLow[i], ColStartHigh[i]}
        private readonly ReadOnlyBuffer<uint> colStartLow;
        private readonly ReadOnlyBuffer<uint> colStartHigh;
        // Precomputed column end times
        private readonly ReadOnlyBuffer<uint> colEndLow;
        private readonly ReadOnlyBuffer<uint> colEndHigh;

        private readonly int screenWidth;
        private readonly int screenHeight;
        private readonly int minV;
        private readonly float vRangeInv; // 1.0f / (maxV - minV) for screen Y calc
        private readonly int dataCount;

        public Pass1Aggregate(
            ReadOnlyBuffer<GpuSamplePoint> data,
            ReadWriteBuffer<GpuColumnResult> results,
            ReadOnlyBuffer<uint> colStartLow, ReadOnlyBuffer<uint> colStartHigh,
            ReadOnlyBuffer<uint> colEndLow, ReadOnlyBuffer<uint> colEndHigh,
            int screenWidth, int screenHeight,
            int minV, float vRangeInv,
            int dataCount)
        {
            this.data = data;
            this.results = results;
            this.colStartLow = colStartLow;
            this.colStartHigh = colStartHigh;
            this.colEndLow = colEndLow;
            this.colEndHigh = colEndHigh;
            this.screenWidth = screenWidth;
            this.screenHeight = screenHeight;
            this.minV = minV;
            this.vRangeInv = vRangeInv;
            this.dataCount = dataCount;
        }

        public void Execute()
        {
            int col = ThreadIds.X;
            if (col >= screenWidth) return;

            uint csLow = colStartLow[col];
            uint csHigh = colStartHigh[col];
            uint ceLow = colEndLow[col];
            uint ceHigh = colEndHigh[col];

            int h = screenHeight - 1;

            // Binary search for first point >= colStartT
            int dataIdx = BinarySearchNearest(csHigh, csLow);

            // Scan forward and aggregate
            int colMinY = 2147483647; // int.MaxValue
            int colMaxY = -2147483648; // int.MinValue
            int leftY = 0;
            int rightY = 0;
            int count = 0;

            while (dataIdx < dataCount)
            {
                var pt = data[dataIdx];
                if (TimeGreater(pt.TimeHigh, pt.TimeLow, ceHigh, ceLow))
                    break;

                // Screen Y: h - (value - minV) * h / range
                float normalized = (float)(pt.Value - minV) * vRangeInv;
                int screenY = (int)(h - normalized * h);

                if (count == 0) leftY = screenY;
                rightY = screenY;

                if (screenY < colMinY) colMinY = screenY;
                if (screenY > colMaxY) colMaxY = screenY;

                count++;
                dataIdx++;
            }

            // Write result
            var result = results[col];
            result.HasData = count > 0 ? 1 : 0;
            result.MinY = count > 0 ? colMinY : 0;
            result.MaxY = count > 0 ? colMaxY : 0;
            result.LeftY = leftY;
            result.RightY = rightY;
            results[col] = result;
        }

        // Returns true if a > b (signed 64-bit comparison via high/low pairs)
        private static bool TimeGreater(uint aHigh, uint aLow, uint bHigh, uint bLow)
        {
            if ((int)aHigh > (int)bHigh) return true;
            if ((int)aHigh < (int)bHigh) return false;
            return aLow > bLow;
        }

        // Binary search: find first index where point.time >= target
        private int BinarySearchNearest(uint targetHigh, uint targetLow)
        {
            int low = 0, high = dataCount - 1;
            while (low <= high)
            {
                int mid = low + ((high - low) >> 1);
                var pt = data[mid];
                // if pt.time < target: low = mid + 1
                if (TimeLess(pt.TimeHigh, pt.TimeLow, targetHigh, targetLow))
                    low = mid + 1;
                else
                    high = mid - 1;
            }
            return low;
        }

        // Returns true if a < b (signed 64-bit comparison via high/low pairs)
        private static bool TimeLess(uint aHigh, uint aLow, uint bHigh, uint bLow)
        {
            if ((int)aHigh < (int)bHigh) return true;
            if ((int)aHigh > (int)bHigh) return false;
            return aLow < bLow;
        }
    }
}
