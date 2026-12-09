using System;
using System.Collections.Generic;
using System.Linq;
using BetterModMenu.Data;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;

namespace BetterModMenu.Patches;

internal sealed class TopBarControls(
    HBoxContainer bar,
    Label profileLabel,
    OptionButton profileDropdown,
    Button newProfileButton,
    Button renameProfileButton,
    Button deleteProfileButton)
{
    public HBoxContainer Bar { get; } = bar;
    public Label ProfileLabel { get; } = profileLabel;
    public OptionButton ProfileDropdown { get; } = profileDropdown;
    public Button NewProfileButton { get; } = newProfileButton;
    public Button RenameProfileButton { get; } = renameProfileButton;
    public Button DeleteProfileButton { get; } = deleteProfileButton;

    public void SetCompact(bool isCompact)
    {
        var presentation = ModdingScreenLayoutRules.GetTopBarPresentation(isCompact);
        ProfileLabel.Visible = !isCompact;
        ProfileDropdown.CustomMinimumSize = new Vector2(
            isCompact ? ModdingScreenConstants.TopBarDropdownCompactWidth : ModdingScreenConstants.TopBarDropdownWidth,
            ModdingScreenConstants.ToolbarControlHeight);
        NewProfileButton.Text = presentation.NewProfile.Text;
        NewProfileButton.Icon = ModdingScreenIcons.Get(ModdingScreenIcon.FilePlus);
        NewProfileButton.TooltipText = ModdingScreenText.Get(presentation.NewProfile.TooltipKey, "New profile: copy the current enabled/disabled mods into a separate saved setup.");
        NewProfileButton.AccessibilityName = NewProfileButton.TooltipText;
        RenameProfileButton.Text = presentation.RenameProfile.Text;
        RenameProfileButton.Icon = ModdingScreenIcons.Get(ModdingScreenIcon.FilePenLine);
        RenameProfileButton.TooltipText = ModdingScreenText.Get(presentation.RenameProfile.TooltipKey, "Rename profile: change the selected profile's name without changing its mods.");
        RenameProfileButton.AccessibilityName = RenameProfileButton.TooltipText;
        DeleteProfileButton.Text = presentation.DeleteProfile.Text;
        DeleteProfileButton.Icon = ModdingScreenIcons.Get(ModdingScreenIcon.FileX);
        DeleteProfileButton.TooltipText = ModdingScreenText.Get(presentation.DeleteProfile.TooltipKey, "Delete profile: remove the selected saved setup. Your installed mod files stay installed.");
        DeleteProfileButton.AccessibilityName = DeleteProfileButton.TooltipText;

        var minSize = new Vector2(presentation.ButtonWidth, ModdingScreenConstants.ToolbarControlHeight);
        NewProfileButton.CustomMinimumSize = minSize;
        RenameProfileButton.CustomMinimumSize = minSize;
        DeleteProfileButton.CustomMinimumSize = minSize;
    }
}

