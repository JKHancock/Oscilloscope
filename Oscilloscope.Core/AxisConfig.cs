using System.Collections.Generic;

namespace Oscilloscope.Core
{
    /// <summary>
    /// 单位换算表项：Factor 表示多少个原始单位 = 1 个该单位
    /// </summary>
    public class UnitScale
    {
        public string Symbol { get; set; }  // e.g. "ns", "μs", "ms", "s"
        public long Factor { get; set; }    // e.g. 1, 1000, 1000000, 1000000000
    }

    public class AxisConfig
    {
        public int Digits { get; set; }
        public long Min { get; set; }       // 缩放下限（原始单位）
        public long Max { get; set; }       // 缩放上限（原始单位）
        public List<UnitScale> Scales { get; set; }

        /// <summary>
        /// 将原始值格式化为最合适的单位显示。
        /// 自动选择最大的满足 rawValue >= scale.Factor 的单位。
        /// </summary>
        public string Format(long rawValue)
        {
            return Format(rawValue, null);
        }

        /// <summary>
        /// 将原始值格式化，使用 referenceValue 所在的单位。
        /// 保证和某个参考值（如 /div）使用相同的量级显示。
        /// </summary>
        public string Format(long rawValue, long? referenceValue)
        {
            if (Scales == null || Scales.Count == 0)
                return rawValue.ToString();

            long absRef = referenceValue.HasValue
                ? Math.Abs(referenceValue.Value)
                : Math.Abs(rawValue);

            // 找最大的 scale 使得 absRef >= scale.Factor
            UnitScale best = Scales[0];
            for (int i = Scales.Count - 1; i >= 0; i--)
            {
                if (absRef >= Scales[i].Factor)
                {
                    best = Scales[i];
                    break;
                }
            }

            double displayValue = (double)rawValue / best.Factor;
            return $"{displayValue.ToString("F" + Digits)} {best.Symbol}";
        }
    }

    public class ScopeConfig
    {
        public AxisConfig XAxis { get; set; }
        public AxisConfig YAxis { get; set; }
    }
}
