using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

/// <summary>
/// The built game runs on Mono, which compiles each C# method the first time it runs: a 10-50 ms hitch, many times
/// over, the first minute of play (measured in a profiled build). This compiles all of the game's own code once at start-up,
/// behind the splash, so play is smooth. Built players only (the editor compiles differently).
/// </summary>
static class JitWarmup
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Run()
    {
#if !UNITY_EDITOR && ENABLE_MONO
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int count = 0;
        const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (System.Type type in typeof(JitWarmup).Assembly.GetTypes())
        {
            if (type.IsInterface || type.ContainsGenericParameters) continue;
            foreach (MethodInfo m in type.GetMethods(all))
            {
                if (m.IsAbstract || m.ContainsGenericParameters) continue;
                try { RuntimeHelpers.PrepareMethod(m.MethodHandle); m.MethodHandle.GetFunctionPointer(); count++; } catch { }   // the pointer forces Mono to compile it
            }
            foreach (ConstructorInfo c in type.GetConstructors(all))
            {
                try { RuntimeHelpers.PrepareMethod(c.MethodHandle); c.MethodHandle.GetFunctionPointer(); count++; } catch { }
            }
        }
        Debug.Log("JIT warm-up: " + count + " methods in " + clock.ElapsedMilliseconds + " ms");
#endif
    }
}