internal sealed class GroupBarControls(
    VBoxContainer bar,
    HBoxContainer searchBar,
    HBoxContainer primaryRow,
    HBoxContainer secondaryRow,
    CheckButton portableToggle,
    Button backupButton,
    Button loadBackupButton,
    Button exportButton,
    Button logsButton,
    Button styleButton,
    Button tutorialButton,
    Button? cloudButton,
    LineEdit searchInput,
    Button allFilterButton,
    Button enabledFilterButton,
    Button disabledFilterButton,
    Label searchResultLabel,
    Label groupLabel,
    LineEdit newGroupInput,
    Button newGroupButton,
    Control flexibleSpacer,
    Button? selectedChipButton = null,
    Button? enableSelectedButton = null,
    Button? disableSelectedButton = null,
    OptionButton? bulkGroupDropdown = null)
{
    public VBoxContainer Bar { get; } = bar;
    public HBoxContainer SearchBar { get; } = searchBar;
    public HBoxContainer PrimaryRow { get; } = primaryRow;
    public HBoxContainer SecondaryRow { get; } = secondaryRow;
    public CheckButton PortableToggle { get; } = portableToggle;
    public Button BackupButton { get; } = backupButton;
    public Button LoadBackupButton { get; } = loadBackupButton;
    public Button ExportButton { get; } = exportButton;
    public Button LogsButton { get; } = logsButton;
    public Button StyleButton { get; } = styleButton;
    public Button TutorialButton { get; } = tutorialButton;
    public Button? CloudButton { get; } = cloudButton;
    public LineEdit SearchInput { get; } = searchInput;
    public Button AllFilterButton { get; } = allFilterButton;
    public Button EnabledFilterButton { get; } = enabledFilterButton;
    public Button DisabledFilterButton { get; } = disabledFilterButton;
    public Label SearchResultLabel { get; } = searchResultLabel;
    public Label GroupLabel { get; } = groupLabel;
    public LineEdit NewGroupInput { get; } = newGroupInput;
    public Button NewGroupButton { get; } = newGroupButton;
    public Control FlexibleSpacer { get; } = flexibleSpacer;
    public Button? SelectedChipButton { get; } = selectedChipButton;
    public Button? EnableSelectedButton { get; } = enableSelectedButton;
    public Button? DisableSelectedButton { get; } = disableSelectedButton;
    public OptionButton? BulkGroupDropdown { get; } = bulkGroupDropdown;

    // Selection cluster is invisible below 2 selected mods.
    public void SetSelectionCount(int count)
    {
        bool visible = count >= 2;
        if (SelectedChipButton != null)
        {
            SelectedChipButton.Visible = visible;
            SelectedChipButton.Text = ModdingScreenText.Format(BmmText.SelectionChipFormat, "Selected ({0})", count);
        }

        if (EnableSelectedButton != null)
            EnableSelectedButton.Visible = visible;
        if (DisableSelectedButton != null)
            DisableSelectedButton.Visible = visible;

        if (BulkGroupDropdown != null)
        {
            BulkGroupDropdown.Visible = visible;
            if (visible)
                ModdingGroupStateOps.SyncGroupDropdown(BulkGroupDropdown, ModdingScreenConstants.UnassignedGroup);
        }
    }

    public void SetShowFilter(ModShowFilter showFilter)
    {
        AllFilterButton.ButtonPressed = showFilter == ModShowFilter.All;
        EnabledFilterButton.ButtonPressed = showFilter == ModShowFilter.Enabled;
        DisabledFilterButton.ButtonPressed = showFilter == ModShowFilter.Disabled;
    }

    public void SetCompact(bool isCompact)
    {
        MoveChild(PortableToggle, PrimaryRow);
        MoveChild(BackupButton, PrimaryRow);
        MoveChild(LoadBackupButton, PrimaryRow);
        MoveChild(ExportButton, PrimaryRow);
        MoveChild(LogsButton, PrimaryRow);
        MoveChild(StyleButton, PrimaryRow);
        MoveChild(TutorialButton, PrimaryRow);
        if (CloudButton != null)
            MoveChild(CloudButton, PrimaryRow);
        MoveChild(FlexibleSpacer, PrimaryRow);
        FlexibleSpacer.Visible = !isCompact;

        if (isCompact)
        {
            SecondaryRow.Visible = true;
            MoveChild(GroupLabel, SecondaryRow);
            MoveChild(NewGroupInput, SecondaryRow);
            MoveChild(NewGroupButton, SecondaryRow);
            NewGroupInput.CustomMinimumSize = new Vector2(ModdingScreenConstants.GroupInputCompactWidth, ModdingScreenConstants.ToolbarControlHeight);
        }
        else
        {
            SecondaryRow.Visible = false;
            MoveChild(GroupLabel, PrimaryRow);
            MoveChild(NewGroupInput, PrimaryRow);
            MoveChild(NewGroupButton, PrimaryRow);
            NewGroupInput.CustomMinimumSize = new Vector2(ModdingScreenConstants.GroupInputWideWidth, ModdingScreenConstants.ToolbarControlHeight);
        }
    }

    private static void MoveChild(Control child, Container target)
    {
        if (child.GetParent() == target)
            return;

        child.Reparent(target);
    }
}

