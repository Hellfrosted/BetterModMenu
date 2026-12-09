using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using BetterModMenu.Data;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;
using MegaCrit.Sts2.Core.Saves;

namespace BetterModMenu.Patches;

internal static class ModdingScreenListOps
{
    // The game's log event, by name and only with the handler it takes now: a changed
    // handler type leaves saves unchecked (fail-open) instead of breaking them.
    private static readonly EventInfo? LogCallbackEvent = ResolveLogCallbackEvent();

    public static bool TryMoveModOrder(string modId, int direction)
    {
        var options = SaveManager.Instance?.SettingsSave?.ModSettings;
        if (options == null)
            return false;

        var list = options.ModList;
        int index = list.FindIndex(mod => mod.Id == modId);
        if (index == -1)
            return false;

        var modIds = list.Select(mod => mod.Id ?? "").ToList();
        var assignedGroups = ModdingGroupStateOps.BuildAssignedGroupLookup(modIds);
        if (!ModOrderRules.TryBuildMove(modIds, assignedGroups, modId, direction, out var move))
            return false;

        var originalList = list.ToList();
        var movedItem = list[move.FromIndex];
        list.RemoveAt(move.FromIndex);
        list.Insert(move.InsertIndex, movedItem);

        try
        {
            if (SaveChecked() && ProfileManager.SaveInMemoryState())
                return true;
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to persist mod order change:\n{ex}");
        }

        list.Clear();
        list.AddRange(originalList);
        try
        {
            SaveChecked();
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to restore mod order after a persistence error:\n{ex}");
        }

        return false;
    }

    // Saves the game settings and checks the save landed: the game catches its own failure
    // and only logs "Failed to save settings", so that line is listened for around the call.
    // Returns false on that line or a throw; the caller rolls back. Without a usable log
    // handler the save goes unchecked (fail-open).
    public static bool SaveChecked()
    {
        var saveManager = SaveManager.Instance;
        if (saveManager == null)
            return false;

        string? failure = null;
        Action<LogLevel, string, int> watch = (level, text, _) =>
        {
            if (level >= LogLevel.Error && text.Contains("Failed to save settings"))
                failure ??= text.Split('\n')[0];
        };

        bool subscribed = false;
        try
        {
            LogCallbackEvent?.AddEventHandler(null, watch);
            subscribed = LogCallbackEvent != null;
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to watch for settings save failures:\n{ex}");
        }

        try
        {
            saveManager.SaveSettings();
        }
        catch (Exception ex)
        {
            failure ??= ex.Message;
        }
        finally
        {
            if (subscribed)
            {
                try
                {
                    LogCallbackEvent?.RemoveEventHandler(null, watch);
                }
                catch (Exception ex)
                {
                    ProfileManager.ModLogger.Error($"Failed to stop watching for settings save failures:\n{ex}");
                }
            }
        }

        return failure == null;
    }

    public static ModDependencyEvaluation EvaluateCurrentDependencies()
    {
        var saved = SaveManager.Instance?.SettingsSave?.ModSettings?.ModList
            ?? new List<SettingsSaveMod>();
        var (entries, _, _) = BuildCurrentEntries(saved);
        return ModDependencyRules.Evaluate(entries);
    }

    public static IReadOnlyList<string> GetFailedToLoadModIds()
    {
        var liveMods = ModManager.Mods ?? Array.Empty<Mod>();
        return CollectFailedModIds(liveMods);
    }

    // Enables every mod a loading mod needs (transitively) and reorders the saved list to
    // ModDependencyRules.Fixed. Snapshot/rollback like TryMoveModOrder; entries are matched
    // by (id, source), never by id alone. Only existing saved entries are switched: a needed
    // copy with no saved entry yet is already on by the game's default and is left alone.
    public static bool TryFixNow(Control? modRowContainer) =>
        TryApplyDependencyFix(modRowContainer, enableRequired: true, reorder: true);

    public static bool TryEnableRequiredMods(Control? modRowContainer) =>
        TryApplyDependencyFix(modRowContainer, enableRequired: true, reorder: false);

