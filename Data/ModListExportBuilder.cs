using System.Text;

namespace BetterModMenu.Data;

internal sealed class InstalledModExportInput
{
    public string ModId { get; init; } = string.Empty;
    public bool Enabled { get; init; }
    public string ManifestPath { get; init; } = string.Empty;
    public string WorkshopUrl { get; init; } = string.Empty;
    // "SteamWorkshop" / "ModsDirectory"; empty means derive from WorkshopUrl.
    public string Source { get; init; } = string.Empty;
}

internal sealed class ModListExportRow
{
    public string ModId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public bool Enabled { get; init; }
    public string Group { get; init; } = string.Empty;
    public string WorkshopUrl { get; init; } = string.Empty;
    public string Alias { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
}

// One mod row read from an imported list. Ids and names from the file are data only:
// they are never used as filesystem paths.
internal sealed class ModListImportEntry
{
    public string ModId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public string Group { get; init; } = string.Empty;
    public string WorkshopUrl { get; init; } = string.Empty;
    public string Source { get; init; } = ModListExportBuilder.SourceLocal;
    public string Alias { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public string Tags { get; init; } = string.Empty;
}

internal sealed class ModListImportResult
{
    public List<ModListImportEntry> Entries { get; init; } = new();
    public string? Error { get; init; }
    public List<string> Warnings { get; init; } = new();
    public bool Success => Error == null;
}

// Which existing values an import may replace instead of only filling empty ones.
// A blank value in the list never clears anything, with or without these.
internal sealed class ModListImportReplaceOptions
{
    public bool Group { get; init; }
    public bool Alias { get; init; }
    public bool Notes { get; init; }
    public bool Tags { get; init; }
}

// Null fields mean "leave as it is"; a blank list value never produces a change.
internal sealed class ModListImportAnnotationChange
{
    public string ModId { get; init; } = string.Empty;
    public string? Alias { get; init; }
    public string? Notes { get; init; }
    public string? Tags { get; init; }
}

// What an import would do, compared with the installed mods right now. Pure: built
// from entries plus snapshots of installed state, groups and annotations.
internal sealed class ModListImportPlan
{
    // Counts over the listed mods (duplicates collapsed by id + workshop link).
    public int EnabledCount { get; init; }
    public int DisabledCount { get; init; }
    // Installed mods the list names, already in the wanted state / turned on / turned off.
    public int SameCount { get; init; }
    public int WillEnableCount { get; init; }
    public int WillDisableCount { get; init; }
    // Installed mods the list does not name; the new profile keeps their current state.
    public int UnlistedCount { get; init; }
    // Listed mods that are not installed, kept in the new profile by id (+ workshop link).
    public List<ModListImportEntry> Missing { get; init; } = new();
    public int MissingCount => Missing.Count;
    // Source-aware entries (Id, Source, Enabled, workshop link) for the new profile:
    // every installed mod plus every missing mod.
    public List<ModListImportEntry> ProfileEntries { get; init; } = new();
    public List<string> NewGroups { get; init; } = new();
    public Dictionary<string, string> GroupAssignments { get; init; } = new(StringComparer.Ordinal);
    public List<ModListImportAnnotationChange> AnnotationChanges { get; init; } = new();
    public int DetailCount => AnnotationChanges.Sum(change =>
        (change.Alias != null ? 1 : 0) + (change.Notes != null ? 1 : 0) + (change.Tags != null ? 1 : 0));
}

internal static class ModListExportBuilder
{
    public const string ErrorNoExportDirectory = "No export directory was provided.";

    public const string SourceWorkshop = "SteamWorkshop";
    public const string SourceLocal = "ModsDirectory";

    // Import caps. Anything over a cap is rejected or shortened and reported in Warnings.
    public const int MaxImportRows = 5000;
    public const int MaxImportTextLength = 1_000_000;
    public const int MaxModIdLength = 200;
    public const int MaxNameLength = 200;
    public const int MaxGroupLength = 40;
    public const int MaxAliasLength = 80;
    public const int MaxTagLength = 40;
    public const int MaxTagsPerMod = 20;
    public const int MaxTagsLength = 500;
    private const int MaxWarnings = 50;
    private const int MaxPreviewMissingLines = 50;

