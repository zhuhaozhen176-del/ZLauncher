using System;
using System.Web.Script.Serialization;

namespace QidongqiPortable
{
    internal static class InstanceLaunchSettingsTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        public static void Main()
        {
            var json = new JavaScriptSerializer();
            var legacy = json.Deserialize<GameProfile>("{\"name\":\"旧实例\",\"version\":\"1.20.1\"}");
            Check(InstanceLaunchSettings.MemoryMode(legacy, "auto") == "auto", "旧实例自动内存继承");
            Check(InstanceLaunchSettings.MemoryMode(legacy, "custom") == "custom", "旧实例自定义内存继承");
            Check(InstanceLaunchSettings.ManualMemoryMb(legacy, 6144) == 6144, "旧实例内存值继承");
            Check(InstanceLaunchSettings.CustomResolution(legacy, true), "旧实例分辨率继承");
            Check(InstanceLaunchSettings.Width(legacy, 1600) == 1600, "旧实例宽度继承");

            var profile = new GameProfile { memoryMode = "custom", memoryMb = 8192,
                customResolution = false };
            Check(InstanceLaunchSettings.MemoryMode(profile, "auto") == "custom", "实例内存覆盖");
            Check(InstanceLaunchSettings.ManualMemoryMb(profile, 4096) == 8192, "实例内存值覆盖");
            Check(!InstanceLaunchSettings.CustomResolution(profile, true), "仅分辨率覆盖为游戏默认");

            profile.memoryMode = "auto";
            profile.memoryMb = null;
            profile.customResolution = true;
            profile.width = 1920;
            profile.height = 1080;
            var restored = json.Deserialize<GameProfile>(json.Serialize(profile));
            Check(InstanceLaunchSettings.MemoryMode(restored, "custom") == "auto", "自动内存覆盖与序列化");
            Check(InstanceLaunchSettings.CustomResolution(restored, false), "自定义分辨率覆盖与序列化");
            Check(InstanceLaunchSettings.Width(restored, 1280) == 1920 &&
                InstanceLaunchSettings.Height(restored, 720) == 1080, "实例分辨率值覆盖");

            restored.memoryMode = null;
            restored.customResolution = null;
            Check(InstanceLaunchSettings.MemoryMode(restored, "custom") == "custom", "恢复全局内存");
            Check(!InstanceLaunchSettings.CustomResolution(restored, false), "恢复全局分辨率");
            Console.WriteLine("Instance launch settings tests passed.");
        }
    }
}
