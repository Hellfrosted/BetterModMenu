using System;
using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using BetterModMenu.Patches;

namespace BetterModMenu;

[MegaCrit.Sts2.Core.Modding.ModInitializer("Initialize")]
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