    private const string WorkshopUrlPrefix = "https://steamcommunity.com/sharedfiles/filedetails/?id=";

    // Existing columns first for compatibility; Source appended last. Header-by-name
    // readers (ours and SpireModManager's) ignore or read it by name, and the value is
    // derivable from the workshop link when a reader does not use it.
    private static readonly string[] Header = ["Mod Id", "Name", "Version", "Enabled", "Group", "Workshop Link", "Alias", "Notes", "Source"];

    // Rows keep the caller's order: the game's ModList load order, not a sort.
    public static List<ModListExportRow> BuildRows(
        IEnumerable<InstalledModExportInput> mods,
        IReadOnlyDictionary<string, string> assignedGroups,
        string unassignedGroup,
        IReadOnlyDictionary<string, ModAnnotation>? annotations = null)
    {
        return mods
            .Select(mod => BuildRow(mod, assignedGroups, unassignedGroup, annotations))
            .ToList();
    }

    public static string BuildCsv(IEnumerable<ModListExportRow> rows)
    {
        var builder = new StringBuilder();
        AppendCsvRow(builder, Header);

        foreach (var row in rows)
        {
            AppendCsvRow(builder,
                row.ModId,
                row.Name,
                row.Version,
                row.Enabled ? "TRUE" : "FALSE",
                row.Group,
                row.WorkshopUrl,
                row.Alias,
                row.Notes,
                ResolveSource(row.Source, row.WorkshopUrl));
        }

        return builder.ToString();
    }

    public static bool TryWriteCsv(string directory, IEnumerable<ModListExportRow> rows, DateTimeOffset timestamp, out string exportPath, out string? error)
    {
        exportPath = string.Empty;
        error = null;

        try
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException(ErrorNoExportDirectory);

            Directory.CreateDirectory(directory);
            exportPath = GetUniqueExportPath(directory, timestamp);
            File.WriteAllText(exportPath, BuildCsv(rows), Encoding.UTF8);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            exportPath = string.Empty;
            return false;
        }
    }

    public static string BuildExportFileName(DateTimeOffset timestamp)
    {
        return $"mod_list.{timestamp.UtcDateTime:yyyyMMdd-HHmmss}.csv";
    }

    // --- Import: forgiving pure reader -------------------------------------
    // BOM, CRLF/LF/CR, comma/semicolon/tab sniffed from the header line, columns
    // found by header name in any order or case. Only the Mod Id and Enabled
    // columns are required; a blank Enabled value means enabled.

