using System;

namespace QidongqiPortable
{
    internal static class InstanceLaunchSettings
    {
        public static string MemoryMode(GameProfile profile, string globalMode)
        {
            if (profile != null && (profile.memoryMode == "auto" ||
                (profile.memoryMode == "custom" && profile.memoryMb.HasValue &&
                 profile.memoryMb.Value >= 1024 && profile.memoryMb.Value <= 65536)))
                return profile.memoryMode;
            return globalMode == "custom" ? "custom" : "auto";
        }

        public static int ManualMemoryMb(GameProfile profile, int globalMb)
        {
            return profile != null && profile.memoryMode == "custom" && profile.memoryMb.HasValue &&
                profile.memoryMb.Value >= 1024 && profile.memoryMb.Value <= 65536 ?
                profile.memoryMb.Value : globalMb;
        }

        public static bool CustomResolution(GameProfile profile, bool globalCustom)
        {
            return profile != null && profile.customResolution.HasValue ?
                profile.customResolution.Value : globalCustom;
        }

        public static int Width(GameProfile profile, int globalWidth)
        {
            return profile != null && profile.customResolution == true && profile.width.HasValue &&
                profile.width.Value >= 640 && profile.width.Value <= 7680 ?
                profile.width.Value : globalWidth;
        }

        public static int Height(GameProfile profile, int globalHeight)
        {
            return profile != null && profile.customResolution == true && profile.height.HasValue &&
                profile.height.Value >= 480 && profile.height.Value <= 4320 ?
                profile.height.Value : globalHeight;
        }
    }
}
