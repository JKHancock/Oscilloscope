using System.Collections.Generic;

namespace Oscilloscope.Core
{
    public class ScopeProjectConfig
    {
        public string ActiveProfile { get; set; }
        public Dictionary<string, ScopeConfig> Profiles { get; set; }

        // 辅助方法：直接获取当前激活的配置
        public ScopeConfig GetActive()
        {
            if (Profiles != null && Profiles.ContainsKey(ActiveProfile))
                return Profiles[ActiveProfile];
            return null;
        }
    }
}
