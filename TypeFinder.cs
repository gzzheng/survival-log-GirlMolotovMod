using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace GirlMolotov
{
    /// <summary>
    /// 纯反射查找类型/方法：不引用 DummyDll，也不依赖程序集名。
    /// IL2CPP 的 interop 程序集在运行时由 BepInEx 生成并加载进 AppDomain。
    /// </summary>
    internal static class TypeFinder
    {
        private static readonly Dictionary<string, Type> _typeCache = new Dictionary<string, Type>();
        private static readonly object _lock = new object();

        public static Type Find(string simpleName, params string[] preferredNamespaces)
        {
            lock (_lock)
            {
                if (_typeCache.TryGetValue(simpleName, out var cached) && cached != null)
                    return cached;

                Type fallback = null;
                foreach (var asm in SafeAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException e)
                    {
                        types = e.Types.Where(t => t != null).ToArray();
                    }
                    catch { continue; }

                    foreach (var t in types)
                    {
                        if (t == null || t.Name != simpleName) continue;
                        if (preferredNamespaces != null && preferredNamespaces.Length > 0
                            && preferredNamespaces.Contains(t.Namespace))
                        {
                            _typeCache[simpleName] = t;
                            return t;
                        }
                        if (fallback == null) fallback = t;
                    }
                }

                if (fallback != null)
                {
                    _typeCache[simpleName] = fallback;
                    return fallback;
                }
                return null;
            }
        }

        /// <summary>按名字 + 参数个数找方法（这些目标方法名在本游戏里唯一，够用）。</summary>
        public static MethodInfo Method(Type type, string name, int paramCount)
        {
            if (type == null) return null;
            try
            {
                return type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                                       | BindingFlags.Static | BindingFlags.Instance)
                           .FirstOrDefault(m => m.Name == name
                                                && m.GetParameters().Length == paramCount);
            }
            catch
            {
                return null;
            }
        }

        private static IEnumerable<Assembly> SafeAssemblies()
        {
            Assembly[] arr;
            try { arr = AppDomain.CurrentDomain.GetAssemblies(); }
            catch { arr = Array.Empty<Assembly>(); }

            foreach (var a in arr) yield return a;

            // 兜底：显式尝试加载常见的 interop 程序集名
            foreach (var name in new[] { "HotUpdate", "Assembly-CSharp", "Il2Cppmscorlib" })
            {
                Assembly a = null;
                try { a = Assembly.Load(name); } catch { }
                if (a != null) yield return a;
            }
        }
    }
}