    public static ModListImportResult ParseImport(string? text)
    {
        var warnings = new List<string>();
        void Warn(string message)
        {
            if (warnings.Count < MaxWarnings)
                warnings.Add(message);
        }

        if (string.IsNullOrWhiteSpace(text?.TrimStart('\uFEFF')))
            return new ModListImportResult { Error = "The import text is empty.", Warnings = warnings };

        if (text!.Length > MaxImportTextLength)
            return new ModListImportResult { Error = $"The import text is over {MaxImportTextLength} characters. Paste a smaller list.", Warnings = warnings };

        var records = ParseRecords(text);
        if (records.Count == 0)
            return new ModListImportResult { Error = "The import text is empty.", Warnings = warnings };

        if (records.Count - 1 > MaxImportRows)
            return new ModListImportResult { Error = $"The import list has more than {MaxImportRows} rows. Import a smaller list.", Warnings = warnings };

        var header = records[0];
        int Column(params string[] names)
        {
            for (int i = 0; i < header.Count; i++)
            {
                string cell = header[i].Trim();
                if (names.Any(name => string.Equals(cell, name, StringComparison.OrdinalIgnoreCase)))
                    return i;
            }
            return -1;
        }

        int idColumn = Column("Mod Id", "Id", "ModId");
        int enabledColumn = Column("Enabled");
        int nameColumn = Column("Name");
        int groupColumn = Column("Group", "Category");
        int workshopColumn = Column("Workshop Link", "Workshop Id", "WorkshopLink", "WorkshopId");
        int sourceColumn = Column("Source");
        int aliasColumn = Column("Alias");
        int notesColumn = Column("Note", "Notes");
        int tagsColumn = Column("Tag", "Tags");

        if (idColumn < 0)
            return new ModListImportResult { Error = "The import list has no Mod Id column.", Warnings = warnings };
        if (enabledColumn < 0)
            return new ModListImportResult { Error = "The import list has no Enabled column.", Warnings = warnings };

        string Cell(List<string> record, int column)
        {
            return column >= 0 && column < record.Count ? UnguardFormulaPrefix(record[column].Trim()) : string.Empty;
        }

        var entries = new List<ModListImportEntry>();
        for (int r = 1; r < records.Count; r++)
        {
            var record = records[r];
            string modId = Cell(record, idColumn);
            if (modId.Length == 0)
                continue;
            if (modId.Length > MaxModIdLength)
            {
                Warn($"Skipped a row whose mod id is over {MaxModIdLength} characters.");
                continue;
            }

            string enabledRaw = Cell(record, enabledColumn);
            if (!TryParseEnabled(enabledRaw, out bool enabled))
            {
                string shown = enabledRaw.Length > 100 ? enabledRaw[..100] : enabledRaw;
                return new ModListImportResult
                {
                    Error = $"Invalid Enabled value '{shown}' for mod '{modId}'. Use TRUE/FALSE, yes/no or 1/0.",
                    Warnings = warnings
                };
            }

            string group = OneLine(Cell(record, groupColumn));
            // Our exports write the unassigned group name for "no group"; it is not a group to create.
            if (string.Equals(group, "Unassigned", StringComparison.Ordinal))
                group = string.Empty;
            if (group.Length > MaxGroupLength)
            {
                group = group[..MaxGroupLength].TrimEnd();
                Warn($"Group for '{modId}' was shortened to {MaxGroupLength} characters.");
            }

            string alias = OneLine(Cell(record, aliasColumn));
            if (alias.Length > MaxAliasLength)
            {
                alias = alias[..MaxAliasLength].TrimEnd();
                Warn($"Alias for '{modId}' was shortened to {MaxAliasLength} characters.");
            }

            string name = OneLine(Cell(record, nameColumn));
            if (name.Length > MaxNameLength)
            {
                name = name[..MaxNameLength].TrimEnd();
                Warn($"Name for '{modId}' was shortened to {MaxNameLength} characters.");
            }

            string notes = NormalizeNotes(Cell(record, notesColumn));
            if (notes.Length > ModAnnotationRules.MaxNotesLength)
            {
                notes = notes[..ModAnnotationRules.MaxNotesLength].TrimEnd();
                Warn($"Notes for '{modId}' were shortened to {ModAnnotationRules.MaxNotesLength} characters.");
            }

            string workshopUrl = CanonicalizeWorkshopUrl(Cell(record, workshopColumn));
            string tags = NormalizeTags(Cell(record, tagsColumn), modId, Warn);

            entries.Add(new ModListImportEntry
            {
                ModId = modId,
                Name = name,
                Enabled = enabled,
                Group = group,
                WorkshopUrl = workshopUrl,
                Source = ResolveSource(Cell(record, sourceColumn), workshopUrl),
                Alias = alias,
                Notes = notes,
                Tags = tags
            });
        }

        if (entries.Count == 0)
            return new ModListImportResult { Error = "The import list has no mod rows.", Warnings = warnings };

        return new ModListImportResult { Entries = entries, Warnings = warnings };
    }

    // The one canonical workshop form: a digits-only published file id rebuilt as a
    // steamcommunity link, or empty. A pasted list can hold any address; nothing else
    // is ever shown as a workshop link or opened.
    public static string CanonicalizeWorkshopUrl(string? value)
    {
        string text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
            return string.Empty;

        if (IsDigits(text) && text.Length <= 20 && ulong.TryParse(text, out ulong bareId) && bareId > 0)
            return WorkshopUrlPrefix + bareId;

        for (int i = 0; i + 3 < text.Length; i++)
        {
            bool atParameter = (text[i] == '?' || text[i] == '&')
                && (text[i + 1] == 'i' || text[i + 1] == 'I')
                && (text[i + 2] == 'd' || text[i + 2] == 'D')
                && text[i + 3] == '=';
            if (!atParameter)
                continue;

            int end = i + 4;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
                end++;
            string digits = text[(i + 4)..end];
            if (digits.Length is >= 1 and <= 20 && ulong.TryParse(digits, out ulong id) && id > 0)
                return WorkshopUrlPrefix + id;
            return string.Empty;
        }

        return string.Empty;
    }

