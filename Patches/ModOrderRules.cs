using System;
using System.Collections.Generic;
using System.Linq;

namespace BetterModMenu.Patches;

internal readonly record struct ModOrderMove(int FromIndex, int InsertIndex);

internal enum ModDependencyProblem
{
    None,
    Missing,
    Off,
    Old,
    LoadsBefore
}

// Plain-data dependency inputs, so the engine runs without the game. Source is opaque
// (the game's ModSource name, set by the caller); OrderIndex is the saved-list position.
internal sealed record ModDependencyRequirementInput(string Id, string? MinVersion);

internal sealed record ModDependencyEntryInput(
    string Id,
    string Source,
    bool Enabled,
    string Version,
    IReadOnlyList<ModDependencyRequirementInput> Dependencies,
    int OrderIndex);

internal sealed record ModDependencyCheck(
    ModDependencyEntryInput Mod,
    string DependencyId,
    ModDependencyEntryInput? Dependency,
    string? MinVersion,
    ModDependencyProblem Problem);

internal sealed record ModDependencyOrderViolation(
    ModDependencyEntryInput Mod,
    ModDependencyEntryInput Dependency);

internal sealed record ModDependencyEvaluation(
    IReadOnlyList<ModDependencyEntryInput> Loaded,
    IReadOnlyList<ModDependencyCheck> Checks,
    IReadOnlyList<ModDependencyEntryInput> NeededOff,
    IReadOnlyList<ModDependencyOrderViolation> OrderViolations,
    int UnmetCount);

internal static class ModOrderRules
{
    private const string UnassignedGroup = "Unassigned";

    public static bool TryBuildMove(
        IReadOnlyList<string> modIds,
        IReadOnlyDictionary<string, string> assignedGroups,
        string modId,
        int direction,
        out ModOrderMove move)
    {
        move = default;
        if (string.IsNullOrWhiteSpace(modId) || direction == 0)
            return false;

        int fromIndex = IndexOf(modIds, modId);
        if (fromIndex < 0)
            return false;

        string groupName = GetGroupName(assignedGroups, modId);
        int step = Math.Sign(direction);
        for (int index = fromIndex + step; index >= 0 && index < modIds.Count; index += step)
        {
            if (string.Equals(GetGroupName(assignedGroups, modIds[index]), groupName, StringComparison.Ordinal))
            {
                move = new ModOrderMove(fromIndex, index);
                return true;
            }
        }

        return false;
    }

    private static int IndexOf(IReadOnlyList<string> modIds, string modId)
    {
        for (int index = 0; index < modIds.Count; index++)
        {
            if (string.Equals(modIds[index], modId, StringComparison.Ordinal))
                return index;
        }

        return -1;
    }

    private static string GetGroupName(IReadOnlyDictionary<string, string> assignedGroups, string modId)
    {
        return !string.IsNullOrWhiteSpace(modId) &&
            assignedGroups.TryGetValue(modId, out string? groupName) &&
            !string.IsNullOrWhiteSpace(groupName)
                ? groupName
                : UnassignedGroup;
    }
}

internal static class ModDependencyRules
{
    // Loads definition (conservative for duplicate ids): of the entries for one id, only the
    // first enabled in OrderIndex loads; if none is enabled none loads. Dependency checks
    // read that entry. Ids match OrdinalIgnoreCase. The same entry listed twice still
    // appears twice here; the caller decides what to do with copies.
    public static ModDependencyEvaluation Evaluate(IReadOnlyList<ModDependencyEntryInput> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var (sorted, loads, representatives) = Resolve(entries);
        var loaded = new List<ModDependencyEntryInput>();
        var checks = new List<ModDependencyCheck>();
        var violations = new List<ModDependencyOrderViolation>();
        var violationKeys = new HashSet<(int Mod, int Dependency)>();
        var unmetModPositions = new HashSet<int>();

        for (int modPosition = 0; modPosition < sorted.Count; modPosition++)
        {
            if (!loads[modPosition])
                continue;

            var mod = sorted[modPosition];
            loaded.Add(mod);
            foreach (var requirement in mod.Dependencies ?? Array.Empty<ModDependencyRequirementInput>())
            {
                if (string.IsNullOrWhiteSpace(requirement.Id))
                    continue;

                ModDependencyEntryInput? dependency = null;
                ModDependencyProblem problem;
                if (!representatives.TryGetValue(requirement.Id, out int dependencyPosition))
                {
                    problem = ModDependencyProblem.Missing;
                }
                else
                {
                    dependency = sorted[dependencyPosition];
                    if (!loads[dependencyPosition])
                        problem = ModDependencyProblem.Off;
                    else if (IsOld(dependency.Version, requirement.MinVersion))
                        problem = ModDependencyProblem.Old;
                    else if (dependency.OrderIndex > mod.OrderIndex)
                        problem = ModDependencyProblem.LoadsBefore;
                    else
                        problem = ModDependencyProblem.None;
                }

                checks.Add(new ModDependencyCheck(mod, requirement.Id, dependency, requirement.MinVersion, problem));
                if (problem is ModDependencyProblem.Missing or ModDependencyProblem.Off or ModDependencyProblem.Old)
                    unmetModPositions.Add(modPosition);
                else if (problem == ModDependencyProblem.LoadsBefore &&
                    representatives.TryGetValue(requirement.Id, out int latePosition) &&
                    violationKeys.Add((modPosition, latePosition)))
                {
                    violations.Add(new ModDependencyOrderViolation(mod, sorted[latePosition]));
                }
            }
        }

        var neededOff = CollectNeededOff(sorted, loads, representatives);
        return new ModDependencyEvaluation(loaded, checks, neededOff, violations, unmetModPositions.Count);
    }

