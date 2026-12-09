using System.Globalization;
using System.Text.Json;

namespace BetterModMenu.Data;

internal static class ProfileSaveStorage
{
    public const string ErrorNoWritableConfigPath = "No writable config path could be resolved.";
    public const string ErrorBackupFileNotFound = "Backup file was not found.";
    public const string ErrorBackupFileNoProfiles = "Backup file does not contain any profiles.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static ProfileSaveData Normalize(ProfileSaveData? saveData)
    {
        if (saveData == null)
            return new ProfileSaveData();

        saveData.Profiles = NormalizeProfiles(saveData.Profiles);
        saveData.CustomGroups ??= new();
        saveData.ModGroups ??= new();
        saveData.CollapsedGroups ??= new();
        saveData.Tutorial ??= new();
        saveData.CloudBackups ??= new();
        saveData.ModNameStyles = NormalizeModNameStyleSettings(saveData.ModNameStyles);
        saveData.ModAnnotations = ModAnnotationRules.NormalizeDictionary(saveData.ModAnnotations);
        return saveData;
    }

    // Null-safe profile migration: issue stable Guids, drop null/blank-named profiles and
    // duplicate Guids, clean and dedupe entries by (id, source). Legacy profiles with only
    // DisabledMods gain wildcard entries; profiles with entries get their legacy DisabledMods
    // resynced from them. Entries for uninstalled mods are never dropped here.
    private static List<ModProfile> NormalizeProfiles(List<ModProfile>? profiles)
    {
        var normalized = new List<ModProfile>();
        if (profiles == null)
            return normalized;

        var seenIds = new HashSet<Guid>();
        foreach (var profile in profiles)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.Name))
                continue;

            profile.Name = profile.Name.Trim();
            if (profile.Id == Guid.Empty)
                profile.Id = Guid.NewGuid();
            if (!seenIds.Add(profile.Id))
                continue;

            profile.DisabledMods = new HashSet<string>(
                (profile.DisabledMods ?? new HashSet<string>()).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()),
                StringComparer.Ordinal);
            profile.Mods = NormalizeEntries(profile.Mods);

            if (profile.Mods.Count == 0 && profile.DisabledMods.Count > 0)
            {
                profile.Mods = profile.DisabledMods
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .Select(id => new ProfileModEntry { Id = id, Source = string.Empty, Enabled = false })
                    .ToList();
            }
            else if (profile.Mods.Count > 0)
            {
                profile.DisabledMods = new HashSet<string>(
                    profile.Mods.Where(entry => !entry.Enabled).Select(entry => entry.Id),
                    StringComparer.Ordinal);
            }

            normalized.Add(profile);
        }

        return normalized;
    }

    private static List<ProfileModEntry> NormalizeEntries(List<ProfileModEntry>? entries)
    {
        var normalized = new List<ProfileModEntry>();
        if (entries == null)
            return normalized;

        var seen = new HashSet<(string, string)>();
        foreach (var entry in entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id))
                continue;

            entry.Id = entry.Id.Trim();
            entry.Source = (entry.Source ?? string.Empty).Trim();
            if (seen.Add((entry.Id, entry.Source)))
                normalized.Add(entry);
        }

        return normalized;
    }

    private static ModNameStyleSettings NormalizeModNameStyleSettings(ModNameStyleSettings? settings)
    {
        if (settings == null)
            return new ModNameStyleSettings();

        settings.TagFormats ??= new();
        settings.TagPriority ??= new();
        settings.DisabledTags ??= new(StringComparer.OrdinalIgnoreCase);
        settings.ModFormats ??= new();
        return settings;
    }

    public static bool TryWrite(string path, ProfileSaveData saveData, out string? error)
    {
        error = null;
        string? tempPath = null;

        try
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new InvalidOperationException(ErrorNoWritableConfigPath);

            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                Directory.CreateDirectory(folder);

            string json = JsonSerializer.Serialize(saveData, JsonOptions);
            tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            try
            {
                if (!string.IsNullOrEmpty(tempPath) && File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception cleanupError)
            {
                error += $" Temporary file cleanup failed: {cleanupError.Message}";
            }
            return false;
        }
    }

    public static ProfileSaveData LoadOrDefault(string path)
    {
        if (!File.Exists(path))
            return new ProfileSaveData();

        string json = File.ReadAllText(path);
        return TryReadSaveDataWithProfiles(json, out var saveData) ? saveData : new ProfileSaveData();
    }

    // Startup load ladder for a corrupt save file: move the unreadable file aside to
    // "<path>.broken-<timestamp>" (never overwriting), then load the newest readable backup,
    // else a fresh default. If the set-aside itself fails, the backup (or default) is loaded
    // read-only so no save can clobber the still-corrupt file.
    public static ProfileSaveData LoadWithRecovery(
        string path,
        IReadOnlyCollection<string> configExtensions,
        DateTimeOffset timestamp,
        out bool recoveredFromBackup,
        out bool readOnly,
        out string? brokenPath)
    {
        recoveredFromBackup = false;
        readOnly = false;
        brokenPath = null;

        if (string.IsNullOrWhiteSpace(path))
        {
            readOnly = true;
            return new ProfileSaveData();
        }

        if (!File.Exists(path))
            return new ProfileSaveData();

        try
        {
            string json = File.ReadAllText(path);
            if (TryReadSaveDataWithProfiles(json, out var saveData))
                return saveData;
        }
        catch (Exception)
        {
            // Unreadable or unparsable: fall through to the recovery ladder.
        }

        bool setAside = TrySetAsideBrokenFile(path, timestamp, out brokenPath);
        if (TryLoadNewestBackup(path, configExtensions, out var backupData))
        {
            recoveredFromBackup = true;
            readOnly = !setAside;
            return backupData;
        }

        readOnly = !setAside;
        return new ProfileSaveData();
    }

    private static bool TrySetAsideBrokenFile(string path, DateTimeOffset timestamp, out string? brokenPath)
    {
        brokenPath = null;
        try
        {
            string? directory = Path.GetDirectoryName(path);
            string fileName = Path.GetFileName(path) + ".broken-" +
                timestamp.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string destination = string.IsNullOrEmpty(directory)
                ? fileName
                : FileNameCollisionRules.GetUniquePath(directory, fileName);
            File.Move(path, destination);
            brokenPath = destination;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryLoadNewestBackup(
        string path,
        IReadOnlyCollection<string> configExtensions,
        out ProfileSaveData saveData)
    {
        saveData = new ProfileSaveData();
        if (!ProfileBackupService.TryListBackups(path, configExtensions, out var backups, out _))
            return false;

        foreach (var backup in backups)
        {
            if (TryReadExisting(backup.Path, out saveData, out _))
                return true;
        }

        saveData = new ProfileSaveData();
        return false;
    }

    public static bool TryReadExisting(string path, out ProfileSaveData saveData, out string? error)
    {
        saveData = new ProfileSaveData();
        error = null;

        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                error = ErrorBackupFileNotFound;
                return false;
            }

            string json = File.ReadAllText(path);
            if (TryReadSaveDataWithProfiles(json, out saveData))
                return true;

            error = ErrorBackupFileNoProfiles;
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool TryReadSaveDataWithProfiles(string json, out ProfileSaveData saveData)
    {
        saveData = new ProfileSaveData();
        try
        {
            var loaded = JsonSerializer.Deserialize<ProfileSaveData>(json, JsonOptions);
            if (loaded != null && loaded.Profiles != null && loaded.Profiles.Count > 0)
            {
                saveData = loaded;
                return true;
            }
        }
        catch (JsonException)
        {
            var legacy = JsonSerializer.Deserialize<List<ModProfile>>(json, JsonOptions);
            if (legacy != null && legacy.Count > 0)
            {
                saveData = new ProfileSaveData { Profiles = legacy };
                return true;
            }
        }

        return false;
    }
}