    // Plain text for a BBCode label: user text (mod ids, names, groups) can never
    // become markup. '[' is the only character that starts a tag.
    public static string EscapeBbCode(string? value)
    {
        return (value ?? string.Empty).Replace("[", "[lb]");
    }

    public static string BuildImportProfileName(string? requested, IEnumerable<string> existingNames)
    {
        var taken = new HashSet<string>(existingNames ?? [], StringComparer.OrdinalIgnoreCase);
        string name = OneLine(requested ?? string.Empty);
        if (name.Length > MaxGroupLength)
            name = name[..MaxGroupLength].TrimEnd();

        // Strip a trailing " (n)" so re-suggesting a taken name numbers from the bare name.
        int suffixStart = name.LastIndexOf(" (", StringComparison.Ordinal);
        if (suffixStart >= 0 && name.EndsWith(')'))
        {
            string digits = name[(suffixStart + 2)..^1];
            if (digits.Length > 0 && IsDigits(digits))
                name = name[..suffixStart].TrimEnd();
        }

        if (name.Length == 0)
            name = "Imported profile";
        if (!taken.Contains(name))
            return name;

        for (int n = 1; ; n++)
        {
            string candidate = $"{name} ({n})";
            if (!taken.Contains(candidate))
                return candidate;
        }
    }

    // --- Import: pure plan ---------------------------------------------------
    // Listed installed mods take the list's state (on when any of its rows is on);
    // unlisted installed mods keep their current state in the new profile; listed
    // mods that are not installed are kept by id and workshop link. Group, alias,
    // notes and tags fill in only empty values unless the replace flag is set.

