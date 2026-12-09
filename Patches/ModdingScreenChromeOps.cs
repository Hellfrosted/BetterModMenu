using System;
using Godot;
using BetterModMenu.Data;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;

namespace BetterModMenu.Patches;

internal static class ModdingScreenChromeOps
{
    private static readonly string[] LayoutControlPaths =
    {
        "%InstalledModsTitle",
        "%ModsScrollContainer",
        "%ModInfoContainer"
    };

    public static void PrepareScreen(
        NModdingScreen screen,
        ModdingScreenSession session,
        Action<long> onProfileSelected,
        Action onNewProfilePressed,
        Action onRenameProfilePressed,
        Action onDeleteProfilePressed,
        Action<bool> onPortableModeToggled,
        Action onManualBackupPressed,
        Action onLoadBackupPressed,
        Action onExportModListPressed,
        Action onViewLogsPressed,
        Action onStyleEditorPressed,
        Action onTutorialPressed,
        Action onCloudBackupPressed,
        Action<string> onSearchChanged,
        Action<ModShowFilter> onShowFilterChanged,
        Func<string, bool> onAddGroupRequested)
    {
        ApplyScrollMaskClip(screen);
        EnsureChromeRoot(screen, session);
        EnsureLayoutSignals(screen, session);
        EnsureScrollbarPersistenceSignals(screen, session);
        EnsureTopBar(session, onProfileSelected, onNewProfilePressed, onRenameProfilePressed, onDeleteProfilePressed);
        EnsureGroupBar(session, onPortableModeToggled, onManualBackupPressed, onLoadBackupPressed, onExportModListPressed, onViewLogsPressed, onStyleEditorPressed, onTutorialPressed, onCloudBackupPressed, onSearchChanged, onShowFilterChanged, onAddGroupRequested);
        EnsureDependencyBanner(session);
    }

    public static void RefreshGroupsUI(
        NModdingScreen screen,
        ModdingScreenSession session,
        Action refreshGroupsUI,
        Action<string> renameGroup,
        Action<string, int> moveGroup,
        Action<string, bool> toggleAllInGroup)
    {
        var modRowContainer = ModdingScreenNodeOps.GetModRowContainer(screen);
        if (modRowContainer == null)
            return;

        ModdingScreenGroupUi.RefreshGroupsUI(
            modRowContainer,
            session.GeneratedGroupNodes,
            session,
            refreshGroupsUI,
            renameGroup,
            moveGroup,
            toggleAllInGroup);

        ApplySearchSelectionRule(screen, session, modRowContainer);
        UpdateSearchStatus(session);
        if (session.DependencyBanner is { } banner && GodotObject.IsInstanceValid(banner.Bar))
            ModdingScreenBars.RefreshDependencyBanner(banner);
        SyncModsScrollbar(screen, modRowContainer);
        UpdateLayout(screen, session);
        Callable.From(() =>
        {
            if (ModdingScreenContext.IsCurrentScreen(screen))
            {
                SyncModsScrollbar(screen, modRowContainer);
                KeepModsScrollbarVisible(screen);
            }
        }).CallDeferred();
    }

