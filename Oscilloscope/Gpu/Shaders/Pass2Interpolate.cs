using ComputeSharp;
using Oscilloscope.Core.Gpu;

namespace Oscilloscope.Gpu.Shaders
{
    /// <summary>
    /// Pass 2: Interpolation for empty columns.
    /// Each thread handles one pixel column.
    /// For empty columns: scan left/right to find nearest non-empty columns,
    /// linearly interpolate using left.rightY and right.leftY.
    /// Result: minY = maxY = rightY = interpolated value.
    /// </summary>
    [ThreadGroupSize(DefaultThreadGroupSizes.X)]
    [GeneratedComputeShaderDescriptor]
    public readonly partial struct Pass2Interpolate : IComputeShader
    {
        private readonly ReadWriteBuffer<GpuColumnResult> results;
        private readonly int width;

        public Pass2Interpolate(ReadWriteBuffer<GpuColumnResult> results, int width)
        {
            this.results = results;
            this.width = width;
        }

        public void Execute()
        {
            int col = ThreadIds.X;
            if (col >= width) return;

            // Only process empty columns
            if (results[col].HasData != 0) return;

            // Scan left for nearest non-empty column
            int leftIdx = -1;
            for (int l = col - 1; l >= 0; l--)
            {
                if (results[l].HasData != 0)
                {
                    leftIdx = l;
                    break;
                }
            }

            // Scan right for nearest non-empty column
            int rightIdx = -1;
            for (int r = col + 1; r < width; r++)
            {
                if (results[r].HasData != 0)
                {
                    rightIdx = r;
                    break;
                }
            }

            // Need both boundaries for interpolation
            if (leftIdx < 0 || rightIdx < 0) return;

            int leftRightY = results[leftIdx].RightY;
            int rightLeftY = results[rightIdx].LeftY;

            // Linear interpolation: slope * current column X offset
            float ratio = (float)(col - leftIdx) / (rightIdx - leftIdx);
            int interpY = (int)(leftRightY + (rightLeftY - leftRightY) * ratio);

            // Fill: minY = maxY = rightY = interpY
            var result = results[col];
            result.HasData = 1;
            result.MinY = interpY;
            result.MaxY = interpY;
            result.LeftY = interpY;
            result.RightY = interpY;
            results[col] = result;
        }
    }
}