internal sealed class DependencyBannerControls(
    HBoxContainer bar,
    Label messageLabel,
    Button fixNowButton,
    Button enableRequiredButton)
{
    public HBoxContainer Bar { get; } = bar;
    public Label MessageLabel { get; } = messageLabel;
    public Button FixNowButton { get; } = fixNowButton;
    public Button EnableRequiredButton { get; } = enableRequiredButton;

    internal int UnmetCount { get; set; }
    internal int FailedToLoadCount { get; set; }
    internal int NeededOffCount { get; set; }
    internal int OrderViolationCount { get; set; }
    internal string ProblemDetail { get; set; } = string.Empty;
}

internal static class ModdingScreenBars
{
    private const int MaxDependencyTooltipLines = 20;

    public static TopBarControls CreateTopBar(
        Action<long> onProfileSelected,
        Action onNewProfilePressed,
        Action onRenameProfilePressed,
        Action onDeleteProfilePressed)
    {
        var topBar = new HBoxContainer();
        topBar.Name = "BetterModMenuTopBar";

        var profileLabel = new Label
        {
            Text = ModdingScreenText.Get(BmmText.ProfileLabel, "Profile:"),
            TooltipText = ModdingScreenText.Get(BmmText.ProfileTooltip, "Saved enabled/disabled mod setup.")
        };
        ModdingScreenVanillaStyle.ApplyLabel(profileLabel, muted: true);
        topBar.AddChild(profileLabel);

        var profileDropdown = new OptionButton
        {
            CustomMinimumSize = new Vector2(120, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FitToLongestItem = false,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        ModdingScreenVanillaStyle.ApplyOptionButton(profileDropdown);
        profileDropdown.ItemSelected += index => onProfileSelected(index);
        topBar.AddChild(profileDropdown);

        var newProfileBtn = new Button { Icon = ModdingScreenIcons.Get(ModdingScreenIcon.FilePlus) };
        ApplyProfileIconButton(newProfileBtn);
        newProfileBtn.Pressed += onNewProfilePressed;
        topBar.AddChild(newProfileBtn);

        var renameProfileBtn = new Button { Icon = ModdingScreenIcons.Get(ModdingScreenIcon.FilePenLine) };
        ApplyProfileIconButton(renameProfileBtn);
        renameProfileBtn.Pressed += onRenameProfilePressed;
        topBar.AddChild(renameProfileBtn);

        var delProfileBtn = new Button { Icon = ModdingScreenIcons.Get(ModdingScreenIcon.FileX) };
        ApplyProfileIconButton(delProfileBtn);
        delProfileBtn.Pressed += onDeleteProfilePressed;
        topBar.AddChild(delProfileBtn);

        return new TopBarControls(topBar, profileLabel, profileDropdown, newProfileBtn, renameProfileBtn, delProfileBtn);
    }

    private static void ApplyProfileIconButton(Button button)
    {
        ModdingScreenVanillaStyle.ApplyIconButton(button);
        button.CustomMinimumSize = new Vector2(ModdingScreenConstants.TopBarButtonCompactWidth, ModdingScreenConstants.ToolbarControlHeight);
    }

    public static GroupBarControls CreateGroupBar(
        bool portableModeEnabled,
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
        var groupBar = new VBoxContainer { Name = "BetterModMenuGroupBar" };
        var searchBar = new HBoxContainer
        {
            Name = "BetterModMenuSearchBar",
            CustomMinimumSize = new Vector2(0, ModdingScreenConstants.SearchBarHeight)
        };
        var primaryRow = new HBoxContainer();
        var secondaryRow = new HBoxContainer();
        groupBar.AddChild(primaryRow);
        groupBar.AddChild(secondaryRow);

        var portableToggle = new CheckButton
        {
            Text = ModdingScreenText.Get(BmmText.PortableMode, "Portable Mode"),
            ButtonPressed = portableModeEnabled,
            TooltipText = ModdingScreenText.Get(BmmText.PortableModeTooltip, "Portable Mode: save Better Mod Menu data beside the mod files instead of the normal game save folder.")
        };
        ModdingScreenVanillaStyle.ApplyButton(portableToggle);
        portableToggle.Toggled += isToggled => onPortableModeToggled(isToggled);
        primaryRow.AddChild(portableToggle);

        var backupButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.Backup, "Backup"),
            TooltipText = ModdingScreenText.Get(BmmText.BackupTooltip, "Backup: save copies of your profiles, groups, and current enabled-mod settings.")
        };
        ModdingScreenVanillaStyle.ApplyButton(backupButton);
        backupButton.Pressed += onManualBackupPressed;
        primaryRow.AddChild(backupButton);

        var loadBackupButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.Load, "Load"),
            TooltipText = ModdingScreenText.Get(BmmText.LoadTooltip, "Load: choose a Better Mod Menu profile and group backup to restore.")
        };
        ModdingScreenVanillaStyle.ApplyButton(loadBackupButton);
        loadBackupButton.Pressed += onLoadBackupPressed;
        primaryRow.AddChild(loadBackupButton);

        var exportButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.Csv, "CSV"),
            TooltipText = ModdingScreenText.Get(BmmText.CsvTooltip, "CSV: export installed mods with versions, enabled state, group names, and Steam Workshop links when available.")
        };
        ModdingScreenVanillaStyle.ApplyButton(exportButton);
        exportButton.Pressed += onExportModListPressed;
        primaryRow.AddChild(exportButton);

        var logsButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.Logs, "Logs"),
            TooltipText = ModdingScreenText.Get(BmmText.LogsTooltip, "Open full Better Mod Menu log output with warnings and errors highlighted.")
        };
        ModdingScreenVanillaStyle.ApplyButton(logsButton);
        logsButton.Pressed += onViewLogsPressed;
        primaryRow.AddChild(logsButton);

        var styleButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.Style, "Style"),
            TooltipText = ModdingScreenText.Get(BmmText.StyleTooltip, "Customize in-game mod name colors by Steam Workshop tag or individual mod.")
        };
        ModdingScreenVanillaStyle.ApplyButton(styleButton);
        styleButton.Pressed += onStyleEditorPressed;
        primaryRow.AddChild(styleButton);

        var tutorialButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.Help, "Help"),
            TooltipText = ModdingScreenText.Get(BmmText.HelpTooltip, "Help: explain what each Better Mod Menu control does.")
        };
        ModdingScreenVanillaStyle.ApplyButton(tutorialButton);
        tutorialButton.Pressed += onTutorialPressed;
        primaryRow.AddChild(tutorialButton);

        Button? cloudButton = null;
