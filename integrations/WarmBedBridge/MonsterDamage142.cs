using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Runtime;
using TaskbarHero;
using TaskbarHero.Data;
using UnityEngine;

namespace TbhHelper
{
    // WarmBed 0.9.24 only observes the old by-value signature. In 1.4.2 the
    // first argument is an in-struct. HarmonySupport 1.5.3 cannot marshal that
    // shape. Use the loader's typed callback for this exact combination only.
    internal static class MonsterDamage142
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void Receive(IntPtr monster, IntPtr damage, byte flag, IntPtr method);

        private static readonly Receive Observer = OnReceive;
        private static Receive original;
        private static INativeDetour subscription;
        private static ManualLogSource log;
        private static PropertyInfo heroClass;
        private static bool reportedError;
        private static int samples;

        internal static unsafe void Install(ManualLogSource logger)
        {
            if (subscription != null || !OperatingSystem.IsWindows() || IntPtr.Size != 8 ||
                File.ReadAllText(Path.Combine(Paths.GameRootPath, "Version.txt")).Trim() != "1.4.2" ||
                typeof(TbhDpsMeter.DpsTracker).Module.ModuleVersionId != new Guid("71686f78-cd07-49bb-aa84-0ba166d003ea"))
                return;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            MethodInfo target = null;
            foreach (var method in typeof(Monster).GetMethods(flags | BindingFlags.DeclaredOnly)) {
                if (!method.IsVirtual || method.IsGenericMethod || method.ReturnType != typeof(void)) continue;
                var args = method.GetParameters();
                if (args.Length != 2 || args[1].ParameterType != typeof(bool)) continue;
                if (args[0].ParameterType == typeof(DamageInfo)) return; // The meter handles this itself.
                if (args[0].ParameterType != typeof(DamageInfo).MakeByRefType() || !args[0].IsIn || args[0].IsOut) continue;
                if (target != null) throw new AmbiguousMatchException();
                target = method;
            }
            if (target == null) throw new MissingMethodException();
            var cache = typeof(Hero).GetProperty("cache", flags);
            foreach (var property in cache.PropertyType.GetProperties(flags)) {
                if (property.PropertyType != typeof(EEquipClassType) || !property.CanRead || property.GetIndexParameters().Length != 0) continue;
                if (heroClass != null) throw new AmbiguousMatchException();
                heroClass = property;
            }
            if (heroClass == null) throw new MissingMemberException();
            var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(target);
            var info = (IntPtr)field.GetValue(null);
            if (info == IntPtr.Zero) throw new MissingMethodException();
            IntPtr entry = UnityVersionHandler.Wrap((Il2CppMethodInfo*)info).MethodPointer;
            if (entry == IntPtr.Zero) throw new MissingMethodException();
            log = logger;
            subscription = INativeDetour.CreateAndApply<Receive>(entry, Observer, out original);
            logger.LogInfo("DPS adapter ready: 1.4.2");
        }

        private static void OnReceive(IntPtr monster, IntPtr damage, byte flag, IntPtr method)
        {
            original(monster, damage, flag, method);
            if (damage == IntPtr.Zero) return;
            try {
                // Only read the boxed copy. Do not retain the game's temporary argument.
                var box = IL2CPP.il2cpp_value_box(Il2CppClassPointerStore<DamageInfo>.NativeClassPtr, damage);
                if (box == IntPtr.Zero) return;
                var hit = new DamageInfo(box);
                var attacker = hit.Attacker;
                if (attacker == null || !attacker.b_isHero) return;
                var hero = attacker.TryCast<Hero>();
                if (hero == null || hero.cache == null) return;
                int id = (int)(EEquipClassType)heroClass.GetValue(hero.cache);
                float amount = hit.ReceivedDamage;
                if (samples++ < 3)
                    log.LogInfo("DPS event: class=" + id + " result=" + hit.ReceiveResult + " received=" + amount);
                int key = DamagePolicy.HeroKey(id, hit.ReceiveResult == EDamageReceive.Landed, amount);
                if (key != 0) TbhDpsMeter.Plugin.Tracker?.Record(amount, hit.IsCritical, 0, Time.time, key);
            } catch (Exception error) {
                if (reportedError) return;
                reportedError = true;
                log.LogWarning("DPS event unavailable: " + error.GetType().Name);
            }
        }
    }
}
