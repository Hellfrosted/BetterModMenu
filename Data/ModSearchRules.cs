using System.Globalization;
using System.Text;

namespace BetterModMenu.Data;

internal enum ModShowFilter
{
    All,
    Enabled,
    Disabled
}

internal sealed class ModSearchDocument(string modId, string name)
{
    public string ModId { get; } = modId;
    public string Name { get; } = name;
    public string Author { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Alias { get; init; } = string.Empty;
    public string Notes { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public IReadOnlyList<string> Dependencies { get; init; } = Array.Empty<string>();
    public string Group { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public string WorkshopId { get; init; } = string.Empty;
    public string WorkshopUrl { get; init; } = string.Empty;
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public bool AffectsGameplay { get; init; }
    public bool IsLibrary { get; init; }
    public bool IsUncategorized { get; init; }

    // Normalized fields built once per (cached) document instead of per keystroke.
    internal IReadOnlyList<ModSearchRules.SearchField>? PreparedFields { get; set; }
}

internal sealed class ModSearchResult
{
    public string ModId { get; init; } = string.Empty;
    public int Score { get; init; }
    public string MatchReason { get; init; } = string.Empty;
    public string MatchReasonKey { get; init; } = string.Empty;
    public IReadOnlyList<string> MatchFields { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MatchFieldKeys { get; init; } = Array.Empty<string>();
}

// Search grammar (compact form of the SpireModManager rules):
//   terms are AND-ed by juxtaposition; OR and "|" bind TIGHTER than that space-AND,
//   so "#a OR #b #c" reads "(#a OR #b) #c"; NOT (or a leading "-") negates the next term
//   or bracketed group and binds tighter than OR; brackets group.
//   Word terms keep the scored fuzzy matching. #tag is a whole workshop tag, @author is
//   the whole author (both case-insensitive), "quoted" is exact text, and bare state
//   words (enabled, disabled, workshop, local, installed, uncategorized, note, renamed,
//   gameplay, library) are whole-name predicates. Uppercase OR/AND/NOT are always
//   operators; lowercase ones are operators only between non-word terms, so a mod named
//   "Rock and Stone" is still found by typing it. Parsing never throws: dangling
//   operators, missing brackets and punctuation-only input degrade to no search.
internal static class ModSearchRules
{
    private const int ExactIdOrNameScore = 1200;
    private const int PrefixIdOrNameScore = 1100;
    private const int TagScore = 800;
    private const int FuzzyNameScore = 780;
    private const int FuzzyIdScore = 740;
    private const int DependencyScore = 620;
    private const int WorkshopScore = 580;
    private const int ExactTextScore = 1000;
    private const int ExactNormalizedScore = 600;
    private const int MetadataScore = 450;
    private const int DescriptionScore = 260;

    public static List<ModSearchResult> Search(IEnumerable<ModSearchDocument> documents, string query)
    {
        if (!HasTerms(query))
            return new List<ModSearchResult>();

        return Evaluate(documents, query, ModShowFilter.All)
            .OrderByDescending(result => result.Score)
            .ThenBy(result => result.ModId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Matching documents in document order (no score reordering), so the UI can filter in place.
    public static List<ModSearchResult> Evaluate(
        IEnumerable<ModSearchDocument> documents,
        string? query,
        ModShowFilter showFilter)
    {
        Clause? root = string.IsNullOrWhiteSpace(query) ? null : ParseQuery(query);
        var results = new List<ModSearchResult>();
        foreach (ModSearchDocument document in documents)
        {
            if (!MatchesShowFilter(document, showFilter))
                continue;

            if (root == null)
            {
                results.Add(new ModSearchResult { ModId = document.ModId });
                continue;
            }

            var (matched, score, fields, bestField) = EvaluateClause(root, document);
            if (!matched)
                continue;

            SearchReason reason = BuildReason(bestField);
            results.Add(new ModSearchResult
            {
                ModId = document.ModId,
                Score = score,
                MatchReason = reason.Fallback,
                MatchReasonKey = reason.Key,
                MatchFields = fields,
                MatchFieldKeys = fields.Select(field => BuildReason(field).Key).ToArray()
            });
        }

        return results;
    }

    public static bool MatchesShowFilter(ModSearchDocument document, ModShowFilter showFilter)
    {
        return showFilter switch
        {
            ModShowFilter.Enabled => document.Enabled,
            ModShowFilter.Disabled => !document.Enabled,
            _ => true
        };
    }

    public static bool HasTerms(string? query)
    {
        return !string.IsNullOrWhiteSpace(query) && ParseQuery(query) != null;
    }

    public static string PickSelectedModId(string currentModId, IReadOnlyList<ModSearchResult> results)
    {
        if (!string.IsNullOrWhiteSpace(currentModId) &&
            results.Any(result => string.Equals(result.ModId, currentModId, StringComparison.OrdinalIgnoreCase)))
        {
            return currentModId;
        }

        ModSearchResult? best = null;
        foreach (ModSearchResult result in results)
        {
            if (best == null || result.Score > best.Score)
                best = result;
        }

        return best?.ModId ?? string.Empty;
    }

    public static string FormatMatchFields(ModSearchResult result)
    {
        if (result.MatchFields.Count == 0)
            return result.MatchReason;

        return string.Join(", ", FormatMatchFieldFallbacks(result));
    }

    public static string[] FormatMatchFieldFallbacks(ModSearchResult result) =>
        result.MatchFields.Select(field => BuildReason(field).Fallback).ToArray();

    // ---- evaluation ----

    private readonly record struct Evaluation(bool Matched, int Score, IReadOnlyList<string> Fields, string BestField)
    {
        public static Evaluation Miss => new(false, 0, Array.Empty<string>(), string.Empty);
    }

    private static Evaluation EvaluateClause(Clause clause, ModSearchDocument document)
    {
        return clause switch
        {
            TermClause term => EvaluateTerm(term, document),
            NotClause not => EvaluateClause(not.Of, document).Matched
                ? Evaluation.Miss
                : new Evaluation(true, 0, Array.Empty<string>(), string.Empty),
            AnyOfClause any => EvaluateAny(any, document),
            AllOfClause all => EvaluateAll(all, document),
            _ => Evaluation.Miss
        };
    }

    private static Evaluation EvaluateAny(AnyOfClause clause, ModSearchDocument document)
    {
        bool matched = false;
        int bestScore = 0;
        string bestField = string.Empty;
        var fields = new List<string>();
        foreach (Clause child in clause.Of)
        {
            Evaluation evaluation = EvaluateClause(child, document);
            if (!evaluation.Matched)
                continue;

            matched = true;
            AddFields(fields, evaluation.Fields);
            if (evaluation.Score > bestScore)
            {
                bestScore = evaluation.Score;
                bestField = evaluation.BestField;
            }
        }

        return matched
            ? new Evaluation(true, bestScore, fields, bestField)
            : Evaluation.Miss;
    }

    private static Evaluation EvaluateAll(AllOfClause clause, ModSearchDocument document)
    {
        int score = 0;
        string bestField = string.Empty;
        int bestScore = -1;
        var fields = new List<string>();
        foreach (Clause child in clause.Of)
        {
            Evaluation evaluation = EvaluateClause(child, document);
            if (!evaluation.Matched)
                return Evaluation.Miss;

            score += evaluation.Score;
            AddFields(fields, evaluation.Fields);
            if (evaluation.Score > bestScore)
            {
                bestScore = evaluation.Score;
                bestField = evaluation.BestField;
            }
        }

        return new Evaluation(true, score, fields, bestField);
    }

    private static void AddFields(List<string> fields, IReadOnlyList<string> additions)
    {
        foreach (string field in additions)
        {
            if (!fields.Contains(field))
                fields.Add(field);
        }
    }

    private static Evaluation EvaluateTerm(TermClause term, ModSearchDocument document)
    {
        return term.Kind switch
        {
            TermKind.Tag => EvaluateTag(term.Value, document),
            TermKind.Author => EvaluateAuthor(term.Value, document),
            TermKind.Exact => EvaluateExact(term.Value, document),
            _ => EvaluateWord(term.Value, document)
        };
    }

    private static Evaluation EvaluateTag(string value, ModSearchDocument document)
    {
        string normalized = Normalize(value);
        bool matched = normalized.Length > 0 && document.Tags.Any(tag => Normalize(tag) == normalized);
        return matched
            ? new Evaluation(true, TagScore, new[] { "tag" }, "tag")
            : Evaluation.Miss;
    }

    private static Evaluation EvaluateAuthor(string value, ModSearchDocument document)
    {
        string normalized = Normalize(value);
        bool matched = normalized.Length > 0 && Normalize(document.Author) == normalized;
        return matched
            ? new Evaluation(true, MetadataScore, new[] { "author" }, "author")
            : Evaluation.Miss;
    }

    private static Evaluation EvaluateExact(string value, ModSearchDocument document)
    {
        if (value.Length == 0)
            return Evaluation.Miss;

        IReadOnlyList<SearchField> fields = PreparedFields(document);
        var hits = fields
            .Where(field => field.Value.Contains(value, StringComparison.Ordinal))
            .Select(field => field.Name)
            .ToList();
        if (hits.Count > 0)
            return new Evaluation(true, ExactTextScore, Distinct(hits), hits[0]);

        string normalized = Normalize(value);
        if (normalized.Length == 0)
            return Evaluation.Miss;

        hits = fields
            .Where(field => field.Normalized.Contains(normalized, StringComparison.Ordinal))
            .Select(field => field.Name)
            .ToList();
        return hits.Count > 0
            ? new Evaluation(true, ExactNormalizedScore, Distinct(hits), hits[0])
            : Evaluation.Miss;
    }

    private static Evaluation EvaluateWord(string value, ModSearchDocument document)
    {
        string normalized = Normalize(value);
        if (normalized.Length == 0)
            return Evaluation.Miss;

        if (MatchesStateWord(normalized, document, out string stateField))
        {
            return stateField.Length > 0
                ? new Evaluation(true, MetadataScore, new[] { stateField }, stateField)
                : Evaluation.Miss;
        }

        var tokens = Tokenize(normalized);
        int bestScore = 0;
        string bestField = string.Empty;
        var hitFields = new List<string>();
        foreach (SearchField field in PreparedFields(document))
        {
            int fieldScore = ScoreField(field, normalized, tokens);
            if (fieldScore <= 0)
                continue;

            hitFields.Add(field.Name);
            if (fieldScore > bestScore)
            {
                bestScore = fieldScore;
                bestField = field.Name;
            }
        }

        return bestScore > 0
            ? new Evaluation(true, bestScore, Distinct(hitFields), bestField)
            : Evaluation.Miss;
    }

    private static List<string> Distinct(List<string> values)
    {
        var distinct = new List<string>();
        AddFields(distinct, values);
        return distinct;
    }

    // Returns true when the word names a state predicate; fieldName is set only when it holds.
    private static bool MatchesStateWord(string normalizedWord, ModSearchDocument document, out string fieldName)
    {
        (bool isState, bool holds, string field) = normalizedWord switch
        {
            "enabled" => (true, document.Enabled, "state"),
            "disabled" => (true, !document.Enabled, "state"),
            "workshop" => (true, !string.IsNullOrWhiteSpace(document.WorkshopId), "workshop"),
            "local" => (true, string.IsNullOrWhiteSpace(document.WorkshopId), "local"),
            "installed" => (true, !string.IsNullOrWhiteSpace(document.ModId), "installed"),
            "uncategorized" => (true, document.IsUncategorized, "uncategorized"),
            "note" or "notes" => (true, !string.IsNullOrWhiteSpace(document.Notes), "notes"),
            "renamed" => (true, !string.IsNullOrWhiteSpace(document.Alias), "alias"),
            "gameplay" => (true, document.AffectsGameplay, "gameplay"),
            "library" => (true, document.IsLibrary, "library"),
            _ => (false, false, string.Empty)
        };

        fieldName = holds ? field : string.Empty;
        return isState;
    }

    private static IReadOnlyList<SearchField> PreparedFields(ModSearchDocument document)
    {
        return document.PreparedFields ??= BuildFields(document);
    }

    private static IReadOnlyList<SearchField> BuildFields(ModSearchDocument document)
    {
        var fields = new List<SearchField>
        {
            new("id", document.ModId, ExactIdOrNameScore, PrefixIdOrNameScore, FuzzyIdScore, IncludeContainsForShortQuery: true),
            new("name", document.Name, ExactIdOrNameScore, PrefixIdOrNameScore, FuzzyNameScore, IncludeContainsForShortQuery: true),
            new("alias", document.Alias, ExactIdOrNameScore, PrefixIdOrNameScore, FuzzyNameScore, IncludeContainsForShortQuery: true),
            new("author", document.Author, MetadataScore, MetadataScore - 40, MetadataScore - 90, IncludeContainsForShortQuery: false),
            new("version", document.Version, MetadataScore, MetadataScore - 40, 0, IncludeContainsForShortQuery: false),
            new("group", document.Group, MetadataScore, MetadataScore - 40, MetadataScore - 120, IncludeContainsForShortQuery: false),
            new("state", document.Enabled ? "enabled" : "disabled", MetadataScore, MetadataScore - 40, 0, IncludeContainsForShortQuery: false),
            new("Steam Workshop id", document.WorkshopId, WorkshopScore, WorkshopScore - 40, 0, IncludeContainsForShortQuery: true),
            new("Steam Workshop link", document.WorkshopUrl, WorkshopScore - 80, WorkshopScore - 100, 0, IncludeContainsForShortQuery: true),
            new("description", document.Description, DescriptionScore, DescriptionScore - 40, DescriptionScore - 80, IncludeContainsForShortQuery: false),
            new("notes", document.Notes, DescriptionScore, DescriptionScore - 40, DescriptionScore - 80, IncludeContainsForShortQuery: false)
        };

        foreach (string tag in document.Tags)
        {
            if (!string.IsNullOrWhiteSpace(tag))
                fields.Add(new SearchField("tag", tag, WorkshopScore, WorkshopScore - 40, 0, IncludeContainsForShortQuery: false));
        }

        foreach (string dependency in document.Dependencies)
            fields.Add(new SearchField("dependency", dependency, DependencyScore, DependencyScore - 40, DependencyScore - 90, IncludeContainsForShortQuery: false));

        return fields;
    }

    private static int ScoreField(SearchField field, string normalizedQuery, IReadOnlyList<string> queryTokens)
    {
        if (string.IsNullOrWhiteSpace(field.Value))
            return 0;

        string normalizedValue = field.Normalized;
        if (normalizedValue.Length == 0)
            return 0;

        bool shortQuery = normalizedQuery.Length <= 2;
        if (normalizedValue.Equals(normalizedQuery, StringComparison.Ordinal))
            return field.ExactScore;

        if (shortQuery && !field.IncludeContainsForShortQuery)
            return 0;

        if (normalizedValue.StartsWith(normalizedQuery, StringComparison.Ordinal))
            return field.PrefixScore;

        var valueTokens = field.Tokens;
        if (valueTokens.Any(token => token.Equals(normalizedQuery, StringComparison.Ordinal)))
            return field.ExactScore - 40;

        if (valueTokens.Any(token => token.StartsWith(normalizedQuery, StringComparison.Ordinal)))
            return field.PrefixScore - 40;

        if (shortQuery)
            return 0;

        int tokenScore = ScoreTokens(field, queryTokens, valueTokens, normalizedValue);
        if (tokenScore > 0)
            return tokenScore;

        return normalizedValue.Contains(normalizedQuery, StringComparison.Ordinal)
            ? Math.Max(1, field.FuzzyScore - 90)
            : 0;
    }

    private static int ScoreTokens(
        SearchField field,
        IReadOnlyList<string> queryTokens,
        IReadOnlyList<string> valueTokens,
        string normalizedValue)
    {
        int score = 0;
        int matched = 0;
        foreach (string queryToken in queryTokens)
        {
            int tokenScore = ScoreOneToken(field, queryToken, valueTokens, normalizedValue);
            if (tokenScore <= 0)
                continue;

            matched++;
            score += tokenScore;
        }

        if (matched == 0)
            return 0;

        int average = score / matched;
        int unmatchedPenalty = (queryTokens.Count - matched) * 35;
        return Math.Max(1, average - unmatchedPenalty);
    }

    private static int ScoreOneToken(
        SearchField field,
        string queryToken,
        IReadOnlyList<string> valueTokens,
        string normalizedValue)
    {
        if (valueTokens.Any(token => token.Equals(queryToken, StringComparison.Ordinal)))
            return field.ExactScore - 60;

        if (valueTokens.Any(token => token.StartsWith(queryToken, StringComparison.Ordinal)))
            return field.PrefixScore - 60;

        if (normalizedValue.Contains(queryToken, StringComparison.Ordinal))
            return Math.Max(1, field.FuzzyScore - 80);

        if (field.FuzzyScore <= 0)
            return 0;

        int allowedDistance = GetAllowedDistance(queryToken.Length);
        foreach (string token in valueTokens)
        {
            if (DamerauLevenshteinDistance(queryToken, token, allowedDistance) <= allowedDistance)
                return field.FuzzyScore;
        }

        string compactValue = string.Concat(valueTokens);
        return DamerauLevenshteinDistance(queryToken, compactValue, allowedDistance) <= allowedDistance
            ? field.FuzzyScore - 20
            : 0;
    }

    private static int GetAllowedDistance(int length)
    {
        return length switch
        {
            <= 4 => 1,
            <= 8 => 2,
            _ => 3
        };
    }

    private static SearchReason BuildReason(string fieldName)
    {
        return fieldName switch
        {
            "id" => new SearchReason(BmmText.SearchMatchModId, "Matched mod id"),
            "name" => new SearchReason(BmmText.SearchMatchModName, "Matched mod name"),
            "alias" => new SearchReason(BmmText.SearchMatchAlias, "Matched alias"),
            "author" => new SearchReason(BmmText.SearchMatchAuthor, "Matched author"),
            "version" => new SearchReason(BmmText.SearchMatchVersion, "Matched version"),
            "group" => new SearchReason(BmmText.SearchMatchGroup, "Matched group"),
            "state" => new SearchReason(BmmText.SearchMatchState, "Matched state"),
            "Steam Workshop id" => new SearchReason(BmmText.SearchMatchWorkshopId, "Matched Steam Workshop id"),
            "Steam Workshop link" => new SearchReason(BmmText.SearchMatchWorkshopLink, "Matched Steam Workshop link"),
            "description" => new SearchReason(BmmText.SearchMatchDescription, "Matched description"),
            "notes" => new SearchReason(BmmText.SearchMatchNotes, "Matched notes"),
            "dependency" => new SearchReason(BmmText.SearchMatchDependency, "Matched dependency"),
            "tag" => new SearchReason(BmmText.SearchMatchTag, "Matched tag"),
            "workshop" => new SearchReason(BmmText.SearchMatchWorkshop, "Matched workshop mod"),
            "local" => new SearchReason(BmmText.SearchMatchLocal, "Matched local mod"),
            "installed" => new SearchReason(BmmText.SearchMatchInstalled, "Matched installed mod"),
            "uncategorized" => new SearchReason(BmmText.SearchMatchUncategorized, "Matched uncategorized"),
            "gameplay" => new SearchReason(BmmText.SearchMatchGameplay, "Matched gameplay mod"),
            "library" => new SearchReason(BmmText.SearchMatchLibrary, "Matched library"),
            _ => new SearchReason(string.Empty, fieldName.Length == 0 ? string.Empty : "Matched " + fieldName)
        };
    }

    // ---- grammar: lexer + parser (never throws) ----

    private enum TermKind { Word, Tag, Author, Exact }

    private enum PieceKind { Term, Open, Close, Or, And, Not }

    private sealed record TermClause(TermKind Kind, string Value) : Clause;

    private abstract record Clause;

    private sealed record NotClause(Clause Of) : Clause;

    private sealed record AnyOfClause(IReadOnlyList<Clause> Of) : Clause;

    private sealed record AllOfClause(IReadOnlyList<Clause> Of) : Clause;

    private sealed record Piece(PieceKind Kind, TermClause? Term = null);

    private static Clause? ParseQuery(string query)
    {
        try
        {
            List<Piece> pieces = PromoteLowercaseOperators(Lex(query));
            int at = 0;

            Clause? All()
            {
                var each = new List<Clause>();
                while (at < pieces.Count && pieces[at].Kind != PieceKind.Close)
                {
                    PieceKind kind = pieces[at].Kind;
                    if (kind is PieceKind.And or PieceKind.Or)
                    {
                        at++; // dangling operator: dropped
                        continue;
                    }

                    int before = at;
                    if (Either() is { } clause)
                        each.Add(clause);

                    if (at == before)
                        at++; // safety: always progress
                }

                return each.Count switch { 0 => null, 1 => each[0], _ => new AllOfClause(each) };
            }

            Clause? Either()
            {
                Clause? clause = Unary();
                while (at < pieces.Count && pieces[at].Kind == PieceKind.Or)
                {
                    at++;
                    if (at >= pieces.Count || pieces[at].Kind is PieceKind.Close or PieceKind.And)
                        break; // dangling OR: dropped

                    if (Unary() is { } other)
                    {
                        clause = clause is null
                            ? other
                            : clause is AnyOfClause any
                                ? new AnyOfClause([.. any.Of, other])
                                : new AnyOfClause([clause, other]);
                    }
                }

                return clause;
            }

            Clause? Unary()
            {
                if (at < pieces.Count && pieces[at].Kind == PieceKind.Not)
                {
                    at++;
                    return Unary() is { } inner ? new NotClause(inner) : null;
                }

                return Primary();
            }

            Clause? Primary()
            {
                if (at >= pieces.Count)
                    return null;

                Piece piece = pieces[at];
                if (piece.Kind == PieceKind.Open)
                {
                    at++;
                    Clause? group = All(); // a missing ")" closes at the end
                    if (at < pieces.Count && pieces[at].Kind == PieceKind.Close)
                        at++;

                    return group;
                }

                if (piece.Kind == PieceKind.Term && piece.Term is { } term && Says(term))
                {
                    at++;
                    return term;
                }

                return null;
            }

            return All();
        }
        catch
        {
            // A search box must never throw: fall back to the raw text as one word.
            string normalized = Normalize(query);
            return normalized.Length == 0 ? null : new TermClause(TermKind.Word, query);
        }
    }

    private static bool Says(TermClause term)
    {
        return term.Kind == TermKind.Exact
            ? term.Value.Length > 0
            : Normalize(term.Value).Length > 0;
    }

    private static bool IsWordDelimiter(char character)
    {
        return char.IsWhiteSpace(character) || character is '|' or '(' or ')' or '"';
    }

    private static List<Piece> Lex(string query)
    {
        var pieces = new List<Piece>();
        int depth = 0;
        int i = 0;
        while (i < query.Length)
        {
            char c = query[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '(')
            {
                depth++;
                pieces.Add(new Piece(PieceKind.Open));
                i++;
            }
            else if (c == ')')
            {
                if (depth > 0)
                {
                    depth--;
                    pieces.Add(new Piece(PieceKind.Close));
                }

                i++;
            }
            else if (c == '|')
            {
                pieces.Add(new Piece(PieceKind.Or));
                i++;
            }
            else if (c == '-' && i + 1 < query.Length && !char.IsWhiteSpace(query[i + 1]) && query[i + 1] is not ('|' or ')'))
            {
                pieces.Add(new Piece(PieceKind.Not));
                i++;
            }
            else if (c == '"')
            {
                int start = ++i;
                while (i < query.Length && query[i] != '"')
                    i++;

                pieces.Add(new Piece(PieceKind.Term, new TermClause(TermKind.Exact, query[start..i])));
                if (i < query.Length)
                    i++;
            }
            else if ((c == '#' || c == '@') && i + 1 < query.Length && !char.IsWhiteSpace(query[i + 1]) && query[i + 1] is not ('|' or ')'))
            {
                TermKind kind = c == '#' ? TermKind.Tag : TermKind.Author;
                i++;
                string value;
                if (query[i] == '"')
                {
                    int start = ++i;
                    while (i < query.Length && query[i] != '"')
                        i++;

                    value = query[start..i];
                    if (i < query.Length)
                        i++;
                }
                else
                {
                    int start = i;
                    while (i < query.Length && !IsWordDelimiter(query[i]))
                        i++;

                    value = query[start..i];
                }

                pieces.Add(new Piece(PieceKind.Term, new TermClause(kind, value)));
            }
            else
            {
                int start = i;
                while (i < query.Length && !IsWordDelimiter(query[i]))
                    i++;

                string word = query[start..i];
                pieces.Add(word switch
                {
                    "OR" => new Piece(PieceKind.Or),
                    "AND" => new Piece(PieceKind.And),
                    "NOT" => new Piece(PieceKind.Not),
                    _ => new Piece(PieceKind.Term, new TermClause(TermKind.Word, word))
                });
            }
        }

        return pieces;
    }

    // Lowercase or/and/not are operators only between non-word terms ("#a or #b");
    // between plain words they stay words ("rock and stone"). Capitals never reach here.
    private static List<Piece> PromoteLowercaseOperators(List<Piece> pieces)
    {
        for (int i = 0; i < pieces.Count; i++)
        {
            if (pieces[i] is not { Kind: PieceKind.Term, Term: { Kind: TermKind.Word } term })
                continue;

            PieceKind? promoted = term.Value switch
            {
                "or" => PieceKind.Or,
                "and" => PieceKind.And,
                "not" => PieceKind.Not,
                _ => null
            };
            if (promoted == null)
                continue;

            Piece? previous = Neighbor(pieces, i, -1);
            Piece? next = Neighbor(pieces, i, 1);
            bool previousOk = previous is { Kind: PieceKind.Close } ||
                previous is { Kind: PieceKind.Term, Term.Kind: not TermKind.Word };
            bool nextOk = next is { Kind: PieceKind.Open } ||
                next is { Kind: PieceKind.Term, Term.Kind: not TermKind.Word };
            if (previousOk && nextOk)
                pieces[i] = new Piece(promoted.Value);
        }

        return pieces;
    }

    private static Piece? Neighbor(List<Piece> pieces, int index, int direction)
    {
        for (int i = index + direction; i >= 0 && i < pieces.Count; i += direction)
        {
            if (pieces[i].Kind is not (PieceKind.Or or PieceKind.And or PieceKind.Not))
                return pieces[i];
        }

        return null;
    }

    // ---- existing fuzzy scoring helpers ----

    private static IReadOnlyList<string> Tokenize(string normalized)
    {
        return normalized
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    public static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        bool previousWasSpace = true;
        foreach (char raw in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark)
                continue;

            char character = NormalizeLookalike(char.ToLowerInvariant(raw));
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                previousWasSpace = false;
                continue;
            }

            if (previousWasSpace)
                continue;

            builder.Append(' ');
            previousWasSpace = true;
        }

        return builder.ToString().Trim();
    }

    private static char NormalizeLookalike(char character)
    {
        return character switch
        {
            '0' => 'o',
            '1' => 'l',
            '3' => 'e',
            '4' => 'a',
            '5' => 's',
            '7' => 't',
            '@' => 'a',
            '$' => 's',
            _ => character
        };
    }

    private static int DamerauLevenshteinDistance(string source, string target, int maxDistance)
    {
        if (Math.Abs(source.Length - target.Length) > maxDistance)
            return maxDistance + 1;

        var distances = new int[source.Length + 1, target.Length + 1];
        for (int i = 0; i <= source.Length; i++)
            distances[i, 0] = i;
        for (int j = 0; j <= target.Length; j++)
            distances[0, j] = j;

        for (int i = 1; i <= source.Length; i++)
        {
            int bestInRow = int.MaxValue;
            for (int j = 1; j <= target.Length; j++)
            {
                int cost = source[i - 1] == target[j - 1] ? 0 : 1;
                int value = Math.Min(
                    Math.Min(distances[i - 1, j] + 1, distances[i, j - 1] + 1),
                    distances[i - 1, j - 1] + cost);

                if (i > 1 &&
                    j > 1 &&
                    source[i - 1] == target[j - 2] &&
                    source[i - 2] == target[j - 1])
                {
                    value = Math.Min(value, distances[i - 2, j - 2] + 1);
                }

                distances[i, j] = value;
                bestInRow = Math.Min(bestInRow, value);
            }

            if (bestInRow > maxDistance)
                return maxDistance + 1;
        }

        return distances[source.Length, target.Length];
    }

    internal sealed record SearchField(
        string Name,
        string Value,
        int ExactScore,
        int PrefixScore,
        int FuzzyScore,
        bool IncludeContainsForShortQuery)
    {
        public string Normalized { get; } = Normalize(Value);
        public IReadOnlyList<string> Tokens { get; } = Tokenize(Normalize(Value));
    }

    private readonly record struct SearchReason(string Key, string Fallback);
}
