using System.Runtime.InteropServices;

namespace Oscilloscope.Core.Gpu
{
    /// <summary>
    /// GPU column result: output of Pass 1 aggregation, input to Pass 2 interpolation.
    /// All Y values are screen pixel coordinates.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GpuColumnResult
    {
        public int HasData;   // 0 = empty column, 1 = has sample points
        public int MinY;      // Screen Y of minimum value in this column
        public int MaxY;      // Screen Y of maximum value in this column
        public int LeftY;     // Screen Y of the earliest (leftmost) point in time
        public int RightY;    // Screen Y of the latest (rightmost) point in time
    }

    /// <summary>
    /// GPU sample point: splits long Time into two ints to avoid double precision requirement.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GpuSamplePoint
    {
        public uint TimeLow;   // Lower 32 bits of time
        public uint TimeHigh;  // Upper 32 bits of time
        public int Value;      // Raw value
    }
}
