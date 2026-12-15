//Created for Patchsu. Not affiliated with ppy Pty Ltd

#nullable disable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using osu.Framework.Bindables;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Configuration
{
    internal static class ModSettingBindableBinder
    {
        private static readonly ConcurrentDictionary<Type, Func<IBindable, Action, IUnbindable>> binder_cache = new ConcurrentDictionary<Type, Func<IBindable, Action, IUnbindable>>();

        private static readonly MethodInfo bind_generic_method = typeof(ModSettingBindableBinder).GetMethod(nameof(bindTyped), BindingFlags.Static | BindingFlags.NonPublic);

        public static void BindAll(IEnumerable<Mod> mods, Func<Mod, Action> onChangedFactory, List<IUnbindable> boundCopies)
        {
            foreach (var mod in mods)
            {
                Action onChanged = onChangedFactory(mod);

                // Patchsu: watch the mod's setting bindables directly instead of instantiating throwaway SettingsItem drawables.
                foreach (var setting in mod.SettingsBindables)
                {
                    if (tryBindFast(setting, onChanged, out var copy))
                    {
                        boundCopies.Add(copy);
                        continue;
                    }

                    var binder = binder_cache.GetOrAdd(setting.GetType(), createBinder);
                    if (binder != null)
                        boundCopies.Add(binder(setting, onChanged));
                }
            }
        }

        private static bool tryBindFast(IBindable setting, Action onChanged, out IUnbindable copy)
        {
            switch (setting)
            {
                case IBindable<bool> b:
                    copy = bindTyped(b, onChanged);
                    return true;

                case IBindable<int> i:
                    copy = bindTyped(i, onChanged);
                    return true;

                case IBindable<int?> ni:
                    copy = bindTyped(ni, onChanged);
                    return true;

                case IBindable<float> f:
                    copy = bindTyped(f, onChanged);
                    return true;

                case IBindable<float?> nf:
                    copy = bindTyped(nf, onChanged);
                    return true;

                case IBindable<double> d:
                    copy = bindTyped(d, onChanged);
                    return true;

                case IBindable<double?> nd:
                    copy = bindTyped(nd, onChanged);
                    return true;

                case IBindable<string> s:
                    copy = bindTyped(s, onChanged);
                    return true;

                default:
                    copy = null;
                    return false;
            }
        }

        private static Func<IBindable, Action, IUnbindable> createBinder(Type bindableType)
        {
            foreach (var iface in bindableType.GetInterfaces())
            {
                if (iface.IsGenericType && iface.GetGenericTypeDefinition() == typeof(IBindable<>))
                {
                    var valueType = iface.GetGenericArguments()[0];
                    var method = bind_generic_method.MakeGenericMethod(valueType);
                    return (setting, onChanged) => (IUnbindable)method.Invoke(null, new object[] { setting, onChanged });
                }
            }

            return null;
        }

        private static IUnbindable bindTyped<T>(IBindable<T> setting, Action onChanged)
        {
            var copy = setting.GetBoundCopy();
            copy.ValueChanged += _ => onChanged();
            return copy;
        }
    }
}
