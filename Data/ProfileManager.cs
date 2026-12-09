using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
#if !BMM_TESTS
using System.Reflection;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Saves;
#endif

namespace BetterModMenu.Data;

// Game-facing profile state. Excluded from the pure test build (BMM_TESTS is defined only
// by the test project, which links this file for the launch-record rules below).
#if !BMM_TESTS
public static class ProfileManager
{
    public const string ErrorRestoredProfileSaveCouldNotBeWritten = "The restored profile save could not be written.";
    public const string ErrorSaveReadOnlyAfterCorruptRecovery = "Profile save is read-only because the corrupt save file could not be set aside.";

    public static readonly MegaCrit.Sts2.Core.Logging.Logger ModLogger = new("BetterModMenu", LogType.Generic);
    private const int AutomaticBackupRetentionCount = 12;
    private const string UnassignedGroupName = "Unassigned";
    private static readonly ProfileConfigPathResolver ConfigPaths = new("BetterModMenu", ".json5", ".jsonc", ".json");
    private static readonly HashSet<ProfileBackupReason> AutomaticBackupsThisProcess = new();
    public static string? LastPersistenceError { get; private set; }
    public static string? LastBackupError { get; private set; }
    // Set when corrupt-save recovery loaded a backup/default in memory but could not set the
    // corrupt file aside. SaveToPath refuses to write while this is set.
    public static bool IsStateReadOnly { get; private set; }

    public static string SavePath => ConfigPaths.SavePath;
    internal static string ExportDirectory => Path.Combine(Path.GetDirectoryName(SavePath) ?? string.Empty, "exports");
    internal static IReadOnlyList<string> ConfigExtensions => ConfigPaths.ConfigExtensions;

    public static bool TryGetPortableConfigPath(out string path) => ConfigPaths.TryGetPortableConfigPath(out path);
    public static bool TryGetPortableConfigPathForExtension(string extension, out string path) => ConfigPaths.TryGetPortableConfigPathForExtension(extension, out path);
    public static string GetUserConfigPathForExtension(string extension) => ConfigPaths.GetUserConfigPathForExtension(extension);
    public static void DeleteOtherConfigVariants(string pathToKeep) => ConfigPaths.DeleteOtherConfigVariants(pathToKeep);

    private static ProfileSaveData State = new();
    public static List<ModProfile> Profiles { get => State.Profiles; set => State.Profiles = value; }
    public static int CurrentProfileIndex { get => State.CurrentProfileIndex; set => State.CurrentProfileIndex = value; }
    public static List<string> CustomGroups { get => State.CustomGroups; set => State.CustomGroups = value; }
    public static Dictionary<string, string> ModGroups { get => State.ModGroups; set => State.ModGroups = value; }
    public static HashSet<string> CollapsedGroups { get => State.CollapsedGroups; set => State.CollapsedGroups = value; }
    public static TutorialState Tutorial { get => State.Tutorial; set => State.Tutorial = value; }
    public static CloudBackupSettings CloudBackups { get => State.CloudBackups; set => State.CloudBackups = value; }
    public static ModNameStyleSettings ModNameStyles { get => State.ModNameStyles; set => State.ModNameStyles = value; }
    public static Dictionary<string, ModAnnotation> ModAnnotations { get => State.ModAnnotations; set => State.ModAnnotations = value; }
    public static Dictionary<string, bool> ModGameplayImpactCache { get; set; } = new();
    public static Dictionary<string, List<string>> ModWorkshopTagsCache { get; set; } = new();
    private static bool WorkshopTagCacheAttempted { get; set; }
    private static readonly WorkshopTagCacheCoordinator WorkshopTags = new(SteamWorkshopTagService.FetchTagsByPublishedFileIdAsync);

    public static void ResetState()
    {
        State = new();
        ModGameplayImpactCache = new();
        ModWorkshopTagsCache = new();
        WorkshopTagCacheAttempted = false;
        WorkshopTags.Reset();
        LastPersistenceError = null;
        LastBackupError = null;
        IsStateReadOnly = false;
    }

    public static ModProfile CurrentProfile
    {
        get
        {
            NormalizeProfileIndex();
            return Profiles[CurrentProfileIndex];
        }
    }

    public static void NormalizeProfileIndex()
    {
        if (Profiles.Count == 0)
            Profiles.Add(new ModProfile { Id = Guid.NewGuid(), Name = "Default" });

        if (CurrentProfileIndex < 0)
            CurrentProfileIndex = 0;
        else if (CurrentProfileIndex >= Profiles.Count)
            CurrentProfileIndex = Profiles.Count - 1;
    }

