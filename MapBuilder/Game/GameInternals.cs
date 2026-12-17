using System;
using System.Runtime.InteropServices;
using HarmonyLib;

using static MapBuilder.PlaytestGameBindings;

namespace MapBuilder;

/// <summary>
/// Keeps platform checks, Harmony patches, and access to game internals behind the plugin's
/// editor and playtest lifecycle.
/// </summary>
internal static class GameInternals
{
    private static Action<int?>? beforeLoad;
    internal static bool HasEditorFocus(bool unityFocused) => unityFocused &&
        (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || WindowsForeground.IsCurrentProcess());

    private static class WindowsForeground
    {
        private static readonly uint ProcessId;

        // An explicit initializer keeps the native call behind the Windows check.
        static WindowsForeground() => ProcessId = GetCurrentProcessId();

        internal static bool IsCurrentProcess()
        {
            // Unity can retain its focus flag while Windows switches foreground windows.
            IntPtr window = GetForegroundWindow();
            return window != IntPtr.Zero && GetWindowThreadProcessId(window, out uint owner) != 0 && owner == ProcessId;
        }

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    }

    /// <summary>
    /// Invoke teardown before the game starts loading. The callback receives the scene index
    /// for a direct scene load or <see langword="null"/> for a saved-game load.
    /// </summary>
    internal static void HookSceneTransitions(Harmony harmony, Action<int?> callback)
    {
        beforeLoad = callback;
        harmony.Patch(RequiredMethod(typeof(SceneLoader), nameof(SceneLoader.LoadScene), typeof(int)),
            new HarmonyMethod(typeof(GameInternals), nameof(BeforeLoadScene)));
        harmony.Patch(RequiredMethod(typeof(SceneLoader), nameof(SceneLoader.LoadGame), typeof(string)),
            new HarmonyMethod(typeof(GameInternals), nameof(BeforeLoadGame)));
    }

    internal static void ClearSceneTransitionHook() => beforeLoad = null;

    [HarmonyPriority(Priority.Last)]
    private static void BeforeLoadScene(int __0, bool __runOriginal)
    {
        if (__runOriginal) beforeLoad?.Invoke(__0);
    }

    [HarmonyPriority(Priority.Last)]
    private static void BeforeLoadGame(bool __runOriginal)
    {
        if (__runOriginal) beforeLoad?.Invoke(null);
    }
}