    public static void UpdateLayout(NModdingScreen screen, ModdingScreenSession session)
    {
        var chromeRoot = session.ChromeRoot;
        if (session.IsUpdatingLayout ||
            chromeRoot == null ||
            !GodotObject.IsInstanceValid(chromeRoot))
            return;

        session.IsUpdatingLayout = true;
        try
        {
            chromeRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var titleNode = screen.GetNodeOrNull<Control>("%InstalledModsTitle");
            var scrollContainer = screen.GetNodeOrNull<Control>("%ModsScrollContainer");
            Vector2 screenOffset = screen.GlobalPosition;

            PrepareInstalledModsTitle(titleNode);

            float groupBarHeight = GetGroupBarHeight(scrollContainer);
            float searchBarHeight = GetSearchBarHeight(scrollContainer);
            float dependencyBannerHeight = GetDependencyBannerHeight(session);
            var topBarControls = session.TopBarControls is { } controls && GodotObject.IsInstanceValid(controls.Bar)
                ? controls
                : null;
            if (scrollContainer != null)
                ReserveModListChromeSpace(session, scrollContainer, groupBarHeight, searchBarHeight, dependencyBannerHeight);

            if (topBarControls != null && scrollContainer?.GetParent() is Control modsPanel)
                MakeRoomAboveModsPanel(session, modsPanel, scrollContainer, topBarControls.Bar.GetCombinedMinimumSize().Y + ModdingScreenConstants.TopBarStackGap);

            if (topBarControls != null)
                LayoutTopBar(topBarControls, scrollContainer, screenOffset);

            if (session.GroupBarControls != null && GodotObject.IsInstanceValid(session.GroupBarControls.Bar))
            {
                LayoutGroupBar(session.GroupBarControls, scrollContainer, screenOffset, groupBarHeight);
                LayoutSearchBar(session.GroupBarControls, scrollContainer, screenOffset, searchBarHeight);
            }

            if (session.DependencyBanner is { } dependencyBanner && GodotObject.IsInstanceValid(dependencyBanner.Bar))
                LayoutDependencyBanner(dependencyBanner, scrollContainer, screenOffset, searchBarHeight, dependencyBannerHeight);

            EnsureScrollbarPersistenceSignals(screen, session);
            KeepModsScrollbarVisible(screen);
        }
        finally
        {
            session.IsUpdatingLayout = false;
        }
    }

    private static void ApplyScrollMaskClip(NModdingScreen screen)
    {
        var scrollContainer = screen.GetNodeOrNull<Control>("%ModsScrollContainer");
        if (scrollContainer == null)
            return;

        var mask = scrollContainer.GetNodeOrNull<Control>("Mask");
        if (mask != null)
            mask.ClipContents = true;

        if (screen.GetNodeOrNull<NScrollableContainer>("%ModsScrollContainer") is { Scrollbar: not null } modsScroll)
            MaintainModsScrollbar(screen, modsScroll);
    }