    public static void SnapshotIntoProfile(ModProfile profile)
    {
        var options = SaveManager.Instance?.SettingsSave?.ModSettings;
        if (options?.ModList == null) return;

        var current = options.ModList
            .Where(mod => !string.IsNullOrWhiteSpace(mod.Id))
            .Select(mod => new ProfileModEntry
            {
                Id = mod.Id!,
                // Game ModSource enum name: "None", "ModsDirectory", or "SteamWorkshop".
                Source = mod.Source.ToString(),
                Enabled = mod.IsEnabled
            })
            .ToList();

        // Game list is truth for installed mods; entries for uninstalled mods are retained.
        profile.Mods = ProfileStateRules.MergeSnapshotMods(profile.Mods, current);
        profile.DisabledMods = new HashSet<string>(
            profile.Mods.Where(entry => !entry.Enabled).Select(entry => entry.Id),
            StringComparer.Ordinal);
        if (profile.Id == Guid.Empty)
            profile.Id = Guid.NewGuid();
    }

    public static void SnapshotCurrentState()
    {
        SnapshotIntoProfile(CurrentProfile);
    }

    /// <summary>
    /// Pure serialization — writes current in-memory profile/group state to the active save path.
    /// Use this when you've already updated in-memory state yourself.
    /// </summary>
    public static bool SaveInMemoryState()
    {
        return SaveToPath(SavePath);
    }

    public static ModAnnotation GetModAnnotation(string modId)
    {
        return !string.IsNullOrWhiteSpace(modId) && ModAnnotations.TryGetValue(modId, out ModAnnotation? annotation)
            ? annotation
            : new ModAnnotation();
    }

    public static bool TrySaveModAnnotation(string modId, string? alias, string? notes, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(modId))
        {
            error = "No mod is selected.";
            return false;
        }

        if (!ModAnnotationRules.TryNormalize(alias, notes, out ModAnnotation annotation, out error))
            return false;

        bool hadPrevious = ModAnnotations.TryGetValue(modId, out ModAnnotation? previous);
        if (string.IsNullOrEmpty(annotation.Alias) && string.IsNullOrEmpty(annotation.Notes))
            ModAnnotations.Remove(modId);
        else
            ModAnnotations[modId] = annotation;

        if (SaveInMemoryState())
            return true;

        if (hadPrevious && previous != null)
            ModAnnotations[modId] = previous;
        else
            ModAnnotations.Remove(modId);

