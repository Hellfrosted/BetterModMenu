namespace BetterModMenu.Data;

internal static class ModAnnotationRules
{
    public const int MaxAliasLength = 120;
    public const int MaxNotesLength = 4000;
    public const int MaxTagCount = 32;
    public const int MaxTagLength = 40;
    public const int MaxTagsTextLength = MaxTagCount * (MaxTagLength + 2);

    public static bool TryNormalize(string? alias, string? notes, out ModAnnotation annotation, out string? error)
    {
        return TryNormalize(alias, notes, (IEnumerable<string>?)null, out annotation, out error);
    }

    public static bool TryNormalize(string? alias, string? notes, string? tagsText, out ModAnnotation annotation, out string? error)
    {
        return TryNormalize(alias, notes, NormalizeTags(tagsText), out annotation, out error);
    }

    public static bool TryNormalize(string? alias, string? notes, IEnumerable<string>? tags, out ModAnnotation annotation, out string? error)
    {
        string normalizedAlias = (alias ?? string.Empty).Trim();
        string normalizedNotes = (notes ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();

        if (normalizedAlias.Length > MaxAliasLength)
        {
            annotation = new ModAnnotation();
            error = $"Alias must be {MaxAliasLength} characters or fewer.";
            return false;
        }

        if (normalizedNotes.Length > MaxNotesLength)
        {
            annotation = new ModAnnotation();
            error = $"Notes must be {MaxNotesLength} characters or fewer.";
            return false;
        }

        annotation = new ModAnnotation { Alias = normalizedAlias, Notes = normalizedNotes, Tags = NormalizeTags(tags) };
        error = null;
        return true;
    }

    public static List<string> NormalizeTags(string? tagsText)
    {
        if (string.IsNullOrWhiteSpace(tagsText))
            return new List<string>();

        return NormalizeTags(tagsText.Split(','));
    }

    public static List<string> NormalizeTags(IEnumerable<string>? tags)
    {
        var normalized = new List<string>();
        if (tags == null)
            return normalized;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? tag in tags)
        {
            string value = TruncateTag((tag ?? string.Empty).Trim());
            if (value.Length == 0 || !seen.Add(value))
                continue;

            normalized.Add(value);
            if (normalized.Count >= MaxTagCount)
                break;
        }

        return normalized;
    }

    public static string FormatTags(IEnumerable<string>? tags)
    {
        return string.Join(", ", NormalizeTags(tags));
    }

    public static string FormatTagsText(string? tagsText)
    {
        return string.Join(", ", NormalizeTags(tagsText));
    }

    // Search hook for the search slice: match each returned tag as a bare word,
    // and match "#tag" as a whole-tag (case-insensitive) query. Null Tags -> empty.
    public static IReadOnlyList<string> GetTags(ModAnnotation? annotation)
    {
        return annotation?.Tags == null ? Array.Empty<string>() : NormalizeTags(annotation.Tags);
    }

    public static bool HasTags(ModAnnotation? annotation)
    {
        return GetTags(annotation).Count > 0;
    }

    public static bool IsEmpty(ModAnnotation? annotation)
    {
        return annotation == null ||
            (string.IsNullOrWhiteSpace(annotation.Alias) &&
             string.IsNullOrWhiteSpace(annotation.Notes) &&
             GetTags(annotation).Count == 0);
    }

    private static string TruncateTag(string tag)
    {
        if (tag.Length <= MaxTagLength)
            return tag;

        string truncated = tag[..MaxTagLength];
        // Avoid splitting a surrogate pair at the cut.
        if (char.IsHighSurrogate(truncated[^1]))
            truncated = truncated[..^1];

        return truncated.TrimEnd();
    }

    public static Dictionary<string, ModAnnotation> NormalizeDictionary(Dictionary<string, ModAnnotation>? annotations)
    {
        var normalized = new Dictionary<string, ModAnnotation>(StringComparer.Ordinal);
        if (annotations == null)
            return normalized;

        foreach ((string modId, ModAnnotation? annotation) in annotations)
        {
            if (string.IsNullOrWhiteSpace(modId) || annotation == null)
                continue;

            var value = new ModAnnotation
            {
                Alias = (annotation.Alias ?? string.Empty).Trim(),
                Notes = (annotation.Notes ?? string.Empty)
                    .Replace("\r\n", "\n", StringComparison.Ordinal)
                    .Replace('\r', '\n')
                    .Trim(),
                Tags = NormalizeTags(annotation.Tags)
            };

            if (!string.IsNullOrEmpty(value.Alias) || !string.IsNullOrEmpty(value.Notes) || value.Tags.Count > 0)
                normalized[modId.Trim()] = value;
        }

        return normalized;
    }
}
