using System;
using BetterModMenu.Data;
using Godot;
using System.Runtime.InteropServices;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;

namespace BetterModMenu.Patches;

internal static class ModdingScreenDialogs
{
    private const int BackupChoicesPerPage = 12;

    private static string T(string key, string fallback) => ModdingScreenText.Get(key, fallback);

    private static string F(string key, string fallback, params object[] args) => ModdingScreenText.Format(key, fallback, args);

    public static void ShowInfoDialog(NModdingScreen screen, string title, string message)
    {
        TutorialDialogLayout layout = ModdingScreenDialogRules.GetPreferredTutorialDialogLayout();
        var popup = new AcceptDialog
        {
            Title = title,
            DialogText = string.Empty
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var label = CreateReadableBodyLabel(message, layout.BodyFontSize);
        label.CustomMinimumSize = new Vector2(Mathf.Min(720, layout.ContentWidth), 0);
        popup.AddChild(CreateStyledDialogShell(label, Mathf.Min(760, layout.ContentWidth + 40)));
        ApplyReadableDialogButtons(popup, layout.ButtonFontSize);
        screen.AddChild(popup);
        popup.PopupCentered(new Vector2I(860, 300));
    }

    public static void ShowConfirmDialog(NModdingScreen screen, string title, string message, Action onConfirmed)
    {
        TutorialDialogLayout layout = ModdingScreenDialogRules.GetPreferredTutorialDialogLayout();
        var popup = new ConfirmationDialog
        {
            Title = title,
            DialogText = string.Empty
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var label = CreateReadableBodyLabel(message, layout.BodyFontSize);
        label.CustomMinimumSize = new Vector2(Mathf.Min(760, layout.ContentWidth), 0);
        popup.AddChild(CreateStyledDialogShell(label, Mathf.Min(800, layout.ContentWidth + 50)));
        ApplyReadableDialogButtons(popup, layout.ButtonFontSize);
        popup.Confirmed += onConfirmed;
        screen.AddChild(popup);
        popup.PopupCentered(new Vector2I(900, 360));
    }

    // Shown once at the main menu when the previous launch never reached it: Restore writes
    // the last working setup back and relaunches, Keep leaves the current setup untouched.
    public static void ShowLaunchNotice()
    {
        var notice = ProfileManager.TakeLaunchNotice();
        if (notice == null)
            return;

        var (working, changes) = notice.Value;
        var lines = new List<string>();
        foreach (var change in changes)
        {
            if (lines.Count >= 5)
                break;
            lines.Add(change.Kind == LaunchChangeKind.Order
                ? T(BmmText.LaunchChangeOrder, "Load order changed")
                : F(BmmText.LaunchChangeFormat, "{0} ({1})", change.Id, LaunchChangeKindWord(change.Kind)));
        }

        if (changes.Count > lines.Count)
            lines.Add(F(BmmText.LaunchNoticeMoreFormat, "+{0} more changes", changes.Count - lines.Count));

        string message = F(
            BmmText.LaunchNoticeBodyFormat,
            "Better Mod Menu could not finish loading on the last launch. Changes since the last working setup ({0}):\n{1}\n\nRestore the last working setup and relaunch? Your other mods stay as they are.",
            working.At.ToString("yyyy-MM-dd HH:mm"),
            string.Join("\n", lines));

        TutorialDialogLayout layout = ModdingScreenDialogRules.GetPreferredTutorialDialogLayout();
        var popup = new ConfirmationDialog
        {
            Title = T(BmmText.LaunchNoticeTitle, "Last launch did not finish"),
            DialogText = string.Empty
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var label = CreateReadableBodyLabel(message, layout.BodyFontSize);
        label.CustomMinimumSize = new Vector2(Mathf.Min(760, layout.ContentWidth), 0);
        popup.AddChild(CreateStyledDialogShell(label, Mathf.Min(800, layout.ContentWidth + 50)));
        ApplyReadableDialogButtons(popup, layout.ButtonFontSize);
        popup.GetOkButton().Text = T(BmmText.LaunchNoticeRestore, "Restore last working setup");
        popup.GetCancelButton().Text = T(BmmText.LaunchNoticeKeep, "Keep current setup");
        popup.Confirmed += () => ProfileManager.RestoreWorkingLaunchAndRelaunch();

        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        root.AddChild(popup);
        popup.PopupCentered(new Vector2I(900, 380));
    }

    private static string LaunchChangeKindWord(LaunchChangeKind kind) => kind switch
    {
        LaunchChangeKind.New => T(BmmText.LaunchChangeNew, "new"),
        LaunchChangeKind.Enabled => T(BmmText.LaunchChangeEnabled, "turned on"),
        LaunchChangeKind.Disabled => T(BmmText.LaunchChangeDisabled, "turned off"),
        LaunchChangeKind.Updated => T(BmmText.LaunchChangeUpdated, "updated"),
        _ => T(BmmText.LaunchChangeOrder, "Load order changed")
    };

    public static void ShowBackupSelectionDialog(NModdingScreen screen, IReadOnlyList<ProfileBackupEntry> backups, Action<string> onConfirmed)
    {
        var visibleBackups = backups.ToList();
        TutorialDialogLayout layout = ModdingScreenDialogRules.GetPreferredTutorialDialogLayout();
        var popup = new ConfirmationDialog
        {
            Title = T(BmmText.DialogLoadBackupTitle, "Load Backup"),
            DialogText = string.Empty
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        var helpLabel = CreateReadableBodyLabel(
            T(BmmText.DialogLoadBackupBody, "Choose a backup to load. Installed mod files are not changed."),
            20);
        helpLabel.CustomMinimumSize = new Vector2(520, 0);
        body.AddChild(helpLabel);

        var backupDropdown = new OptionButton
        {
            CustomMinimumSize = new Vector2(520, ModdingScreenConstants.ToolbarControlHeight),
            TooltipText = T(BmmText.DialogLoadBackupOrderTooltip, "Backups are ordered from newest to oldest.")
        };
        ModdingScreenVanillaStyle.ApplyOptionButton(backupDropdown);
        body.AddChild(backupDropdown);

        var pageRow = new HBoxContainer();
        pageRow.AddThemeConstantOverride("separation", 8);
        string newerBackupsLabel = T(BmmText.DialogLoadBackupNewerPageTooltip, "Show newer backups.");
        var newerButton = new Button
        {
            Text = "<",
            TooltipText = newerBackupsLabel,
            AccessibilityName = newerBackupsLabel
        };
        ModdingScreenVanillaStyle.ApplyButton(newerButton);
        pageRow.AddChild(newerButton);
        var pageLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        ModdingScreenVanillaStyle.ApplyLabel(pageLabel, muted: true);
        pageLabel.AddThemeFontSizeOverride("font_size", 18);
        pageRow.AddChild(pageLabel);
        string olderBackupsLabel = T(BmmText.DialogLoadBackupOlderPageTooltip, "Show older backups.");
        var olderButton = new Button
        {
            Text = ">",
            TooltipText = olderBackupsLabel,
            AccessibilityName = olderBackupsLabel
        };
        ModdingScreenVanillaStyle.ApplyButton(olderButton);
        pageRow.AddChild(olderButton);
        body.AddChild(pageRow);

        var cleanupButton = new Button
        {
            Text = T("DIALOG.LOAD_BACKUP.CLEANUP", "Delete backups 3+ days old"),
            TooltipText = T("DIALOG.LOAD_BACKUP.CLEANUP_TOOLTIP", "Keep the newest 2 manual backups and newest automatic backup. Unrecognized backups are kept.")
        };
        ModdingScreenVanillaStyle.ApplyButton(cleanupButton);
        body.AddChild(cleanupButton);

        int requestedPageIndex = 0;
        int pageStartIndex = 0;
        void RefreshPage()
        {
            BackupSelectionPage page = ModdingScreenDialogRules.GetBackupSelectionPage(visibleBackups.Count, requestedPageIndex, BackupChoicesPerPage);
            requestedPageIndex = page.PageIndex;
            pageStartIndex = page.StartIndex;
            backupDropdown.Clear();
            for (int i = 0; i < page.ItemCount; i++)
                backupDropdown.AddItem(BuildBackupDisplayLabel(visibleBackups[page.StartIndex + i]), i);
            if (page.ItemCount > 0)
                backupDropdown.Select(0);

            int firstVisible = page.ItemCount == 0 ? 0 : page.StartIndex + 1;
            pageLabel.Text = $"{firstVisible}-{page.StartIndex + page.ItemCount} / {visibleBackups.Count}";
            backupDropdown.Disabled = visibleBackups.Count == 0;
            popup.GetOkButton().Disabled = visibleBackups.Count == 0;
            newerButton.Disabled = page.PageIndex == 0;
            olderButton.Disabled = page.PageIndex + 1 >= page.PageCount;
        }

        newerButton.Pressed += () =>
        {
            requestedPageIndex--;
            RefreshPage();
        };
        olderButton.Pressed += () =>
        {
            requestedPageIndex++;
            RefreshPage();
        };
        cleanupButton.Pressed += () => ShowConfirmDialog(screen,
            T("DIALOG.LOAD_BACKUP.CLEANUP_CONFIRM_TITLE", "Delete Old Backups?"),
            T("DIALOG.LOAD_BACKUP.CLEANUP_CONFIRM", "Delete profile backups last modified 3 or more days ago? The newest 2 manual backups and newest automatic backup will be kept."),
            () =>
            {
                bool success = ProfileBackupService.TryDeleteOldBackups(ProfileManager.SavePath, ProfileManager.ConfigExtensions, DateTimeOffset.UtcNow, out int deleted, out string? error);
                ProfileBackupService.TryListBackups(ProfileManager.SavePath, ProfileManager.ConfigExtensions, out var refreshed, out string? listError);
                visibleBackups.Clear();
                visibleBackups.AddRange(refreshed);
                RefreshPage();
                string message = success && listError == null
                    ? F("DIALOG.LOAD_BACKUP.CLEANUP_RESULT", "Deleted {0} old backup(s).", deleted)
                    : F("DIALOG.LOAD_BACKUP.CLEANUP_ERROR", "Deleted {0} backup(s), but cleanup or refresh could not finish:\n{1}", deleted, error ?? listError ?? "Unknown error");
                ShowInfoDialog(screen, T("DIALOG.LOAD_BACKUP.CLEANUP_RESULT_TITLE", "Backup Cleanup"), message);
            });
        RefreshPage();

        popup.AddChild(CreateStyledDialogShell(body, 560));
        ApplyReadableDialogButtons(popup, layout.ButtonFontSize);
        popup.Confirmed += () =>
        {
            int selectedIndex = backupDropdown.Selected;
            int backupIndex = pageStartIndex + selectedIndex;
            if (selectedIndex >= 0 && backupIndex < visibleBackups.Count)
                onConfirmed(visibleBackups[backupIndex].Path);
        };
        screen.AddChild(popup);
        popup.PopupCentered(new Vector2I(640, 300));
    }

    public static void ShowLogDialog(NModdingScreen screen, string title, string content, string logPath)
    {
        LogDialogLayout layout = ModdingScreenDialogRules.GetPreferredLogDialogLayout();
        if (content == LogViewerService.EmptyLogContent)
            content = T(BmmText.LogFileEmpty, LogViewerService.EmptyLogContent);

        var popup = new AcceptDialog
        {
            Title = title,
            DialogText = string.Empty
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        popup.AddChild(CreateLogDialogBody(layout, content, logPath, () => OpenLogFolder(screen, logPath)));
        ApplyReadableDialogButtons(popup, layout.ButtonFontSize);
        screen.AddChild(popup);
        popup.PopupCentered(new Vector2I(layout.PopupWidth, layout.PopupHeight));
    }

    private static Control CreateLogDialogBody(LogDialogLayout layout, string content, string logPath, Action onOpenFolderPressed)
    {
        LogLevelFilter includedLevels = LogLevelFilter.All;
        string displayedContent = content;
        int renderVersion = 0;
        var dialogBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(layout.PanelWidth, layout.PanelHeight + layout.ActionRowHeight + layout.ToolbarGap),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        dialogBox.AddThemeConstantOverride("separation", layout.ToolbarGap);

        var toolbarPanel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(layout.PanelWidth, layout.ActionRowHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        ModdingScreenVanillaStyle.ApplyLogToolbarPanel(toolbarPanel);
        var actionRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, layout.ActionRowHeight)
        };
        actionRow.AddThemeConstantOverride("separation", 8);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(layout.PanelWidth, layout.PanelHeight)
        };
        ModdingScreenVanillaStyle.ApplyLogPanel(panel);

        var label = new RichTextLabel
        {
            BbcodeEnabled = false,
            Text = displayedContent,
            SelectionEnabled = false,
            ContextMenuEnabled = false,
            ScrollActive = true,
            FitContent = false,
            Threaded = true,
            ProgressBarDelay = 250,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0, layout.ScrollHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        label.AddThemeColorOverride("default_color", new Color(0.96f, 0.91f, 0.82f, 1f));
        label.AddThemeFontSizeOverride("normal_font_size", layout.BodyFontSize);
        label.AddThemeFontSizeOverride("bold_font_size", layout.BodyFontSize);
        label.AddThemeFontSizeOverride("italics_font_size", layout.BodyFontSize);
        label.AddThemeFontSizeOverride("bold_italics_font_size", layout.BodyFontSize);

        void RefreshLogText()
        {
            displayedContent = LogLevelFilterService.Filter(content, includedLevels);
            int currentRenderVersion = ++renderVersion;
            label.BbcodeEnabled = false;
            label.Text = displayedContent;
            Callable.From(() => ApplyHighlightedLogText(currentRenderVersion)).CallDeferred();
        }

        void ApplyHighlightedLogText(int expectedRenderVersion)
        {
            if (expectedRenderVersion != renderVersion)
                return;

            label.BbcodeEnabled = true;
            label.Text = LogHighlightService.BuildHighlightedBbCode(displayedContent);
        }

        var copyButton = new Button
        {
            Text = T(BmmText.LogCopyAll, "Copy All"),
            TooltipText = T(BmmText.LogCopyAllTooltip, "Copy the full displayed log text to the clipboard")
        };
        ModdingScreenVanillaStyle.ApplyButton(copyButton);
        copyButton.Pressed += () => DisplayServer.ClipboardSet(displayedContent);
        actionRow.AddChild(copyButton);

        var reportButton = new Button
        {
            Text = T("LOG.COPY_REPORT", "Copy Report"),
            TooltipText = T("LOG.COPY_REPORT.TOOLTIP", "Copy a diagnostic report with version, platform, and the displayed log.")
        };
        ModdingScreenVanillaStyle.ApplyButton(reportButton);
        reportButton.Pressed += () =>
        {
            string report = LogDiagnosticReportBuilder.Build(
                ModVersionProvider.CurrentVersion,
                logPath,
                System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                RuntimeInformation.FrameworkDescription,
                displayedContent);
            DisplayServer.ClipboardSet(report);
        };
        actionRow.AddChild(reportButton);

        var openFolderButton = new Button
        {
            Text = T(BmmText.LogOpenFolder, "Open Folder"),
            TooltipText = T(BmmText.LogOpenFolderTooltip, "Open the folder that contains this log file.")
        };
        ModdingScreenVanillaStyle.ApplyButton(openFolderButton);
        openFolderButton.Pressed += onOpenFolderPressed;
        actionRow.AddChild(openFolderButton);

        var spacer = new Control
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        actionRow.AddChild(spacer);

        var levelLabel = new Label
        {
            Text = T(BmmText.LogLevels, "Levels"),
            TooltipText = T(BmmText.LogLevelsTooltip, "Checked levels are shown. Uncheck a level to exclude it.")
        };
        ModdingScreenVanillaStyle.ApplyLabel(levelLabel);
        levelLabel.AddThemeFontSizeOverride("font_size", layout.ButtonFontSize);
        actionRow.AddChild(levelLabel);

        actionRow.AddChild(CreateLogLevelToggle(T(BmmText.LogLevelDebug, "Debug"), LogLevelFilter.Debug));
        actionRow.AddChild(CreateLogLevelToggle(T(BmmText.LogLevelInfo, "Info"), LogLevelFilter.Info));
        actionRow.AddChild(CreateLogLevelToggle(T(BmmText.LogLevelWarn, "Warn"), LogLevelFilter.Warning));
        actionRow.AddChild(CreateLogLevelToggle(T(BmmText.LogLevelError, "Error"), LogLevelFilter.Error));
        actionRow.AddChild(CreateLogLevelToggle(T(BmmText.LogLevelOther, "Other"), LogLevelFilter.Other));

        Callable.From(RefreshLogText).CallDeferred();
        panel.AddChild(label);
        toolbarPanel.AddChild(actionRow);
        dialogBox.AddChild(toolbarPanel);
        dialogBox.AddChild(panel);

        CheckButton CreateLogLevelToggle(string text, LogLevelFilter level)
        {
            var toggle = new CheckButton
            {
                Text = text,
                ButtonPressed = true,
                TooltipText = F(BmmText.LogLevelTooltipFormat, "Show or hide {0} log lines.", text.ToLowerInvariant())
            };
            ModdingScreenVanillaStyle.ApplyButton(toggle);
            toggle.CustomMinimumSize = new Vector2(Mathf.Max(toggle.CustomMinimumSize.X, 82), 34);
            toggle.AddThemeFontSizeOverride("font_size", layout.ButtonFontSize);
            toggle.Toggled += pressed =>
            {
                includedLevels = pressed
                    ? includedLevels | level
                    : includedLevels & ~level;
                RefreshLogText();
            };
            return toggle;
        }

        return dialogBox;
    }

    private static void OpenLogFolder(NModdingScreen screen, string logPath)
    {
        if (!LogFolderOpenRules.TryGetContainingDirectory(logPath, out string directory, out string? error))
        {
            string localizedError = ModdingScreenText.LocalizeKnownError(error);
            ShowInfoDialog(
                screen,
                T(BmmText.LogFolderNotOpenedTitle, "Log Folder Not Opened"),
                string.IsNullOrWhiteSpace(localizedError)
                    ? T(BmmText.LogFolderNotOpenedGeneric, "The log folder could not be opened.")
                    : localizedError);
            return;
        }

        if (!LogFolderOpenRules.TryOpenDirectory(directory, out string? openError))
        {
            ShowInfoDialog(
                screen,
                T(BmmText.LogFolderNotOpenedTitle, "Log Folder Not Opened"),
                F(BmmText.LogFolderOsErrorFormat, "The operating system could not open this folder:\n{0}\n\nError:\n{1}", directory, ModdingScreenText.LocalizeKnownError(openError)));
        }
    }

    private static string BuildBackupDisplayLabel(ProfileBackupEntry entry)
    {
        string reason = entry.Reason switch
        {
            ProfileBackupReason.Manual => T(BmmText.BackupReasonManual, "Manual backup"),
            ProfileBackupReason.Resume => T(BmmText.BackupReasonAuto, "Auto backup"),
            ProfileBackupReason.RunStart => T(BmmText.BackupReasonStartup, "Startup backup"),
            _ => T(BmmText.BackupReasonGeneric, "Backup")
        };

        int separator = entry.Label.LastIndexOf(" - ", StringComparison.Ordinal);
        if (separator < 0)
            return reason;

        return entry.Label[..separator] + " - " + reason;
    }


    public static void ShowTutorialDialog(NModdingScreen screen, string version, Action onDismissed)
    {
        TutorialDialogLayout layout = GetTutorialLayoutForScreen(screen);
        var popup = new AcceptDialog
        {
            Title = F(BmmText.TutorialTitleFormat, "Better Mod Menu v{0}", version),
            DialogText = string.Empty
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var pages = TutorialContentBuilder.BuildPages(ModdingScreenText.Get);
        var tabs = new TabContainer
        {
            CustomMinimumSize = new Vector2(layout.ContentWidth, layout.ContentHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        foreach (var page in pages)
        {
            var scroll = new ScrollContainer
            {
                Name = page.Title,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            var label = CreateReadableBodyLabel(page.Body, layout.BodyFontSize);
            label.CustomMinimumSize = new Vector2(layout.ContentWidth - 32, 0);
            scroll.AddChild(label);
            tabs.AddChild(scroll);
        }
        popup.AddChild(CreateStyledDialogShell(tabs, layout.ContentWidth + 32, layout.ContentHeight + 24));
        popup.AddThemeFontSizeOverride("font_size", layout.BodyFontSize);
        ApplyReadableDialogButtons(popup, layout.ButtonFontSize);
        popup.Confirmed += onDismissed;
        popup.Canceled += onDismissed;
        screen.AddChild(popup);
        PopupTutorialDialog(screen, popup);
        screen.Resized += () =>
        {
            if (!GodotObject.IsInstanceValid(popup) || !popup.Visible)
                return;

            PopupTutorialDialog(screen, popup);
        };
    }

    public static void ShowRenameGroupDialog(NModdingScreen screen, string oldName, Action<string> onConfirmed)
    {
        ShowTextInputDialog(
            screen,
            T(BmmText.DialogRenameGroupTitle, "Rename Group"),
            oldName,
            T(BmmText.DialogRenameGroupHelp, "This changes the group label for every mod currently assigned to it."),
            onConfirmed);
    }

    public static void ShowRenameProfileDialog(NModdingScreen screen, string currentName, Action<string> onConfirmed)
    {
        ShowTextInputDialog(
            screen,
            T(BmmText.DialogRenameProfileTitle, "Rename Profile"),
            currentName,
            T(BmmText.DialogRenameProfileHelp, "This changes the profile name only. The enabled and disabled mods in the profile stay the same."),
            onConfirmed);
    }

    public static void ShowModAnnotationDialog(
        NModdingScreen screen,
        string modName,
        ModAnnotation annotation,
        Func<string, string, string, bool> onConfirmed)
    {
        var popup = new ConfirmationDialog
        {
            Title = F(BmmText.DialogAnnotationTitleFormat, "Alias / Notes — {0}", modName),
            DialogText = string.Empty,
            DialogHideOnOk = false
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);

        var helpLabel = CreateReadableBodyLabel(
            T(BmmText.DialogAnnotationHelp, "Aliases and notes are personal metadata. They are searchable, included in backups and CSV exports, and do not rename the installed mod."),
            18);
        helpLabel.CustomMinimumSize = new Vector2(620, 0);
        helpLabel.SizeFlagsVertical = Control.SizeFlags.Fill;
        body.AddChild(helpLabel);

        var aliasLabel = CreateReadableBodyLabel(T(BmmText.DialogAnnotationAlias, "Alias"), 18);
        aliasLabel.SizeFlagsVertical = Control.SizeFlags.Fill;
        body.AddChild(aliasLabel);
        var aliasInput = new LineEdit
        {
            Text = annotation.Alias,
            PlaceholderText = T(BmmText.DialogAnnotationAliasPlaceholder, "Personal name for this mod..."),
            MaxLength = ModAnnotationRules.MaxAliasLength,
            CustomMinimumSize = new Vector2(620, 0)
        };
        ModdingScreenVanillaStyle.ApplyLineEdit(aliasInput);
        body.AddChild(aliasInput);

        var notesLabel = CreateReadableBodyLabel(T(BmmText.DialogAnnotationNotes, "Notes"), 18);
        notesLabel.SizeFlagsVertical = Control.SizeFlags.Fill;
        body.AddChild(notesLabel);
        var notesInput = new TextEdit
        {
            Text = annotation.Notes,
            PlaceholderText = T(BmmText.DialogAnnotationNotesPlaceholder, "What this mod does, compatibility reminders, or setup notes..."),
            CustomMinimumSize = new Vector2(620, 180),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        ModdingScreenVanillaStyle.ApplyTextEdit(notesInput);
        body.AddChild(notesInput);

        // Plain comma-separated tags field; pill editor/suggestions deferred.
        var tagsLabel = CreateReadableBodyLabel(T(BmmText.DialogAnnotationTags, "Tags"), 18);
        tagsLabel.SizeFlagsVertical = Control.SizeFlags.Fill;
        body.AddChild(tagsLabel);
        var tagsInput = new LineEdit
        {
            Text = ModAnnotationRules.FormatTags(annotation.Tags),
            PlaceholderText = T(BmmText.DialogAnnotationTagsPlaceholder, "Comma-separated tags, e.g. multiplayer, keep-on..."),
            TooltipText = T(BmmText.DialogAnnotationTagsTooltip, "Personal tags for this mod. Separate with commas; duplicates are removed."),
            MaxLength = ModAnnotationRules.MaxTagsTextLength,
            CustomMinimumSize = new Vector2(620, 0)
        };
        ModdingScreenVanillaStyle.ApplyLineEdit(tagsInput);
        body.AddChild(tagsInput);

        popup.AddChild(CreateStyledDialogShell(body, 660, 400));
        popup.Confirmed += () =>
        {
            if (onConfirmed(aliasInput.Text, notesInput.Text, tagsInput.Text))
                popup.Hide();
        };
        ApplyReadableDialogButtons(popup, 20);
        screen.AddChild(popup);
        popup.PopupCentered(new Vector2I(720, 560));
    }

    // Paste a mod-list CSV: previews counts and changes live (capped input, so a huge
    // paste cannot freeze the dialog), then creates a profile after the active one via
    // ProfileManager.TryApplyModListImport. onImported gets the new profile's index;
    // the caller applies it to the game list and refreshes the screen, as for a
    // profile-dropdown switch. No subscribe/download: missing mods are only named.
    public static void ShowImportModListDialog(NModdingScreen screen, Action<int> onImported)
    {
        var popup = new ConfirmationDialog
        {
            Title = T(BmmText.ImportTitle, "Import Mod List"),
            DialogText = string.Empty,
            DialogHideOnOk = false
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var installed = ModListExportInputCollector.Collect(ProfileManager.ConfigExtensions);
        var assignedGroups = new Dictionary<string, string>(ProfileManager.ModGroups, StringComparer.Ordinal);
        var customGroups = new List<string>(ProfileManager.CustomGroups);
        var annotations = new Dictionary<string, ModAnnotation>(ProfileManager.ModAnnotations, StringComparer.Ordinal);
        var existingNames = ProfileManager.Profiles.Select(profile => profile.Name).ToList();

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);

        var helpLabel = CreateReadableBodyLabel(
            T(BmmText.ImportBody, "Paste a mod list (CSV). A new profile is created after the active one and switched to: mods the list turns on or off change, mods it does not name keep their current state, and missing mods are kept by name. Blank group, alias, notes or tag values never clear existing ones unless you tick Replace below."),
            18);
        helpLabel.CustomMinimumSize = new Vector2(660, 0);
        body.AddChild(helpLabel);

        var nameInput = new LineEdit
        {
            Text = ModListExportBuilder.BuildImportProfileName(null, existingNames),
            PlaceholderText = T(BmmText.ImportNamePlaceholder, "Imported profile"),
            MaxLength = ModListExportBuilder.MaxGroupLength,
            CustomMinimumSize = new Vector2(660, 0)
        };
        ModdingScreenVanillaStyle.ApplyLineEdit(nameInput);
        body.AddChild(nameInput);

        var csvInput = new TextEdit
        {
            PlaceholderText = T(BmmText.ImportCsvPlaceholder, "Mod Id,Name,Version,Enabled,Group,Workshop Link,Alias,Notes"),
            CustomMinimumSize = new Vector2(660, 170),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        ModdingScreenVanillaStyle.ApplyTextEdit(csvInput);
        body.AddChild(csvInput);

        var statusLabel = CreateReadableBodyLabel(string.Empty, 18);
        statusLabel.CustomMinimumSize = new Vector2(660, 0);
        statusLabel.AddThemeColorOverride("font_color", new Color(1f, 0.5f, 0.44f, 1f));
        statusLabel.Visible = false;
        body.AddChild(statusLabel);

        var replaceRow = new HBoxContainer();
        replaceRow.AddThemeConstantOverride("separation", 8);
        var groupToggle = CreateImportReplaceToggle(T(BmmText.ImportReplaceGroup, "Replace groups"));
        var aliasToggle = CreateImportReplaceToggle(T(BmmText.ImportReplaceAlias, "Replace aliases"));
        var notesToggle = CreateImportReplaceToggle(T(BmmText.ImportReplaceNotes, "Replace notes"));
        var tagsToggle = CreateImportReplaceToggle(T(BmmText.ImportReplaceTags, "Replace tags"));
        replaceRow.AddChild(groupToggle);
        replaceRow.AddChild(aliasToggle);
        replaceRow.AddChild(notesToggle);
        replaceRow.AddChild(tagsToggle);
        body.AddChild(replaceRow);

        var preview = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = false,
            ScrollActive = true,
            SelectionEnabled = false,
            ContextMenuEnabled = false,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(660, 160),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        preview.AddThemeColorOverride("default_color", new Color(0.96f, 0.91f, 0.82f, 1f));
        preview.AddThemeFontSizeOverride("normal_font_size", 18);
        preview.AddThemeFontSizeOverride("bold_font_size", 18);
        preview.AddThemeFontSizeOverride("italics_font_size", 18);
        preview.AddThemeFontSizeOverride("bold_italics_font_size", 18);
        body.AddChild(preview);

        ModListImportPlan? currentPlan = null;

        void SetStatus(string? text)
        {
            statusLabel.Text = text ?? string.Empty;
            statusLabel.Visible = !string.IsNullOrEmpty(text);
        }

        void RefreshPreview()
        {
            string text = csvInput.Text ?? string.Empty;
            if (text.Length > ModListExportBuilder.MaxImportTextLength)
            {
                currentPlan = null;
                SetStatus(F(BmmText.ImportTooLong, "The pasted text is over {0} characters. Paste a smaller list.", ModListExportBuilder.MaxImportTextLength));
                preview.Text = string.Empty;
                popup.GetOkButton().Disabled = true;
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                currentPlan = null;
                SetStatus(null);
                preview.Text = T(BmmText.ImportPreviewEmpty, "Paste a mod list above to preview it.");
                popup.GetOkButton().Disabled = true;
                return;
            }

            var result = ModListExportBuilder.ParseImport(text);
            if (!result.Success)
            {
                currentPlan = null;
                SetStatus(result.Error);
                preview.Text = string.Empty;
                popup.GetOkButton().Disabled = true;
                return;
            }

            var replace = new ModListImportReplaceOptions
            {
                Group = groupToggle.ButtonPressed,
                Alias = aliasToggle.ButtonPressed,
                Notes = notesToggle.ButtonPressed,
                Tags = tagsToggle.ButtonPressed
            };
            currentPlan = ModListExportBuilder.PlanImport(
                result.Entries, installed, assignedGroups, customGroups, annotations,
                ModdingScreenConstants.UnassignedGroup, replace);
            SetStatus(result.Warnings.Count > 0
                ? result.Warnings[0] + (result.Warnings.Count > 1 ? F(BmmText.ImportWarningsMore, " ({0} import notes)", result.Warnings.Count) : string.Empty)
                : null);
            string previewName = ModListExportBuilder.BuildImportProfileName(nameInput.Text, existingNames);
            preview.Text = ModListExportBuilder.BuildImportPreviewText(currentPlan, previewName);
            popup.GetOkButton().Disabled = false;
        }

        csvInput.TextChanged += RefreshPreview;
        nameInput.TextChanged += _ => RefreshPreview();
        groupToggle.Toggled += _ => RefreshPreview();
        aliasToggle.Toggled += _ => RefreshPreview();
        notesToggle.Toggled += _ => RefreshPreview();
        tagsToggle.Toggled += _ => RefreshPreview();

        popup.AddChild(CreateStyledDialogShell(body, 700));
        ApplyReadableDialogButtons(popup, 20);
        popup.Confirmed += () =>
        {
            RefreshPreview();
            if (currentPlan == null)
                return;

            string name = ModListExportBuilder.BuildImportProfileName(nameInput.Text, existingNames);
            if (ProfileManager.TryApplyModListImport(currentPlan, name, out int newProfileIndex, out string? error))
            {
                popup.Hide();
                onImported(newProfileIndex);
            }
            else
            {
                SetStatus(string.IsNullOrWhiteSpace(error)
                    ? T(BmmText.ImportApplyFailed, "The import could not be saved. Your profiles were not changed.")
                    : error);
            }
        };
        screen.AddChild(popup);
        popup.PopupCentered(new Vector2I(760, 620));
        RefreshPreview();
        csvInput.GrabFocus();
    }

    private static CheckButton CreateImportReplaceToggle(string text)
    {
        var toggle = new CheckButton
        {
            Text = text,
            ButtonPressed = false,
            TooltipText = T(BmmText.ImportReplaceTooltip, "Unticked, the list only fills in values a mod has none of. Blank values never clear.")
        };
        ModdingScreenVanillaStyle.ApplyButton(toggle);
        toggle.AddThemeFontSizeOverride("font_size", 18);
        return toggle;
    }

    public static void ShowCloudBackupDialog(NModdingScreen screen, string currentDirectory, Action<string> onConfirmed)
    {
        ShowTextInputDialog(
            screen,
            T(BmmText.DialogCloudFolderTitle, "Cloud Backup Folder"),
            currentDirectory,
            T(BmmText.DialogCloudFolderHelp, "Enter a OneDrive, Dropbox, or other synced folder. Leave it blank to turn cloud mirroring off."),
            onConfirmed);
    }

    private static void ShowTextInputDialog(NModdingScreen screen, string title, string initialText, string helpText, Action<string> onConfirmed)
    {
        var popup = new AcceptDialog
        {
            Title = title,
            DialogText = string.Empty
        };
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        var helpLabel = CreateReadableBodyLabel(helpText, 20);
        helpLabel.CustomMinimumSize = new Vector2(440, 0);
        body.AddChild(helpLabel);

        var input = new LineEdit
        {
            Text = initialText,
            CustomMinimumSize = new Vector2(440, 0)
        };
        ModdingScreenVanillaStyle.ApplyLineEdit(input);
        body.AddChild(input);

        popup.AddChild(CreateStyledDialogShell(body, 480));
        popup.Confirmed += () => onConfirmed(input.Text);
        ApplyReadableDialogButtons(popup, 22);

        screen.AddChild(popup);
        popup.PopupCentered(new Vector2I(520, 180));
    }

    private static Label CreateReadableBodyLabel(string text, int fontSize)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        ModdingScreenVanillaStyle.ApplyLabel(label);
        label.VerticalAlignment = VerticalAlignment.Top;
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    private static PanelContainer CreateStyledDialogShell(Control content, float width, float height = 0)
    {
        var shell = new PanelContainer
        {
            CustomMinimumSize = new Vector2(width, height),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        ModdingScreenVanillaStyle.ApplyDialogPanel(shell);

        var margins = new MarginContainer();
        margins.AddThemeConstantOverride("margin_left", 12);
        margins.AddThemeConstantOverride("margin_right", 12);
        margins.AddThemeConstantOverride("margin_top", 10);
        margins.AddThemeConstantOverride("margin_bottom", 10);
        margins.AddChild(content);
        shell.AddChild(margins);
        return shell;
    }

    private static void ApplyReadableDialogButtons(AcceptDialog popup, int fontSize)
    {
        ModdingScreenVanillaStyle.ApplyDialogWindow(popup);
        var okButton = popup.GetOkButton();
        ModdingScreenVanillaStyle.ApplyButton(okButton);
        okButton.AddThemeFontSizeOverride("font_size", fontSize);
        okButton.CustomMinimumSize = new Vector2(Mathf.Max(okButton.CustomMinimumSize.X, 72), 40);

        if (popup is ConfirmationDialog confirmation)
        {
            var cancelButton = confirmation.GetCancelButton();
            ModdingScreenVanillaStyle.ApplyButton(cancelButton);
            cancelButton.AddThemeFontSizeOverride("font_size", fontSize);
            cancelButton.CustomMinimumSize = new Vector2(Mathf.Max(cancelButton.CustomMinimumSize.X, 96), 40);
        }
    }

    private static TutorialDialogLayout GetTutorialLayoutForScreen(NModdingScreen screen)
    {
        var viewportSize = screen.GetViewportRect().Size;
        return ModdingScreenDialogRules.FitTutorialDialogToViewport(
            ModdingScreenDialogRules.GetPreferredTutorialDialogLayout(),
            (int)viewportSize.X,
            (int)viewportSize.Y);
    }

    private static void PopupTutorialDialog(NModdingScreen screen, AcceptDialog popup)
    {
        TutorialDialogLayout layout = GetTutorialLayoutForScreen(screen);
        popup.PopupCentered(new Vector2I(layout.PopupWidth, layout.PopupHeight));
    }
}
