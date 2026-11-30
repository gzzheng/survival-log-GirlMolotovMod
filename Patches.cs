using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace GirlMolotov
{
    /// <summary>
    /// 七处补丁的具体实现。
    ///
    /// 全部只做两件事之一：
    ///   A. 把一个 bool / int 结果改口（不改任何对象状态）；
    ///   B. 往游戏自己的 List&lt;int&gt; 里补一个配方 ID，后续构建全部交回游戏完成。
    ///
    /// 之所以这样写：游戏把「配方数据」和「配方展示静态信息（图标/描述）」拆成了
    /// RecipeList 与 RecipeStaticList / RecipeStaticCache 两套结构。旧版 mod 自己造
    /// 对象塞进列表，静态信息那半边没人填，于是整张制造台变成没有图标和说明的空白列表。
    /// 现在只喂 ID，图标和描述由游戏自己按 ID 去查缓存，天然不会错位。
    /// </summary>
    internal static class Patches
    {
        /// <summary>劣质 / 普通 / 烈性 燃烧瓶的配方 ID。</summary>
        private static readonly int[] MolotovRecipeIds = { 404, 405, 406 };

        /// <summary>普通燃烧瓶。它的解锁链本来就是通的，无需额外放行。</summary>
        private const int OrdinaryMolotovId = 405;

        private static MethodInfo _getPlayerSelectId;
        private static bool _resolved;
        private static bool _announced;

        // ================================================================
        // 层 1：总闸。返回 false 时整个投掷物类别对当前角色不可见。
        // ================================================================
        public static void Postfix_CanUnlockThrowable(ref bool __result)
        {
            try
            {
                if (__result || !IsTargetPlayer()) return;

                __result = true;
                AnnounceOnce("throwable recipe gate opened for the female college student");
            }
            catch (Exception e) { Warn(nameof(Postfix_CanUnlockThrowable), e); }
        }

        // ================================================================
        // 层 2：角色专属配方列。女大的列里只有普通燃烧瓶，把同族另外两个补齐。
        // ================================================================
        public static void Postfix_GetDefenseRoleRecipeColumn(object[] __args, object __result)
        {
            try
            {
                if (!IsTargetPlayer()) return;
                AddMissingVariants(__result, "GetDefenseRoleRecipeColumn");
            }
            catch (Exception e) { Warn(nameof(Postfix_GetDefenseRoleRecipeColumn), e); }
        }

        public static void Postfix_GetDefenseUnlockRecipes(object __result)
        {
            try
            {
                if (!IsTargetPlayer()) return;
                AddMissingVariants(__result, "GetDefenseUnlockRecipes");
            }
            catch (Exception e) { Warn(nameof(Postfix_GetDefenseUnlockRecipes), e); }
        }

        // ================================================================
        // 层 3：角色锁。返回 int.MaxValue 的语义是「该角色永远不能解锁这条配方」，
        // 不是「等级不够」，所以压成 1（1 级即可）。
        // ================================================================
        public static void Postfix_GetDefenseRequiredLevelForRecipe(object[] __args, ref int __result)
        {
            try
            {
                if (!IsTargetPlayer()) return;
                if (__result != int.MaxValue) return;

                int recipeId = ToInt(Arg(__args, 0));
                if (!IsMolotov(recipeId)) return;

                __result = 1;
                Verbose("role lock released for recipe " + recipeId + " (required level int.MaxValue -> 1)");
            }
            catch (Exception e) { Warn(nameof(Postfix_GetDefenseRequiredLevelForRecipe), e); }
        }

        // ================================================================
        // 层 4-a：制造台可见配方集合，列表渲染的直接来源。
        // ================================================================
        public static void Postfix_BuildWorkbenchConfigIds(object __result)
        {
            try
            {
                if (!IsTargetPlayer()) return;
                AddMissingVariants(__result, "BuildWorkbenchConfigIds");
            }
            catch (Exception e) { Warn(nameof(Postfix_BuildWorkbenchConfigIds), e); }
        }

        // ================================================================
        // 层 4-b：逐条配方的制造放行判断。
        // 最后一个参数是 out string lockText，只改返回值而留着锁文本，
        // UI 仍会按「未解锁」显示，因此一并清空。
        // ================================================================
        public static void Postfix_EvalCraftUnlocked(object[] __args, ref bool __result)
        {
            try
            {
                if (__result || !IsTargetPlayer()) return;

                int recipeId = ToInt(Prop(Arg(__args, 0), "ID"));
                if (!IsMolotov(recipeId) || recipeId == OrdinaryMolotovId) return;

                __result = true;
                if (__args != null && __args.Length >= 7) __args[6] = null;

                Verbose("allowed craft check for recipe " + recipeId);
            }
            catch (Exception e) { Warn(nameof(Postfix_EvalCraftUnlocked), e); }
        }

        // ================================================================
        // 层 4-c：ToolTableManager 这一层的逐条制造开关，UI 与制造动作都看它。
        // ================================================================
        public static void Postfix_IsProductionCraftUnlocked(object[] __args, ref bool __result)
        {
            try
            {
                if (__result || !IsTargetPlayer()) return;

                int recipeId = ToInt(Prop(Arg(__args, 0), "ID"));
                if (!IsMolotov(recipeId)) return;

                __result = true;
                Verbose("unlocked craft switch for recipe " + recipeId);
            }
            catch (Exception e) { Warn(nameof(Postfix_IsProductionCraftUnlocked), e); }
        }

        // ================================================================
        // 同族补齐
        // ================================================================

        /// <summary>
        /// 列表里只要已有任意一种燃烧瓶，就把另外两种也补上。
        /// 列表里一个燃烧瓶都没有时不动手 —— 避免污染与本功能无关的列表。
        /// 幂等：已存在的 ID 不会重复添加。
        /// </summary>
        private static void AddMissingVariants(object list, string source)
        {
            if (list == null) return;

            var existing = ToIntList(list);
            if (existing.Count == 0) return;
            if (!existing.Any(IsMolotov)) return;

            foreach (var recipeId in MolotovRecipeIds)
            {
                if (existing.Contains(recipeId)) continue;
                if (!TryAdd(list, recipeId)) continue;

                Verbose(source + ": added recipe " + recipeId);
            }
        }

        private static bool TryAdd(object list, int value)
        {
            try
            {
                var add = list.GetType()
                              .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                              .FirstOrDefault(m => m.Name == "Add" && m.GetParameters().Length == 1);

                if (add == null) return false;

                add.Invoke(list, new object[] { value });
                return true;
            }
            catch { return false; }
        }

        // ================================================================
        // 通用工具
        // ================================================================

        private static bool IsMolotov(int recipeId)
        {
            return recipeId == 404 || recipeId == 405 || recipeId == 406;
        }

        private static bool IsTargetPlayer()
        {
            return GetPlayerSelectId() == Plugin.CfgPlayerId.Value;
        }

        private static int GetPlayerSelectId()
        {
            try
            {
                if (!_resolved)
                {
                    _resolved = true;
                    var cm = TypeFinder.Find("ConfigManager", "GameCore.HotUpdate");
                    _getPlayerSelectId = cm?.GetMethod("GetCurrentPlayerSelectId",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                        null, Type.EmptyTypes, null);
                }
                if (_getPlayerSelectId == null) return -1;
                return Convert.ToInt32(_getPlayerSelectId.Invoke(null, null));
            }
            catch { return -1; }
        }

        private static object Arg(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length) return null;
            return args[index];
        }

        private static object Prop(object obj, string name)
        {
            if (obj == null) return null;
            try { return obj.GetType().GetProperty(name)?.GetValue(obj); }
            catch { return null; }
        }

        private static int ToInt(object obj)
        {
            if (obj == null) return -1;
            try { return Convert.ToInt32(obj); }
            catch { return -1; }
        }

        private static List<int> ToIntList(object container)
        {
            var result = new List<int>();
            foreach (var item in Enumerate(container)) result.Add(ToInt(item));
            return result;
        }

        /// <summary>
        /// 遍历 IL2CPP interop 的 List / ObservableList。
        /// 优先用 Count + 索引器：interop 的 ObservableList 往往不实现
        /// System.Collections.IEnumerable，这条路最可靠。
        /// </summary>
        private static IEnumerable<object> Enumerate(object container)
        {
            if (container == null) yield break;

            int count = -1;
            MethodInfo getItem = null;
            try
            {
                count = ToInt(container.GetType().GetProperty("Count")?.GetValue(container));
                getItem = container.GetType().GetMethod("get_Item", new[] { typeof(int) });
            }
            catch { count = -1; }

            if (count >= 0 && getItem != null)
            {
                for (int i = 0; i < count; i++)
                {
                    object cur = null;
                    try { cur = getItem.Invoke(container, new object[] { i }); } catch { }
                    yield return cur;
                }
                yield break;
            }

            if (!(container is IEnumerable seq)) yield break;

            IEnumerator enumerator = null;
            try { enumerator = seq.GetEnumerator(); } catch { }
            if (enumerator == null) yield break;

            while (true)
            {
                bool moved;
                try { moved = enumerator.MoveNext(); } catch { yield break; }
                if (!moved) yield break;

                object cur = null;
                try { cur = enumerator.Current; } catch { }
                yield return cur;
            }
        }

        private static void AnnounceOnce(string message)
        {
            if (_announced) return;
            _announced = true;
            Plugin.Logger.LogInfo("[Unlock] " + message + ".");
        }

        private static void Verbose(string message)
        {
            if (Plugin.CfgVerbose.Value) Plugin.Logger.LogInfo("[Patch] " + message);
        }

        private static void Warn(string where, Exception e)
        {
            Plugin.Logger.LogWarning("[Patch error] " + where + ": " + e.Message);
        }
    }
}
