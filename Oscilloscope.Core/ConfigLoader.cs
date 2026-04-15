using System.Text.Json;
using System.IO;

namespace Oscilloscope.Core
{
    public static class ConfigLoader
    {
        public static ScopeConfig Load(string filePath)
        {
            // 如果文件不存在，给一个默认配置，防止程序崩溃
            if (!File.Exists(filePath)) return GetDefaultConfig();

            string json = File.ReadAllText(filePath);

            var options = new JsonSerializerOptions
            {
                ReadCommentHandling = JsonCommentHandling.Skip, // 跳过注释
                AllowTrailingCommas = true // 允许末尾多一个逗号（这也是常见错误）
            };

            return JsonSerializer.Deserialize<ScopeConfig>(json, options);
        }

        private static ScopeConfig GetDefaultConfig()
        {
            return new ScopeConfig
            {
                XAxis = new AxisConfig { Unit = "s", Factor = 1_000_000_000, Digits = 3, StepTable = new long[] { 1000, 2000, 5000, 10000 } },
                YAxis = new AxisConfig { Unit = "V", Factor = 1000, Digits = 2, StepTable = new long[] { 100, 200, 500, 1000 } }
            };
        }
    }
}