    private static bool TryApplyDependencyFix(Control? modRowContainer, bool enableRequired, bool reorder)
    {
        var options = SaveManager.Instance?.SettingsSave?.ModSettings;
        if (options?.ModList is not { } list)
            return false;

        var originalList = list.ToList();
        var originalEnabled = originalList.Select(entry => entry.IsEnabled).ToList();
        var originalDisabled = new HashSet<string>(ProfileManager.CurrentProfile.DisabledMods, StringComparer.Ordinal);
        bool changed = false;

        try
        {
            var (entries, savedIndexByEntry, _) = BuildCurrentEntries(originalList);
            var evaluation = ModDependencyRules.Evaluate(entries);

            if (enableRequired)
            {
                var neededKeys = new HashSet<(string Id, string Source)>();
                foreach (var needed in evaluation.NeededOff)
                    neededKeys.Add((needed.Id, needed.Source));

                if (neededKeys.Count > 0)
                {
                    foreach (var entry in list)
                    {
                        string id = entry.Id ?? "";
                        if (!string.IsNullOrWhiteSpace(id) &&
                            neededKeys.Contains((id, entry.Source.ToString())) &&
                            !entry.IsEnabled)
                        {
                            entry.IsEnabled = true;
                            changed = true;
                        }
                    }

                    var profile = ProfileManager.CurrentProfile;
                    foreach (var (id, _) in neededKeys)
                    {
                        if (profile.DisabledMods.Remove(id))
                            changed = true;
                    }
                }
            }

            if (reorder)
            {
                var savedIndexByReference = new Dictionary<ModDependencyEntryInput, int>(ReferenceEqualityComparer.Instance);
                for (int i = 0; i < entries.Count; i++)
                {
                    if (savedIndexByEntry[i] is int savedIndex)
                        savedIndexByReference[entries[i]] = savedIndex;
                }

                var newOrder = new List<SettingsSaveMod>(originalList.Count);
                var placed = new HashSet<int>();
                foreach (var fixedEntry in ModDependencyRules.Fixed(entries))
                {
                    if (savedIndexByReference.TryGetValue(fixedEntry, out int savedIndex) && placed.Add(savedIndex))
                        newOrder.Add(originalList[savedIndex]);
                }

                for (int i = 0; i < originalList.Count; i++)
                {
                    if (placed.Add(i))
                        newOrder.Add(originalList[i]);
                }

                for (int i = 0; i < newOrder.Count && i < list.Count; i++)
                {
                    if (!ReferenceEquals(newOrder[i], list[i]))
                    {
                        changed = true;
                        break;
                    }
                }

                list.Clear();
                list.AddRange(newOrder);
            }

            if (!changed)
                return true;

            if (!SaveChecked())
                throw new InvalidOperationException("Failed to save settings.");
            ProfileManager.SnapshotIntoProfile(ProfileManager.CurrentProfile);
            if (!ProfileManager.SaveInMemoryState())
                throw new InvalidOperationException(ProfileManager.LastPersistenceError ?? "Failed to save profiles.");
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to apply dependency fix:\n{ex}");
            RollbackDependencyFix(list, originalList, originalEnabled, originalDisabled);
            return false;
        }

        SyncTickboxesAfterDependencyFix(modRowContainer);
        return true;
    }

    private static void RollbackDependencyFix(
        List<SettingsSaveMod> list,
        List<SettingsSaveMod> originalList,
        List<bool> originalEnabled,
        HashSet<string> originalDisabled)
    {
        list.Clear();
        list.AddRange(originalList);
        for (int i = 0; i < originalList.Count; i++)
            originalList[i].IsEnabled = originalEnabled[i];

        var profile = ProfileManager.CurrentProfile;
        profile.DisabledMods.Clear();
        profile.DisabledMods.UnionWith(originalDisabled);
        ProfileManager.SnapshotIntoProfile(profile);

        try
        {
            ProfileManager.SaveInMemoryState();
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to restore profiles after a dependency fix error:\n{ex}");
        }

        try
        {
            SaveChecked();
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to restore settings after a dependency fix error:\n{ex}");
        }
    }

