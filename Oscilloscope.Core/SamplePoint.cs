using System.Runtime.InteropServices;

namespace Oscilloscope.Core
{
    // 使用 Sequential 布局确保 Time 在前，Value 在后，内存占满 16 字节
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public struct SamplePoint
    {
        public const int Size = 16; // sizeof(long) * 2

        public long Time;  // 绝对时间 (ns)
        public long Value; // 原始采样值

        // 可以在这里加一个构造函数，方便初始化
        public SamplePoint(long time, long value)
        {
            this.Time = time;
            this.Value = value;
        }
    }
}
