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
        TopBarControls = null;
        TickboxSuppressionDepth = 0;
        WorkshopTagsChanged = null;
    }
}
