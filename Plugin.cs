using System;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace GirlMolotov
{
    /// <summary>
    /// 《生存日志》女大学生解锁燃烧瓶配方。
    ///
    /// 设计原则：
    ///   1. 只改「判断结果」，不构造任何游戏对象、不向 UI 集合注入自制数据。
    ///      旧版 mod 注入自制配方对象，游戏改版后因 RecipeStaticList/Cache 分离而整表渲染空白。
    ///   2. 每个补丁独立挂载，单个失败不影响其余；失败只记一行日志，不抛异常打断游戏。
    ///   3. 所有逻辑都对角色做判断，非目标角色完全不介入。
    /// </summary>
    [BepInPlugin(GUID, NAME, VERSION)]
    public class Plugin : BasePlugin
    {
        public const string GUID = "gzzheng.survival-log.girlmolotov";
        public const string NAME = "Girl Molotov Unlock";
        public const string VERSION = "1.0.0";

        internal static ManualLogSource Logger;

        internal static ConfigEntry<bool> CfgEnable;
        internal static ConfigEntry<int> CfgPlayerId;
        internal static ConfigEntry<bool> CfgVerbose;

        private Timer _timer;
        private int _attempts;

        public override void Load()
        {
            Logger = base.Log;

            CfgEnable = Config.Bind("General", "Enable", true,
                "Master switch. false = apply no patches at all.");

            CfgPlayerId = Config.Bind("General", "PlayerSelectId", 2,
                "Role ID of the female college student.");

            CfgVerbose = Config.Bind("General", "VerboseLog", false,
                "Log every recipe ID as it is added or allowed.");

            if (!CfgEnable.Value)
            {
                Logger.LogInfo("Disabled (Enable = false), no patches applied.");
                return;
            }

            Logger.LogInfo(NAME + " v" + VERSION + " loading...");

            // 绝大多数情况下此时 interop 已就绪，先同步试一次；
            // 未就绪再交给定时器重试，避免等到第一帧之后才生效。
            if (Patcher.Apply()) return;

            _timer = new Timer(OnTick, null, 500, 500);
        }

        private void OnTick(object state)
        {
            try
            {
                _attempts++;
                if (Patcher.Apply()) return;

                if (_attempts >= 20)
                {
                    Logger.LogWarning("Timed out waiting for game types; no patches were applied. "
                                      + "A game update has likely renamed the target classes or methods.");
                    StopTimer();
                }
            }
            catch (Exception e)
            {
                Logger.LogError("Patch thread failed: " + e);
                StopTimer();
            }
        }

        private void StopTimer()
        {
            try
            {
                _timer?.Dispose();
                _timer = null;
            }
            catch { }
        }
    }
}
