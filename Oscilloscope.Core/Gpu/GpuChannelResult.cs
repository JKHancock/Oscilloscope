using System.Runtime.InteropServices;

namespace Oscilloscope.Core.Gpu
{
    /// <summary>
    /// 多通道 GPU 渲染结果 — 每通道一份 column results。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GpuChannelResult
    {
        public int ChannelIndex;
        public int Color;       // ARGB 颜色
        public GpuColumnResult[] Columns;
    }
}