    private static void EnsureChromeRoot(NModdingScreen screen, ModdingScreenSession session)
    {
        if (session.ChromeRoot != null && GodotObject.IsInstanceValid(session.ChromeRoot) && session.ChromeRoot.GetParent() == screen)
            return;

        var chromeRoot = new Control
        {
            Name = ModdingScreenConstants.ChromeRootName,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        chromeRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.AddChild(chromeRoot);
        session.ChromeRoot = chromeRoot;
    }

    private static void EnsureTopBar(
        ModdingScreenSession session,
        Action<long> onProfileSelected,
        Action onNewProfilePressed,
        Action onRenameProfilePressed,
        Action onDeleteProfilePressed)
    {
        if (session.ChromeRoot == null)
            return;

        if (session.TopBarControls != null &&
            GodotObject.IsInstanceValid(session.TopBarControls.Bar) &&
            session.TopBarControls.Bar.GetParent() == session.ChromeRoot)
        {
            return;
        }

        var builtTopBar = ModdingScreenBars.CreateTopBar(
            onProfileSelected,
            onNewProfilePressed,
            onRenameProfilePressed,
            onDeleteProfilePressed);

        session.TopBarControls = builtTopBar;
        session.ChromeRoot.AddChild(builtTopBar.Bar);
    }

    private static void EnsureGroupBar(
        ModdingScreenSession session,
        Action<bool> onPortableModeToggled,
        Action onManualBackupPressed,
        Action onLoadBackupPressed,
        Action onExportModListPressed,
        Action onViewLogsPressed,
        Action onStyleEditorPressed,
        Action onTutorialPressed,
        Action onCloudBackupPressed,
        Action<string> onSearchChanged,
        Action<ModShowFilter> onShowFilterChanged,
        Func<string, bool> onAddGroupRequested)
    {
        if (session.ChromeRoot == null)
            return;

        if (session.GroupBarControls != null &&
            GodotObject.IsInstanceValid(session.GroupBarControls.Bar) &&
            GodotObject.IsInstanceValid(session.GroupBarControls.SearchBar) &&
            session.GroupBarControls.Bar.GetParent() == session.ChromeRoot &&
            session.GroupBarControls.SearchBar.GetParent() == session.ChromeRoot)
        {
            return;
        }

        bool portableModeEnabled = ProfileManager.TryGetPortableConfigPath(out string portableConfigPath) &&
            System.IO.File.Exists(portableConfigPath);
        var builtGroupBar = ModdingScreenBars.CreateGroupBar(
            portableModeEnabled,
            onPortableModeToggled,
            onManualBackupPressed,
            onLoadBackupPressed,
            onExportModListPressed,
            onViewLogsPressed,
            onStyleEditorPressed,
            onTutorialPressed,
            onCloudBackupPressed,
            onSearchChanged,
            onShowFilterChanged,
            onAddGroupRequested);

        session.GroupBarControls = builtGroupBar;
        session.ChromeRoot.AddChild(builtGroupBar.Bar);
        session.ChromeRoot.AddChild(builtGroupBar.SearchBar);
    }

    private static void ApplySearchSelectionRule(NModdingScreen screen, ModdingScreenSession session, Control modRowContainer)
    {
        if (!ModSearchRules.HasTerms(session.SearchQuery) && session.ShowFilter == ModShowFilter.All)
        {
            ModdingScreenInfoPanelOps.Refresh(screen, session);
            return;
        }

        string selectedModId = ModSearchRules.PickSelectedModId(session.SelectedModId, session.SearchResults.Values.ToList());
        if (string.IsNullOrWhiteSpace(selectedModId))
        {
            session.SelectedModId = string.Empty;
            ModdingScreenInfoPanelOps.Refresh(screen, session);
            return;
        }

        if (string.Equals(session.SelectedModId, selectedModId, StringComparison.OrdinalIgnoreCase))
        {
            ModdingScreenInfoPanelOps.Refresh(screen, session);
            return;
        }

        var row = modRowContainer.GetChildren()
            .OfType<NModMenuRow>()
            .FirstOrDefault(candidate => string.Equals(candidate.Mod?.manifest?.id, selectedModId, StringComparison.OrdinalIgnoreCase));
        if (row == null)
        {
            ModdingScreenInfoPanelOps.Refresh(screen, session);
            return;
        }

        session.SelectedModId = selectedModId;
        screen.OnRowSelected(row);
        ModdingScreenInfoPanelOps.Refresh(screen, session);
    }

    private static void UpdateSearchStatus(ModdingScreenSession session)
    {
        var controls = session.GroupBarControls;
        if (controls == null || !GodotObject.IsInstanceValid(controls.SearchResultLabel))
            return;

        controls.SetShowFilter(session.ShowFilter);
        controls.SearchResultLabel.Text = !ModSearchRules.HasTerms(session.SearchQuery) && session.ShowFilter == ModShowFilter.All
            ? string.Empty
            : ModdingScreenText.Format(BmmText.SearchResultFoundFormat, "{0} found", session.SearchResults.Count);
    }

    private static void EnsureLayoutSignals(NModdingScreen screen, ModdingScreenSession session)
    {
        if (session.LayoutSignalsConnected)
            return;

        session.LayoutSignalsConnected = true;
        screen.Resized += () => UpdateLayoutIfCurrent(screen, session);

        foreach (string path in LayoutControlPaths)
        {
            var control = screen.GetNodeOrNull<Control>(path);
            if (control != null)
                control.Resized += () => UpdateLayoutIfCurrent(screen, session);
        }
    }

    private static void UpdateLayoutIfCurrent(NModdingScreen screen, ModdingScreenSession session)
    {
        if (ModdingScreenContext.IsCurrentScreen(screen))
            UpdateLayout(screen, session);
    }

    private static void EnsureScrollbarPersistenceSignals(NModdingScreen screen, ModdingScreenSession session)
    {
        if (session.ModsScrollbarPersistenceSignalsConnected)
            return;

        if (screen.GetNodeOrNull<NScrollableContainer>("%ModsScrollContainer") is not { Scrollbar: not null } scrollContainer)
            return;

        session.ModsScrollbarPersistenceSignalsConnected = true;
        scrollContainer.GuiInput += _ => ReapplyModsScrollbarAfterFrame(screen, scrollContainer);
        scrollContainer.Scrollbar.GuiInput += _ => ReapplyModsScrollbarAfterFrame(screen, scrollContainer);
        scrollContainer.Scrollbar.VisibilityChanged += () =>
        {
            if (!GodotObject.IsInstanceValid(scrollContainer) ||
                scrollContainer.Scrollbar == null ||
                scrollContainer.Scrollbar.Visible)
            {
                return;
            }

            ReapplyModsScrollbarAfterFrame(screen, scrollContainer);
        };
    }

    private static void SyncModsScrollbar(NModdingScreen screen, Control modRowContainer)
    {
        if (modRowContainer is Container container)
            container.QueueSort();

        modRowContainer.UpdateMinimumSize();

        var scrollContainer = screen.GetNodeOrNull<NScrollableContainer>("%ModsScrollContainer");
        var viewport = modRowContainer.GetParentOrNull<Control>();
        if (scrollContainer?.Scrollbar == null || viewport == null)
            return;

        MaintainModsScrollbar(screen, scrollContainer);
    }

    private static void KeepModsScrollbarVisible(NModdingScreen screen)
    {
        if (screen.GetNodeOrNull<NScrollableContainer>("%ModsScrollContainer") is not { Scrollbar: not null } scrollContainer)
            return;

        MaintainModsScrollbar(screen, scrollContainer);
        Callable.From(() =>
        {
            if (ModdingScreenContext.IsCurrentScreen(screen) && GodotObject.IsInstanceValid(scrollContainer))
                MaintainModsScrollbar(screen, scrollContainer);
        }).CallDeferred();
    }

    private static void ReapplyModsScrollbarAfterFrame(NModdingScreen screen, NScrollableContainer scrollContainer)
    {
        Callable.From(() =>
        {
            if (ModdingScreenContext.IsCurrentScreen(screen) && GodotObject.IsInstanceValid(scrollContainer))
                MaintainModsScrollbar(screen, scrollContainer);
        }).CallDeferred();
    }

    private static void MaintainModsScrollbar(NModdingScreen screen, NScrollableContainer scrollContainer)
    {
        if (ClampModsScrollIfContentFits(screen, scrollContainer))
            return;

        ForceModsScrollbarVisible(screen, scrollContainer);
    }

    private static bool ClampModsScrollIfContentFits(NModdingScreen screen, NScrollableContainer scrollContainer)
    {
        var content = ModdingScreenNodeOps.GetModRowContainer(screen);
        var viewport = content?.GetParentOrNull<Control>();
        if (content == null || viewport == null)
            return false;

        content.UpdateMinimumSize();
        if (content.GetCombinedMinimumSize().Y > viewport.Size.Y + ModdingScreenConstants.ScrollFitTolerance)
            return false;

        scrollContainer.DisableScrollingIfContentFits();
        scrollContainer.InstantlyScrollToTop();
        return true;
    }

    private static void ForceModsScrollbarVisible(NModdingScreen screen, NScrollableContainer scrollContainer)
    {
        if (scrollContainer.Scrollbar == null)
            return;

        float scrollbarWidth = ModdingScreenConstants.ModsScrollbarLaneWidth;
        float scrollbarX = GetCenteredModsScrollbarX(screen, scrollContainer, scrollbarWidth);
        scrollContainer.Scrollbar.CustomMinimumSize = new Vector2(scrollbarWidth, 0);
        scrollContainer.Scrollbar.Size = new Vector2(scrollbarWidth, scrollContainer.Scrollbar.Size.Y);
        scrollContainer.Scrollbar.Position = new Vector2(scrollbarX, scrollContainer.Scrollbar.Position.Y);
        scrollContainer.Scrollbar.Visible = true;
        scrollContainer.Scrollbar.Show();
        scrollContainer.Scrollbar.MouseFilter = Control.MouseFilterEnum.Stop;
        scrollContainer.Scrollbar.MoveToFront();
    }

    private static float GetCenteredModsScrollbarX(NModdingScreen screen, NScrollableContainer scrollContainer, float scrollbarWidth)
    {
        var infoPanel = screen.GetNodeOrNull<Control>("%ModInfoContainer");
        if (infoPanel == null)
            return scrollContainer.Size.X + ModdingScreenConstants.ModsScrollbarOutsideGap;

        float scrollRight = scrollContainer.GlobalPosition.X + scrollContainer.Size.X;
        float availableGap = infoPanel.GlobalPosition.X - scrollRight;
        if (availableGap <= scrollbarWidth)
            return scrollContainer.Size.X;

        return scrollContainer.Size.X +
            ((availableGap - scrollbarWidth) / 2f) +
            ModdingScreenConstants.ModsScrollbarOpticalCenterOffset;
    }

    private static void LayoutTopBar(TopBarControls topBarControls, Control? scrollContainer, Vector2 screenOffset)
    {
        var topBar = topBarControls.Bar;
        float x = ModdingScreenConstants.TopBarFallbackX;
        float y = ModdingScreenConstants.TopBarFallbackY;
        float width = ModdingScreenConstants.TopBarFallbackWidth;
        float height = topBar.GetCombinedMinimumSize().Y;

        if (scrollContainer?.GetParent() is Control modsPanel)
        {
            x = modsPanel.GlobalPosition.X - screenOffset.X;
            y = modsPanel.GlobalPosition.Y - screenOffset.Y - height - ModdingScreenConstants.TopBarStackGap;
            width = modsPanel.Size.X;
        }

        topBarControls.SetCompact(width < ModdingScreenConstants.TopBarCompactThreshold);
        topBar.Position = new Vector2(x, y);
        topBar.Size = new Vector2(width, height);
    }

    private static void MakeRoomAboveModsPanel(
        ModdingScreenSession session,
        Control modsPanel,
        Control scrollContainer,
        float height)
    {
        if (session.AppliedTopBarRoomHeight is float appliedHeight &&
            Math.Abs(appliedHeight - height) < 0.01f)
        {
            return;
        }

        if (session.AppliedTopBarRoomHeight is float previousHeight)
        {
            modsPanel.Position -= new Vector2(0f, previousHeight);
            modsPanel.Size += new Vector2(0f, previousHeight);
            foreach (var child in modsPanel.GetChildren())
            {
                if (child is Control control && control != scrollContainer)
                    control.Position += new Vector2(0f, previousHeight);
            }

            scrollContainer.Size += new Vector2(0f, previousHeight);
        }

        session.AppliedTopBarRoomHeight = height;
        float scrollHeight = scrollContainer.Size.Y;
        modsPanel.Position += new Vector2(0f, height);
        modsPanel.Size -= new Vector2(0f, height);
        foreach (var child in modsPanel.GetChildren())
        {
            if (child is Control control && control != scrollContainer)
                control.Position -= new Vector2(0f, height);
        }
        scrollContainer.Size = new Vector2(scrollContainer.Size.X, scrollHeight - height);
    }

    private static void PrepareInstalledModsTitle(Control? titleNode)
    {
        if (titleNode is not Label label)
            return;

        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.ClipText = true;
    }

    private static float GetGroupBarHeight(Control? scrollContainer)
    {
        float width = scrollContainer?.Size.X ?? ModdingScreenConstants.GroupBarFallbackWidth;
        return width < ModdingScreenConstants.GroupBarCompactThreshold
            ? ModdingScreenConstants.GroupBarCompactHeight
            : ModdingScreenConstants.GroupBarWideHeight;
    }

    private static float GetSearchBarHeight(Control? scrollContainer)
    {
        return scrollContainer == null ? 0f : ModdingScreenConstants.SearchBarHeight;
    }

    private static void ReserveModListChromeSpace(
        ModdingScreenSession session,
        Control scrollContainer,
        float groupBarHeight,
        float searchBarHeight,
        float dependencyBannerHeight = 0f)
    {
        if (!session.OriginalModsScrollPosition.HasValue)
            session.OriginalModsScrollPosition = scrollContainer.Position;

        if (!session.OriginalModsScrollSize.HasValue)
            session.OriginalModsScrollSize = scrollContainer.Size;

        Vector2 originalPosition = session.OriginalModsScrollPosition.Value;
        Vector2 originalSize = session.OriginalModsScrollSize.Value;
        float reservedTopHeight = groupBarHeight + ModdingScreenConstants.GroupBarListGap;
        float reservedBottomHeight = searchBarHeight + ModdingScreenConstants.SearchBarListGap +
            (dependencyBannerHeight > 0f ? dependencyBannerHeight + ModdingScreenConstants.SearchBarListGap : 0f);
        scrollContainer.Position = new Vector2(originalPosition.X, originalPosition.Y + reservedTopHeight);
        scrollContainer.Size = new Vector2(originalSize.X, Math.Max(120f, originalSize.Y - reservedTopHeight - reservedBottomHeight));
    }

    private static void LayoutGroupBar(GroupBarControls groupBarControls, Control? scrollContainer, Vector2 screenOffset, float groupBarHeight)
    {
        var groupBar = groupBarControls.Bar;
        float x = ModdingScreenConstants.GroupBarFallbackX;
        float y = ModdingScreenConstants.GroupBarFallbackY;
        float width = ModdingScreenConstants.GroupBarFallbackWidth;

        if (scrollContainer != null)
        {
            x = scrollContainer.GlobalPosition.X - screenOffset.X;
            y = scrollContainer.GlobalPosition.Y - screenOffset.Y -
                groupBarHeight -
                ModdingScreenConstants.GroupBarListGap;
            width = scrollContainer.Size.X;
        }

        bool isCompact = groupBarHeight > ModdingScreenConstants.GroupBarWideHeight;
        groupBarControls.SetCompact(isCompact);
        groupBar.Position = new Vector2(x, y);
        groupBar.Size = new Vector2(width, groupBarHeight);
    }

    private static void LayoutSearchBar(
        GroupBarControls groupBarControls,
        Control? scrollContainer,
        Vector2 screenOffset,
        float searchBarHeight)
    {
        var searchBar = groupBarControls.SearchBar;
        float x = ModdingScreenConstants.GroupBarFallbackX;
        float y = ModdingScreenConstants.GroupBarFallbackY;
        float width = ModdingScreenConstants.GroupBarFallbackWidth;

        if (scrollContainer != null)
        {
            x = scrollContainer.GlobalPosition.X - screenOffset.X;
            y = scrollContainer.GlobalPosition.Y - screenOffset.Y +
                scrollContainer.Size.Y +
                ModdingScreenConstants.SearchBarListGap;
            width = scrollContainer.Size.X;
        }

        searchBar.Position = new Vector2(x, y);
        searchBar.Size = new Vector2(width, searchBarHeight);
    }

    private static float GetDependencyBannerHeight(ModdingScreenSession session)
    {
        return session.DependencyBanner is { } banner &&
            GodotObject.IsInstanceValid(banner.Bar) &&
            banner.Bar.Visible
            ? banner.Bar.GetCombinedMinimumSize().Y
            : 0f;
    }

    private static void EnsureDependencyBanner(ModdingScreenSession session)
    {
        if (session.ChromeRoot == null)
            return;
        if (session.DependencyBanner is { } existing &&
            GodotObject.IsInstanceValid(existing.Bar) &&
            existing.Bar.GetParent() == session.ChromeRoot)
            return;

        var banner = ModdingScreenBars.CreateDependencyBanner();
        session.DependencyBanner = banner;
        session.ChromeRoot.AddChild(banner.Bar);
    }

    private static void LayoutDependencyBanner(
        DependencyBannerControls controls,
        Control? scrollContainer,
        Vector2 screenOffset,
        float searchBarHeight,
        float dependencyBannerHeight)
    {
        var banner = controls.Bar;
        float x = ModdingScreenConstants.GroupBarFallbackX;
        float y = ModdingScreenConstants.GroupBarFallbackY;
        float width = ModdingScreenConstants.GroupBarFallbackWidth;

        if (scrollContainer != null)
        {
            x = scrollContainer.GlobalPosition.X - screenOffset.X;
            y = scrollContainer.GlobalPosition.Y - screenOffset.Y +
                scrollContainer.Size.Y +
                ModdingScreenConstants.SearchBarListGap +
                searchBarHeight +
                ModdingScreenConstants.SearchBarListGap;
            width = scrollContainer.Size.X;
        }

        banner.Position = new Vector2(x, y);
        banner.Size = new Vector2(width, dependencyBannerHeight);
    }

}
