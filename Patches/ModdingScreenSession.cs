using System.Collections.Generic;
using BetterModMenu.Data;
using Godot;

namespace BetterModMenu.Patches;

internal sealed class ModdingScreenSession
{
    public int AutoSaveSuppressionDepth { get; set; }
    public Control? ChromeRoot { get; set; }
    public List<Node> GeneratedGroupNodes { get; } = new();
    public GroupBarControls? GroupBarControls { get; set; }
    public bool LayoutSignalsConnected { get; set; }
    public bool ModsScrollbarPersistenceSignalsConnected { get; set; }
    public bool IsUpdatingLayout { get; set; }
    public float? AppliedTopBarRoomHeight { get; set; }
    public Vector2? OriginalModsScrollPosition { get; set; }
    public Vector2? OriginalModsScrollSize { get; set; }
    public string SearchQuery { get; set; } = string.Empty;
    public Dictionary<string, ModSearchResult> SearchResults { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ModShowFilter ShowFilter { get; set; } = ModShowFilter.All;
    public List<ModSearchDocument>? CachedSearchDocuments { get; set; }
    public long CachedSearchFingerprint { get; set; }
    public HashSet<string> PinnedVisibleModIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? PinKey { get; set; }
    public string SelectedModId { get; set; } = string.Empty;
    public HashSet<string> SelectedModIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string SelectionAnchorModId { get; set; } = string.Empty;

    // Multi-select is invisible below 2 (single selection = plain row selection).
    public bool HasMultipleSelection => SelectedModIds.Count >= 2;

    public bool IsSelected(string? modId)
    {
        return !string.IsNullOrWhiteSpace(modId) && SelectedModIds.Contains(modId);
    }

    public void SelectSingle(string? modId)
    {
        SelectedModIds.Clear();
        SelectionAnchorModId = string.Empty;
        if (string.IsNullOrWhiteSpace(modId))
            return;

        SelectedModIds.Add(modId);
        SelectionAnchorModId = modId;
    }

    public void ToggleSelected(string? modId)
    {
        if (string.IsNullOrWhiteSpace(modId))
            return;

        if (!SelectedModIds.Remove(modId))
            SelectedModIds.Add(modId);
        SelectionAnchorModId = modId;
    }

    // Replace selection with the inclusive range anchor..target in visible order.
    public void SelectRange(string? targetModId, IReadOnlyList<string> visibleModIds)
    {
        if (string.IsNullOrWhiteSpace(targetModId) || visibleModIds == null)
            return;

        int anchorIndex = IndexOfModId(visibleModIds, SelectionAnchorModId);
        int targetIndex = IndexOfModId(visibleModIds, targetModId);
        if (anchorIndex < 0 || targetIndex < 0)
        {
            SelectSingle(targetModId);
            return;
        }

        SelectedModIds.Clear();
        int start = Math.Min(anchorIndex, targetIndex);
        int end = Math.Max(anchorIndex, targetIndex);
        for (int i = start; i <= end; i++)
        {
            if (!string.IsNullOrWhiteSpace(visibleModIds[i]))
                SelectedModIds.Add(visibleModIds[i]);
        }
    }

    public void SelectAllVisible(IEnumerable<string>? visibleModIds)
    {
        SelectedModIds.Clear();
        if (visibleModIds == null)
            return;

        string? firstModId = null;
        foreach (string modId in visibleModIds)
        {
            if (!string.IsNullOrWhiteSpace(modId) && SelectedModIds.Add(modId))
                firstModId ??= modId;
        }

        if (string.IsNullOrWhiteSpace(SelectionAnchorModId) || !SelectedModIds.Contains(SelectionAnchorModId))
            SelectionAnchorModId = firstModId ?? string.Empty;
    }

    public void ClearSelection()
    {
        SelectedModIds.Clear();
        SelectionAnchorModId = string.Empty;
    }

    private static int IndexOfModId(IReadOnlyList<string> modIds, string? modId)
    {
        if (string.IsNullOrWhiteSpace(modId))
            return -1;

        for (int i = 0; i < modIds.Count; i++)
        {
            if (string.Equals(modIds[i], modId, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }
    public DependencyBannerControls? DependencyBanner { get; set; }
    public TopBarControls? TopBarControls { get; set; }
    public int TickboxSuppressionDepth { get; set; }
    public Action? WorkshopTagsChanged { get; set; }

    public void Reset()
    {
        AutoSaveSuppressionDepth = 0;
        ChromeRoot = null;
        GeneratedGroupNodes.Clear();
        GroupBarControls = null;
        LayoutSignalsConnected = false;
        ModsScrollbarPersistenceSignalsConnected = false;
        IsUpdatingLayout = false;
        AppliedTopBarRoomHeight = null;
        OriginalModsScrollPosition = null;
        OriginalModsScrollSize = null;
        SearchQuery = string.Empty;
        SearchResults.Clear();
        ShowFilter = ModShowFilter.All;
        CachedSearchDocuments = null;
        CachedSearchFingerprint = 0;
        PinnedVisibleModIds.Clear();
        PinKey = null;
        SelectedModId = string.Empty;
        ClearSelection();
        DependencyBanner = null;
        TopBarControls = null;
        TickboxSuppressionDepth = 0;
        WorkshopTagsChanged = null;
    }
}
