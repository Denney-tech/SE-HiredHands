using System;
using System.Reflection;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Sets the loaded server plugin's config (Shared.Plugin.Common.Config) by property name. The plugin is loaded by
    /// Magnetar, not referenced by the scenarios, so this goes through reflection; the plugin reads its config on
    /// every pass, so a change applies at once.
    /// </summary>
    public static class PluginSettings
    {
        public static bool Set(string property, object value)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "HiredHandsPlugin")
                    continue;
                var common = assembly.GetType("Shared.Plugin.Common");
                var config = common?.GetProperty("Config", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var setting = config?.GetType().GetProperty(property);
                if (setting == null)
                    return false;
                setting.SetValue(config, value);
                return true;
            }

            return false;
        }

        /// <summary>Calls a public static method of a plugin type; its result, or null when it isn't there.</summary>
        public static object Call(string typeName, string method)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "HiredHandsPlugin")
                    continue;
                var m = assembly.GetType(typeName)?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
                return m?.Invoke(null, null);
            }

            return null;
        }

        /// <summary>Calls a static method of a plugin type (public or internal) with arguments; its result, or null when
        /// it isn't there.</summary>
        public static object CallWith(string typeName, string method, params object[] args)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "HiredHandsPlugin")
                    continue;
                foreach (var m in assembly.GetType(typeName)?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) ?? new MethodInfo[0])
                {
                    if (m.Name == method && m.GetParameters().Length == args.Length)
                        return m.Invoke(null, args);
                }

                return null;
            }

            return null;
        }

        /// <summary>A static property of a plugin type (public or internal), or null.</summary>
        public static object Get(string typeName, string property)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "HiredHandsPlugin")
                    continue;
                return assembly.GetType(typeName)?.GetProperty(property, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            }

            return null;
        }
    }
}
