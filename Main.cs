using System;
using System.Collections.Generic;
#if !BMM_TESTS
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using BetterModMenu.Patches;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using Logger = MegaCrit.Sts2.Core.Logging.Logger;
#endif

namespace BetterModMenu;

// Game entry point. Excluded from the pure test build (BMM_TESTS is defined only by the
// test project, which links this file for RelaunchArgsBuilder): see ProfileManager.cs.
#if !BMM_TESTS
[ModInitializer("Initialize")]
public static class Main
{
    public const string ModId = "BetterModMenu";
    public static Logger Logger { get; } = new(ModId, LogType.Generic);

    // Explicit ordered patch list (one PatchAll would stop at the first failure). Sibling branches add one line here.
    internal static readonly Type[] PatchTypes =
    [
        typeof(NModdingScreenPatch),
        typeof(NModMenuRowPatch),
        typeof(NModInfoContainerPatch),
        typeof(LaunchRecordPatch),
    ];

    // Critical: the _Ready chrome chain entry (Postfix_Ready -> ModdingScreenActionFlow.Ready). The rest only add to the vanilla page.
    private static readonly HashSet<Type> CriticalPatchTypes = new() { typeof(NModdingScreenPatch) };

    private static readonly List<string> _failedPatches = new();

    internal static IReadOnlyList<string> FailedPatches => _failedPatches;

    // True when a critical patch failed: the screen patch gates chrome build on this and shows the vanilla page.
    internal static bool PageDisabled { get; private set; }

    public static void Initialize()
    {
        Logger.Info("Initializing BetterModMenu...");
        try
        {
            Data.ProfileManager.LoadProfiles();
        }
        catch (Exception ex)
        {
            Logger.Error($"BetterModMenu could not load profiles, continuing with defaults: {ex}");
        }

        try
        {
            Data.ProfileManager.BuildManifestCache();
        }
        catch (Exception ex)
        {
            Logger.Error($"BetterModMenu could not build the manifest cache, continuing without it: {ex}");
        }

        try
        {
            Data.ProfileManager.NormalizePersistedStateAndSaveIfNeeded();
        }
        catch (Exception ex)
        {
            Logger.Error($"BetterModMenu could not normalize persisted state, continuing without it: {ex}");
        }

        try
        {
            Data.ProfileManager.BeginLaunchRecord();
        }
        catch (Exception ex)
        {
            Logger.Error($"BetterModMenu could not begin the launch record, continuing without it: {ex}");
        }

        var harmony = new Harmony(ModId);
        foreach (Type type in PatchTypes)
        {
            try
            {
                harmony.CreateClassProcessor(type).Patch();
            }
            catch (Exception ex)
            {
                _failedPatches.Add(type.Name);
                if (CriticalPatchTypes.Contains(type))
                    PageDisabled = true;
                Logger.Error($"BetterModMenu could not patch {type.Name}; this game version may need an update of the mod: {ex}");
            }
        }

        Logger.Info(PageDisabled
            ? "BetterModMenu initialized with its page disabled; the vanilla mod list is shown."
            : "BetterModMenu initialized successfully.");
    }
}

// Promotes this launch's pending record to last-working at the first main menu.
// NOTE (failsoft sibling): keep this as its own patch class in this file and register it
// alongside the other explicit patch list; Priority.First so a throwing menu _Ready can't skip it.
[HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
internal static class LaunchRecordPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static void Prefix()
    {
        try
        {
            Data.ProfileManager.LaunchRecordMenuReached();
            if (Data.ProfileManager.LaunchNotice != null)
            {
                Callable.From(() =>
                {
                    try { ModdingScreenDialogs.ShowLaunchNotice(); }
                    catch (Exception ex) { Main.Logger.Error($"Could not show the launch notice:\n{ex}"); }
                }).CallDeferred();
            }
        }
        catch (Exception ex) { Main.Logger.Error($"Could not settle the launch record:\n{ex}"); }
    }
}

