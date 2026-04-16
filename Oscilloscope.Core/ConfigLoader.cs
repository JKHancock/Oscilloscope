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
                XAxis = new AxisConfig
                {
                    Digits = 3, Min = 1000, Max = 500000000,
                    Scales = new List<UnitScale>
                    {
                        new() { Symbol = "ns", Factor = 1 },
                        new() { Symbol = "μs", Factor = 1000 },
                        new() { Symbol = "ms", Factor = 1000000 },
                        new() { Symbol = "s",  Factor = 1000000000 }
                    }
                },
                YAxis = new AxisConfig
                {
                    Digits = 2, Min = 10, Max = 5000,
                    Scales = new List<UnitScale>
                    {
                        new() { Symbol = "mV", Factor = 1 },
                        new() { Symbol = "V",  Factor = 1000 }
                    }
                }
            };
        }
    }
}
