public class AxisConfig
{
    public string Unit { get; set; }
    public long Factor { get; set; }
    public int Digits { get; set; }
    public long[] StepTable { get; set; } // 步进数组

    public string Format(long rawValue)
    {
        // val 是换算后的物理值（如 0.001s）
        double val = (double)rawValue / Factor;

        // 自动处理量级显示 (μ, m, BaseUnit)
        if (Math.Abs(val) < 0.000001) return $"{(val * 1000000000):F1} n{Unit}";
        if (Math.Abs(val) < 0.001) return $"{(val * 1000000):F1} μ{Unit}";
        if (Math.Abs(val) < 1) return $"{(val * 1000):F1} m{Unit}";

        return $"{val.ToString("F" + Digits)} {Unit}";
    }
}

public class ScopeConfig
{
    public AxisConfig XAxis { get; set; }
    public AxisConfig YAxis { get; set; }
}