// Restart in place: same arguments (window/renderer adjusted), then the game's quit path
// so settings save first. Never call from Initialize.
internal static class GameRelauncher
{
    public static bool Relaunch()
    {
        try
        {
            var size = DisplayServer.WindowGetSize();
            var position = DisplayServer.WindowGetPosition();
            var args = RelaunchArgsBuilder.Build(
                OS.GetCmdlineArgs(),
                System.Environment.GetCommandLineArgs(),
                MapWindowMode(DisplayServer.WindowGetMode()),
                size.X,
                size.Y,
                position.X,
                position.Y);
            Main.Logger.Info($"Relaunching with args: {string.Join(" ", args)}");
            OS.SetRestartOnExit(true, args);
            if (NGame.Instance is { } game)
                game.Quit();
            else
                ((SceneTree)Engine.GetMainLoop()).Quit();
            return true;
        }
        catch (Exception ex)
        {
            try { OS.SetRestartOnExit(false); } catch (Exception) { }
            Main.Logger.Error($"Could not relaunch:\n{ex}");
            return false;
        }
    }

    private static RelaunchWindowMode MapWindowMode(DisplayServer.WindowMode mode) => mode switch
    {
        DisplayServer.WindowMode.Fullscreen => RelaunchWindowMode.Fullscreen,
        DisplayServer.WindowMode.ExclusiveFullscreen => RelaunchWindowMode.ExclusiveFullscreen,
        DisplayServer.WindowMode.Maximized => RelaunchWindowMode.Maximized,
        DisplayServer.WindowMode.Minimized => RelaunchWindowMode.Minimized,
        DisplayServer.WindowMode.Windowed => RelaunchWindowMode.Windowed,
        _ => RelaunchWindowMode.Other,
    };
}
#endif

public enum RelaunchWindowMode { Windowed, Fullscreen, ExclusiveFullscreen, Maximized, Minimized, Other }

// Pure relaunch-argument builder (no Godot/game types) so tests can cover it.
public static class RelaunchArgsBuilder
{
    public static string[] Build(string[] given, string[] process, RelaunchWindowMode mode, int sizeX, int sizeY, int positionX, int positionY)
    {
        given ??= [];
        process ??= [];
        var args = new List<string>();
        for (int i = 0; i < given.Length; i++)
        {
            string token = given[i];
            if (token is "--fullscreen" or "-f" or "--maximized" or "-m" or "--windowed" or "-w")
                continue;
            if (token is "--resolution" or "--position" or "--rendering-driver" or "--rendering-method")
            {
                i++; // and its value, if any
                continue;
            }
            if (token.StartsWith("--resolution=", StringComparison.Ordinal)
                || token.StartsWith("--position=", StringComparison.Ordinal)
                || token.StartsWith("--rendering-driver=", StringComparison.Ordinal)
                || token.StartsWith("--rendering-method=", StringComparison.Ordinal))
                continue;
            // Steam invite: passed on, the new copy would rejoin that lobby.
            string key = token.TrimStart('-');
            if (key == "+connect_lobby")
            {
                if (i + 1 < given.Length && !given[i + 1].StartsWith("-", StringComparison.Ordinal) && !given[i + 1].StartsWith("+", StringComparison.Ordinal))
                    i++;
                continue;
            }
            if (key.StartsWith("+connect_lobby=", StringComparison.Ordinal))
                continue;
            args.Add(token);
        }

        // Renderer options OS.GetCmdlineArgs omits (the launch_*.bat scripts pass them):
        // recover from the process args, each at most once.
        foreach (string option in new[] { "--rendering-driver", "--rendering-method" })
        {
            if (args.Contains(option) || args.Any(a => a.StartsWith(option + "=", StringComparison.Ordinal)))
                continue;
            int at = Array.IndexOf(process, option);
            if (at >= 0 && at + 1 < process.Length && !process[at + 1].StartsWith("-", StringComparison.Ordinal))
                args.AddRange([option, process[at + 1]]);
            else if (process.FirstOrDefault(p => p.StartsWith(option + "=", StringComparison.Ordinal)) is { } inline)
                args.Add(inline);
        }

        switch (mode)
        {
            case RelaunchWindowMode.Fullscreen:
            case RelaunchWindowMode.ExclusiveFullscreen:
                args.Add("--fullscreen");
                break;
            case RelaunchWindowMode.Maximized:
                args.Add("--maximized");
                break;
            case RelaunchWindowMode.Windowed when sizeX > 0 && sizeY > 0:
                args.AddRange(["--windowed", "--resolution", $"{sizeX}x{sizeY}", "--position", $"{positionX},{positionY}"]);
                break;
        }
        return args.ToArray();
    }
}
