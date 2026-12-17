// PatchCheck: applies every GordianQoL feature to a game version outside the game, so a build
// can be checked against several game versions (GOG 1.3.7, Steam 1.4.3...) without playing.
//
//   mono PatchCheck.exe <GordianQoL.dll> <scratch dir>
//
// Run it with MONO_PATH set to the game's own DLLs (without its mscorlib/System*: those are
// Unity's Windows builds and break plain Mono) plus BepInEx/core; build.sh check does this.
// It runs the same startup check the plugin does (every game member each feature uses must
// exist) and then really patches each target, transpilers included, which fail loudly when
// the code they look for isn't there. Exit code = number of features that failed.
// It can't run the game: Unity's engine calls aren't available outside it.
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

internal static class PatchCheck
{
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: PatchCheck.exe <GordianQoL.dll> <scratch dir>");
            return 100;
        }
        // BepInEx's paths are normally set by its loader; point them somewhere harmless.
        foreach (string name in new[] { "BepInExConfigPath", "ConfigPath", "PluginPath", "BepInExRootPath", "GameRootPath" })
        {
            PropertyInfo p = typeof(BepInEx.Paths).GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null) try { p.SetValue(null, args[1]); } catch (Exception) { }
        }

        Assembly mod = Assembly.LoadFrom(args[0]);
        Type[] types = mod.GetTypes();
        MethodInfo check = types.First(t => t.Name == "Plugin")
            .GetMethod("CheckGameReferences", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        int ok = 0, bad = 0;
        foreach (Type t in types.OrderBy(x => x.Name))
        {
            MethodInfo apply = t.GetMethod("Apply", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                                           null, new[] { typeof(Harmony) }, null);
            if (apply == null) continue;
            var harmony = new Harmony("patchcheck." + t.Name);
            try
            {
                check.Invoke(null, new object[] { t });
                apply.Invoke(null, new object[] { harmony });
                Console.WriteLine("OK   " + t.Name + " (" + harmony.GetPatchedMethods().Count() + " game methods patched)");
                ok++;
            }
            catch (Exception e)
            {
                while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
                Console.WriteLine("FAIL " + t.Name + ": " + e.GetType().Name + ": " + e.Message);
                bad++;
            }
            finally
            {
                try { harmony.UnpatchSelf(); } catch (Exception) { }
            }
        }
        Console.WriteLine(bad == 0 ? "ALL OK (" + ok + " features)" : bad + " FAILED, " + ok + " ok");
        return bad;
    }
}