    // Stable topo-sort keyed by OrderIndex: a dependency that loads is placed before what
    // needs it, everything else keeps its relative order. Cycle members keep old order at the end.
    public static IReadOnlyList<ModDependencyEntryInput> Fixed(IReadOnlyList<ModDependencyEntryInput> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var (sorted, loads, representatives) = Resolve(entries);
        int count = sorted.Count;
        var waitingOn = new int[count];
        var dependents = new List<int>[count];
        for (int i = 0; i < count; i++)
            dependents[i] = new List<int>();

        for (int position = 0; position < count; position++)
        {
            if (!loads[position])
                continue;

            var needs = new HashSet<int>();
            foreach (var requirement in sorted[position].Dependencies ?? Array.Empty<ModDependencyRequirementInput>())
            {
                if (!string.IsNullOrWhiteSpace(requirement.Id) &&
                    representatives.TryGetValue(requirement.Id, out int dependencyPosition) &&
                    loads[dependencyPosition] &&
                    dependencyPosition != position)
                {
                    needs.Add(dependencyPosition);
                }
            }

            waitingOn[position] = needs.Count;
            foreach (int dependencyPosition in needs)
                dependents[dependencyPosition].Add(position);
        }

        var ready = new PriorityQueue<int, (int OrderIndex, int Position)>();
        for (int position = 0; position < count; position++)
        {
            if (waitingOn[position] == 0)
                ready.Enqueue(position, (sorted[position].OrderIndex, position));
        }

        var result = new List<ModDependencyEntryInput>(count);
        var placed = new bool[count];
        while (ready.TryDequeue(out int position, out _))
        {
            placed[position] = true;
            result.Add(sorted[position]);
            foreach (int dependent in dependents[position])
            {
                if (--waitingOn[dependent] == 0)
                    ready.Enqueue(dependent, (sorted[dependent].OrderIndex, dependent));
            }
        }

        for (int position = 0; position < count; position++)
        {
            if (!placed[position])
                result.Add(sorted[position]);
        }

        return result;
    }

    private static List<ModDependencyEntryInput> CollectNeededOff(
        IReadOnlyList<ModDependencyEntryInput> sorted,
        bool[] loads,
        IReadOnlyDictionary<string, int> representatives)
    {
        var needed = new List<ModDependencyEntryInput>();
        var seen = new HashSet<int>();
        var waiting = new Queue<int>();
        for (int position = 0; position < sorted.Count; position++)
        {
            if (loads[position])
                waiting.Enqueue(position);
        }

        while (waiting.TryDequeue(out int position))
        {
            foreach (var requirement in sorted[position].Dependencies ?? Array.Empty<ModDependencyRequirementInput>())
            {
                if (string.IsNullOrWhiteSpace(requirement.Id) ||
                    !representatives.TryGetValue(requirement.Id, out int dependencyPosition) ||
                    loads[dependencyPosition] ||
                    !seen.Add(dependencyPosition))
                {
                    continue;
                }

                needed.Add(sorted[dependencyPosition]);
                waiting.Enqueue(dependencyPosition);
            }
        }

        return needed;
    }

