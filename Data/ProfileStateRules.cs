using System;
using System.Collections.Generic;
using System.Linq;

namespace BetterModMenu.Data;

public static class ProfileStateRules
{
    public static bool NormalizeGroups(
        IReadOnlyCollection<string> customGroups,
        Dictionary<string, string> modGroups,
        HashSet<string> collapsedGroups,
        IEnumerable<string> installedModIds,
        string unassignedGroupName)
    {
        var installedMods = new HashSet<string>(
            installedModIds.Where(id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.Ordinal);
        var validGroups = new HashSet<string>(customGroups, StringComparer.Ordinal);
        bool changed = false;

        foreach (var modId in modGroups.Keys.ToList())
        {
            if (!installedMods.Contains(modId) ||
                !modGroups.TryGetValue(modId, out string? groupName) ||
                string.IsNullOrWhiteSpace(groupName) ||
                !validGroups.Contains(groupName))
            {
                modGroups.Remove(modId);
                changed = true;
            }
        }

        if (collapsedGroups.Remove(unassignedGroupName))
            changed = true;

        foreach (var collapsedGroup in collapsedGroups.ToList())
        {
            if (!validGroups.Contains(collapsedGroup))
            {
                collapsedGroups.Remove(collapsedGroup);
                changed = true;
            }
        }

        return changed;
    }

    // Legacy profiles only knew a mod id was disabled. Expand them against the current game list:
    // a legacy-disabled id turns every source off, while a split already in the game list
    // (one source on, another off for an id the profile has on) is preserved. Disabled ids that
    // are not installed keep a wildcard entry so reinstalling restores them as off.
    public static List<ProfileModEntry> DeriveModsFromLegacyDisabled(
        IReadOnlyCollection<string> disabledModIds,
        IReadOnlyCollection<ProfileModEntry> currentMods)
    {
        var disabled = new HashSet<string>(
            disabledModIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()),
            StringComparer.Ordinal);
        var current = CleanEntries(currentMods);
        var splitOff = new HashSet<(string, string)>(
            current
                .Where(entry => !entry.Enabled && current.Any(other => other.Id == entry.Id && other.Enabled))
                .Select(entry => (entry.Id, entry.Source)));

        var result = current
            .Select(entry => new ProfileModEntry
            {
                Id = entry.Id,
                Source = entry.Source,
                Enabled = !disabled.Contains(entry.Id) && !splitOff.Contains((entry.Id, entry.Source))
            })
            .ToList();

        var presentIds = new HashSet<string>(current.Select(entry => entry.Id), StringComparer.Ordinal);
        foreach (string id in disabled.OrderBy(id => id, StringComparer.Ordinal))
        {
            if (!presentIds.Contains(id))
                result.Add(new ProfileModEntry { Id = id, Source = string.Empty, Enabled = false });
        }

        return result;
    }

    // Snapshot merge: current game entries win (in game order); entries for mods no longer in the
    // game list are retained in their previous order, except legacy wildcards superseded by a
    // real entry for the same id. Nothing uninstalled is dropped.
    public static List<ProfileModEntry> MergeSnapshotMods(
        IReadOnlyList<ProfileModEntry>? existing,
        IEnumerable<ProfileModEntry> currentMods)
    {
        var current = CleanEntries(currentMods);
        var currentKeys = new HashSet<(string, string)>(current.Select(entry => (entry.Id, entry.Source)));
        var currentIds = new HashSet<string>(current.Select(entry => entry.Id), StringComparer.Ordinal);

        var result = new List<ProfileModEntry>(current);
        if (existing == null)
            return result;

        var retainedKeys = new HashSet<(string, string)>();
        foreach (var entry in existing)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id))
                continue;

            var clean = new ProfileModEntry
            {
                Id = entry.Id.Trim(),
                Source = (entry.Source ?? string.Empty).Trim(),
                Enabled = entry.Enabled
            };
            bool superseded = currentKeys.Contains((clean.Id, clean.Source)) ||
                (clean.Source.Length == 0 && currentIds.Contains(clean.Id));
            if (!superseded && retainedKeys.Add((clean.Id, clean.Source)))
                result.Add(clean);
        }

        return result;
    }

    // Resolve the enabled state a profile dictates for one game entry. Exact (id, source) wins,
    // then a legacy wildcard (id, "") entry. A profile with no entries at all falls back to the
    // legacy DisabledMods set. Otherwise the profile has never seen this copy: return false so
    // the caller leaves the game entry as it is (new mods join as-is, never flipped by a switch).
    public static bool TryResolveEnabled(ModProfile profile, string? modId, string? source, out bool enabled)
    {
        enabled = true;
        if (profile == null || string.IsNullOrWhiteSpace(modId))
            return false;

        string id = modId.Trim();
        string wantedSource = (source ?? string.Empty).Trim();
        var mods = profile.Mods;
        if (mods == null || mods.Count == 0)
        {
            enabled = profile.DisabledMods == null || !profile.DisabledMods.Contains(id);
            return true;
        }

        ProfileModEntry? wildcard = null;
        foreach (var entry in mods)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || entry.Id.Trim() != id)
                continue;

            string entrySource = (entry.Source ?? string.Empty).Trim();
            if (entrySource == wantedSource)
            {
                enabled = entry.Enabled;
                return true;
            }

            if (entrySource.Length == 0)
                wildcard = entry;
        }

        if (wildcard != null)
        {
            enabled = wildcard.Enabled;
            return true;
        }

        return false;
    }

    private static List<ProfileModEntry> CleanEntries(IEnumerable<ProfileModEntry>? entries)
    {
        var cleaned = new List<ProfileModEntry>();
        var seen = new HashSet<(string, string)>();
        if (entries == null)
            return cleaned;

        foreach (var entry in entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id))
                continue;

            string id = entry.Id.Trim();
            string source = (entry.Source ?? string.Empty).Trim();
            if (seen.Add((id, source)))
                cleaned.Add(new ProfileModEntry { Id = id, Source = source, Enabled = entry.Enabled });
        }

        return cleaned;
    }

    public static List<string> BuildVisibleGroupOrder(
        IReadOnlyDictionary<string, int> groupCounts,
        IReadOnlyList<string> customGroups,
        string unassignedGroupName)
    {
        var visibleGroups = new List<string>();

        if (groupCounts.TryGetValue(unassignedGroupName, out int unassignedCount) && unassignedCount > 0)
            visibleGroups.Add(unassignedGroupName);

        foreach (var groupName in customGroups)
        {
            if (groupCounts.ContainsKey(groupName))
                visibleGroups.Add(groupName);
        }

        return visibleGroups;
    }
}
