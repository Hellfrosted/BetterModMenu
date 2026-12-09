using System.Collections.Generic;
using Godot;
using BetterModMenu.Data;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;
using MegaCrit.Sts2.Core.Saves;

namespace BetterModMenu.Patches;

internal static class ModdingScreenProfileOps
{
    public static bool TryApplyProfileSelection(int index, bool snapshotCurrentProfile, out ModProfile? profile)
        => TryApplyProfileSelection(index, snapshotCurrentProfile, false, out profile);

    public static bool TryDeleteCurrentProfile(out ModProfile? profile)
    {
        profile = null;
        if (ProfileManager.Profiles.Count <= 1)
            return false;

        int replacementIndex = Math.Min(ProfileManager.CurrentProfileIndex, ProfileManager.Profiles.Count - 2);
        return TryApplyProfileSelection(replacementIndex, false, true, out profile);
    }

    private static bool TryApplyProfileSelection(int index, bool snapshotCurrentProfile, bool deleteCurrentProfile, out ModProfile? profile)
    {
        profile = null;
        var previousProfiles = CloneProfiles(ProfileManager.Profiles);
        int previousProfileIndex = ProfileManager.CurrentProfileIndex;
        var options = SaveManager.Instance?.SettingsSave?.ModSettings;
        List<bool>? previousEnabledStates = options?.ModList.Select(mod => mod.IsEnabled).ToList();

        try
        {
            if (deleteCurrentProfile)
                ProfileManager.Profiles.RemoveAt(ProfileManager.CurrentProfileIndex);

            if (snapshotCurrentProfile)
                ProfileManager.SnapshotCurrentState();

            ProfileManager.CurrentProfileIndex = index;
            ProfileManager.NormalizeProfileIndex();

            profile = ProfileManager.CurrentProfile;
            if (options != null)
            {
                foreach (var mod in options.ModList)
                {
                    // Source-aware: unseen (id, source) copies are left as they are in the game list.
                    if (ProfileStateRules.TryResolveEnabled(profile, mod.Id, mod.Source.ToString(), out bool enabled))
                        mod.IsEnabled = enabled;
                }
            }

            if (!ProfileManager.SaveInMemoryState())
                throw new InvalidOperationException(ProfileManager.LastPersistenceError ?? "Failed to save the selected profile.");

            SaveManager.Instance?.SaveSettings();
            return true;
        }
        catch (Exception ex)
        {
            ProfileManager.Profiles = previousProfiles;
            ProfileManager.CurrentProfileIndex = previousProfileIndex;

            if (options != null && previousEnabledStates != null)
            {
                for (int i = 0; i < options.ModList.Count && i < previousEnabledStates.Count; i++)
                    options.ModList[i].IsEnabled = previousEnabledStates[i];
            }

            ProfileManager.SaveInMemoryState();
            try
            {
                SaveManager.Instance?.SaveSettings();
            }
            catch (Exception restoreEx)
            {
                ProfileManager.ModLogger.Error($"Failed to restore settings after a profile-selection error:\n{restoreEx}");
            }

            ProfileManager.ModLogger.Error($"Failed to apply profile selection:\n{ex}");
            return false;
        }
    }

    public static void SyncTickboxesForProfile(Control modRowContainer, ModProfile profile)
    {
        foreach (Node child in modRowContainer.GetChildren())
        {
            if (child is not NModMenuRow row || row.Mod?.manifest == null)
                continue;

            string modId = row.Mod.manifest.id ?? "";
            bool isOn = ProfileStateRules.TryResolveEnabled(profile, modId, row.Mod.modSource.ToString(), out bool resolved)
                ? resolved
                : !string.IsNullOrEmpty(modId) && !profile.DisabledMods.Contains(modId);
            var tickbox = row.GetNodeOrNull<NTickbox>(ModdingScreenConstants.TickboxPath);
            if (tickbox == null)
                continue;

            try
            {
                tickbox.IsTicked = isOn;
            }
            catch (System.Exception ex)
            {
                ProfileManager.ModLogger.Error($"Failed to set tickbox state:\n{ex}");
            }
        }
    }

    public static void CreateNewProfileFromCurrentState()
    {
        ProfileManager.SnapshotCurrentState();
        var previousProfiles = CloneProfiles(ProfileManager.Profiles);
        int previousProfileIndex = ProfileManager.CurrentProfileIndex;
        string newName = "Profile " + (ProfileManager.Profiles.Count + 1);
        while (ProfileManager.Profiles.Any(profile => string.Equals(profile.Name, newName, StringComparison.Ordinal)))
            newName += " (2)";

        var newProfile = new ModProfile
        {
            Id = Guid.NewGuid(),
            Name = newName,
            Mods = CloneEntries(ProfileManager.CurrentProfile.Mods),
            DisabledMods = new HashSet<string>(ProfileManager.CurrentProfile.DisabledMods)
        };

        ProfileManager.Profiles.Add(newProfile);
        ProfileManager.CurrentProfileIndex = ProfileManager.Profiles.Count - 1;
        if (ProfileManager.SaveInMemoryState())
            return;

        ProfileManager.Profiles = previousProfiles;
        ProfileManager.CurrentProfileIndex = previousProfileIndex;
    }

    public static bool TryRenameCurrentProfile(string? newName)
    {
        // Matches ModdingGroupRules: trimmed, non-empty, and no other profile with the same
        // name under ordinal (case-sensitive) comparison. Keeping the current name is a no-op success.
        string trimmedName = newName?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmedName))
            return false;

        var current = ProfileManager.CurrentProfile;
        if (string.Equals(trimmedName, current.Name, StringComparison.Ordinal))
            return true;
        if (ProfileManager.Profiles.Any(profile =>
                !ReferenceEquals(profile, current) &&
                string.Equals(profile.Name, trimmedName, StringComparison.Ordinal)))
            return false;

        string previousName = current.Name;
        ProfileManager.CurrentProfile.Name = trimmedName;
        if (ProfileManager.SaveInMemoryState())
            return true;

        ProfileManager.CurrentProfile.Name = previousName;
        return false;
    }

    private static List<ModProfile> CloneProfiles(IReadOnlyList<ModProfile> profiles)
    {
        return profiles
            .Select(profile => new ModProfile
            {
                Id = profile.Id,
                Name = profile.Name,
                Mods = CloneEntries(profile.Mods),
                DisabledMods = new HashSet<string>(profile.DisabledMods, StringComparer.Ordinal)
            })
            .ToList();
    }

    private static List<ProfileModEntry> CloneEntries(IReadOnlyList<ProfileModEntry>? entries)
    {
        return entries?
            .Where(entry => entry != null)
            .Select(entry => new ProfileModEntry { Id = entry.Id, Source = entry.Source, Enabled = entry.Enabled })
            .ToList() ?? new List<ProfileModEntry>();
    }
}