    public static ModListImportPlan PlanImport(
        IReadOnlyList<ModListImportEntry> entries,
        IReadOnlyList<InstalledModExportInput> installedMods,
        IReadOnlyDictionary<string, string> assignedGroups,
        IReadOnlyList<string> customGroups,
        IReadOnlyDictionary<string, ModAnnotation>? annotations,
        string unassignedGroup,
        ModListImportReplaceOptions? replace = null)
    {
        replace ??= new ModListImportReplaceOptions();

        var installedById = new Dictionary<string, InstalledModExportInput>(StringComparer.Ordinal);
        foreach (var installed in installedMods)
        {
            if (!string.IsNullOrWhiteSpace(installed.ModId) && !installedById.ContainsKey(installed.ModId))
                installedById[installed.ModId] = installed;
        }

        var rowsById = new Dictionary<string, List<ModListImportEntry>>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.ModId))
                continue;
            if (!rowsById.TryGetValue(entry.ModId, out var rows))
                rowsById[entry.ModId] = rows = new List<ModListImportEntry>();
            rows.Add(entry);
        }

        // Listed counts collapse duplicates by id + workshop link, like the preview names them.
        var collapsedListed = entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry.ModId))
            .GroupBy(entry => (entry.ModId, entry.WorkshopUrl))
            .Select(group => group.Any(row => row.Enabled))
            .ToList();
        int enabledCount = collapsedListed.Count(on => on);
        int disabledCount = collapsedListed.Count - enabledCount;

        var profileEntries = new List<ModListImportEntry>();
        var missing = new List<ModListImportEntry>();
        int same = 0, willEnable = 0, willDisable = 0, unlisted = 0;

        foreach (var installed in installedById.Values)
        {
            if (!rowsById.TryGetValue(installed.ModId, out var rows))
            {
                unlisted++;
                profileEntries.Add(new ModListImportEntry
                {
                    ModId = installed.ModId,
                    Enabled = installed.Enabled,
                    WorkshopUrl = installed.WorkshopUrl,
                    Source = ResolveSource(installed.Source, installed.WorkshopUrl)
                });
                continue;
            }

            bool listedEnabled = rows.Any(row => row.Enabled);
            if (listedEnabled == installed.Enabled)
                same++;
            else if (listedEnabled)
                willEnable++;
            else
                willDisable++;

            profileEntries.Add(new ModListImportEntry
            {
                ModId = installed.ModId,
                Name = rows.Select(row => row.Name).FirstOrDefault(name => name.Length > 0) ?? string.Empty,
                Enabled = listedEnabled,
                WorkshopUrl = installed.WorkshopUrl.Length > 0
                    ? installed.WorkshopUrl
                    : rows.Select(row => row.WorkshopUrl).FirstOrDefault(url => url.Length > 0) ?? string.Empty,
                Source = ResolveSource(installed.Source, installed.WorkshopUrl)
            });
        }

        foreach (var group in entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry.ModId) && !installedById.ContainsKey(entry.ModId))
            .GroupBy(entry => (entry.ModId, entry.WorkshopUrl)))
        {
            var first = group.First();
            var missingEntry = new ModListImportEntry
            {
                ModId = group.Key.ModId,
                Name = group.Select(row => row.Name).FirstOrDefault(name => name.Length > 0) ?? string.Empty,
                Enabled = group.Any(row => row.Enabled),
                Group = first.Group,
                WorkshopUrl = group.Key.WorkshopUrl,
                Source = ResolveSource(first.Source, group.Key.WorkshopUrl),
                Alias = first.Alias,
                Notes = first.Notes,
                Tags = first.Tags
            };
            missing.Add(missingEntry);
            profileEntries.Add(missingEntry);
        }

        var newGroups = new List<string>();
        var groupAssignments = new Dictionary<string, string>(StringComparer.Ordinal);
        var annotationChanges = new List<ModListImportAnnotationChange>();

        foreach ((string modId, var rows) in rowsById)
        {
            string First(Func<ModListImportEntry, string> value) =>
                rows.Select(value).FirstOrDefault(v => v.Length > 0) ?? string.Empty;

            string wantedGroup = First(row => row.Group);
            if (string.Equals(wantedGroup, unassignedGroup, StringComparison.Ordinal))
                wantedGroup = string.Empty;
            if (wantedGroup.Length > 0)
            {
                assignedGroups.TryGetValue(modId, out string? currentGroup);
                if (replace.Group || string.IsNullOrWhiteSpace(currentGroup))
                {
                    string? resolved = customGroups.FirstOrDefault(name => string.Equals(name, wantedGroup, StringComparison.OrdinalIgnoreCase))
                        ?? newGroups.FirstOrDefault(name => string.Equals(name, wantedGroup, StringComparison.OrdinalIgnoreCase));
                    if (resolved == null)
                    {
                        resolved = wantedGroup;
                        newGroups.Add(resolved);
                    }
                    if (!string.Equals(resolved, currentGroup, StringComparison.Ordinal))
                        groupAssignments[modId] = resolved;
                }
            }

            ModAnnotation mine = annotations != null && annotations.TryGetValue(modId, out ModAnnotation? annotation) && annotation != null
                ? annotation
                : new ModAnnotation();
            string? Taken(string value, string? current, bool replaces) =>
                value.Length > 0 && (string.IsNullOrEmpty(current) || replaces) && value != current ? value : null;

            string? newAlias = Taken(First(row => row.Alias), mine.Alias, replace.Alias);
            string? newNotes = Taken(First(row => row.Notes), mine.Notes, replace.Notes);
            string? newTags = Taken(First(row => row.Tags), null, replace.Tags);
            if (newAlias != null || newNotes != null || newTags != null)
            {
                annotationChanges.Add(new ModListImportAnnotationChange
                {
                    ModId = modId,
                    Alias = newAlias,
                    Notes = newNotes,
                    Tags = newTags
                });
            }
        }

        return new ModListImportPlan
        {
            EnabledCount = enabledCount,
            DisabledCount = disabledCount,
            SameCount = same,
            WillEnableCount = willEnable,
            WillDisableCount = willDisable,
            UnlistedCount = unlisted,
            Missing = missing,
            ProfileEntries = profileEntries,
            NewGroups = newGroups,
            GroupAssignments = groupAssignments,
            AnnotationChanges = annotationChanges
        };
    }

    // BBCode preview text. Every user-supplied string goes through EscapeBbCode.
    public static string BuildImportPreviewText(ModListImportPlan plan, string profileName)
    {
        var lines = new List<string>
        {
            $"New profile: [b]{EscapeBbCode(profileName)}[/b] (created after the active profile)"
        };

        string contains = plan.DisabledCount > 0
            ? $"{plan.EnabledCount} enabled, {plan.DisabledCount} disabled in the list"
            : $"{plan.EnabledCount} enabled in the list";
        lines.Add($"  \u2022  {contains}");
        lines.Add(string.Empty);
        lines.Add("Changes compared with now:");

        if (plan.WillEnableCount > 0)
            lines.Add($"  \u2022  {plan.WillEnableCount} turned on");
        if (plan.WillDisableCount > 0)
            lines.Add($"  \u2022  {plan.WillDisableCount} turned off");
        if (plan.SameCount > 0)
            lines.Add($"  \u2022  {plan.SameCount} already match");
        if (plan.UnlistedCount > 0)
            lines.Add($"  \u2022  {plan.UnlistedCount} not listed (kept as they are)");
        if (plan.NewGroups.Count > 0)
            lines.Add($"  \u2022  {plan.NewGroups.Count} new group(s)");
        if (plan.DetailCount > 0)
            lines.Add($"  \u2022  {plan.DetailCount} alias, notes or tag value(s) would be set");
        if (plan.WillEnableCount == 0 && plan.WillDisableCount == 0 && plan.GroupAssignments.Count == 0 && plan.DetailCount == 0)
            lines.Add("  \u2022  No changes compared with now");

        if (plan.Missing.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add($"Not installed ({plan.Missing.Count}) \u2014 kept in the new profile:");
            foreach (var entry in plan.Missing.Take(MaxPreviewMissingLines))
            {
                string label = entry.Name.Length > 0 ? entry.Name : entry.ModId;
                string suffix = string.Empty;
                if (entry.WorkshopUrl.Length > 0)
                {
                    int separator = entry.WorkshopUrl.LastIndexOf('=');
                    if (separator >= 0 && separator + 1 < entry.WorkshopUrl.Length)
                        suffix = $" ({entry.WorkshopUrl[(separator + 1)..]})";
                }
                string off = entry.Enabled ? string.Empty : " (off)";
                lines.Add($"  \u2022  [b]{EscapeBbCode(label + suffix)}[/b]{EscapeBbCode(off)}");
            }
            if (plan.Missing.Count > MaxPreviewMissingLines)
                lines.Add($"  \u2022  ... and {plan.Missing.Count - MaxPreviewMissingLines} more");
        }

        return string.Join("\n", lines);
    }

    private static ModListExportRow BuildRow(
        InstalledModExportInput mod,
        IReadOnlyDictionary<string, string> assignedGroups,
        string unassignedGroup,
        IReadOnlyDictionary<string, ModAnnotation>? annotations)
    {
        ModManifestInfo manifestInfo = new();
        if (!string.IsNullOrWhiteSpace(mod.ManifestPath) && File.Exists(mod.ManifestPath))
            ManifestScanner.TryReadManifestInfo(mod.ManifestPath, mod.ModId, out manifestInfo);

        string modId = string.IsNullOrWhiteSpace(manifestInfo.Id) ? mod.ModId : manifestInfo.Id;
        ModAnnotation annotation = annotations != null && annotations.TryGetValue(modId, out ModAnnotation? value)
            ? value
            : new ModAnnotation();
        return new ModListExportRow
        {
            ModId = modId,
            Name = manifestInfo.Name,
            Version = manifestInfo.Version,
            Enabled = mod.Enabled,
            Group = assignedGroups.TryGetValue(modId, out string? group) && !string.IsNullOrWhiteSpace(group)
                ? group
                : unassignedGroup,
            WorkshopUrl = mod.WorkshopUrl,
            Alias = annotation.Alias,
            Notes = annotation.Notes,
            Source = ResolveSource(mod.Source, mod.WorkshopUrl)
        };
    }

    private static string ResolveSource(string? source, string workshopUrl)
    {
        if (workshopUrl.Length > 0)
            return SourceWorkshop;
        if (string.Equals(source, SourceWorkshop, StringComparison.OrdinalIgnoreCase))
            return SourceWorkshop;
        return SourceLocal;
    }

    private static bool TryParseEnabled(string value, out bool enabled)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "true":
            case "yes":
            case "1":
            case "":
                enabled = true;
                return true;
            case "false":
            case "no":
            case "0":
                enabled = false;
                return true;
            default:
                enabled = false;
                return false;
        }
    }

    private static string NormalizeTags(string value, string modId, Action<string> warn)
    {
        var tags = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string tag = OneLine(part);
            if (tag.Length == 0)
                continue;
            if (tag.Length > MaxTagLength)
            {
                tag = tag[..MaxTagLength].TrimEnd();
                warn($"A tag for '{modId}' was shortened to {MaxTagLength} characters.");
            }
            if (tags.Count >= MaxTagsPerMod)
            {
                warn($"Tags for '{modId}' were limited to {MaxTagsPerMod}.");
                break;
            }
            if (seen.Add(tag))
                tags.Add(tag);
        }

        string joined = string.Join(", ", tags);
        if (joined.Length > MaxTagsLength)
        {
            joined = joined[..MaxTagsLength].TrimEnd();
            warn($"Tags for '{modId}' were shortened to {MaxTagsLength} characters.");
        }
        return joined;
    }

    private static string OneLine(string value)
    {
        return string.Join(" ", value.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string NormalizeNotes(string value)
    {
        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
    }

    private static bool IsDigits(string value)
    {
        return value.Length > 0 && value.All(char.IsAsciiDigit);
    }

    // The CSV records in text, each a list of values (blank lines skipped), with the
    // separator sniffed from the first line that has text.
    private static List<List<string>> ParseRecords(string text)
    {
        int start = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;
        char separator = SniffSeparator(text, start);

        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;

        void EndRecord()
        {
            record.Add(field.ToString());
            field.Clear();
            if (record.Count > 1 || record[0].Trim().Length > 0)
                records.Add(record);
            record = new List<string>();
        }

        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (c == separator)
            {
                record.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                EndRecord();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || record.Count > 0)
            EndRecord();

        return records;
    }

    private static char SniffSeparator(string text, int start)
    {
        string firstLine = string.Empty;
        foreach (string line in text[start..].Split(['\r', '\n']))
        {
            if (line.Trim().Length > 0)
            {
                firstLine = line;
                break;
            }
        }

        char separator = ',';
        int best = firstLine.Count(c => c == ',');
        foreach (char candidate in new[] { ';', '\t' })
        {
            int count = firstLine.Count(c => c == candidate);
            if (count > best)
            {
                best = count;
                separator = candidate;
            }
        }
        return separator;
    }

    private static void AppendCsvRow(StringBuilder builder, params string[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (i > 0)
                builder.Append(',');
            AppendCsvValue(builder, values[i]);
        }

        builder.AppendLine();
    }

    private static void AppendCsvValue(StringBuilder builder, string value)
    {
        string safeValue = NeutralizeFormulaPrefix(value);
        if (!RequiresEscaping(safeValue))
        {
            builder.Append(safeValue);
            return;
        }

        builder.Append('"');
        builder.Append(safeValue.Replace("\"", "\"\""));
        builder.Append('"');
    }

    private static string NeutralizeFormulaPrefix(string value)
    {
        return value.Length > 0 && IsFormulaPrefix(value[0]) ? "'" + value : value;
    }

    // Reading back our own (and similar) exports: drop the guard apostrophe again.
    private static string UnguardFormulaPrefix(string value)
    {
        return value.Length > 1 && value[0] == '\'' && IsFormulaPrefix(value[1]) ? value[1..] : value;
    }

    private static bool IsFormulaPrefix(char value)
    {
        return value is '=' or '+' or '-' or '@' or '\t' or '\r';
    }

    private static bool RequiresEscaping(string value)
    {
        return value.Contains(',') || value.Contains('"') || value.Contains('\r') || value.Contains('\n');
    }

    private static string GetUniqueExportPath(string directory, DateTimeOffset timestamp)
    {
        string fileName = BuildExportFileName(timestamp);
        return FileNameCollisionRules.GetUniquePath(directory, fileName);
    }
}