        error = LastPersistenceError;
        return false;
    }

    public static bool SnapshotCurrentStateAndSave()
    {
        SnapshotCurrentState();
        return SaveInMemoryState();
    }

    public static bool SaveCurrentStateToPath(string path)
    {
        SnapshotCurrentState();
        return SaveToPath(path);
    }

    public static bool SaveToPath(string path)
    {
        LastPersistenceError = null;
        if (IsStateReadOnly)
        {
            LastPersistenceError = ErrorSaveReadOnlyAfterCorruptRecovery;
            ModLogger.Error($"Refusing to save profile state to '{path}': {LastPersistenceError}");
            return false;
        }
        if (ProfileSaveStorage.TryWrite(path, State, out string? error))
        {
            ConfigPaths.SetActiveConfigExtensionFromPath(path);
            return true;
        }

        LastPersistenceError = error;
        try
        {
            throw new InvalidOperationException(error ?? "Failed to save mod profiles.");
        }
        catch (Exception ex)
        {
            ModLogger.Error($"Failed to save mod profiles to '{path}':\n{ex}");
        }

        return false;
    }

    public static void LoadProfiles()
    {
        try
        {
            ResetState();
            string savePath = SavePath;
            if (File.Exists(savePath))
                BackupExistingSaveOnce(savePath, ProfileBackupReason.RunStart, out _);

            var loaded = ProfileSaveStorage.LoadWithRecovery(
                savePath, ConfigExtensions, DateTimeOffset.UtcNow,
                out bool recoveredFromBackup, out bool readOnly, out string? brokenPath);
            IsStateReadOnly = readOnly;
            if (!string.IsNullOrEmpty(brokenPath))
                ModLogger.Error($"Corrupt profile save was set aside to '{brokenPath}'" +
                    (recoveredFromBackup ? "; recovered the newest readable backup." : "; no readable backup was found, starting fresh."));
            else if (recoveredFromBackup || readOnly)
                ModLogger.Error("Corrupt profile save could not be set aside; loaded state is read-only until the corrupt file is removed.");
            ApplySaveData(loaded);
            if (File.Exists(savePath))
                ConfigPaths.SetActiveConfigExtensionFromPath(savePath);
        }
        catch (JsonException ex)
        {
            ResetState();
            ModLogger.Error($"Profile format corrupted:\n{ex}");
            Profiles.Add(new ModProfile { Id = Guid.NewGuid(), Name = "Default" });
            NormalizeProfileIndex();
        }
        catch (IOException ex)
        {
            ResetState();
            ModLogger.Error($"Unable to read profile save file. It may be locked by another program.\n{ex}");
            Profiles.Add(new ModProfile { Id = Guid.NewGuid(), Name = "Default" });
            NormalizeProfileIndex();
        }
        catch (Exception ex)
        {
            ResetState();
            ModLogger.Error($"Failed to load mod profiles:\n{ex}");
            Profiles.Add(new ModProfile { Id = Guid.NewGuid(), Name = "Default" });
            NormalizeProfileIndex();
        }
    }

    internal static bool BackupExistingSave(ProfileBackupReason reason)
    {
        return TryBackupExistingSave(reason, out _);
    }

    internal static bool TryBackupExistingSave(ProfileBackupReason reason, out string backupPath)
    {
        return BackupExistingSave(SavePath, reason, out backupPath);
    }

    internal static bool TryBackupResumeOnce(out string backupPath)
    {
        return BackupExistingSaveOnce(SavePath, ProfileBackupReason.Resume, out backupPath);
    }

    internal static bool TryRestoreProfileBackup(string backupPath, out string? error)
    {
        error = null;
        var previousState = State;

        if (!TryReadProfileSaveData(backupPath, out var restoredState, out error))
        {
            LastBackupError = error;
            return false;
        }

        ApplySaveData(restoredState);
        if (SaveInMemoryState())
        {
            LastBackupError = null;
            return true;
        }

        error = LastPersistenceError ?? ErrorRestoredProfileSaveCouldNotBeWritten;
        LastBackupError = error;
        ApplySaveData(previousState);
        SaveInMemoryState();
        return false;
    }

    internal static bool TryExportModList(IEnumerable<InstalledModExportInput> mods, out string exportPath)
    {
        var rows = ModListExportBuilder.BuildRows(mods, ModGroups, UnassignedGroupName, ModAnnotations);
        if (ModListExportBuilder.TryWriteCsv(ExportDirectory, rows, DateTimeOffset.UtcNow, out exportPath, out string? error))
        {
            MirrorCloudBackup(CloudBackupKind.ModList, exportPath);
            return true;
        }

        LastPersistenceError = error;
        if (!string.IsNullOrEmpty(error))
            ModLogger.Error($"Failed to export mod list: {error}");

        return false;
    }

    internal static bool TryExportCurrentModList(out string exportPath)
    {
        var inputs = ModListExportInputCollector.Collect(ConfigExtensions);
        return TryExportModList(inputs, out exportPath);
    }

    // --- Mod list CSV import apply (append-only glue for the csv-import slice) ---
    // INTEGRATOR ADAPTER: ModProfile stores only DisabledMods today, so the plan's
    // source-aware entries (id, source, enabled, workshop item for missing mods) are
    // flattened by ToImportedDisabledMods below and a missing enabled workshop mod's
    // item link is not retained. When the profile model gains source-aware entries,
    // swap that one method (and the Tags note in the annotation merge) and nothing
    // else here changes. Rollback follows the profile-selection pattern: restore the
    // cloned state and save it back.
    internal static bool TryApplyModListImport(ModListImportPlan plan, string profileName, out int newProfileIndex, out string? error)
    {
        newProfileIndex = -1;
        error = null;
        string trimmedName = profileName.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            error = "No name was given for the imported profile.";
            return false;
        }

        SnapshotCurrentState();

        var previousProfiles = Profiles
            .Select(profile => new ModProfile
            {
                Name = profile.Name,
                DisabledMods = new HashSet<string>(profile.DisabledMods, StringComparer.Ordinal)
            })
            .ToList();
        var previousCustomGroups = new List<string>(CustomGroups);
        var previousModGroups = new Dictionary<string, string>(ModGroups, StringComparer.Ordinal);
        var previousAnnotations = ModAnnotations.ToDictionary(
            pair => pair.Key,
            pair => new ModAnnotation { Alias = pair.Value.Alias, Notes = pair.Value.Notes },
            StringComparer.Ordinal);
        int previousProfileIndex = CurrentProfileIndex;

        try
        {
            foreach (string group in plan.NewGroups)
            {
                if (!CustomGroups.Contains(group, StringComparer.OrdinalIgnoreCase))
                    CustomGroups.Add(group);
            }

            foreach ((string modId, string group) in plan.GroupAssignments)
                ModGroups[modId] = group;

            foreach (var change in plan.AnnotationChanges)
            {
                // INTEGRATOR ADAPTER: change.Tags has nowhere to go until ModAnnotation
                // gains per-mod tags (tags-selection slice); the plan still carries it.
                ModAnnotation annotation = GetModAnnotation(change.ModId);
                if (change.Alias != null)
                    annotation.Alias = change.Alias;
                if (change.Notes != null)
                    annotation.Notes = change.Notes;
                if (string.IsNullOrEmpty(annotation.Alias) && string.IsNullOrEmpty(annotation.Notes))
                    ModAnnotations.Remove(change.ModId);
                else
                    ModAnnotations[change.ModId] = annotation;
            }

            var profile = new ModProfile
            {
                Name = trimmedName,
                DisabledMods = ToImportedDisabledMods(plan)
            };
            int insertIndex = Math.Min(previousProfileIndex + 1, Profiles.Count);
            Profiles.Insert(insertIndex, profile);
            CurrentProfileIndex = insertIndex;
            newProfileIndex = insertIndex;

            if (!SaveInMemoryState())
                throw new InvalidOperationException(LastPersistenceError ?? "Failed to save the imported profile.");

            return true;
        }
        catch (Exception ex)
        {
            Profiles = previousProfiles;
            CustomGroups = previousCustomGroups;
            ModGroups = previousModGroups;
            ModAnnotations = previousAnnotations;
            CurrentProfileIndex = previousProfileIndex;
            SaveInMemoryState();

            error = LastPersistenceError ?? ex.Message;
            newProfileIndex = -1;
            ModLogger.Error($"Failed to import mod list:\n{ex}");
            return false;
        }
    }

    // INTEGRATOR ADAPTER: plan entries -> DisabledMods. Replace with the profile
    // model's source-aware entries when it lands; missing mods stay kept by id
    // (disabled ones land here, enabled workshop ones need the new model).
    private static HashSet<string> ToImportedDisabledMods(ModListImportPlan plan)
    {
        return new HashSet<string>(
            plan.ProfileEntries.Where(entry => !entry.Enabled).Select(entry => entry.ModId),
            StringComparer.Ordinal);
    }

    internal static bool TryReadLogViewerContent(out string title, out string content, out string logPath, out string? error)
    {
        return LogViewerService.TryReadLatestLog(
            EnumerateLogCandidatePaths(),
            LogViewerService.DefaultMaxLines,
            LogViewerService.DefaultMaxChars,
            out title,
            out content,
            out logPath,
            out error);
    }

    internal static bool ShouldShowTutorial(string currentVersion)
    {
        return TutorialStateRules.ShouldShowTutorial(Tutorial, currentVersion);
    }

    internal static void MarkTutorialSeenAndSave(string currentVersion)
    {
        TutorialStateRules.MarkSeen(Tutorial, currentVersion);
        SaveInMemoryState();
    }

    internal static bool SaveCloudBackupDirectory(string directory)
    {
        CloudBackups = CloudBackupSettingsRules.WithDirectory(CloudBackups, directory);
        return SaveInMemoryState();
    }

    private static bool BackupExistingSave(string savePath, ProfileBackupReason reason)
    {
        return BackupExistingSave(savePath, reason, out _);
    }

    private static void ApplySaveData(ProfileSaveData saveData)
    {
        State = ProfileSaveStorage.Normalize(saveData);
        ExpandLegacyWildcardProfiles(State);
        NormalizeProfileIndex();
    }

    // Profiles migrated from legacy DisabledMods carry wildcard ("") entries. Expand them once
    // against the current game split so a copy set aside in the game list stays off (and legacy
    // on/off is kept for every installed copy). Skipped when the game list is not loaded yet;
    // wildcard resolution still applies the legacy disabled set on switch.
    private static void ExpandLegacyWildcardProfiles(ProfileSaveData saveData)
    {
        var options = SaveManager.Instance?.SettingsSave?.ModSettings;
        if (options?.ModList == null || options.ModList.Count == 0)
            return;

        var current = options.ModList
            .Where(mod => !string.IsNullOrWhiteSpace(mod.Id))
            .Select(mod => new ProfileModEntry { Id = mod.Id!, Source = mod.Source.ToString(), Enabled = mod.IsEnabled })
            .ToList();
        if (current.Count == 0)
            return;

        foreach (var profile in saveData.Profiles)
        {
            if (profile.Mods.Count > 0 && profile.Mods.All(entry => string.IsNullOrWhiteSpace(entry.Source)))
                profile.Mods = ProfileStateRules.DeriveModsFromLegacyDisabled(profile.DisabledMods, current);
        }
    }

    private static bool TryReadProfileSaveData(string path, out ProfileSaveData saveData, out string? error)
    {
        return ProfileSaveStorage.TryReadExisting(path, out saveData, out error);
    }

    private static bool BackupExistingSave(string savePath, ProfileBackupReason reason, out string backupPath)
    {
        if (ProfileBackupService.TryBackupExistingSave(savePath, reason, DateTimeOffset.UtcNow, out backupPath, out string? error))
        {
            LastBackupError = null;
            MirrorCloudBackup(CloudBackupKind.ProfileSettings, backupPath);
            if (reason != ProfileBackupReason.Manual &&
                !ProfileBackupService.TryPruneAutomaticBackups(savePath, ConfigExtensions, AutomaticBackupRetentionCount, out string? pruneError) &&
                !string.IsNullOrEmpty(pruneError))
            {
                ModLogger.Error($"Failed to prune automatic profile backups: {pruneError}");
            }
            return true;
        }

        LastBackupError = error;
        if (!string.IsNullOrEmpty(error))
            ModLogger.Error($"Failed to create {reason} profile backup for '{savePath}': {error}");

        return false;
    }

    private static void MirrorCloudBackup(CloudBackupKind kind, string sourcePath)
    {
#if BETTERMODMENU_CLOUD_FEATURES
        if (!CloudBackupService.TryMirrorFile(CloudBackups, kind, sourcePath, out _, out string? error) && !string.IsNullOrEmpty(error))
            ModLogger.Error($"Failed to mirror BetterModMenu backup to cloud directory: {error}");
#endif
    }

    private static bool BackupExistingSaveOnce(string savePath, ProfileBackupReason reason, out string backupPath)
    {
        backupPath = string.Empty;
        if (!BackupTriggerRules.ShouldCreateAutomaticBackup(AutomaticBackupsThisProcess, reason))
            return false;

        if (!BackupExistingSave(savePath, reason, out backupPath))
            return false;

        BackupTriggerRules.MarkAutomaticBackupCreated(AutomaticBackupsThisProcess, reason);
        return true;
    }

    private static IEnumerable<string> EnumerateLogCandidatePaths()
    {
        string? configDirectory = Path.GetDirectoryName(SavePath);
        string assemblyDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
        return LogViewerService.BuildCandidatePaths(new[] { configDirectory, assemblyDirectory });
    }

    public static bool NormalizePersistedState(IEnumerable<string> installedModIds)
    {
        return ProfileStateRules.NormalizeGroups(CustomGroups, ModGroups, CollapsedGroups, installedModIds, UnassignedGroupName);
    }

    public static void NormalizePersistedStateAndSaveIfNeeded()
    {
        var installedModIds = ProfileInstalledModIds.Collect();

        if (installedModIds.Count == 0)
            return;

        if (NormalizePersistedState(installedModIds))
            SaveInMemoryState();
    }

    public static void BuildManifestCache()
    {
        ProfileManifestCacheBuilder.Rebuild(ModGameplayImpactCache, ModLogger, ConfigPaths.ConfigExtensions);
    }

    public static void BuildWorkshopTagCache()
    {
        WorkshopTags.Reset();
        WorkshopTagCacheAttempted = ProfileWorkshopTagCacheBuilder.Rebuild(ModWorkshopTagsCache, ModLogger);
        if (WorkshopTagCacheAttempted && ProfileWorkshopTagCacheBuilder.GetInstallations() is { } installations)
            WorkshopTags.Seed(installations, ModWorkshopTagsCache);
    }

    public static void BuildWorkshopTagCacheIfNeeded() => BuildWorkshopTagCacheIfNeeded(ModNameStyles);

    private static void BuildWorkshopTagCacheIfNeeded(ModNameStyleSettings settings)
    {
        if (WorkshopTagCacheAttempted || !ModNameStyleRules.RequiresWorkshopTags(settings))
            return;

        BuildWorkshopTagCache();
    }

    internal static bool RequestWorkshopTags(ModNameStyleSettings settings, bool retryFailure = false)
    {
        if (!ModNameStyleRules.RequiresWorkshopTags(settings))
            return false;
        var installations = ProfileWorkshopTagCacheBuilder.GetInstallations();
        if (installations == null || !WorkshopTags.Request(installations, retryFailure))
            return false;

        bool hadCachedTags = ModWorkshopTagsCache.Count > 0;
        ModWorkshopTagsCache.Clear();
        WorkshopTagCacheAttempted = false;
        return hadCachedTags;
    }

    internal static bool PublishWorkshopTags()
    {
        if (WorkshopTags.TryPublish(out string? error))
        {
            ModWorkshopTagsCache = new Dictionary<string, List<string>>(WorkshopTags.Tags, StringComparer.Ordinal);
            WorkshopTagCacheAttempted = true;
            return true;
        }
        if (error != null)
            ModLogger.Error($"Failed to read Steam Workshop tags: {error}");
        return false;
    }

    public static IEnumerable<string> GetWorkshopTags(string modId)
    {
        if (!string.IsNullOrWhiteSpace(modId) && ModWorkshopTagsCache.TryGetValue(modId, out var tags))
        {
            foreach (string tag in tags)
                yield return tag;
        }
    }

    // --- Launch records (appended region): pending/working snapshots beside the profile save.
    // Fail-soft: every entry point swallows errors so a record problem never blocks startup.

    private static LaunchRecord? _plannedLaunch;
    private static LaunchRecord? _failedLaunch;
    private static LaunchRecord? _workingLaunch;
    private static bool _launchRecordSettled;

    internal static LaunchRecord? PlannedLaunch => _plannedLaunch;

    // Set at the first main menu when the previous launch never reached it and something
    // besides a version update changed since the last working setup. Taken once by the
    // notice dialog (ModdingScreenDialogs.ShowLaunchNotice).
    internal static (LaunchRecord Working, List<LaunchChange> Changes)? LaunchNotice { get; private set; }

    internal static (LaunchRecord Working, List<LaunchChange> Changes)? TakeLaunchNotice()
    {
        var notice = LaunchNotice;
        LaunchNotice = null;
        return notice;
    }

    internal static string LaunchRecordDirectory => Path.GetDirectoryName(SavePath) ?? string.Empty;

    internal static void BeginLaunchRecord()
    {
        try
        {
            var planned = CaptureLaunchRecord();
            if (planned == null)
                return; // ModManager not ready yet; retried lazily (EnsureLaunchRecordSnapshot).
            (_failedLaunch, _workingLaunch) = LaunchRecordStore.Begin(LaunchRecordDirectory, planned);
            _plannedLaunch = planned;
        }
        catch (Exception ex)
        {
            ModLogger.Error($"Could not record this launch:\n{ex}");
        }
    }

    internal static void EnsureLaunchRecordSnapshot()
    {
        if (_plannedLaunch == null)
            BeginLaunchRecord();
    }

    internal static void LaunchRecordMenuReached()
    {
        if (_launchRecordSettled || _plannedLaunch == null)
            return;
        _launchRecordSettled = true;
        try
        {
            var saved = _plannedLaunch with { At = DateTime.Now };
            var changes = LaunchRecordStore.Reached(LaunchRecordDirectory, saved, _failedLaunch, _workingLaunch);
            if (changes.Count == 0 || _workingLaunch == null)
                return;
            if (IsCompetingModEnabledNow())
            {
                ModLogger.Info("SpireModManager is enabled, so BetterModMenu suppresses its own last-launch notice.");
                return;
            }
            LaunchNotice = (_workingLaunch, changes);
            ModLogger.Warn($"Last launch did not reach the main menu. Changes since the last working setup ({_workingLaunch.At:yyyy-MM-dd HH:mm}): {string.Join(", ", changes.Select(c => $"{c.Id} {c.Kind}".TrimEnd()))}");
        }
        catch (Exception ex)
        {
            ModLogger.Error($"Could not settle the launch record:\n{ex}");
        }
    }

    // Writes the last working setup back to the game's mod list, saves settings, then relaunches.
    // The notice dialog that would offer this is integrator wiring; this is the method it calls.
    internal static bool RestoreWorkingLaunchAndRelaunch()
    {
        try
        {
            var working = LaunchRecordStore.Read(Path.Combine(LaunchRecordDirectory, LaunchRecordStore.WorkingFileName));
            var settings = SaveManager.Instance?.SettingsSave?.ModSettings;
            if (working == null || settings?.ModList == null)
                return false;

            var installed = CaptureCurrentModEntries() ?? [];
            var restored = new List<SettingsSaveMod>();
            foreach (var entry in LaunchRecordStore.BuildRestoreEntries(working.Entries, installed))
            {
                if (!Enum.TryParse<ModSource>(entry.Source, out var source))
                    continue;
                restored.Add(new SettingsSaveMod { Id = entry.Id, Source = source, IsEnabled = entry.Enabled });
            }
            if (restored.Count == 0)
                return false;

            settings.ModList.Clear();
            settings.ModList.AddRange(restored);
            SaveManager.Instance?.SaveSettings();
            ModLogger.Info("Restored the last working mod list; relaunching.");
            return GameRelauncher.Relaunch();
        }
        catch (Exception ex)
        {
            ModLogger.Error($"Could not restore the last working mod list:\n{ex}");
            return false;
        }
    }

    private static LaunchRecord? CaptureLaunchRecord()
    {
        var entries = CaptureCurrentModEntries();
        return entries == null ? null : new LaunchRecord(DateTime.Now, CaptureGameVersion(), entries);
    }

    // Installed mods with their saved on/off state (default on when the saved list has no entry).
    internal static List<LaunchEntry>? CaptureCurrentModEntries()
    {
        var mods = ModManager.Mods;
        if (mods == null || mods.Count == 0)
            return null;

        var enabledByKey = new Dictionary<(string Id, string Source), bool>();
        var modList = SaveManager.Instance?.SettingsSave?.ModSettings?.ModList;
        if (modList != null)
        {
            foreach (var mod in modList)
            {
                if (!string.IsNullOrWhiteSpace(mod.Id))
                    enabledByKey[(mod.Id, mod.Source.ToString())] = mod.IsEnabled;
            }
        }

        var entries = new List<LaunchEntry>();
        foreach (var mod in mods)
        {
            string id = mod.manifest?.id ?? string.Empty;
            if (string.IsNullOrWhiteSpace(id))
                continue;
            string source = mod.modSource.ToString();
            bool enabled = !enabledByKey.TryGetValue((id, source), out bool isEnabled) || isEnabled;
            entries.Add(new LaunchEntry(id, source, enabled, mod.manifest?.version));
        }
        return entries.Count == 0 ? null : entries;
    }

    private static string? CaptureGameVersion()
    {
        try
        {
            var info = MegaCrit.Sts2.Core.Debug.ReleaseInfoManager.Instance?.ReleaseInfo;
            return info == null ? null : $"{info.Version} ({info.Commit})";
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool IsCompetingModEnabledNow()
    {
        try
        {
            var entries = CaptureCurrentModEntries();
            return entries != null && LaunchRecordStore.IsCompetingModEnabled(entries);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
#endif

// Launch-record types and rules. Pure (BCL only) so the test project can compile this file
// with BMM_TESTS and exercise them without the game.
public sealed record LaunchEntry(string Id, string Source, bool Enabled, string? Version);

public sealed record LaunchRecord(DateTime At, string? GameVersion, List<LaunchEntry> Entries);

public enum LaunchChangeKind { New, Enabled, Disabled, Updated, Order }

public sealed record LaunchChange(LaunchChangeKind Kind, string Id, string? From = null, string? To = null);

public static class LaunchRecordStore
{
    public const string PendingFileName = "launch-pending.json";
    public const string WorkingFileName = "last-working.json";
    public const string SelfModId = "BetterModMenu";
    public const string CompetingModId = "SpireModManager";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    // Reads the previous launch's pending record and the last working setup, then writes this
    // launch's pending record. A pending record no newer than the working setup is discarded:
    // that launch reached the menu and already replaced it.
    public static (LaunchRecord? Failed, LaunchRecord? Working) Begin(string directory, LaunchRecord planned)
    {
        var failed = Read(Path.Combine(directory, PendingFileName));
        var working = Read(Path.Combine(directory, WorkingFileName));
        if (failed != null && working != null && failed.At <= working.At)
            failed = null;
        Directory.CreateDirectory(directory);
        WriteAtomic(Path.Combine(directory, PendingFileName), planned);
        return (failed, working);
    }

    // This launch worked: delete its pending record, save it as the last working setup, and
    // return what the failed launch before it changed since the working setup. Empty when the
    // failed launch loaded the same mods or only updated versions (nothing Restore could undo).
    public static List<LaunchChange> Reached(string directory, LaunchRecord saved, LaunchRecord? failed, LaunchRecord? working)
    {
        try
        {
            string pending = Path.Combine(directory, PendingFileName);
            if (File.Exists(pending))
                File.Delete(pending);
        }
        catch (Exception)
        {
            // Next Begin ignores a pending record no newer than the working setup.
        }
        WriteAtomic(Path.Combine(directory, WorkingFileName), saved);
        if (failed == null || working == null)
            return [];
        if (failed.Entries.SequenceEqual(saved.Entries))
            return [];
        var changes = Diff(failed.Entries, working.Entries);
        return changes.Any(c => c.Kind != LaunchChangeKind.Updated) ? changes : [];
    }

    // What tried changed since working: mods new/enabled/disabled/updated, and whether mods
    // enabled in both load in another order. BetterModMenu itself is never reported.
    public static List<LaunchChange> Diff(IReadOnlyList<LaunchEntry> tried, IReadOnlyList<LaunchEntry> working)
    {
        var workingByKey = ByKey(working);
        var changes = new List<LaunchChange>();
        foreach (var mod in ByKey(tried).Values)
        {
            if (IsSelf(mod.Id))
                continue;
            if (!workingByKey.TryGetValue((mod.Id, mod.Source), out var was))
            {
                if (mod.Enabled)
                    changes.Add(new LaunchChange(LaunchChangeKind.New, mod.Id));
            }
            else if (mod.Enabled != was.Enabled)
                changes.Add(new LaunchChange(mod.Enabled ? LaunchChangeKind.Enabled : LaunchChangeKind.Disabled, mod.Id));
            else if (mod.Enabled && !string.IsNullOrEmpty(was.Version) && !string.IsNullOrEmpty(mod.Version) && mod.Version != was.Version)
                changes.Add(new LaunchChange(LaunchChangeKind.Updated, mod.Id, was.Version, mod.Version));
        }

        var both = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mod in tried)
        {
            if (mod != null && mod.Enabled && !IsSelf(mod.Id)
                && workingByKey.TryGetValue((mod.Id, mod.Source), out var was) && was.Enabled)
                both.Add(mod.Id);
        }
        if (!RankedIds(tried, both).SequenceEqual(RankedIds(working, both)))
            changes.Add(new LaunchChange(LaunchChangeKind.Order, string.Empty));
        return changes;
    }

    // True when the competing crash-dialog mod is installed and enabled: suppress our own
    // notice/restore UI so the two don't fight over the same failure.
    public static bool IsCompetingModEnabled(IEnumerable<LaunchEntry> entries) =>
        entries.Any(e => e != null && e.Enabled && string.Equals(e.Id, CompetingModId, StringComparison.Ordinal));

    // The mod list a restore writes: the working setup in its order (BetterModMenu always on),
    // then mods installed since it, off.
    public static List<LaunchEntry> BuildRestoreEntries(IReadOnlyList<LaunchEntry> working, IReadOnlyList<LaunchEntry> installed)
    {
        var result = new List<LaunchEntry>();
        var known = new HashSet<(string Id, string Source)>();
        foreach (var entry in working)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Source))
                continue;
            known.Add((entry.Id, entry.Source));
            result.Add(IsSelf(entry.Id) ? entry with { Enabled = true } : entry);
        }
        foreach (var entry in installed)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Source))
                continue;
            if (known.Add((entry.Id, entry.Source)))
                result.Add(entry with { Enabled = false });
        }
        return result;
    }

    // A record from its file, or null. Entries missing id/source, or a missing time, make the
    // whole record count as none: a partial record can't be restored safely.
    public static LaunchRecord? Read(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;
            var record = JsonSerializer.Deserialize<LaunchRecord>(File.ReadAllText(path), JsonOptions);
            if (record?.Entries == null || record.At == default)
                return null;
            if (record.Entries.Any(e => e == null || string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Source)))
                return null;
            return record;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static void WriteAtomic(string path, LaunchRecord record)
    {
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
            Directory.CreateDirectory(folder);
        string tempPath = path + ".tmp";
        try
        {
            File.WriteAllText(tempPath, JsonSerializer.Serialize(record, JsonOptions));
            File.Move(tempPath, path, true);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch (Exception) { }
            throw;
        }
    }

    private static bool IsSelf(string? id) => string.Equals(id, SelfModId, StringComparison.Ordinal);

    // One entry per id+source: the enabled copy if there is one, else the first.
    private static Dictionary<(string Id, string Source), LaunchEntry> ByKey(IEnumerable<LaunchEntry> entries)
    {
        var byKey = new Dictionary<(string Id, string Source), LaunchEntry>();
        foreach (var entry in entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Source))
                continue;
            var key = (entry.Id, entry.Source);
            if (!byKey.TryGetValue(key, out var existing) || (!existing.Enabled && entry.Enabled))
                byKey[key] = entry;
        }
        return byKey;
    }

    private static List<string> RankedIds(IReadOnlyList<LaunchEntry> entries, HashSet<string> ids)
    {
        var last = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] != null && !string.IsNullOrWhiteSpace(entries[i].Id))
                last[entries[i].Id] = i;
        }
        return last.Where(p => ids.Contains(p.Key)).OrderBy(p => p.Value).Select(p => p.Key).ToList();
    }
}