    private static void SyncTickboxesAfterDependencyFix(Control? modRowContainer)
    {
        if (modRowContainer == null || !GodotObject.IsInstanceValid(modRowContainer))
            return;

        try
        {
            var screen = ModdingScreenNodeOps.FindOwningScreen(modRowContainer);
            if (screen != null)
            {
                using var suppression = new ModdingScreenSuppressionScope(screen);
                ModdingScreenProfileOps.SyncTickboxesForProfile(modRowContainer, ProfileManager.CurrentProfile);
            }
            else
            {
                ModdingScreenProfileOps.SyncTickboxesForProfile(modRowContainer, ProfileManager.CurrentProfile);
            }
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to sync tickboxes after a dependency fix:\n{ex}");
        }
    }

    // One engine entry per saved entry (joined with the first live copy of its id+source for
    // version/deps), then live copies with no saved entry appended. A key is off when any of
    // its saved entries is off; a key with no saved entry is on, as the game defaults it.
    private static (List<ModDependencyEntryInput> Entries, List<int?> SavedIndexByEntry, List<string> FailedModIds) BuildCurrentEntries(
        IReadOnlyList<SettingsSaveMod> saved)
    {
        var liveMods = ModManager.Mods ?? Array.Empty<Mod>();
        var failedModIds = CollectFailedModIds(liveMods);

        var firstLiveByKey = new Dictionary<(string Id, string Source), Mod>();
        foreach (var mod in liveMods)
        {
            string id = mod.manifest?.id ?? "";
            if (!string.IsNullOrWhiteSpace(id))
                firstLiveByKey.TryAdd(KeyOf(mod), mod);
        }

        var offKeys = new HashSet<(string Id, string Source)>();
        foreach (var entry in saved)
        {
            if (!entry.IsEnabled)
                offKeys.Add((entry.Id ?? "", entry.Source.ToString()));
        }

        var entries = new List<ModDependencyEntryInput>();
        var savedIndexByEntry = new List<int?>();
        var usedLive = new HashSet<Mod>(ReferenceEqualityComparer.Instance);

        for (int i = 0; i < saved.Count; i++)
        {
            var savedEntry = saved[i];
            string id = savedEntry.Id ?? "";
            string source = savedEntry.Source.ToString();
            Mod? live = null;
            if (!string.IsNullOrWhiteSpace(id) &&
                firstLiveByKey.TryGetValue((id, source), out var found))
            {
                live = found;
                usedLive.Add(found);
            }

            bool enabled = string.IsNullOrWhiteSpace(id)
                ? savedEntry.IsEnabled
                : !offKeys.Contains((id, source));
            entries.Add(new ModDependencyEntryInput(id, source, enabled, live?.manifest?.version ?? "", DependenciesOf(live), i));
            savedIndexByEntry.Add(i);
        }

        int nextOrder = saved.Count;
        foreach (var mod in liveMods)
        {
            if (usedLive.Contains(mod))
                continue;

            string id = mod.manifest?.id ?? "";
            if (string.IsNullOrWhiteSpace(id))
                continue;

            var key = KeyOf(mod);
            entries.Add(new ModDependencyEntryInput(id, key.Source, !offKeys.Contains(key), mod.manifest?.version ?? "", DependenciesOf(mod), nextOrder++));
            savedIndexByEntry.Add(null);
        }

        return (entries, savedIndexByEntry, failedModIds);
    }

    private static (string Id, string Source) KeyOf(Mod mod) =>
        (mod.manifest?.id ?? "", mod.modSource.ToString());

    private static IReadOnlyList<ModDependencyRequirementInput> DependenciesOf(Mod? mod) =>
        mod?.manifest?.dependencies
            ?.Select(dependency => new ModDependencyRequirementInput(dependency.id ?? "", dependency.minVersion))
            .ToArray()
        ?? Array.Empty<ModDependencyRequirementInput>();

    private static List<string> CollectFailedModIds(IReadOnlyList<Mod> liveMods)
    {
        var failed = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in liveMods)
        {
            string id = mod.manifest?.id ?? "";
            if (mod.state == ModLoadState.Failed && !string.IsNullOrWhiteSpace(id) && seen.Add(id))
                failed.Add(id);
        }

