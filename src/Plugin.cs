// DuneBots v0.3 — «прокачані» боти для копії Dune: Imperium (D:\DuneMod), без Harmony-перехоплень.
// Історія: v0.1 (Harmony на 432 геттери) валив гру на Unity 6000.3 (Il2CppInterop #283);
//          v0.2 — штатний TrySetFrom(json) гра відхиляє.
// v0.3: власний клас ваг BoostedConstants : AIConstantsRef (437 перевизначень = «Складно» × множники),
//       вбудовується через ClassInjector і призначається рівню «Легко» штатним SetInstance(рівень, ваги).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using WormConst = worm.canis.ai.AIConstants;
using WormRef = worm.canis.ai.AIConstantsRef;

namespace DuneBots
{
    public static class Values
    {
        public static Dictionary<string, double> Boosted = new();
        public static long Reads;
        public static double Get(string name)
        {
            Interlocked.Increment(ref Reads);
            return Boosted.TryGetValue(name, out var v) ? v : 0.0;
        }
    }

    [BepInPlugin("ua.darvin.dunebots", "DuneBots", "0.4.0")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource L;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<int> BoostLevel;
        static readonly (string prefix, string key, double val)[] Defaults =
        {
            ("SolariValue", "solari", 0.5), ("WaterValue", "water", 0.5), ("IntrigueValue", "intrigue", 1.5),
            ("ResearchValue", "research", 2.5), ("Dreadnought", "dreadnought", 0.5),
            ("InfluenceValue", "influence", 1.5), ("RecallAgentValue", "recall", 2.5),
        };
        static readonly List<(string prefix, ConfigEntry<double> m)> Rules = new();
        static BoostedConstants _boosted;
        static bool _registered;

        public override void Load()
        {
            L = Log;
            Enabled = Config.Bind("General", "Enabled", true, "Увімкнути прокачаних ботів");
            BoostLevel = Config.Bind("General", "BoostLevel", 0, "Рівень у меню, що стає «Прокачаним»: 0 = Легко, 1 = Нормально");
            foreach (var d in Defaults)
                Rules.Add((d.prefix, Config.Bind("Multipliers", d.key, d.val, $"Множник для ваг {d.prefix}*")));
            if (!Enabled.Value) { L.LogInfo("DuneBots вимкнено в конфігу"); return; }
            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<BoostedConstants>();
                _registered = true;
                L.LogInfo("DuneBots 0.3: клас прокачаних ваг вбудовано в гру");
            }
            catch (Exception e) { L.LogError("DuneBots: не вдалось вбудувати клас ваг: " + e); return; }
            new Thread(Worker) { IsBackground = true, Name = "DuneBots" }.Start();
        }

        static double ReadViaIl2Cpp(Il2CppSystem.Object obj, string fieldName)
        {
            // Виклик геттера через віртуальну таблицю il2cpp — так само, як його викликає ШІ гри
            var f = typeof(WormRef).GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Static);
            var mi = (IntPtr)f.GetValue(null);
            var virt = IL2CPP.il2cpp_object_get_virtual_method(obj.Pointer, mi);
            IntPtr exc = IntPtr.Zero;
            unsafe
            {
                var ret = IL2CPP.il2cpp_runtime_invoke(virt, obj.Pointer, (void**)IntPtr.Zero, ref exc);
                if (exc != IntPtr.Zero || ret == IntPtr.Zero) return double.NaN;
                return *(double*)IL2CPP.il2cpp_object_unbox(ret);
            }
        }

        static void Worker()
        {
            try
            {
                IL2CPP.il2cpp_thread_attach(IL2CPP.il2cpp_domain_get());
                L.LogInfo("DuneBots: чекаю на партію з ботами (ваги завантажуються на старті партії)");
                WormRef hard = null;
                while (hard == null)
                {
                    try { hard = WormConst.HardAIConstantsRef; } catch { }
                    if (hard == null) Thread.Sleep(1000);
                }
                var props = typeof(WormRef).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .Where(p => p.GetMethod != null && (p.PropertyType == typeof(double) || p.PropertyType == typeof(int))).ToList();
                // Точні значення за назвами (підбір у пісочниці): BepInEx/config/dunebots_overrides.json
                var exact = new Dictionary<string, double>();
                var ovPath = System.IO.Path.Combine(Paths.ConfigPath, "dunebots_overrides.json");
                if (System.IO.File.Exists(ovPath))
                {
                    var txt = System.IO.File.ReadAllText(ovPath);
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                                 txt, "\"([A-Za-z0-9_]+)\"\\s*:\\s*(-?[0-9.eE+-]+)"))
                        exact[m.Groups[1].Value] = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    L.LogInfo($"DuneBots: точних ваг з файлу: {exact.Count}");
                }
                var b = new Dictionary<string, double>();
                int fromFile = 0;
                foreach (var p in props)
                {
                    var o = p.GetValue(hard);
                    double v = o is int i ? i : (double)o;
                    if (exact.TryGetValue(p.Name, out var ev)) { v = ev; fromFile++; }
                    else foreach (var r in Rules) if (p.Name.StartsWith(r.prefix)) { v *= r.m.Value; break; }
                    b[p.Name] = v;
                }
                L.LogInfo($"DuneBots: з файлу підбору взято {fromFile} ваг, решта — «Складно» × множники конфігу");
                Values.Boosted = b;
                _boosted = new BoostedConstants();
                double probe = ReadViaIl2Cpp(_boosted, "NativeMethodInfoPtr_get_SolariValueEarly_Public_Virtual_New_get_Double_0");
                L.LogInfo($"DuneBots: прокачані ваги готові ({b.Count}); перевірка через гру: SolariValueEarly = {probe} " +
                          $"(«Складно» {hard.SolariValueEarly}, очікую {b["SolariValueEarly"]})");
                Interlocked.Exchange(ref Values.Reads, 0); // далі рахуємо лише звернення самої гри
                int level = BoostLevel.Value, applied = 0;
                while (true)
                {
                    WormRef cur = null;
                    try { cur = level == 0 ? WormConst.EasyAIConstantsRef : WormConst.MediumAIConstantsRef; } catch { }
                    // Призначаємо прокачані ваги рівню (гра бере їх звідси — перевірено лічильником звернень)
                    if (applied == 0 || applied % 10 == 0) WormConst.SetInstance(level, _boosted);
                    if (applied == 0) L.LogInfo($"DuneBots: рівень {level} → прокачані ваги");
                    applied++;
                    Thread.Sleep(1000);
                    long r2 = Interlocked.Read(ref Values.Reads);
                    if (r2 > 0 && !_reported) { _reported = true; L.LogInfo("DuneBots: прокачаний бот думає — гра читає нові ваги"); }
                    if (r2 >= _nextReport) { L.LogInfo($"DuneBots: звернень гри до прокачаних ваг: {r2}"); _nextReport *= 10; }
                }
            }
            catch (Exception e) { L.LogError("DuneBots: " + e); }
        }
        static bool _reported;
        static long _nextReport = 1000;
    }
}