#if BETTERMODMENU_CLOUD_FEATURES
        cloudButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.Cloud, "Cloud"),
            TooltipText = ModdingScreenText.Get(BmmText.CloudTooltip, "Cloud: choose a synced folder where backups and CSV exports should also be copied.")
        };
        ModdingScreenVanillaStyle.ApplyButton(cloudButton);
        cloudButton.Pressed += onCloudBackupPressed;
        primaryRow.AddChild(cloudButton);
#endif

        var flexibleSpacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var searchInput = new LineEdit
        {
            PlaceholderText = ModdingScreenText.Get(BmmText.SearchPlaceholder, "Search mods..."),
            TooltipText = ModdingScreenText.Get(BmmText.SearchTooltip, "Search by mod name, id, author, description, version, dependency, group, enabled state, or Steam Workshop id."),
            CustomMinimumSize = new Vector2(ModdingScreenConstants.SearchInputWidth, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        ModdingScreenVanillaStyle.ApplyLineEdit(searchInput);
        searchInput.TextChanged += text => onSearchChanged(text);
        searchBar.AddChild(searchInput);

        var allFilterButton = CreateShowFilterChip(ModdingScreenText.Get(BmmText.FilterAll, "All"), ModdingScreenText.Get(BmmText.FilterAllTooltip, "Show all mods, enabled and disabled."), ModShowFilter.All, onShowFilterChanged);
        searchBar.AddChild(allFilterButton);
        var enabledFilterButton = CreateShowFilterChip(ModdingScreenText.Get(BmmText.FilterEnabled, "Enabled"), ModdingScreenText.Get(BmmText.FilterEnabledTooltip, "Show only enabled mods. Combines with the search text."), ModShowFilter.Enabled, onShowFilterChanged);
        searchBar.AddChild(enabledFilterButton);
        var disabledFilterButton = CreateShowFilterChip(ModdingScreenText.Get(BmmText.FilterDisabled, "Disabled"), ModdingScreenText.Get(BmmText.FilterDisabledTooltip, "Show only disabled mods. Combines with the search text."), ModShowFilter.Disabled, onShowFilterChanged);
        searchBar.AddChild(disabledFilterButton);
        allFilterButton.ButtonPressed = true;

        var searchResultLabel = new Label
        {
            Text = "",
            TooltipText = ModdingScreenText.Get(BmmText.SearchResultTooltip, "Search result count.")
        };
        ModdingScreenVanillaStyle.ApplyLabel(searchResultLabel, muted: true);
        searchBar.AddChild(searchResultLabel);

        var selectedChip = new Button
        {
            Text = ModdingScreenText.Format(BmmText.SelectionChipFormat, "Selected ({0})", 0),
            TooltipText = ModdingScreenText.Get(BmmText.SelectionChipTooltip, "Clear the multi-selection (Ctrl-click to select more mods)."),
            Visible = false
        };
        ModdingScreenVanillaStyle.ApplyButton(selectedChip);
        selectedChip.Pressed += () =>
        {
            var screen = ModdingScreenNodeOps.FindOwningScreen(selectedChip);
            if (screen == null)
                return;

            ModdingScreenContext.GetSession(screen).ClearSelection();
            NModMenuRowPatch.RefreshSelection(screen);
        };
        searchBar.AddChild(selectedChip);

        var enableSelectedButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.SelectionEnable, "Enable"),
            TooltipText = ModdingScreenText.Get(BmmText.SelectionEnableTooltip, "Enable all selected mods."),
            Visible = false
        };
        ModdingScreenVanillaStyle.ApplyButton(enableSelectedButton);
        enableSelectedButton.Pressed += () => ApplyBulkToggle(enableSelectedButton, true);
        searchBar.AddChild(enableSelectedButton);

        var disableSelectedButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.SelectionDisable, "Disable"),
            TooltipText = ModdingScreenText.Get(BmmText.SelectionDisableTooltip, "Disable all selected mods."),
            Visible = false
        };
        ModdingScreenVanillaStyle.ApplyButton(disableSelectedButton);
        disableSelectedButton.Pressed += () => ApplyBulkToggle(disableSelectedButton, false);
        searchBar.AddChild(disableSelectedButton);

        var bulkGroupDropdown = new OptionButton
        {
            TooltipText = ModdingScreenText.Get("BMM.SELECTION.GROUP_TOOLTIP", "Assign all selected mods to this group."),
            Visible = false,
            FitToLongestItem = false,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        ModdingScreenVanillaStyle.ApplyOptionButton(bulkGroupDropdown);
        ModdingGroupStateOps.SyncGroupDropdown(bulkGroupDropdown, ModdingScreenConstants.UnassignedGroup);
        bulkGroupDropdown.ItemSelected += index =>
        {
            var screen = ModdingScreenNodeOps.FindOwningScreen(bulkGroupDropdown);
            if (screen == null)
                return;

            var session = ModdingScreenContext.GetSession(screen);
            if (!session.HasMultipleSelection)
                return;

            string group = ModdingGroupStateOps.GetDropdownGroupValue(bulkGroupDropdown, (int)index);
            if (ModdingScreenListOps.TryAssignGroupToMods(session.SelectedModIds.ToArray(), group))
                NModdingScreenPatch.RefreshGroupsUI();
            else
                ModdingGroupStateOps.SyncGroupDropdown(bulkGroupDropdown, ModdingScreenConstants.UnassignedGroup);
        };
        searchBar.AddChild(bulkGroupDropdown);

        void ApplyBulkToggle(Button button, bool isToggled)
        {
            var screen = ModdingScreenNodeOps.FindOwningScreen(button);
            if (screen == null)
                return;

            var session = ModdingScreenContext.GetSession(screen);
            if (!session.HasMultipleSelection)
                return;

            var container = ModdingScreenNodeOps.GetModRowContainer(screen);
            if (container == null)
                return;

            using var suppression = new ModdingScreenSuppressionScope(screen);
            if (ModdingScreenListOps.ApplyToggleToMods(container, session.SelectedModIds.ToArray(), isToggled, persist: true))
                screen.OnModEnabledOrDisabled();
        }

        primaryRow.AddChild(flexibleSpacer);

        var groupLabel = new Label
        {
            Text = ModdingScreenText.Get(BmmText.GroupLabel, "Group:"),
            TooltipText = ModdingScreenText.Get(BmmText.GroupTooltip, "Custom labels for organizing mods.")
        };
        ModdingScreenVanillaStyle.ApplyLabel(groupLabel, muted: true);
        primaryRow.AddChild(groupLabel);

        var newGroupInput = new LineEdit
        {
            PlaceholderText = ModdingScreenText.Get(BmmText.GroupNamePlaceholder, "Group name..."),
            TooltipText = ModdingScreenText.Get(BmmText.GroupNameTooltip, "Type a new group name, then press Add."),
            CustomMinimumSize = new Vector2(ModdingScreenConstants.GroupInputWideWidth, 0)
        };
        ModdingScreenVanillaStyle.ApplyLineEdit(newGroupInput);
        primaryRow.AddChild(newGroupInput);

        var newGroupBtn = new Button
        {
            Text = ModdingScreenText.Get(BmmText.AddGroup, "+ Add"),
            TooltipText = ModdingScreenText.Get(BmmText.AddGroupTooltip, "Add this group name to the mod list.")
        };
        ModdingScreenVanillaStyle.ApplyButton(newGroupBtn);
        newGroupBtn.Pressed += () =>
        {
            if (onAddGroupRequested(newGroupInput.Text))
                newGroupInput.Text = "";
        };
        primaryRow.AddChild(newGroupBtn);

        return new GroupBarControls(groupBar, searchBar, primaryRow, secondaryRow, portableToggle, backupButton, loadBackupButton, exportButton, logsButton, styleButton, tutorialButton, cloudButton, searchInput, allFilterButton, enabledFilterButton, disabledFilterButton, searchResultLabel, groupLabel, newGroupInput, newGroupBtn, flexibleSpacer, selectedChip, enableSelectedButton, disableSelectedButton, bulkGroupDropdown);
    }

    private static Button CreateShowFilterChip(string text, string tooltip, ModShowFilter filter, Action<ModShowFilter> onShowFilterChanged)
    {
        var chip = new Button
        {
            Text = text,
            TooltipText = tooltip,
            ToggleMode = true,
            CustomMinimumSize = new Vector2(ModdingScreenConstants.TopBarButtonMinWidth, ModdingScreenConstants.ToolbarControlHeight)
        };
        ModdingScreenVanillaStyle.ApplyButton(chip);
        chip.Pressed += () => onShowFilterChanged(filter);
        return chip;
    }

    // One banner for unmet dependencies and failed loads. Hidden until RefreshDependencyBanner
    // shows it, so adding it to the chrome tree changes nothing until problems exist. With no
    // callbacks the buttons run the default ListOps actions (Fix now asks first).
    public static DependencyBannerControls CreateDependencyBanner(
        Action? onFixNowPressed = null,
        Action? onEnableRequiredPressed = null)
    {
        var bar = new HBoxContainer
        {
            Name = "BetterModMenuDependencyBanner",
            Visible = false
        };
        bar.AddThemeConstantOverride("separation", 8);

        var messageLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        ModdingScreenVanillaStyle.ApplyLabel(messageLabel);
        bar.AddChild(messageLabel);

        var fixNowButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.DependencyFixNow, "Fix now"),
            TooltipText = ModdingScreenText.Get(BmmText.DependencyFixNowTooltip, "Turn on required mods and fix the saved load order.")
        };
        fixNowButton.AccessibilityName = fixNowButton.TooltipText;
        ModdingScreenVanillaStyle.ApplyButton(fixNowButton);
        bar.AddChild(fixNowButton);

        var enableRequiredButton = new Button
        {
            Text = ModdingScreenText.Get(BmmText.DependencyEnableRequired, "Enable required mods"),
            TooltipText = ModdingScreenText.Get(BmmText.DependencyEnableRequiredTooltip, "Turn on the mods that loaded mods need.")
        };
        enableRequiredButton.AccessibilityName = enableRequiredButton.TooltipText;
        ModdingScreenVanillaStyle.ApplyButton(enableRequiredButton);
        bar.AddChild(enableRequiredButton);

        DependencyBannerControls? controls = null;
        fixNowButton.Pressed += () =>
        {
            if (onFixNowPressed != null)
                onFixNowPressed();
            else if (controls != null)
                OnFixNowPressed(controls, fixNowButton);
        };
        enableRequiredButton.Pressed += () =>
        {
            if (onEnableRequiredPressed != null)
                onEnableRequiredPressed();
            else if (controls != null)
                OnEnableRequiredPressed(controls, enableRequiredButton);
        };

        controls = new DependencyBannerControls(bar, messageLabel, fixNowButton, enableRequiredButton);
        return controls;
    }

    // Recomputes the current dependency state and shows or hides the banner. Fail-soft:
    // any error hides the banner and keeps the vanilla page usable.
    public static void RefreshDependencyBanner(DependencyBannerControls controls)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(controls.Bar) ||
                !GodotObject.IsInstanceValid(controls.MessageLabel) ||
                !GodotObject.IsInstanceValid(controls.FixNowButton) ||
                !GodotObject.IsInstanceValid(controls.EnableRequiredButton))
            {
                return;
            }

            var evaluation = ModdingScreenListOps.EvaluateCurrentDependencies();
            var failedModIds = ModdingScreenListOps.GetFailedToLoadModIds();
            ApplyDependencyBanner(controls, evaluation, failedModIds);
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to refresh the dependency banner:\n{ex}");
            try
            {
                if (GodotObject.IsInstanceValid(controls.Bar))
                    controls.Bar.Visible = false;
            }
            catch (Exception)
            {
            }
        }
    }

    private static void ApplyDependencyBanner(
        DependencyBannerControls controls,
        ModDependencyEvaluation evaluation,
        IReadOnlyList<string> failedModIds)
    {
        controls.UnmetCount = evaluation.UnmetCount;
        controls.FailedToLoadCount = failedModIds.Count;
        controls.NeededOffCount = evaluation.NeededOff.Count;
        controls.OrderViolationCount = evaluation.OrderViolations.Count;
        controls.ProblemDetail = BuildProblemTooltip(evaluation, failedModIds);

        var parts = new List<string>();
        if (evaluation.UnmetCount > 0)
        {
            parts.Add(ModdingScreenText.Format(
                BmmText.DependencyBannerUnmetFormat,
                "{0} mod(s) have unmet dependencies",
                evaluation.UnmetCount));
        }

        if (failedModIds.Count > 0)
        {
            parts.Add(ModdingScreenText.Format(
                BmmText.DependencyBannerFailedFormat,
                "{0} mod(s) failed to load",
                failedModIds.Count));
        }

        controls.MessageLabel.Text = string.Join("; ", parts);
        controls.MessageLabel.TooltipText = controls.ProblemDetail;
        controls.Bar.TooltipText = controls.ProblemDetail;

        bool canEnableRequired = evaluation.NeededOff.Count > 0;
        bool canFixNow = canEnableRequired || evaluation.OrderViolations.Count > 0;
        controls.EnableRequiredButton.Visible = canEnableRequired;
        controls.EnableRequiredButton.Disabled = !canEnableRequired;
        controls.FixNowButton.Visible = canFixNow;
        controls.FixNowButton.Disabled = !canFixNow;

        controls.Bar.Visible = evaluation.UnmetCount > 0 || failedModIds.Count > 0;
    }

    private static string BuildProblemTooltip(ModDependencyEvaluation evaluation, IReadOnlyList<string> failedModIds)
    {
        var lines = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var check in evaluation.Checks)
        {
            if (check.Problem == ModDependencyProblem.None)
                continue;

            string word = check.Problem switch
            {
                ModDependencyProblem.Missing => ModdingScreenText.Get(BmmText.DependencyProblemMissing, "missing"),
                ModDependencyProblem.Off => ModdingScreenText.Get(BmmText.DependencyProblemOff, "off"),
                ModDependencyProblem.Old => ModdingScreenText.Get(BmmText.DependencyProblemOld, "too old"),
                ModDependencyProblem.LoadsBefore => ModdingScreenText.Get(BmmText.DependencyProblemLoadsBefore, "loads before"),
                _ => ModdingScreenText.Get(BmmText.DependencyProblemUnknown, "unknown")
            };
            string line = ModdingScreenText.Format(
                BmmText.DependencyTooltipLineFormat,
                "{0} needs {1} ({2})",
                check.Mod.Id,
                check.DependencyId,
                word);
            if (seen.Add(line))
                lines.Add(line);
        }

        var shown = lines.Take(MaxDependencyTooltipLines).ToList();
        if (lines.Count > MaxDependencyTooltipLines)
        {
            shown.Add(ModdingScreenText.Format(
                BmmText.DependencyTooltipMoreFormat,
                "+{0} more",
                lines.Count - MaxDependencyTooltipLines));
        }

        if (failedModIds.Count > 0)
        {
            shown.Add(ModdingScreenText.Format(
                BmmText.DependencyTooltipFailedFormat,
                "Failed to load: {0}",
                string.Join(", ", failedModIds.Take(MaxDependencyTooltipLines))));
        }

        return string.Join("\n", shown);
    }

    private static void OnFixNowPressed(DependencyBannerControls controls, Button button)
    {
        var screen = ModdingScreenNodeOps.FindOwningScreen(button);
        if (screen == null || !ModdingScreenContext.IsCurrentScreen(screen))
            return;

        ModDependencyEvaluation evaluation;
        try
        {
            evaluation = ModdingScreenListOps.EvaluateCurrentDependencies();
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to check dependencies before fixing them:\n{ex}");
            return;
        }

        if (evaluation.NeededOff.Count == 0 && evaluation.OrderViolations.Count == 0)
        {
            RefreshDependencyBanner(controls);
            return;
        }

        string message = ModdingScreenText.Format(
            BmmText.DependencyFixConfirmFormat,
            "Turn on {0} required mod(s) and fix the saved load order for {1} mod(s) with unmet dependencies? Missing or too-old dependencies cannot be fixed here.",
            evaluation.NeededOff.Count,
            evaluation.UnmetCount);
        ModdingScreenDialogs.ShowConfirmDialog(
            screen,
            ModdingScreenText.Get(BmmText.DependencyFixConfirmTitle, "Fix dependencies?"),
            message,
            () =>
            {
                if (!ModdingScreenContext.IsCurrentScreen(screen))
                    return;

                try
                {
                    var modRowContainer = ModdingScreenNodeOps.GetModRowContainer(screen);
                    if (ModdingScreenListOps.TryFixNow(modRowContainer))
                    {
                        NModdingScreenPatch.RefreshGroupsUI();
                        RefreshDependencyBanner(controls);
                    }
                }
                catch (Exception ex)
                {
                    ProfileManager.ModLogger.Error($"Failed to fix dependencies:\n{ex}");
                }
            });
    }

    private static void OnEnableRequiredPressed(DependencyBannerControls controls, Button button)
    {
        var screen = ModdingScreenNodeOps.FindOwningScreen(button);
        if (screen == null || !ModdingScreenContext.IsCurrentScreen(screen))
            return;

        try
        {
            var modRowContainer = ModdingScreenNodeOps.GetModRowContainer(screen);
            if (ModdingScreenListOps.TryEnableRequiredMods(modRowContainer))
            {
                NModdingScreenPatch.RefreshGroupsUI();
                RefreshDependencyBanner(controls);
            }
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to enable required mods:\n{ex}");
        }
    }
}