        return failed;
    }

    private static EventInfo? ResolveLogCallbackEvent()
    {
        try
        {
            var logCallback = typeof(Log).GetEvent("LogCallback");
            return logCallback != null && logCallback.EventHandlerType == typeof(Action<LogLevel, string, int>)
                ? logCallback
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static bool ApplyToggleAllInGroup(Control modRowContainer, string groupName, bool isToggled)
    {
        var profile = ProfileManager.CurrentProfile;
        var options = SaveManager.Instance?.SettingsSave?.ModSettings;
        if (options == null)
            return false;

        var assignedGroups = ModdingGroupStateOps.BuildAssignedGroupLookup(
            modRowContainer.GetChildren()
                .OfType<NModMenuRow>()
                .Select(row => row.Mod?.manifest?.id ?? ""));
        var settingsById = options.ModList
            .Where(mod => !string.IsNullOrWhiteSpace(mod.Id))
            .GroupBy(mod => mod.Id!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        bool changed = false;
        foreach (Node child in modRowContainer.GetChildren())
        {
            if (child is not NModMenuRow row || row.Mod?.manifest == null)
                continue;

            string modId = row.Mod.manifest.id ?? "";
            if (string.IsNullOrEmpty(modId) ||
                !assignedGroups.TryGetValue(modId, out string? assignedGroup) ||
                assignedGroup == null ||
                assignedGroup != groupName)
                continue;

            if (settingsById.TryGetValue(modId, out var settingsMod))
            {
                settingsMod.IsEnabled = isToggled;
                if (isToggled)
                    profile.DisabledMods.Remove(modId);
                else
                    profile.DisabledMods.Add(modId);
                changed = true;
            }

            var tickbox = row.GetNodeOrNull<NTickbox>(ModdingScreenConstants.TickboxPath);
            if (tickbox == null)
                continue;

            try
            {
                tickbox.IsTicked = isToggled;
            }
            catch (System.Exception ex)
            {
                ProfileManager.ModLogger.Error($"Failed to toggle tickbox:\n{ex}");
            }
        }

        if (changed)
            ProfileManager.SnapshotIntoProfile(profile);

        return changed;
    }

    // Bulk toggle for an explicit id set (multi-select). Tickbox sets run under
    // TickboxSuppressionDepth so per-row handlers do not re-fire. When persist is
    // requested a failed save rolls settings/profile/tickboxes back to the snapshot.
    public static bool ApplyToggleToMods(Control modRowContainer, IEnumerable<string> modIds, bool isToggled, bool persist = true)
    {
        var profile = ProfileManager.CurrentProfile;
        var options = SaveManager.Instance?.SettingsSave?.ModSettings;
        if (options == null || modRowContainer == null)
            return false;

        var wanted = new HashSet<string>(
            (modIds ?? Array.Empty<string>()).Where(id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0)
            return false;

        var settingsById = options.ModList
            .Where(mod => !string.IsNullOrWhiteSpace(mod.Id))
            .GroupBy(mod => mod.Id!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var rowsById = new Dictionary<string, NModMenuRow>(StringComparer.OrdinalIgnoreCase);
        foreach (Node child in modRowContainer.GetChildren())
        {
            if (child is not NModMenuRow row || row.Mod?.manifest == null)
                continue;

            string modId = row.Mod.manifest.id ?? "";
            if (!string.IsNullOrEmpty(modId) && wanted.Contains(modId) && !rowsById.ContainsKey(modId))
                rowsById[modId] = row;
        }

        var snapshot = new List<ToggleSnapshot>();
        foreach (string modId in wanted)
        {
            rowsById.TryGetValue(modId, out var row);
            NTicketbox? tickbox = row == null ? null : row.GetNodeOrNull<NTicketbox>(ModdingScreenConstants.TickboxPath);
            bool wasTicked = false;
            if (tickbox != null)
            {
                try { wasTicked = tickbox.IsTicked; }
                catch (Exception ex) { ProfileManager.ModLogger.Error($"Failed to read tickbox state:\n{ex}"); }
            }

            snapshot.Add(new ToggleSnapshot(
                modId,
                settingsById.TryGetValue(modId, out var settingsMod) && settingsMod.IsEnabled,
                profile.DisabledMods.Contains(modId),
                wasTicked));
        }

        bool changed = snapshot.Any(entry => settingsById.ContainsKey(entry.ModId));
        if (!changed)
            return false;

        var screen = ModdingScreenNodeOps.FindOwningScreen(modRowContainer);
        var session = screen == null ? null : ModdingScreenContext.GetSession(screen);
        if (session != null)
            session.TickboxSuppressionDepth++;

        try
        {
            foreach (ToggleSnapshot entry in snapshot)
            {
                if (settingsById.TryGetValue(entry.ModId, out var settingsMod))
                {
                    settingsMod.IsEnabled = isToggled;
                    if (isToggled)
                        profile.DisabledMods.Remove(entry.ModId);
                    else
                        profile.DisabledMods.Add(entry.ModId);
                }

                if (!rowsById.TryGetValue(entry.ModId, out var row))
                    continue;

                var tickbox = row.GetNodeOrNull<NTicketbox>(ModdingScreenConstants.TickboxPath);
                if (tickbox == null)
                    continue;

                try { tickbox.IsTicked = isToggled; }
                catch (Exception ex) { ProfileManager.ModLogger.Error($"Failed to toggle tickbox:\n{ex}"); }
            }
        }
        finally
        {
            if (session != null && session.TickboxSuppressionDepth > 0)
                session.TickboxSuppressionDepth--;
        }

        if (!persist)
            return true;

        bool saved;
        try
        {
            ProfileManager.SnapshotIntoProfile(profile);
            SaveManager.Instance?.SaveSettings();
            saved = ProfileManager.SaveInMemoryState();
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to persist bulk toggle:\n{ex}");
            saved = false;
        }

        if (saved)
            return true;

        if (session != null)
            session.TickboxSuppressionDepth++;

        try
        {
            foreach (ToggleSnapshot entry in snapshot)
            {
                if (settingsById.TryGetValue(entry.ModId, out var settingsMod))
                    settingsMod.IsEnabled = entry.WasEnabled;

                if (entry.WasDisabled)
                    profile.DisabledMods.Add(entry.ModId);
                else
                    profile.DisabledMods.Remove(entry.ModId);

                if (!rowsById.TryGetValue(entry.ModId, out var row))
                    continue;

                var tickbox = row.GetNodeOrNull<NTicketbox>(ModdingScreenConstants.TickboxPath);
                if (tickbox == null)
                    continue;

                try { tickbox.IsTicked = entry.WasTicked; }
                catch (Exception ex) { ProfileManager.ModLogger.Error($"Failed to restore tickbox:\n{ex}"); }
            }
        }
        finally
        {
            if (session != null && session.TickboxSuppressionDepth > 0)
                session.TickboxSuppressionDepth--;
        }

        ProfileManager.SnapshotIntoProfile(profile);

        try { SaveManager.Instance?.SaveSettings(); }
        catch (Exception ex) { ProfileManager.ModLogger.Error($"Failed to restore mod settings after bulk toggle rollback:\n{ex}"); }

        return false;
    }

    public static bool TryAssignGroupToMods(IEnumerable<string> modIds, string groupName)
    {
        var ids = (modIds ?? Array.Empty<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (ids.Count == 0)
            return false;

        var previousGroups = new Dictionary<string, string>(ProfileManager.ModGroups, StringComparer.Ordinal);
        foreach (string modId in ids)
        {
            if (ModdingGroupStateOps.TryAssignGroup(modId, groupName))
                continue;

            ProfileManager.ModGroups.Clear();
            foreach ((string key, string value) in previousGroups)
                ProfileManager.ModGroups[key] = value;
            ProfileManager.SaveInMemoryState();
            return false;
        }

        return true;
    }

    private sealed record ToggleSnapshot(string ModId, bool WasEnabled, bool WasDisabled, bool WasTicked);
}
