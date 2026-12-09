using HarmonyLib;
using Godot;
using BetterModMenu.Data;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen;

namespace BetterModMenu.Patches;

[HarmonyPatch(typeof(NModMenuRow))]
public static class NModMenuRowPatch
{
    private static readonly Color SelectedModTint = new(1.15f, 1.05f, 0.8f, 1f);

    [HarmonyPatch("OnTickboxToggled")]
    [HarmonyPrefix]
    public static bool Prefix_OnTickboxToggled(NModMenuRow __instance)
    {
        var screen = ModdingScreenNodeOps.FindOwningScreen(__instance);
        if (screen == null)
            return true;

        if (NModdingScreenPatch.IsTickboxHandlerSuppressed(screen))
            return false;

        // Multi-select sync: vanilla still handles this row; mirror its new state to the rest.
        string modId = __instance.Mod?.manifest?.id ?? string.Empty;
        var session = ModdingScreenContext.GetSession(screen);
        if (session.HasMultipleSelection && session.IsSelected(modId) && TryGetRowTicked(__instance) is { } isToggled)
        {
            var others = session.SelectedModIds
                .Where(id => !string.Equals(id, modId, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var container = ModdingScreenNodeOps.GetModRowContainer(screen);
            if (container != null && others.Length > 0)
                ModdingScreenListOps.ApplyToggleToMods(container, others, isToggled, persist: false);
        }

        return true;
    }

    private static bool? TryGetRowTicked(NModMenuRow row)
    {
        var tickbox = row.GetNodeOrNull<NTickbox>(ModdingScreenConstants.TickboxPath);
        if (tickbox == null)
            return null;

        try
        {
            return tickbox.IsTicked;
        }
        catch (Exception ex)
        {
            ProfileManager.ModLogger.Error($"Failed to read tickbox state:\n{ex}");
            return null;
        }
    }

    [HarmonyPatch(nameof(NModMenuRow._Ready))]
    [HarmonyPostfix]
    public static void Postfix_Ready(NModMenuRow __instance)
    {
        if (__instance.Mod is null || __instance.Mod.manifest is null) return;

        var modId = __instance.Mod.manifest.id ?? "";
        if (string.IsNullOrEmpty(modId)) return;

        var platformIcon = __instance.GetNodeOrNull<TextureRect>("PlatformIcon");
        if (platformIcon != null)
            platformIcon.Visible = false;

        ApplyCurrentModNameStyle(__instance);
        Callable.From(() => ApplyCurrentModNameStyle(__instance)).CallDeferred();

        if (__instance.GetNodeOrNull<HBoxContainer>("RowCustomControls") != null) return;

        var container = new HBoxContainer { Name = "RowCustomControls" };
        __instance.AddChild(container);
        __instance.GuiInput += inputEvent => OnRowGuiInput(__instance, inputEvent);
        ApplySelectionTint(__instance);

        if (ProfileManager.ModGameplayImpactCache.TryGetValue(modId, out bool affectsGameplay) && affectsGameplay)
            AddGameplayImpactIndicator(container);

        string orderTooltip = ModdingScreenText.Get(
            BmmText.RowMoveOrderTooltip,
            "Move this mod in the saved load order for the next launch. Dependency rules may still move it during startup.");

        var upBtn = new Button
        {
            Icon = ModdingScreenIcons.Get(ModdingScreenIcon.ChevronUp),
            CustomMinimumSize = new Vector2(ModdingScreenConstants.RowButtonSize, ModdingScreenConstants.RowButtonSize),
            TooltipText = orderTooltip
        };
        ModdingScreenVanillaStyle.ApplyIconButton(upBtn);
        upBtn.Pressed += () => QueueMoveModOrder(__instance, modId, -1);
        container.AddChild(upBtn);

        var downBtn = new Button
        {
            Icon = ModdingScreenIcons.Get(ModdingScreenIcon.ChevronDown),
            CustomMinimumSize = new Vector2(ModdingScreenConstants.RowButtonSize, ModdingScreenConstants.RowButtonSize),
            TooltipText = orderTooltip
        };
        ModdingScreenVanillaStyle.ApplyIconButton(downBtn);
        downBtn.Pressed += () => QueueMoveModOrder(__instance, modId, 1);
        container.AddChild(downBtn);

        var groupDropdown = new OptionButton
        {
            Name = "GroupDropdown",
            TooltipText = ModdingScreenText.Get(
                BmmText.RowGroupDropdownTooltip,
                "Choose which custom group this mod appears under. This does not enable, disable, install, or uninstall the mod."),
            CustomMinimumSize = new Vector2(ModdingScreenConstants.RowDropdownWidth, 0),
            FitToLongestItem = false,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        ModdingScreenVanillaStyle.ApplyOptionButton(groupDropdown);

        groupDropdown.ItemSelected += (idx) =>
        {
            string previousVisibleGroup = ModdingGroupStateOps.GetAssignedGroup(modId);
            string selectedGroup = ModdingGroupStateOps.GetDropdownGroupValue(groupDropdown, (int)idx);
            if (!ModdingGroupStateOps.TryAssignGroup(modId, selectedGroup))
            {
                ModdingGroupStateOps.SyncGroupDropdown(groupDropdown, previousVisibleGroup);
                return;
            }

            QueueRefreshGroupsUI(__instance);
        };

        container.AddChild(groupDropdown);

        __instance.Resized += () => UpdateCustomControlsLayout(__instance, container, upBtn, downBtn, groupDropdown);
        foreach (Control clippingAncestor in EnumerateClippingAncestors(__instance))
        {
            clippingAncestor.Resized += () =>
                UpdateCustomControlsLayout(__instance, container, upBtn, downBtn, groupDropdown);
        }
        Callable.From(() => UpdateCustomControlsLayout(__instance, container, upBtn, downBtn, groupDropdown)).CallDeferred();
    }

    internal static void RefreshVisibleModNames(NModdingScreen screen)
    {
        var modRowContainer = ModdingScreenNodeOps.GetModRowContainer(screen);
        if (modRowContainer == null)
            return;

        foreach (var row in modRowContainer.GetChildren().OfType<NModMenuRow>())
            ApplyCurrentModNameStyle(row);
    }

    private static void AddGameplayImpactIndicator(HBoxContainer container)
    {
        var slot = new CenterContainer
        {
            Name = "GameplayImpactIndicator",
            TooltipText = ModdingScreenText.Get(BmmText.GameplayImpactTooltip, "This mod affects gameplay."),
            CustomMinimumSize = new Vector2(
                ModdingScreenConstants.RowGameplayIndicatorSlotWidth,
                ModdingScreenConstants.RowButtonSize)
        };

        var marker = new ColorRect
        {
            Color = new Color(1f, 0.67f, 0.36f, 0.95f),
            CustomMinimumSize = new Vector2(
                ModdingScreenConstants.RowGameplayIndicatorSize,
                ModdingScreenConstants.RowGameplayIndicatorSize),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        slot.AddChild(marker);
        container.AddChild(slot);
    }

    private static void ApplyCurrentModNameStyle(NModMenuRow row)
    {
        string modId = row.Mod?.manifest?.id ?? string.Empty;
        if (string.IsNullOrWhiteSpace(modId))
            return;

        string displayName = row.Mod?.manifest?.name ?? modId;
        if (string.IsNullOrWhiteSpace(displayName))
            displayName = modId;

        var nameNode = FindVanillaNameTextNode(row, displayName);
        if (nameNode == null)
            return;

        var styleTags = ProfileManager.GetWorkshopTags(modId).ToArray();
        if (!ModNameStyleRules.TryBuildBbCode(modId, displayName, styleTags, ProfileManager.ModNameStyles, out string bbCode))
        {
            RestorePlainModName(row, nameNode, displayName);
            return;
        }

        if (ModNameStyleRules.TryBuildSimpleColor(modId, displayName, styleTags, ProfileManager.ModNameStyles, out string simpleColor) &&
            TryParseColor(simpleColor, out Color labelColor))
        {
            RemoveColoredNameLabel(row);
            nameNode.Visible = true;
            ApplySimpleNameColor(nameNode, displayName, labelColor);
            return;
        }

        if (nameNode is RichTextLabel richNameLabel)
        {
            RemoveColoredNameLabel(row);
            nameNode.Visible = true;
            ClearSimpleNameOverride(nameNode);
            richNameLabel.BbcodeEnabled = true;
            richNameLabel.ParseBbcode(bbCode);
            return;
        }

        if (FindColoredNameLabel(row) is { } existing)
        {
            existing.BbcodeEnabled = true;
            existing.ParseBbcode(bbCode);
            return;
        }

        if (nameNode.GetParent() is not Control parent)
            return;

        var richLabel = new RichTextLabel
        {
            Name = "BetterModMenuColoredName",
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = nameNode.GetCombinedMinimumSize(),
            SizeFlagsHorizontal = nameNode.SizeFlagsHorizontal,
            SizeFlagsVertical = nameNode.SizeFlagsVertical,
            TooltipText = nameNode.TooltipText
        };
        ClearSimpleNameOverride(nameNode);
        ApplyRichNameTheme(nameNode, richLabel);
        richLabel.ParseBbcode(bbCode);

        parent.AddChild(richLabel);
        parent.MoveChild(richLabel, nameNode.GetIndex());
        nameNode.Visible = false;
    }

    private static void RestorePlainModName(NModMenuRow row, Control nameNode, string displayName)
    {
        RemoveColoredNameLabel(row);
        nameNode.Visible = true;

        if (nameNode is Label label)
        {
            label.Text = displayName;
            label.RemoveThemeColorOverride("font_color");
        }
        else if (nameNode is RichTextLabel richTextLabel)
        {
            richTextLabel.BbcodeEnabled = false;
            richTextLabel.Text = displayName;
            richTextLabel.RemoveThemeColorOverride("default_color");
        }
    }

    private static void ClearSimpleNameOverride(Control nameNode)
    {
        if (nameNode is Label label)
            label.RemoveThemeColorOverride("font_color");
        else if (nameNode is RichTextLabel richTextLabel)
            richTextLabel.RemoveThemeColorOverride("default_color");
    }

    private static void ApplySimpleNameColor(Control nameNode, string displayName, Color color)
    {
        if (nameNode is Label label)
        {
            label.Text = displayName;
            label.AddThemeColorOverride("font_color", color);
        }
        else if (nameNode is RichTextLabel richTextLabel)
        {
            richTextLabel.BbcodeEnabled = false;
            richTextLabel.Text = displayName;
            richTextLabel.AddThemeColorOverride("default_color", color);
        }
    }

    private static void ApplyRichNameTheme(Control source, RichTextLabel target)
    {
        if (source is Label label)
        {
            target.AddThemeFontOverride("normal_font", label.GetThemeFont("font"));
            target.AddThemeFontSizeOverride("normal_font_size", label.GetThemeFontSize("font_size"));
            target.AddThemeColorOverride("default_color", label.GetThemeColor("font_color"));
            target.AddThemeColorOverride("font_shadow_color", label.GetThemeColor("font_shadow_color"));
            target.AddThemeConstantOverride("shadow_offset_x", label.GetThemeConstant("shadow_offset_x"));
            target.AddThemeConstantOverride("shadow_offset_y", label.GetThemeConstant("shadow_offset_y"));
            target.AddThemeConstantOverride("shadow_outline_size", label.GetThemeConstant("shadow_outline_size"));
        }
        else if (source is RichTextLabel richTextLabel)
        {
            target.AddThemeFontOverride("normal_font", richTextLabel.GetThemeFont("normal_font"));
            target.AddThemeFontSizeOverride("normal_font_size", richTextLabel.GetThemeFontSize("normal_font_size"));
            target.AddThemeColorOverride("default_color", richTextLabel.GetThemeColor("default_color"));
            target.AddThemeColorOverride("font_shadow_color", richTextLabel.GetThemeColor("font_shadow_color"));
            target.AddThemeConstantOverride("shadow_offset_x", richTextLabel.GetThemeConstant("shadow_offset_x"));
            target.AddThemeConstantOverride("shadow_offset_y", richTextLabel.GetThemeConstant("shadow_offset_y"));
            target.AddThemeConstantOverride("shadow_outline_size", richTextLabel.GetThemeConstant("shadow_outline_size"));
        }
    }


    private static bool TryParseColor(string value, out Color color)
    {
        string normalized = value.StartsWith("#", StringComparison.Ordinal) ? value : "#" + value;
        if (Color.HtmlIsValid(normalized))
        {
            color = Color.FromHtml(normalized);
            return true;
        }

        color = default;
        return false;
    }

    private static RichTextLabel? FindColoredNameLabel(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is RichTextLabel richTextLabel &&
                string.Equals(richTextLabel.Name.ToString(), "BetterModMenuColoredName", StringComparison.Ordinal))
                return richTextLabel;

            var nested = FindColoredNameLabel(child);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private static void RemoveColoredNameLabel(Node root)
    {
        if (FindColoredNameLabel(root) is { } existing)
        {
            existing.GetParent()?.RemoveChild(existing);
            existing.QueueFree();
        }
    }

    private static Control? FindVanillaNameTextNode(Node root, string displayName)
    {
        foreach (Node child in root.GetChildren())
        {
            if (string.Equals(child.Name.ToString(), "BetterModMenuColoredName", StringComparison.Ordinal))
                continue;

            if (child is Label label && string.Equals(label.Text, displayName, StringComparison.Ordinal))
                return label;

            if (child is RichTextLabel richTextLabel && string.Equals(richTextLabel.Text, displayName, StringComparison.Ordinal))
                return richTextLabel;

            var nested = FindVanillaNameTextNode(child, displayName);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private static void UpdateCustomControlsLayout(
        NModMenuRow row,
        HBoxContainer container,
        Button upButton,
        Button downButton,
        OptionButton groupDropdown)
    {
        if (!GodotObject.IsInstanceValid(row) || !GodotObject.IsInstanceValid(container))
            return;

        VisibleRowSpan visibleSpan = GetVisibleRowSpan(row);
        float visibleRowRight = visibleSpan.Right;
        float visibleRowWidth = visibleSpan.Width;

        groupDropdown.CustomMinimumSize = new Vector2(ModdingScreenConstants.RowDropdownWidth, ModdingScreenConstants.ToolbarControlHeight);

        float preferredWidth = container.GetCombinedMinimumSize().X;
        bool isCompact = visibleRowWidth > 0 && visibleRowWidth - preferredWidth < ModdingScreenConstants.RowMinimumLeftContentWidth;
        if (isCompact)
        {
            groupDropdown.CustomMinimumSize = new Vector2(ModdingScreenConstants.RowDropdownCompactWidth, ModdingScreenConstants.ToolbarControlHeight);
        }

        upButton.Visible = true;
        downButton.Visible = true;
        float compactControlsWidth = container.GetCombinedMinimumSize().X;
        bool showMoveButtons = ModdingScreenLayoutRules.ShouldShowRowMoveButtons(visibleRowWidth, compactControlsWidth);
        upButton.Visible = showMoveButtons;
        downButton.Visible = showMoveButtons;
        if (!showMoveButtons)
            groupDropdown.CustomMinimumSize = new Vector2(ModdingScreenConstants.RowDropdownNarrowWidth, ModdingScreenConstants.ToolbarControlHeight);

        float width = container.GetCombinedMinimumSize().X;
        float height = container.GetCombinedMinimumSize().Y;
        container.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        container.Position = new Vector2(
            visibleRowRight - ModdingScreenConstants.RowControlsRightPadding - ModdingScreenConstants.RowNativeTickboxReserveWidth - width,
            Math.Max(0f, (row.Size.Y - height) / 2f));
        container.Size = new Vector2(width, height);
    }

    private static VisibleRowSpan GetVisibleRowSpan(NModMenuRow row)
    {
        var visibleSpan = new VisibleRowSpan(0f, Math.Max(0f, row.Size.X));
        foreach (Control control in EnumerateClippingAncestors(row))
        {
            visibleSpan = ModdingScreenLayoutRules.IntersectVisibleRowSpan(
                visibleSpan,
                row.GlobalPosition.X,
                control.GlobalPosition.X,
                control.Size.X);
        }

        return visibleSpan;
    }

    private static IEnumerable<Control> EnumerateClippingAncestors(Node node)
    {
        Node? ancestor = node.GetParent();
        while (ancestor != null)
        {
            if (ancestor is Control control && control.ClipContents)
                yield return control;

            ancestor = ancestor.GetParent();
        }
    }

    private static void QueueMoveModOrder(NModMenuRow row, string modId, int direction)
    {
        var screen = ModdingScreenNodeOps.FindOwningScreen(row);
        if (screen == null)
            return;

        Callable.From(() =>
        {
            if (NModdingScreenPatch.IsCurrentScreen(screen))
                NModdingScreenPatch.MoveModOrder(modId, direction);
        }).CallDeferred();
    }

    private static void QueueRefreshGroupsUI(NModMenuRow row)
    {
        var screen = ModdingScreenNodeOps.FindOwningScreen(row);
        if (screen == null)
            return;

        Callable.From(() =>
        {
            if (NModdingScreenPatch.IsCurrentScreen(screen))
                NModdingScreenPatch.RefreshGroupsUI();
        }).CallDeferred();
    }

    // Selection input lives here (ModOrderKeyboardNode is not owned): mouse via the
    // row GuiInput signal, keys only while this row has focus. Integrator may later
    // move Esc/Ctrl+A/Ctrl+D into ModOrderKeyboardNode for unfocused rows.
    private static void OnRowGuiInput(NModMenuRow row, InputEvent inputEvent)
    {
        var screen = ModdingScreenNodeOps.FindOwningScreen(row);
        if (screen == null || !ModdingScreenContext.IsCurrentScreen(screen))
            return;

        if (screen.GetChildren().OfType<Window>().Any(window => window.Visible))
            return;

        string modId = row.Mod?.manifest?.id ?? string.Empty;
        if (string.IsNullOrEmpty(modId))
            return;

        var session = ModdingScreenContext.GetSession(screen);

        if (inputEvent is InputEventMouseButton mouse &&
            mouse.Pressed && mouse.ButtonIndex == MouseButton.Left)
        {
            if (mouse.ShiftPressed)
                session.SelectRange(modId, GetVisibleRowModIds(screen));
            else if (mouse.CtrlPressed)
                session.ToggleSelected(modId);
            else
                session.SelectSingle(modId);

            RefreshSelection(screen);
            if (mouse.ShiftPressed || mouse.CtrlPressed)
                screen.GetViewport().SetInputAsHandled();
            return;
        }

        if (inputEvent is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        var focus = screen.GetViewport().GuiGetFocusOwner();
        if (focus == null || focus is LineEdit or TextEdit)
            return;

        if (focus != row && !IsDescendantOf(focus, row))
            return;

        bool handled = false;
        if (key.Keycode == Key.Escape && !key.CtrlPressed && !key.AltPressed)
        {
            session.ClearSelection();
            handled = true;
        }
        else if (key.Keycode == Key.A && key.CtrlPressed && !key.AltPressed)
        {
            session.SelectAllVisible(GetVisibleRowModIds(screen));
            handled = true;
        }
        else if (key.Keycode == Key.D && key.CtrlPressed && !key.AltPressed)
        {
            session.ClearSelection();
            handled = true;
        }

        if (!handled)
            return;

        RefreshSelection(screen);
        screen.GetViewport().SetInputAsHandled();
    }

    private static bool IsDescendantOf(Node? node, Node ancestor)
    {
        while (node != null)
        {
            if (node == ancestor)
                return true;

            node = node.GetParent();
        }

        return false;
    }

    // Visible order = row-container child order (group/search layout already reordered it).
    private static List<string> GetVisibleRowModIds(NModdingScreen screen)
    {
        var modIds = new List<string>();
        var container = ModdingScreenNodeOps.GetModRowContainer(screen);
        if (container == null)
            return modIds;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in container.GetChildren().OfType<NModMenuRow>())
        {
            if (!row.IsVisibleInTree())
                continue;

            string modId = row.Mod?.manifest?.id ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(modId) && seen.Add(modId))
                modIds.Add(modId);
        }

        return modIds;
    }

    internal static void RefreshSelection(NModdingScreen screen)
    {
        var session = ModdingScreenContext.GetSession(screen);
        bool multi = session.HasMultipleSelection;

        var container = ModdingScreenNodeOps.GetModRowContainer(screen);
        if (container != null)
        {
            foreach (var row in container.GetChildren().OfType<NModMenuRow>())
            {
                string modId = row.Mod?.manifest?.id ?? string.Empty;
                row.Modulate = multi && session.IsSelected(modId) ? SelectedModTint : new Color(1f, 1f, 1f, 1f);
            }
        }

        session.GroupBarControls?.SetSelectionCount(session.SelectedModIds.Count);
    }

    private static void ApplySelectionTint(NModMenuRow row)
    {
        var screen = ModdingScreenNodeOps.FindOwningScreen(row);
        if (screen == null)
            return;

        var session = ModdingScreenContext.GetSession(screen);
        string modId = row.Mod?.manifest?.id ?? string.Empty;
        row.Modulate = session.HasMultipleSelection && session.IsSelected(modId) ? SelectedModTint : new Color(1f, 1f, 1f, 1f);
    }
}