    private static (List<ModDependencyEntryInput> Sorted, bool[] Loads, Dictionary<string, int> Representatives) Resolve(
        IReadOnlyList<ModDependencyEntryInput> entries)
    {
        var seen = new HashSet<ModDependencyEntryInput>(ReferenceEqualityComparer.Instance);
        var indexed = new List<(ModDependencyEntryInput Entry, int InputIndex)>();
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] != null && seen.Add(entries[i]))
                indexed.Add((entries[i], i));
        }

        var sorted = indexed
            .OrderBy(pair => pair.Entry.OrderIndex)
            .ThenBy(pair => pair.InputIndex)
            .Select(pair => pair.Entry)
            .ToList();

        var firstById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var firstEnabledById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int position = 0; position < sorted.Count; position++)
        {
            string id = sorted[position].Id;
            if (string.IsNullOrWhiteSpace(id))
                continue;

            if (!firstById.ContainsKey(id))
                firstById[id] = position;
            if (sorted[position].Enabled && !firstEnabledById.ContainsKey(id))
                firstEnabledById[id] = position;
        }

        var representatives = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, first) in firstById)
            representatives[id] = firstEnabledById.TryGetValue(id, out int enabled) ? enabled : first;

        var loads = new bool[sorted.Count];
        for (int position = 0; position < sorted.Count; position++)
        {
            string id = sorted[position].Id;
            loads[position] = !string.IsNullOrWhiteSpace(id) &&
                firstEnabledById.TryGetValue(id, out int representative) &&
                representative == position;
        }

        return (sorted, loads, representatives);
    }

    // A named minimum must parse and be met, as the game reads them: unreadable either side is Old.
    private static bool IsOld(string? version, string? minVersion)
    {
        if (minVersion == null)
            return false;
        if (!TryParseVersion(minVersion, out var minimum))
            return true;
        if (!TryParseVersion(version, out var actual))
            return true;

        return CompareVersions(actual, minimum) < 0;
    }

    // The game's grammar: trimmed, optional "v", exactly three numeric parts, "-prerelease"
    // dot parts, "+build" ignored. Anything else is unreadable.
    private static bool TryParseVersion(string? text, out ParsedVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string value = text.Trim();
        if (value.Length > 1 && (value[0] == 'v' || value[0] == 'V'))
            value = value[1..];

        int plus = value.IndexOf('+');
        if (plus >= 0)
            value = value[..plus];

        string core = value;
        string[]? prerelease = null;
        int dash = value.IndexOf('-');
        if (dash >= 0)
        {
            core = value[..dash];
            string prereleaseText = value[(dash + 1)..];
            if (prereleaseText.Contains('-'))
                return false;
            prerelease = prereleaseText.Split('.');
        }

        string[] parts = core.Split('.');
        if (parts.Length != 3 ||
            !TryParseCorePart(parts[0], out int major) ||
            !TryParseCorePart(parts[1], out int minor) ||
            !TryParseCorePart(parts[2], out int patch))
        {
            return false;
        }

        version = new ParsedVersion(major, minor, patch, prerelease);
        return true;
    }

    private static bool TryParseCorePart(string text, out int value)
    {
        value = 0;
        if (text.Length == 0)
            return false;

        foreach (char character in text)
        {
            if (!char.IsAsciiDigit(character))
                return false;
        }

        return int.TryParse(text, out value);
    }

    private static int CompareVersions(ParsedVersion left, ParsedVersion right)
    {
        int byMajor = left.Major.CompareTo(right.Major);
        if (byMajor != 0)
            return byMajor;
        int byMinor = left.Minor.CompareTo(right.Minor);
        if (byMinor != 0)
            return byMinor;
        int byPatch = left.Patch.CompareTo(right.Patch);
        if (byPatch != 0)
            return byPatch;

        // A release is above its prereleases.
        if (left.Prerelease == null || right.Prerelease == null)
            return (left.Prerelease == null ? 1 : 0) - (right.Prerelease == null ? 1 : 0);

        for (int i = 0; i < Math.Min(left.Prerelease.Length, right.Prerelease.Length); i++)
        {
            string a = left.Prerelease[i];
            string b = right.Prerelease[i];
            bool aNumeric = IsNumericIdentifier(a);
            bool bNumeric = IsNumericIdentifier(b);
            int comparison = (aNumeric, bNumeric) switch
            {
                (true, true) => CompareNumericIdentifiers(a, b),
                (true, false) => -1,
                (false, true) => 1,
                _ => Math.Sign(string.CompareOrdinal(a, b))
            };
            if (comparison != 0)
                return comparison;
        }

        return left.Prerelease.Length.CompareTo(right.Prerelease.Length);
    }

    private static bool IsNumericIdentifier(string value)
    {
        if (value.Length == 0)
            return false;

        foreach (char character in value)
        {
            if (!char.IsAsciiDigit(character))
                return false;
        }

        return true;
    }

    private static int CompareNumericIdentifiers(string a, string b)
    {
        string left = a.TrimStart('0');
        string right = b.TrimStart('0');
        if (left.Length != right.Length)
            return left.Length.CompareTo(right.Length);
        return Math.Sign(string.CompareOrdinal(left, right));
    }

    private readonly record struct ParsedVersion(int Major, int Minor, int Patch, string[]? Prerelease);
}
