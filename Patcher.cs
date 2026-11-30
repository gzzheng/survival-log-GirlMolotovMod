using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace GirlMolotov
{
    /// <summary>
    /// 定位目标方法并挂 Harmony 补丁。
    ///
    /// 全部按「类型名 + 方法名 + 参数个数」定位，不写死参数类型：
    /// 游戏改版后最多是某条补丁挂不上（日志里会报出来），不会静默改坏数据。
    /// </summary>
    internal static class Patcher
    {
        private static readonly Harmony Harmony = new Harmony(Plugin.GUID);
        private static readonly HashSet<MethodBase> Patched = new HashSet<MethodBase>();
        private static readonly List<string> Failures = new List<string>();

        /// <summary>
        /// 是否已收工。类型一旦解析成功，补丁结果就固定了（方法签名不会在运行期再变），
        /// 成功或失败都不再重试，避免刷日志。
        /// </summary>
        private static bool _done;

        private sealed class Target
        {
            public string Label;
            public Type Type;
            public string Method;
            public int Arity;
            public string Prefix;
            public string Postfix;
        }

        public static bool Apply()
        {
            if (_done) return true;

            var cm = TypeFinder.Find("ConfigManager", "GameCore.HotUpdate");
            var reducer = TypeFinder.Find("Reducer_Web_ToolTable", "GameCore.HotUpdate.ReduxUI");
            var toolTable = TypeFinder.Find("ToolTableManager", "GameCore.HotUpdate");

            // 三个类型缺任一都说明 interop 还没就绪，返回 false 让调用方稍后重试。
            if (cm == null || reducer == null || toolTable == null) return false;

            var targets = new[]
            {
                // —— 层 1：角色能否解锁投掷物配方（总闸）——
                new Target
                {
                    Label = "ConfigManager.CanCurrentRoleUnlockThrowableRecipe",
                    Type = cm, Method = "CanCurrentRoleUnlockThrowableRecipe", Arity = 0,
                    Postfix = nameof(Patches.Postfix_CanUnlockThrowable)
                },

                // —— 层 2：角色专属配方列（把同族三个 ID 补齐）——
                new Target
                {
                    Label = "ConfigManager.GetDefenseRoleRecipeColumn",
                    Type = cm, Method = "GetDefenseRoleRecipeColumn", Arity = 2,
                    Postfix = nameof(Patches.Postfix_GetDefenseRoleRecipeColumn)
                },
                new Target
                {
                    Label = "ConfigManager.GetDefenseUnlockRecipes",
                    Type = cm, Method = "GetDefenseUnlockRecipes", Arity = 1,
                    Postfix = nameof(Patches.Postfix_GetDefenseUnlockRecipes)
                },

                // —— 层 3：角色锁 —— 返回 int.MaxValue 表示该角色永远锁死 ——
                new Target
                {
                    Label = "ConfigManager.GetDefenseRequiredLevelForRecipe",
                    Type = cm, Method = "GetDefenseRequiredLevelForRecipe", Arity = 1,
                    Postfix = nameof(Patches.Postfix_GetDefenseRequiredLevelForRecipe)
                },

                // —— 层 4：制造台列表与逐条放行 ——
                new Target
                {
                    Label = "Reducer_Web_ToolTable.BuildWorkbenchConfigIds",
                    Type = reducer, Method = "BuildWorkbenchConfigIds", Arity = 1,
                    Postfix = nameof(Patches.Postfix_BuildWorkbenchConfigIds)
                },
                new Target
                {
                    Label = "Reducer_Web_ToolTable.EvalCraftUnlocked",
                    Type = reducer, Method = "EvalCraftUnlocked", Arity = 7,
                    Postfix = nameof(Patches.Postfix_EvalCraftUnlocked)
                },
                new Target
                {
                    Label = "ToolTableManager.IsProductionCraftUnlocked",
                    Type = toolTable, Method = "IsProductionCraftUnlocked", Arity = 1,
                    Postfix = nameof(Patches.Postfix_IsProductionCraftUnlocked)
                },
            };

            Failures.Clear();
            foreach (var t in targets) Patch(t);

            _done = true;

            if (Patched.Count == 0)
            {
                Plugin.Logger.LogError("No patches applied — the mod is inactive.");
                foreach (var f in Failures) Plugin.Logger.LogError("  - " + f);
                return true;
            }

            Report(targets.Length);
            return true;
        }

        private static void Patch(Target t)
        {
            if (t.Type == null)
            {
                Failures.Add(t.Label + "（类型未找到）");
                return;
            }

            var method = TypeFinder.Method(t.Type, t.Method, t.Arity);
            if (method == null)
            {
                Failures.Add(t.Label + "（方法未找到）");
                return;
            }
            if (Patched.Contains(method)) return;

            try
            {
                Harmony.Patch(method,
                    prefix: t.Prefix == null ? null
                        : new HarmonyMethod(typeof(Patches), t.Prefix),
                    postfix: t.Postfix == null ? null
                        : new HarmonyMethod(typeof(Patches), t.Postfix));

                Patched.Add(method);
            }
            catch (Exception e)
            {
                Failures.Add(t.Label + "（" + e.GetType().Name + ": " + e.Message + "）");
            }
        }

        /// <summary>只在挂载完成时输出一次结论，运行期不再刷日志。</summary>
        private static void Report(int total)
        {
            string msg = "Patched " + Patched.Count + "/" + total;

            if (Failures.Count == 0)
            {
                Plugin.Logger.LogInfo(msg + " — PlayerSelectId="
                                   + Plugin.CfgPlayerId.Value
                                   + " can now craft all three Molotov cocktails.");
                return;
            }

            Plugin.Logger.LogWarning(msg + ", not applied:");
            foreach (var f in Failures) Plugin.Logger.LogWarning("  - " + f);
        }
    }
}
