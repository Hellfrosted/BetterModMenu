using BetterModMenu.Data;
using BetterModMenu.Patches;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace BetterModMenu.Tests;

[TestClass]
public class LogicTests
{
    [TestMethod]
    public void CanAdd_TrimsAndAcceptsValidNames()
    {
        var existingGroups = new List<string> { "Bosses" };

        bool isValid = ModdingGroupRules.CanAdd(existingGroups, "  New Group  ", out string trimmedName);

        Assert.IsTrue(isValid);
        Assert.AreEqual("New Group", trimmedName);
    }

    [TestMethod]
    public void CanAdd_RejectsReservedGroupName()
    {
        bool isValid = ModdingGroupRules.CanAdd(Array.Empty<string>(), ModdingScreenConstants.UnassignedGroup, out _);

        Assert.IsFalse(isValid);
    }

    [TestMethod]
    public void CanRename_AllowsNoOpRename()
    {
        bool canRename = ModdingGroupRules.CanRename(new[] { "Bosses" }, "Bosses", "Bosses", out string trimmedName, out bool unchanged);

        Assert.IsTrue(canRename);
        Assert.IsTrue(unchanged);
        Assert.AreEqual("Bosses", trimmedName);
    }

    [TestMethod]
    public void CanRename_RejectsDuplicateTarget()
    {
        bool canRename = ModdingGroupRules.CanRename(new[] { "Bosses", "Elites" }, "Bosses", "Elites", out _, out bool unchanged);

        Assert.IsFalse(canRename);
        Assert.IsFalse(unchanged);
    }

    [TestMethod]
    public void FindManifestPath_ReturnsOnlyExactManifestNames()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(tempDirectory, "RouteSuggestConfig.json"), "{ }");
            File.WriteAllText(Path.Combine(tempDirectory, "BetterModMenu.json"), "{ }");

            string? manifestPath = ManifestScanner.FindManifestPath(tempDirectory, "BetterModMenu", new[] { ".json" });

            Assert.AreEqual(Path.Combine(tempDirectory, "BetterModMenu.json"), manifestPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void FindManifestPath_ReturnsLegacyModManifestWhenExactManifestIsMissing()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string legacyPath = Path.Combine(tempDirectory, "mod_manifest.json");
            File.WriteAllText(legacyPath, """
            {
              "id": "MultiHitDamage"
            }
            """);

            string? manifestPath = ManifestScanner.FindManifestPath(tempDirectory, "MultiHitDamage", new[] { ".json" });

            Assert.AreEqual(legacyPath, manifestPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void FindManifestPath_ReturnsTopLevelManifestWithMatchingId()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string manifestPath = Path.Combine(tempDirectory, "alternate.json");
            File.WriteAllText(manifestPath, """
            {
              "id": "P9"
            }
            """);
            File.WriteAllText(Path.Combine(tempDirectory, "config.json"), "{ }");

            string? foundPath = ManifestScanner.FindManifestPath(tempDirectory, "P9", new[] { ".json" });

            Assert.AreEqual(manifestPath, foundPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void FindManifestPath_RejectsUnsafeManifestIds()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(tempDirectory, "BetterModMenu.json"), "{ }");

            string? traversed = ManifestScanner.FindManifestPath(tempDirectory, @"..\BetterModMenu", new[] { ".json" });
            string rootedId = Path.Combine(tempDirectory, "BetterModMenu");
            string? rooted = ManifestScanner.FindManifestPath(tempDirectory, rootedId, new[] { ".json" });

            Assert.IsNull(traversed);
            Assert.IsNull(rooted);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryGetDirectoryFromPath_ReturnsDirectoryForFolderOrFilePath()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string manifestPath = Path.Combine(tempDirectory, "BetterModMenu.json");
            File.WriteAllText(manifestPath, "{ }");

            Assert.IsTrue(ModInstallPathResolver.TryGetDirectoryFromPath(tempDirectory, out string directoryFromFolder));
            Assert.AreEqual(Path.GetFullPath(tempDirectory), directoryFromFolder);

            Assert.IsTrue(ModInstallPathResolver.TryGetDirectoryFromPath(manifestPath, out string directoryFromFile));
            Assert.AreEqual(Path.GetFullPath(tempDirectory), directoryFromFile);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryGetDirectoryFromPath_ReturnsFalseForMissingWorkshopPlaceholderPath()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string missingPath = Path.Combine(tempDirectory, "workshop-content", "BetterModMenu.json");

            Assert.IsFalse(ModInstallPathResolver.TryGetDirectoryFromPath(missingPath, out string directory));
            Assert.AreEqual(string.Empty, directory);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryReadManifestInfo_IgnoresMismatchedIds()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), "BetterModMenuTests_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(tempPath, """
            {
              "id": "AnotherMod",
              "affects_gameplay": true
            }
            """);

            bool found = ManifestScanner.TryReadManifestInfo(tempPath, "BetterModMenu", out var info);

            Assert.IsFalse(found);
            Assert.IsFalse(info.AffectsGameplay);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [TestMethod]
    public void TryReadManifestInfo_ReadsSearchMetadata()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), "BetterModMenuTests_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(tempPath, """
            {
              "id": "Example.Mod",
              "name": "Example Mod",
              "author": "Tester",
              "description": "Adds config helpers.",
              "version": "1.2.3",
              "dependencies": [
                "BaseLib",
                { "id": "STS2-RitsuLib", "min_version": "0.4.0" }
              ],
              "affects_gameplay": true
            }
            """);

            bool found = ManifestScanner.TryReadManifestInfo(tempPath, "Example.Mod", out var info);

            Assert.IsTrue(found);
            Assert.AreEqual("Tester", info.Author);
            Assert.AreEqual("Adds config helpers.", info.Description);
            CollectionAssert.AreEqual(new[] { "BaseLib", "STS2-RitsuLib" }, info.Dependencies.ToList());
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [TestMethod]
    public void Search_RanksExactDependencyModBeforeDependents()
    {
        var documents = new[]
        {
            new ModSearchDocument("BaseLib", "BaseLib") { Description = "Modding utility" },
            new ModSearchDocument("Example.Mod", "Example Mod") { Dependencies = new[] { "BaseLib" } }
        };

        var results = ModSearchRules.Search(documents, "BaseLib");

        Assert.AreEqual("BaseLib", results[0].ModId);
        Assert.AreEqual("Example.Mod", results[1].ModId);
        StringAssert.Contains(results[1].MatchReason, "dependency");
    }

    [TestMethod]
    public void Search_ProvidesLocalizationKeyForMatchReason()
    {
        var documents = new[]
        {
            new ModSearchDocument("Example.Mod", "Example Mod") { Author = "Tester" }
        };

        var results = ModSearchRules.Search(documents, "Tester");

        Assert.AreEqual(BmmText.SearchMatchAuthor, results[0].MatchReasonKey);
        Assert.AreEqual("Matched author", results[0].MatchReason);
    }

    [TestMethod]
    public void Search_MatchesPersonalAliasAndNotes()
    {
        var documents = new[]
        {
            new ModSearchDocument("Example.Mod", "Example Mod")
            {
                Alias = "Daily run helper",
                Notes = "Disable before multiplayer"
            }
        };

        var aliasResults = ModSearchRules.Search(documents, "Daily run helper");
        var noteResults = ModSearchRules.Search(documents, "multiplayer");

        Assert.AreEqual(BmmText.SearchMatchAlias, aliasResults[0].MatchReasonKey);
        Assert.AreEqual(BmmText.SearchMatchNotes, noteResults[0].MatchReasonKey);
    }

    [TestMethod]
    public void ModAnnotations_NormalizeWhitespaceAndDiscardEmptyEntries()
    {
        var annotations = ModAnnotationRules.NormalizeDictionary(new Dictionary<string, ModAnnotation>
        {
            [" Example.Mod "] = new() { Alias = "  Helper  ", Notes = "line one\r\nline two  " },
            ["Empty.Mod"] = new()
        });

        Assert.AreEqual(1, annotations.Count);
        Assert.AreEqual("Helper", annotations["Example.Mod"].Alias);
        Assert.AreEqual("line one\nline two", annotations["Example.Mod"].Notes);
    }

    [TestMethod]
    public void ModAnnotations_LoadNormalizationPreservesFutureOrManuallyEditedLengths()
    {
        string longNotes = new('x', ModAnnotationRules.MaxNotesLength + 1);
        var annotations = ModAnnotationRules.NormalizeDictionary(new Dictionary<string, ModAnnotation>
        {
            ["Example.Mod"] = new() { Notes = longNotes }
        });

        Assert.AreEqual(longNotes, annotations["Example.Mod"].Notes);
    }

    [TestMethod]
    public void Search_ToleratesTyposAndLookalikesForLongQueries()
    {
        var documents = new[]
        {
            new ModSearchDocument("BaseLib", "BaseLib"),
            new ModSearchDocument("Other.Mod", "Other Mod")
        };

        var results = ModSearchRules.Search(documents, "ba5e lib");

        Assert.AreEqual(1, results.Count);
        Assert.AreEqual("BaseLib", results[0].ModId);
    }

    [TestMethod]
    public void Search_KeepsShortQueriesPrecise()
    {
        var documents = new[]
        {
            new ModSearchDocument("BaseLib", "BaseLib"),
            new ModSearchDocument("CombatTweaks", "Combat Tweaks") { Description = "Better balance" }
        };

        var results = ModSearchRules.Search(documents, "b");

        CollectionAssert.AreEqual(new[] { "BaseLib" }, results.Select(result => result.ModId).ToList());
    }

    [TestMethod]
    public void Search_MatchesWorkshopId()
    {
        var documents = new[]
        {
            new ModSearchDocument("Example.Mod", "Example Mod")
            {
                WorkshopId = "3456789012",
                WorkshopUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=3456789012"
            }
        };

        var results = ModSearchRules.Search(documents, "3456789012");

        Assert.AreEqual("Example.Mod", results[0].ModId);
        StringAssert.Contains(results[0].MatchReason, "Workshop");
    }

    [TestMethod]
    public void PickSelectedMod_PreservesCurrentMatchOtherwiseUsesTopResult()
    {
        var results = new[]
        {
            new ModSearchResult { ModId = "Top.Mod", Score = 100 },
            new ModSearchResult { ModId = "Current.Mod", Score = 80 }
        };

        Assert.AreEqual("Current.Mod", ModSearchRules.PickSelectedModId("Current.Mod", results));
        Assert.AreEqual("Top.Mod", ModSearchRules.PickSelectedModId("Hidden.Mod", results));
        Assert.AreEqual(string.Empty, ModSearchRules.PickSelectedModId("Hidden.Mod", Array.Empty<ModSearchResult>()));
    }

    [TestMethod]
    public void SelectProvider_PrefersRitsuLibThenBaseLib()
    {
        Assert.AreEqual(ModConfigProviderKind.RitsuLib, ModConfigProviderRules.SelectProvider(ritsuLibAvailable: true, baseLibAvailable: true));
        Assert.AreEqual(ModConfigProviderKind.BaseLib, ModConfigProviderRules.SelectProvider(ritsuLibAvailable: false, baseLibAvailable: true));
        Assert.AreEqual(ModConfigProviderKind.None, ModConfigProviderRules.SelectProvider(ritsuLibAvailable: false, baseLibAvailable: false));
    }

    [TestMethod]
    public void NormalizeGroups_RemovesStaleEntries()
    {
        var customGroups = new List<string> { "Bosses", "Elites" };
        var modGroups = new Dictionary<string, string>
        {
            ["keep-mod"] = "Bosses",
            ["missing-mod"] = "Bosses",
            ["wrong-group"] = "Missing"
        };
        var collapsedGroups = new HashSet<string> { "Bosses", "Missing", "Unassigned" };

        bool changed = ProfileStateRules.NormalizeGroups(customGroups, modGroups, collapsedGroups, new[] { "keep-mod", "other-mod" }, "Unassigned");

        Assert.IsTrue(changed);
        Assert.AreEqual(1, modGroups.Count);
        Assert.AreEqual("Bosses", modGroups["keep-mod"]);
        Assert.IsTrue(collapsedGroups.Contains("Bosses"));
        Assert.IsFalse(collapsedGroups.Contains("Missing"));
        Assert.IsFalse(collapsedGroups.Contains("Unassigned"));
    }

    [TestMethod]
    public void NormalizeGroups_ReportsNoOpWhenAlreadyValid()
    {
        var customGroups = new List<string> { "Bosses" };
        var modGroups = new Dictionary<string, string> { ["keep-mod"] = "Bosses" };
        var collapsedGroups = new HashSet<string> { "Bosses" };

        bool changed = ProfileStateRules.NormalizeGroups(customGroups, modGroups, collapsedGroups, new[] { "keep-mod" }, "Unassigned");

        Assert.IsFalse(changed);
    }

    [TestMethod]
    public void BuildGroupLayout_SortsRowsAndGroupsBySavedOrder()
    {
        var rows = new[]
        {
            new ModdingScreenGroupLayoutRow<string>("Boss Mod", "boss"),
            new ModdingScreenGroupLayoutRow<string>("Second Boss Mod", "second-boss"),
            new ModdingScreenGroupLayoutRow<string>("Unassigned Mod", "free"),
            new ModdingScreenGroupLayoutRow<string>("Elite Mod", "elite")
        };
        var assignedGroups = new Dictionary<string, string>
        {
            ["boss"] = "Bosses",
            ["second-boss"] = "Bosses",
            ["elite"] = "Elites"
        };
        var modOrder = new Dictionary<string, int>
        {
            ["elite"] = 0,
            ["free"] = 1,
            ["boss"] = 3,
            ["second-boss"] = 2
        };

        var layout = ModdingScreenGroupLayoutBuilder.Build(
            rows,
            assignedGroups,
            new[] { "Bosses", "Elites" },
            new HashSet<string> { "Elites" },
            modOrder,
            ModdingScreenConstants.UnassignedGroup);

        CollectionAssert.AreEqual(
            new[] { ModdingScreenConstants.UnassignedGroup, "Bosses", "Elites" },
            layout.Groups.Select(group => group.Name).ToList());
        CollectionAssert.AreEqual(new[] { "Unassigned Mod" }, layout.Groups[0].Rows.Select(row => row.Item).ToList());
        CollectionAssert.AreEqual(new[] { "Second Boss Mod", "Boss Mod" }, layout.Groups[1].Rows.Select(row => row.Item).ToList());
        CollectionAssert.AreEqual(new[] { "Elite Mod" }, layout.Groups[2].Rows.Select(row => row.Item).ToList());
        Assert.IsFalse(layout.Groups[0].IsCollapsed);
        Assert.IsTrue(layout.Groups[2].IsCollapsed);
    }

    [TestMethod]
    public void BuildGroupLayout_OmitsEmptyUnassignedGroup()
    {
        var rows = new[]
        {
            new ModdingScreenGroupLayoutRow<string>("Boss Mod", "boss")
        };
        var assignedGroups = new Dictionary<string, string>
        {
            ["boss"] = "Bosses"
        };

        var layout = ModdingScreenGroupLayoutBuilder.Build(
            rows,
            assignedGroups,
            new[] { "Bosses" },
            Array.Empty<string>().ToHashSet(),
            new Dictionary<string, int>(),
            ModdingScreenConstants.UnassignedGroup);

        CollectionAssert.AreEqual(new[] { "Bosses" }, layout.Groups.Select(group => group.Name).ToList());
        CollectionAssert.AreEqual(new[] { "Boss Mod" }, layout.Groups[0].Rows.Select(row => row.Item).ToList());
    }

    [TestMethod]
    public void TryBuildMove_RepositionsModAcrossInterveningGroups_when_GroupedMoveRequested()
    {
        var modIds = new List<string> { "A", "X", "B", "C" };
        var assignedGroups = new Dictionary<string, string>
        {
            ["A"] = "Bosses",
            ["B"] = "Bosses",
            ["C"] = "Bosses",
            ["X"] = "Other"
        };

        Assert.IsTrue(ModOrderRules.TryBuildMove(modIds, assignedGroups, "A", 1, out var moveDown));
        CollectionAssert.AreEqual(
            new[] { "X", "B", "A", "C" },
            ApplyMove(modIds, moveDown.FromIndex, moveDown.InsertIndex));

        Assert.IsTrue(ModOrderRules.TryBuildMove(modIds, assignedGroups, "B", -1, out var moveUp));
        CollectionAssert.AreEqual(
            new[] { "B", "A", "X", "C" },
            ApplyMove(modIds, moveUp.FromIndex, moveUp.InsertIndex));
    }

    [TestMethod]
    public void TryBuildMove_ReturnsFalse_when_ModIsAlreadyAtGroupBoundary()
    {
        var modIds = new List<string> { "OtherTop", "A", "OtherMiddle", "B", "OtherBottom" };
        var assignedGroups = new Dictionary<string, string>
        {
            ["OtherTop"] = "Other",
            ["A"] = "Bosses",
            ["OtherMiddle"] = "Other",
            ["B"] = "Bosses",
            ["OtherBottom"] = "Other"
        };

        bool movePastGroupStart = ModOrderRules.TryBuildMove(modIds, assignedGroups, "A", -1, out _);
        bool movePastGroupEnd = ModOrderRules.TryBuildMove(modIds, assignedGroups, "B", 1, out _);

        Assert.IsFalse(movePastGroupStart);
        Assert.IsFalse(movePastGroupEnd);
    }

    [TestMethod]
    public void GetTopBarPresentation_UsesIconOnlyActions()
    {
        var compact = ModdingScreenLayoutRules.GetTopBarPresentation(isCompact: true);

        Assert.AreEqual(string.Empty, compact.NewProfile.Text);
        Assert.AreEqual(string.Empty, compact.RenameProfile.Text);
        Assert.AreEqual(string.Empty, compact.DeleteProfile.Text);
        Assert.AreEqual(ModdingScreenConstants.TopBarButtonCompactWidth, compact.ButtonWidth);
        Assert.AreEqual(BmmText.NewProfileTooltip, compact.NewProfile.TooltipKey);
        Assert.AreEqual(BmmText.RenameProfileTooltip, compact.RenameProfile.TooltipKey);
        Assert.AreEqual(BmmText.DeleteProfileTooltip, compact.DeleteProfile.TooltipKey);

        var wide = ModdingScreenLayoutRules.GetTopBarPresentation(isCompact: false);

        Assert.AreEqual(string.Empty, wide.NewProfile.Text);
        Assert.AreEqual(string.Empty, wide.RenameProfile.Text);
        Assert.AreEqual(string.Empty, wide.DeleteProfile.Text);
        Assert.AreEqual(ModdingScreenConstants.TopBarButtonCompactWidth, wide.ButtonWidth);
    }

    [TestMethod]
    public void ShouldShowRowMoveButtons_PreservesGroupPickerOnNarrowRows()
    {
        const float compactControlsWidth = 184f;
        const float exactThreshold =
            compactControlsWidth +
            ModdingScreenConstants.RowControlsRightPadding +
            ModdingScreenConstants.RowNativeTickboxReserveWidth +
            ModdingScreenConstants.RowMinimumCompactLeftContentWidth;

        Assert.IsFalse(ModdingScreenLayoutRules.ShouldShowRowMoveButtons(rowWidth: 270f, compactControlsWidth));
        Assert.IsFalse(ModdingScreenLayoutRules.ShouldShowRowMoveButtons(rowWidth: exactThreshold - 1f, compactControlsWidth));
        Assert.IsTrue(ModdingScreenLayoutRules.ShouldShowRowMoveButtons(rowWidth: exactThreshold, compactControlsWidth));
        Assert.IsTrue(ModdingScreenLayoutRules.ShouldShowRowMoveButtons(rowWidth: 0f, compactControlsWidth));
    }

    [TestMethod]
    public void IntersectVisibleRowSpan_UsesActualClippingIntersection()
    {
        var aligned = ModdingScreenLayoutRules.IntersectVisibleRowSpan(
            new VisibleRowSpan(0f, 900f),
            rowGlobalLeft: 200f,
            clipGlobalLeft: 200f,
            clipWidth: 300f);
        var inset = ModdingScreenLayoutRules.IntersectVisibleRowSpan(
            new VisibleRowSpan(0f, 900f),
            rowGlobalLeft: 200f,
            clipGlobalLeft: 250f,
            clipWidth: 300f);
        var zero = ModdingScreenLayoutRules.IntersectVisibleRowSpan(
            new VisibleRowSpan(0f, 900f),
            rowGlobalLeft: 200f,
            clipGlobalLeft: 200f,
            clipWidth: 0f);
        var nested = ModdingScreenLayoutRules.IntersectVisibleRowSpan(
            inset,
            rowGlobalLeft: 200f,
            clipGlobalLeft: 300f,
            clipWidth: 100f);

        Assert.AreEqual(new VisibleRowSpan(0f, 300f), aligned);
        Assert.AreEqual(new VisibleRowSpan(50f, 350f), inset);
        Assert.AreEqual(0f, zero.Width);
        Assert.AreEqual(new VisibleRowSpan(100f, 200f), nested);
    }

    [TestMethod]
    public void Localization_UsesSts2LanguageCodesPlusVietnamese()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                "eng",
                "fra",
                "ita",
                "deu",
                "esp",
                "jpn",
                "kor",
                "pol",
                "ptb",
                "rus",
                "zhs",
                "spa",
                "tha",
                "tur",
                "vie"
            },
            BmmLocalization.SupportedLanguageCodes.ToList());
    }

    [TestMethod]
    public void Localization_NormalizesGameAndLocaleCodes()
    {
        var cases = new Dictionary<string, string[]>
        {
            ["eng"] = ["english", "en", "en-US", "en_GB", "eng"],
            ["fra"] = ["french", "fr", "fr-FR", "fra"],
            ["ita"] = ["italian", "it", "it-IT", "ita"],
            ["deu"] = ["german", "de", "de-DE", "deu"],
            ["esp"] = ["spanish", "spanish_spain", "es", "es-ES", "esp"],
            ["jpn"] = ["japanese", "ja", "ja-JP", "jpn"],
            ["kor"] = ["koreana", "korean", "ko", "ko-KR", "kor"],
            ["pol"] = ["polish", "pl", "pl-PL", "pol"],
            ["ptb"] = ["brazilian", "portuguese_brazil", "pt", "pt-BR", "ptb"],
            ["rus"] = ["russian", "ru", "ru-RU", "rus"],
            ["zhs"] = ["schinese", "simplified_chinese", "zh", "zh-CN", "zh-Hans", "zh-SG", "zhs"],
            ["spa"] = ["latam", "spanish_latin_america", "es-419", "es-MX", "es-AR", "es-CL", "es-CO", "spa"],
            ["tha"] = ["thai", "th", "th-TH", "tha"],
            ["tur"] = ["turkish", "tr", "tr-TR", "tur"],
            ["vie"] = ["vietnamese", "vi", "vi-VN", "vie"]
        };

        foreach (var entry in cases)
        {
            foreach (string input in entry.Value)
                Assert.AreEqual(entry.Key, BmmLocalization.NormalizeLanguageCode(input), input);
        }
    }

    [TestMethod]
    public void Localization_FilesCoverEveryEnglishKey()
    {
        string localizationDirectory = Path.Combine(GetRepoRoot(), "Localization");
        var catalogs = BmmLocalization.SupportedLanguageCodes.ToDictionary(
            code => code,
            code => BmmLocalization.LoadJsonFile(Path.Combine(localizationDirectory, code + ".json")),
            StringComparer.Ordinal);

        var errors = BmmLocalization.FindCoverageErrors(catalogs);

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, errors));
    }

    [TestMethod]
    public void Localization_EnglishFileCoversEveryBmmTextKey()
    {
        string localizationDirectory = Path.Combine(GetRepoRoot(), "Localization");
        var englishCatalog = BmmLocalization.LoadJsonFile(Path.Combine(localizationDirectory, BmmLocalization.EnglishLanguageCode + ".json"));
        var bmmTextKeys = typeof(BmmText)
            .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
            .Where(field => field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();
        var missing = bmmTextKeys
            .Where(key => !englishCatalog.ContainsKey(key))
            .ToList();

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, missing));
    }

    [TestMethod]
    public void Localization_UnsupportedLanguageFallsBackToEnglishThenCallerFallback()
    {
        string localizationDirectory = Path.Combine(GetRepoRoot(), "Localization");
        var englishCatalog = BmmLocalization.LoadJsonFile(Path.Combine(localizationDirectory, BmmLocalization.EnglishLanguageCode + ".json"));
        var catalog = new BmmLocalizationCatalog(
            BmmLocalization.NormalizeLanguageCode("nl-NL"),
            englishCatalog,
            new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.AreEqual("nl_nl", catalog.Language);
        Assert.AreEqual("Backup", catalog.Get(BmmText.Backup, "fallback"));
        Assert.AreEqual("fallback", catalog.Get("MISSING.KEY", "fallback"));
    }

    [TestMethod]
    public void Localization_FilesDoNotContainDuplicateKeys()
    {
        string localizationDirectory = Path.Combine(GetRepoRoot(), "Localization");
        var errors = new List<string>();

        foreach (string code in BmmLocalization.SupportedLanguageCodes)
        {
            string path = Path.Combine(localizationDirectory, code + ".json");
            var duplicates = ReadDuplicateJsonPropertyNames(path);

            if (duplicates.Count > 0)
                errors.Add(code + " has duplicate localization keys: " + string.Join(", ", duplicates));
        }

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, errors));
    }

    [TestMethod]
    public void Localization_TargetFilesAreNotEnglishPlaceholders()
    {
        string localizationDirectory = Path.Combine(GetRepoRoot(), "Localization");
        var englishCatalog = BmmLocalization.LoadJsonFile(Path.Combine(localizationDirectory, BmmLocalization.EnglishLanguageCode + ".json"));
        int maxAllowedEnglishCopies = englishCatalog.Count / 4;
        var errors = new List<string>();

        foreach (string code in BmmLocalization.SupportedLanguageCodes.Where(code => code != BmmLocalization.EnglishLanguageCode))
        {
            var catalog = BmmLocalization.LoadJsonFile(Path.Combine(localizationDirectory, code + ".json"));
            int copiedValueCount = catalog.Count(entry =>
                englishCatalog.TryGetValue(entry.Key, out string? englishValue) &&
                string.Equals(entry.Value, englishValue, StringComparison.Ordinal));

            if (copiedValueCount > maxAllowedEnglishCopies)
            {
                errors.Add(
                    code + " has " + copiedValueCount + " values identical to English; " +
                    "this looks like an English placeholder catalog.");
            }
        }

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, errors));
    }

    [TestMethod]
    public void Localization_FormatStringsAcceptEnglishPlaceholderShape()
    {
        string localizationDirectory = Path.Combine(GetRepoRoot(), "Localization");
        var catalogs = BmmLocalization.SupportedLanguageCodes.ToDictionary(
            code => code,
            code => BmmLocalization.LoadJsonFile(Path.Combine(localizationDirectory, code + ".json")),
            StringComparer.Ordinal);
        var errors = new List<string>();

        foreach (var key in catalogs[BmmLocalization.EnglishLanguageCode].Keys)
        {
            int argumentCount = CountFormatArguments(catalogs[BmmLocalization.EnglishLanguageCode][key]);
            if (argumentCount == 0)
                continue;

            object[] args = Enumerable.Range(0, argumentCount).Select(index => (object)($"[[argument-{index}]]")).ToArray();
            string english = string.Format(catalogs[BmmLocalization.EnglishLanguageCode][key], args);
            foreach (var catalog in catalogs)
            {
                try
                {
                    string translated = string.Format(catalog.Value[key], args);
                    foreach (string argument in args)
                    {
                        if (english.Contains(argument, StringComparison.Ordinal) && !translated.Contains(argument, StringComparison.Ordinal))
                            errors.Add(catalog.Key + " omits " + argument + " for " + key);
                    }
                }
                catch (FormatException ex)
                {
                    errors.Add(catalog.Key + " has invalid format string for " + key + ": " + ex.Message);
                }
            }
        }

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, errors));
    }

    [TestMethod]
    public void DetailActionPanelGeometry_ReservesOnlyTheVisibleActionArea()
    {
        float expectedContentHeight =
            ModdingScreenConstants.DetailStatusLineHeight +
            ModdingScreenConstants.DetailConfigButtonHeight +
            ModdingScreenConstants.DetailActionGap;
        float expectedPanelDistanceFromBottom =
            expectedContentHeight + ModdingScreenConstants.DetailActionBottomInset;
        float expectedDescriptionInset =
            expectedPanelDistanceFromBottom + ModdingScreenConstants.DetailDescriptionActionGap;

        Assert.AreEqual(expectedContentHeight, ModdingScreenConstants.DetailActionContentHeight);
        Assert.AreEqual(expectedPanelDistanceFromBottom, ModdingScreenConstants.DetailActionPanelHeight);
        Assert.AreEqual(expectedDescriptionInset, ModdingScreenConstants.DetailDescriptionBottomInset);
    }

    [TestMethod]
    public void TryBackupExistingSave_CopiesSaveIntoTimestampedBackupFolder()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            File.WriteAllText(savePath, "{ \"Profiles\": [] }");
            var timestamp = new DateTimeOffset(2026, 6, 5, 21, 0, 0, TimeSpan.Zero);

            bool backedUp = ProfileBackupService.TryBackupExistingSave(savePath, ProfileBackupReason.RunStart, timestamp, out string backupPath, out string? error);

            Assert.IsTrue(backedUp, error);
            Assert.AreEqual(Path.Combine(tempDirectory, "backups", "mod_profiles.20260605-210000.runstart.json5"), backupPath);
            Assert.AreEqual(File.ReadAllText(savePath), File.ReadAllText(backupPath));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void ProfileSaveStorage_RoundTripsCurrentSaveData()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            var saveData = new ProfileSaveData
            {
                Profiles = new List<ModProfile>
                {
                    new() { Name = "Bosses", DisabledMods = new HashSet<string> { "mod-a" } }
                },
                CurrentProfileIndex = 0,
                CustomGroups = new List<string> { "Bosses" },
                ModGroups = new Dictionary<string, string> { ["mod-a"] = "Bosses" },
                CollapsedGroups = new HashSet<string> { "Bosses" },
                ModAnnotations = new Dictionary<string, ModAnnotation>
                {
                    ["mod-a"] = new() { Alias = "My boss mod", Notes = "Load after BaseLib" }
                }
            };

            bool wrote = ProfileSaveStorage.TryWrite(savePath, saveData, out string? error);
            var loaded = ProfileSaveStorage.LoadOrDefault(savePath);

            Assert.IsTrue(wrote, error);
            Assert.AreEqual("Bosses", loaded.Profiles[0].Name);
            Assert.IsTrue(loaded.Profiles[0].DisabledMods.Contains("mod-a"));
            Assert.AreEqual("Bosses", loaded.CustomGroups[0]);
            Assert.AreEqual("Bosses", loaded.ModGroups["mod-a"]);
            Assert.IsTrue(loaded.CollapsedGroups.Contains("Bosses"));
            Assert.AreEqual("My boss mod", loaded.ModAnnotations["mod-a"].Alias);
            Assert.AreEqual("Load after BaseLib", loaded.ModAnnotations["mod-a"].Notes);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void ProfileSaveStorage_LoadOrDefault_ReadsLegacyProfileList()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json");
            File.WriteAllText(savePath, """
            [
              {
                "Name": "Legacy",
                "DisabledMods": ["mod-a"]
              }
            ]
            """);

            var loaded = ProfileSaveStorage.LoadOrDefault(savePath);

            Assert.AreEqual("Legacy", loaded.Profiles[0].Name);
            Assert.IsTrue(loaded.Profiles[0].DisabledMods.Contains("mod-a"));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void ProfileSaveStorage_RestoreAcceptsLegacyAndCurrentFormatsAndRejectsInvalidBackups()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "backup.json");
            foreach (string json in new[]
            {
                "[{\"Name\":\"Legacy\",\"DisabledMods\":[],},]",
                "{ /* current format */ \"Profiles\":[{\"Name\":\"Legacy\",\"DisabledMods\":[]}],}"
            })
            {
                File.WriteAllText(path, json);
                Assert.IsTrue(ProfileSaveStorage.TryReadExisting(path, out var restored, out var error), error);
                Assert.AreEqual("Legacy", restored.Profiles[0].Name);
                Assert.AreEqual("Legacy", ProfileSaveStorage.LoadOrDefault(path).Profiles[0].Name);
            }

            File.WriteAllText(path, "{\"Profiles\":[]}");
            Assert.IsFalse(ProfileSaveStorage.TryReadExisting(path, out _, out var emptyError));
            Assert.AreEqual(ProfileSaveStorage.ErrorBackupFileNoProfiles, emptyError);

            File.WriteAllText(path, "{");
            Assert.IsFalse(ProfileSaveStorage.TryReadExisting(path, out _, out var malformedError));
            Assert.IsFalse(string.IsNullOrWhiteSpace(malformedError));
            Assert.ThrowsExactly<System.Text.Json.JsonException>(() => ProfileSaveStorage.LoadOrDefault(path));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void ProfileSaveStorage_FailedWriteReturnsErrorAndRemovesTemporaryFile()
    {
        string directory = CreateTempDirectory();
        try
        {
            string destination = Path.Combine(directory, "existing.json");
            Directory.CreateDirectory(destination);
            Assert.IsFalse(ProfileSaveStorage.TryWrite(destination, new ProfileSaveData(), out var error));
            Assert.IsFalse(string.IsNullOrWhiteSpace(error));
            Assert.IsFalse(File.Exists(destination + ".tmp"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void TryBackupExistingSave_ReturnsFalseWithoutErrorWhenSourceDoesNotExist()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            bool backedUp = ProfileBackupService.TryBackupExistingSave(
                Path.Combine(tempDirectory, "mod_profiles.json"),
                ProfileBackupReason.Manual,
                DateTimeOffset.UnixEpoch,
                out string backupPath,
                out string? error);

            Assert.IsFalse(backedUp);
            Assert.AreEqual(string.Empty, backupPath);
            Assert.IsNull(error);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryListBackups_ReturnsProfileBackupsNewestFirst()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json");
            string backupDirectory = Path.Combine(tempDirectory, "backups");
            Directory.CreateDirectory(backupDirectory);
            string oldBackup = Path.Combine(backupDirectory, "mod_profiles.20260605-210000.manual.json");
            string newBackup = Path.Combine(backupDirectory, "mod_profiles.20260606-210000.manual.json");
            string collisionBackup = Path.Combine(backupDirectory, "mod_profiles.20260606-210000.manual-2.json");
            string settingsBackup = Path.Combine(backupDirectory, "mod_settings.20260607-210000.manual.json");
            File.WriteAllText(oldBackup, "{ \"Profiles\": [{ \"Name\": \"Old\" }] }");
            File.WriteAllText(newBackup, "{ \"Profiles\": [{ \"Name\": \"New\" }] }");
            File.WriteAllText(collisionBackup, "{ \"Profiles\": [{ \"Name\": \"Collision\" }] }");
            File.WriteAllText(settingsBackup, "[]");
            File.SetLastWriteTimeUtc(oldBackup, new DateTime(2026, 6, 5, 21, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(newBackup, new DateTime(2026, 6, 6, 21, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(collisionBackup, new DateTime(2026, 6, 6, 22, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(settingsBackup, new DateTime(2026, 6, 7, 21, 0, 0, DateTimeKind.Utc));

            bool found = ProfileBackupService.TryListBackups(savePath, new[] { ".json", ".json5", ".jsonc" }, out var backups, out string? error);

            Assert.IsTrue(found, error);
            Assert.AreEqual(3, backups.Count);
            Assert.AreEqual(collisionBackup, backups[0].Path);
            Assert.AreEqual(newBackup, backups[1].Path);
            Assert.AreEqual(oldBackup, backups[2].Path);
            StringAssert.Contains(backups[0].Label, "2026-06-06");
            StringAssert.Contains(backups[0].Label, "Manual backup");
            Assert.AreEqual(ProfileBackupReason.Manual, backups[0].Reason);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryPruneAutomaticProfileBackups_KeepsNewestTwelveAndPreservesOtherFiles()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            File.WriteAllText(savePath, "{ \"Profiles\": [] }");
            var automaticBackups = new List<string>();

            for (int i = 0; i < 14; i++)
            {
                var timestamp = new DateTimeOffset(2026, 6, 1, 0, i, 0, TimeSpan.Zero);
                var reason = i % 2 == 0 ? ProfileBackupReason.RunStart : ProfileBackupReason.Resume;
                Assert.IsTrue(ProfileBackupService.TryBackupExistingSave(savePath, reason, timestamp, out string backupPath, out string? backupError), backupError);
                File.SetLastWriteTimeUtc(backupPath, timestamp.UtcDateTime);
                automaticBackups.Add(backupPath);
            }

            var manualBackups = new List<string>();
            var manualTimestamp = new DateTimeOffset(2026, 6, 2, 0, 0, 0, TimeSpan.Zero);
            for (int i = 0; i < 14; i++)
            {
                Assert.IsTrue(ProfileBackupService.TryBackupExistingSave(savePath, ProfileBackupReason.Manual, manualTimestamp, out string manualBackup, out string? manualError), manualError);
                manualBackups.Add(manualBackup);
            }
            string backupDirectory = Path.Combine(tempDirectory, "backups");
            string unknownBackup = Path.Combine(backupDirectory, "mod_profiles.not-a-timestamp.runstart.json5");
            string unrelatedBackup = Path.Combine(backupDirectory, "other_profiles.20260602-020000.runstart.json5");
            string settingsBackup = Path.Combine(backupDirectory, "mod_settings.20260602-030000.runstart.json");
            File.WriteAllText(unknownBackup, "{}");
            File.WriteAllText(unrelatedBackup, "{}");
            File.WriteAllText(settingsBackup, "[]");

            bool pruned = ProfileBackupService.TryPruneAutomaticBackups(
                savePath,
                new[] { ".json", ".json5", ".jsonc" },
                12,
                out string? error);

            Assert.IsTrue(pruned, error);
            Assert.IsFalse(File.Exists(automaticBackups[0]));
            Assert.IsFalse(File.Exists(automaticBackups[1]));
            Assert.IsTrue(automaticBackups.Skip(2).All(File.Exists));
            Assert.IsTrue(manualBackups.All(File.Exists));
            Assert.IsTrue(File.Exists(unknownBackup));
            Assert.IsTrue(File.Exists(unrelatedBackup));
            Assert.IsTrue(File.Exists(settingsBackup));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryPruneAutomaticModSettingsBackups_KeepsNewestTwelveAndPreservesOtherFiles()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            var mods = new[] { new InstalledModExportInput { ModId = "Example.Mod", Enabled = true } };
            var automaticBackups = new List<string>();

            for (int i = 0; i < 14; i++)
            {
                var timestamp = new DateTimeOffset(2026, 6, 1, 0, i, 0, TimeSpan.Zero);
                var reason = i % 2 == 0 ? ProfileBackupReason.RunStart : ProfileBackupReason.Resume;
                Assert.IsTrue(ModSettingsBackupService.TryWriteSnapshot(tempDirectory, mods, reason, timestamp, out string backupPath, out string? backupError), backupError);
                File.SetLastWriteTimeUtc(backupPath, timestamp.UtcDateTime);
                automaticBackups.Add(backupPath);
            }

            var manualBackups = new List<string>();
            var manualTimestamp = new DateTimeOffset(2026, 6, 2, 0, 0, 0, TimeSpan.Zero);
            for (int i = 0; i < 14; i++)
            {
                Assert.IsTrue(ModSettingsBackupService.TryWriteSnapshot(tempDirectory, mods, ProfileBackupReason.Manual, manualTimestamp, out string manualBackup, out string? manualError), manualError);
                manualBackups.Add(manualBackup);
            }
            string unknownBackup = Path.Combine(tempDirectory, "mod_settings.not-a-timestamp.runstart.json");
            string unrelatedBackup = Path.Combine(tempDirectory, "other_settings.20260602-020000.runstart.json");
            string profileBackup = Path.Combine(tempDirectory, "mod_profiles.20260602-030000.runstart.json5");
            File.WriteAllText(unknownBackup, "[]");
            File.WriteAllText(unrelatedBackup, "[]");
            File.WriteAllText(profileBackup, "{}");

            bool pruned = ModSettingsBackupService.TryPruneAutomaticBackups(tempDirectory, 12, out string? error);

            Assert.IsTrue(pruned, error);
            Assert.IsFalse(File.Exists(automaticBackups[0]));
            Assert.IsFalse(File.Exists(automaticBackups[1]));
            Assert.IsTrue(automaticBackups.Skip(2).All(File.Exists));
            Assert.IsTrue(manualBackups.All(File.Exists));
            Assert.IsTrue(File.Exists(unknownBackup));
            Assert.IsTrue(File.Exists(unrelatedBackup));
            Assert.IsTrue(File.Exists(profileBackup));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void BackupSelectionPages_BoundEachDropdownPageAndReachEveryBackup()
    {
        BackupSelectionPage firstPage = ModdingScreenDialogRules.GetBackupSelectionPage(25, 0, 12);
        BackupSelectionPage secondPage = ModdingScreenDialogRules.GetBackupSelectionPage(25, 1, 12);
        BackupSelectionPage lastPage = ModdingScreenDialogRules.GetBackupSelectionPage(25, 99, 12);
        BackupSelectionPage clampedFirstPage = ModdingScreenDialogRules.GetBackupSelectionPage(25, -1, 12);

        Assert.AreEqual(new BackupSelectionPage(0, 12, 0, 3), firstPage);
        Assert.AreEqual(new BackupSelectionPage(12, 12, 1, 3), secondPage);
        Assert.AreEqual(new BackupSelectionPage(24, 1, 2, 3), lastPage);
        Assert.AreEqual(firstPage, clampedFirstPage);

        var backupPaths = Enumerable.Range(0, 25).Select(index => $"backup-{index}").ToList();
        Assert.AreEqual("backup-24", backupPaths[lastPage.StartIndex]);
    }

    [TestMethod]
    public void BuildCsv_EscapesExcelFriendlyModExportRows()
    {
        string csv = ModListExportBuilder.BuildCsv(new[]
        {
            new ModListExportRow
            {
                ModId = "Example.Mod",
                Name = "Example, Mod",
                Version = "1.2.3",
                Enabled = true,
                Group = "QoL \"Core\""
            }
        });

        string expected = string.Join(Environment.NewLine,
            "Mod Id,Name,Version,Enabled,Group,Workshop Link,Alias,Notes,Source",
            "Example.Mod,\"Example, Mod\",1.2.3,TRUE,\"QoL \"\"Core\"\"\",,,,ModsDirectory",
            string.Empty);

        Assert.AreEqual(expected, csv);
    }

    [TestMethod]
    public void TryReadManifestInfo_ReadsSpecManifestInfo()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string manifestPath = Path.Combine(tempDirectory, "Example.Mod.json");
            File.WriteAllText(manifestPath, """
            {
              "id": "Example.Mod",
              "name": "Example Mod",
              "version": "1.2.3",
              "affects_gameplay": true
            }
            """);

            bool read = ManifestScanner.TryReadManifestInfo(manifestPath, "Example.Mod", out var info);

            Assert.IsTrue(read);
            Assert.AreEqual("Example.Mod", info.Id);
            Assert.AreEqual("Example Mod", info.Name);
            Assert.AreEqual("1.2.3", info.Version);
            Assert.IsTrue(info.AffectsGameplay);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void BuildRows_UsesManifestInfoAndAssignedGroups()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string manifestPath = Path.Combine(tempDirectory, "Example.Mod.json");
            File.WriteAllText(manifestPath, """
            {
              "id": "Example.Mod",
              "name": "Example Mod",
              "version": "1.2.3"
            }
            """);

            var rows = ModListExportBuilder.BuildRows(
                new[]
                {
                    new InstalledModExportInput
                    {
                        ModId = "Example.Mod",
                        Enabled = false,
                        ManifestPath = manifestPath,
                        WorkshopUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=3456789012"
                    }
                },
                new Dictionary<string, string> { ["Example.Mod"] = "Core" },
                "Unassigned",
                new Dictionary<string, ModAnnotation>
                {
                    ["Example.Mod"] = new() { Alias = "My helper", Notes = "Keep enabled" }
                });

            Assert.AreEqual(1, rows.Count);
            Assert.AreEqual("Example.Mod", rows[0].ModId);
            Assert.AreEqual("Example Mod", rows[0].Name);
            Assert.AreEqual("1.2.3", rows[0].Version);
            Assert.IsFalse(rows[0].Enabled);
            Assert.AreEqual("Core", rows[0].Group);
            Assert.AreEqual("https://steamcommunity.com/sharedfiles/filedetails/?id=3456789012", rows[0].WorkshopUrl);
            Assert.AreEqual("My helper", rows[0].Alias);
            Assert.AreEqual("Keep enabled", rows[0].Notes);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryWriteCsv_WritesUniqueTimestampedExport()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            var timestamp = new DateTimeOffset(2026, 6, 5, 22, 0, 0, TimeSpan.Zero);
            File.WriteAllText(Path.Combine(tempDirectory, "mod_list.20260605-220000.csv"), "existing");

            bool wrote = ModListExportBuilder.TryWriteCsv(
                tempDirectory,
                Array.Empty<ModListExportRow>(),
                timestamp,
                out string exportPath,
                out string? error);

            Assert.IsTrue(wrote, error);
            Assert.AreEqual(Path.Combine(tempDirectory, "mod_list.20260605-220000-2.csv"), exportPath);
            Assert.IsTrue(File.ReadAllText(exportPath).StartsWith("Mod Id,Name,Version,Enabled,Group,Workshop Link", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryWriteSnapshot_WritesUniqueTimestampedModSettingsBackup()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            var timestamp = new DateTimeOffset(2026, 6, 5, 23, 0, 0, TimeSpan.Zero);
            File.WriteAllText(Path.Combine(tempDirectory, "mod_settings.20260605-230000.manual.json"), "existing");

            bool wrote = ModSettingsBackupService.TryWriteSnapshot(
                tempDirectory,
                new[]
                {
                    new InstalledModExportInput { ModId = "Example.B", Enabled = false },
                    new InstalledModExportInput
                    {
                        ModId = "Example.A",
                        Enabled = true,
                        WorkshopUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=123456789"
                    }
                },
                ProfileBackupReason.Manual,
                timestamp,
                out string backupPath,
                out string? error);

            Assert.IsTrue(wrote, error);
            Assert.AreEqual(Path.Combine(tempDirectory, "mod_settings.20260605-230000.manual-2.json"), backupPath);
            string content = File.ReadAllText(backupPath);
            Assert.IsTrue(content.IndexOf("Example.A", StringComparison.Ordinal) < content.IndexOf("Example.B", StringComparison.Ordinal));
            Assert.IsTrue(content.Contains("\"Enabled\": true", StringComparison.Ordinal));
            Assert.IsTrue(content.Contains("\"Enabled\": false", StringComparison.Ordinal));
            StringAssert.Contains(content, "https://steamcommunity.com/sharedfiles/filedetails/?id=123456789");
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryWriteSnapshot_ReturnsFalseWithoutErrorWhenNoModSettingsExist()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            bool wrote = ModSettingsBackupService.TryWriteSnapshot(
                tempDirectory,
                Array.Empty<InstalledModExportInput>(),
                ProfileBackupReason.Manual,
                DateTimeOffset.UnixEpoch,
                out string backupPath,
                out string? error);

            Assert.IsFalse(wrote);
            Assert.AreEqual(string.Empty, backupPath);
            Assert.IsNull(error);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void ShouldShowTutorial_ReturnsTrueOnFirstOpenAndAfterVersionChange()
    {
        var state = new TutorialState();

        Assert.IsTrue(TutorialStateRules.ShouldShowTutorial(state, "1.6.0"));

        TutorialStateRules.MarkSeen(state, "1.6.0");

        Assert.IsFalse(TutorialStateRules.ShouldShowTutorial(state, "1.6.0"));
        Assert.IsTrue(TutorialStateRules.ShouldShowTutorial(state, "1.6.1"));
    }

    [TestMethod]
    public void ShouldShowTutorial_ReturnsFalseWhenCurrentVersionIsUnknown()
    {
        Assert.IsFalse(TutorialStateRules.ShouldShowTutorial(new TutorialState(), ""));
        Assert.IsFalse(TutorialStateRules.ShouldShowTutorial(new TutorialState(), "   "));
    }

    [TestMethod]
    public void BuildPages_OrganizesHelpIntoShortTopics()
    {
        var pages = TutorialContentBuilder.BuildPages((_, fallback) => fallback);
        Assert.AreEqual(4, pages.Count);
        StringAssert.Contains(pages[1].Body, "Up or Down");
        StringAssert.Contains(pages[2].Body, "Load");
        StringAssert.Contains(pages[3].Body, "CSV");
        Assert.IsTrue(pages.All(page => page.Body.Length < 350));
    }

    [TestMethod]
    public void TryReadTail_ReturnsLastRequestedLines()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string logPath = Path.Combine(tempDirectory, "BetterModMenu.log");
            File.WriteAllLines(logPath, new[] { "one", "two", "three", "four" });

            bool read = LogViewerService.TryReadTail(logPath, maxLines: 2, maxChars: 100, out string content, out string? error);

            Assert.IsTrue(read, error);
            Assert.AreEqual(string.Join(Environment.NewLine, "three", "four"), content);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryReadTail_LongSingleLineReturnsBoundedTail()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string logPath = Path.Combine(tempDirectory, "BetterModMenu.log");
            File.WriteAllText(logPath, new string('a', 100_000) + new string('b', 12_000));

            bool read = LogViewerService.TryReadTail(logPath, maxLines: 1, maxChars: 10000, out string content, out string? error);

            Assert.IsTrue(read, error);
            Assert.AreEqual(10000, content.Length);
            Assert.AreEqual(new string('b', 10000), content);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void BuildHighlightedBbCode_HighlightsStartupWarningModNames()
    {
        string content = string.Join('\n',
            "Mod STS2-QuickAnimationMode has a mod manifest that should be migrated! See logs for more info.",
            "Assembly DLL for mod SoloOne failed to initialize! See logs for more info.",
            "Running Modded. Loaded 19 mods WITH ERRORS!");

        string highlighted = LogHighlightService.BuildHighlightedBbCode(content);

        StringAssert.Contains(highlighted, "[color=ff5a4e][b]STS2-QuickAnimationMode[/b][/color]");
        StringAssert.Contains(highlighted, "[color=ff4d4d][b]SoloOne[/b][/color]");
        StringAssert.Contains(highlighted, "[color=ff4040][b]Running Modded. Loaded 19 mods WITH ERRORS![/b][/color]");
    }

    [TestMethod]
    public void BuildHighlightedBbCode_HighlightsGenericWarningsAndErrors()
    {
        string content = string.Join('\n',
            "WARNING: base game reported a stale manifest",
            "System.Exception: load failed");

        string highlighted = LogHighlightService.BuildHighlightedBbCode(content);

        StringAssert.Contains(highlighted, "[color=f0b14a][b]WARNING: base game reported a stale manifest[/b][/color]");
        StringAssert.Contains(highlighted, "[color=ff4040][b]System.Exception: load failed[/b][/color]");
    }

    [TestMethod]
    public void Classify_RecognizesCommonLogLevelVariants()
    {
        Assert.AreEqual(LogLevelFilter.Debug, LogLevelFilterService.Classify("[DEBUG] Debug message"));
        Assert.AreEqual(LogLevelFilter.Debug, LogLevelFilterService.Classify("[lb]DEBUG[rb] Escaped debug message"));
        Assert.AreEqual(LogLevelFilter.Info, LogLevelFilterService.Classify("[Server thread/INFO] Informational message"));
        Assert.AreEqual(LogLevelFilter.Warning, LogLevelFilterService.Classify("[WARN] Warning message"));
        Assert.AreEqual(LogLevelFilter.Warning, LogLevelFilterService.Classify("[Server thread/WARN] Warning message"));
        Assert.AreEqual(LogLevelFilter.Warning, LogLevelFilterService.Classify("WARN: warning message"));
        Assert.AreEqual(LogLevelFilter.Warning, LogLevelFilterService.Classify("WARN: operation failed"));
        Assert.AreEqual(LogLevelFilter.Warning, LogLevelFilterService.Classify("WARNING: warning message"));
        Assert.AreEqual(LogLevelFilter.Warning, LogLevelFilterService.Classify("WARNING: Running Modded. Loaded 19 mods WITH ERRORS!"));
        Assert.AreEqual(LogLevelFilter.Error, LogLevelFilterService.Classify("[ERROR] Error message"));
        Assert.AreEqual(LogLevelFilter.Error, LogLevelFilterService.Classify("[Server thread/ERROR] Error message"));
        Assert.AreEqual(LogLevelFilter.Error, LogLevelFilterService.Classify("[ERR] Error message"));
        Assert.AreEqual(LogLevelFilter.Error, LogLevelFilterService.Classify("System.Exception: load failed"));
        Assert.AreEqual(LogLevelFilter.Other, LogLevelFilterService.Classify("plain continuation line"));
    }

    [TestMethod]
    public void Filter_CanShowOnlyOneLevelOrExcludeAnyLevel()
    {
        string content = string.Join('\n',
            "[DEBUG] debug line",
            "[INFO] info line",
            "[WARN] warning line",
            "[ERROR] error line",
            "plain continuation");

        Assert.AreEqual("[DEBUG] debug line", LogLevelFilterService.Filter(content, LogLevelFilter.Debug));
        Assert.AreEqual("[INFO] info line", LogLevelFilterService.Filter(content, LogLevelFilter.Info));
        Assert.AreEqual("[WARN] warning line", LogLevelFilterService.Filter(content, LogLevelFilter.Warning));
        Assert.AreEqual("[ERROR] error line", LogLevelFilterService.Filter(content, LogLevelFilter.Error));

        string withoutDebug = LogLevelFilterService.Filter(content, LogLevelFilter.All & ~LogLevelFilter.Debug);

        Assert.IsFalse(withoutDebug.Contains("debug line", StringComparison.Ordinal));
        StringAssert.Contains(withoutDebug, "info line");
        StringAssert.Contains(withoutDebug, "warning line");
        StringAssert.Contains(withoutDebug, "error line");
        StringAssert.Contains(withoutDebug, "plain continuation");
    }

    [TestMethod]
    public void TryReadTail_CanReadLogOpenForSharedWriting()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string logPath = Path.Combine(tempDirectory, "godot.log");
            using (var writerStream = new FileStream(logPath, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            {
                using var writer = new StreamWriter(writerStream, Encoding.UTF8, leaveOpen: true);
                writer.WriteLine("one");
                writer.WriteLine("two");
                writer.Flush();

                bool read = LogViewerService.TryReadTail(logPath, maxLines: 10, maxChars: 100, out string content, out string? error);

                Assert.IsTrue(read, error);
                StringAssert.Contains(content, "one");
                StringAssert.Contains(content, "two");
            }
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryReadTail_TruncatesByCharactersAfterLineSelection()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string logPath = Path.Combine(tempDirectory, "BetterModMenu.log");
            File.WriteAllText(logPath, "abcdef");

            bool read = LogViewerService.TryReadTail(logPath, maxLines: 10, maxChars: 3, out string content, out string? error);

            Assert.IsTrue(read, error);
            Assert.AreEqual("def", content);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryReadLatestLog_UsesMostRecentlyWrittenCandidate()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string first = Path.Combine(tempDirectory, "older.log");
            string second = Path.Combine(tempDirectory, "BetterModMenu.log");
            File.WriteAllText(first, "old");
            File.WriteAllText(second, "new");
            File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddMinutes(-2));
            File.SetLastWriteTimeUtc(second, DateTime.UtcNow);

            bool read = LogViewerService.TryReadLatestLog(new[] { first, second }, 10, 100, out string title, out string content, out string logPath, out string? error);

            Assert.IsTrue(read, error);
            Assert.AreEqual("BetterModMenu.log", title);
            Assert.AreEqual("new", content);
            Assert.AreEqual(second, logPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void BuildCandidatePaths_PreservesCaseVariantsForCaseSensitiveFileSystems()
    {
        string directory = Path.Combine(Path.GetTempPath(), "BetterModMenuLogTest");
        var candidates = LogViewerService.BuildCandidatePaths([directory]);
        CollectionAssert.Contains(candidates.ToArray(), Path.Combine(directory, "logs", "BetterModMenu.log"));
        CollectionAssert.Contains(candidates.ToArray(), Path.Combine(directory, "Logs", "bettermodmenu.log"));
    }

    [TestMethod]
    public void LogDiagnosticReportBuilder_IncludesRuntimeContextAndLogTail()
    {
        string report = LogDiagnosticReportBuilder.Build(
            "1.1.4",
            @"C:\logs\latest.log",
            "SteamOS",
            ".NET 9",
            "stack trace");

        StringAssert.Contains(report, "Better Mod Menu version: 1.1.4");
        StringAssert.Contains(report, "Operating system: SteamOS");
        StringAssert.Contains(report, "Runtime: .NET 9");
        StringAssert.Contains(report, "Log file: C:\\logs\\latest.log");
        StringAssert.Contains(report, "stack trace");
    }

    [TestMethod]
    public void TryReadLatestLog_DefaultLimitsReadRepresentativeFullLog()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string logPath = Path.Combine(tempDirectory, "BetterModMenu.log");
            File.WriteAllLines(logPath, Enumerable.Range(1, 250).Select(number => "line " + number));

            bool read = LogViewerService.TryReadLatestLog(
                new[] { logPath },
                LogViewerService.DefaultMaxLines,
                LogViewerService.DefaultMaxChars,
                out _,
                out string content,
                out string? error);

            Assert.IsTrue(read, error);
            StringAssert.Contains(content, "line 1");
            StringAssert.Contains(content, "line 250");
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryGetContainingDirectory_ReturnsLogParentDirectory()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string logPath = Path.Combine(tempDirectory, "logs", "BetterModMenu.log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.WriteAllText(logPath, "hello");

            bool found = LogFolderOpenRules.TryGetContainingDirectory(logPath, out string directory, out string? error);

            Assert.IsTrue(found, error);
            Assert.AreEqual(Path.GetDirectoryName(logPath), directory);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void TryGetContainingDirectory_ReturnsFalseWhenLogFileIsMissing()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string missingLogPath = Path.Combine(tempDirectory, "missing.log");

            bool found = LogFolderOpenRules.TryGetContainingDirectory(
                missingLogPath,
                out string directory,
                out string? error);

            Assert.IsFalse(found);
            Assert.AreEqual(string.Empty, directory);
            Assert.AreEqual("Log file no longer exists.", error);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void BuildOpenFolderCommands_UsesExplorerForWindows()
    {
        var commands = LogFolderOpenRules.BuildOpenFolderCommands(@"C:\Users\you\AppData\LocalLow\STS2\logs", FolderOpenPlatform.Windows);

        Assert.AreEqual(1, commands.Count);
        Assert.AreEqual("explorer.exe", commands[0].Executable);
        CollectionAssert.AreEqual(new[] { @"C:\Users\you\AppData\LocalLow\STS2\logs" }, commands[0].Arguments.ToArray());
    }

    [TestMethod]
    public void BuildOpenFolderCommands_UsesNonBlockingLinuxOpenersWithFileUri()
    {
        string directory = Path.Combine(Path.GetTempPath(), "My Games", "STS2", "logs");
        string expectedUri = new Uri(directory + Path.DirectorySeparatorChar).AbsoluteUri;
        var commands = LogFolderOpenRules.BuildOpenFolderCommands(directory, FolderOpenPlatform.Linux);

        Assert.IsTrue(commands.Count >= 3);
        Assert.AreEqual("xdg-open", commands[0].Executable);
        Assert.AreEqual(expectedUri, commands[0].Arguments[0]);
        StringAssert.Contains(commands[0].Arguments[0], "My%20Games");
        Assert.AreEqual("gio", commands[1].Executable);
        CollectionAssert.AreEqual(new[] { "open", expectedUri }, commands[1].Arguments.ToArray());
    }

    [TestMethod]
    public void TryGetWorkshopUrl_ReturnsSteamSharedFileLinkForSts2WorkshopPath()
    {
        bool resolved = SteamWorkshopLinkResolver.TryGetWorkshopUrl(
            @"D:\SteamLibrary\steamapps\workshop\content\2868840\3456789012\Example.Mod\Example.Mod.json",
            out string workshopUrl);

        Assert.IsTrue(resolved);
        Assert.AreEqual("https://steamcommunity.com/sharedfiles/filedetails/?id=3456789012", workshopUrl);
    }

    [TestMethod]
    public void TryGetPublishedFileId_ReturnsSts2WorkshopId()
    {
        bool resolved = SteamWorkshopLinkResolver.TryGetPublishedFileId(
            @"D:\SteamLibrary\steamapps\workshop\content\2868840\3456789012\Example.Mod\Example.Mod.json",
            out string publishedFileId);

        Assert.IsTrue(resolved);
        Assert.AreEqual("3456789012", publishedFileId);
    }

    [TestMethod]
    public void TryGetWorkshopUrl_ReturnsFalseForLocalModPath()
    {
        bool resolved = SteamWorkshopLinkResolver.TryGetWorkshopUrl(
            @"D:\SteamLibrary\steamapps\common\Slay the Spire 2\mods\Example.Mod\Example.Mod.json",
            out string workshopUrl);

        Assert.IsFalse(resolved);
        Assert.AreEqual(string.Empty, workshopUrl);
    }

    [TestMethod]
    public void GetDefaultTagFormats_ReturnsOnlySupportedSteamWorkshopTags()
    {
        string[] supportedTags =
        {
            "<none selected>",
            "Acts",
            "Ancients",
            "Audio",
            "Cards",
            "Characters",
            "Cosmetics",
            "Events",
            "Expansion",
            "Extensions",
            "Humor",
            "Modifiers",
            "Monsters",
            "Potions",
            "QoL",
            "Relics",
            "Rooms",
            "Tools & APIs",
            "Utility",
            "Misc"
        };

        CollectionAssert.AreEqual(supportedTags, ModNameStyleRules.GetDefaultTagFormats().Keys.ToArray());
    }

    [TestMethod]
    public void TrySetTagColor_CanonicalizesTagAndNormalizesHexColor()
    {
        var settings = new ModNameStyleSettings
        {
            DisabledTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "QoL"
            }
        };

        bool set = ModNameStyleEditorRules.TrySetTagColor(
            settings,
            " Quality of Life ",
            " ABCDEF ",
            out string supportedTag,
            out string normalizedColor);

        Assert.IsTrue(set);
        Assert.AreEqual("QoL", supportedTag);
        Assert.AreEqual("#abcdef", normalizedColor);
        Assert.AreEqual("#abcdef", settings.TagFormats["QoL"]);
        Assert.IsFalse(settings.DisabledTags.Contains("QoL"));
    }

    [TestMethod]
    public void TryDisableAndResetTagColor_UseCanonicalWorkshopTags()
    {
        var settings = new ModNameStyleSettings();

        bool disabled = ModNameStyleEditorRules.TryDisableTagColor(settings, "Tools and APIs", out string disabledTag);
        string disabledPreview = ModNameStyleEditorRules.BuildPreviewBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Tools & APIs" },
            settings);
        bool wasDisabled = settings.DisabledTags.Contains("Tools & APIs");

        bool reset = ModNameStyleEditorRules.TryResetTagColor(settings, "Tool", out string resetTag);
        string resetPreview = ModNameStyleEditorRules.BuildPreviewBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Tools & APIs" },
            settings);

        Assert.IsTrue(disabled);
        Assert.AreEqual("Tools & APIs", disabledTag);
        Assert.IsTrue(wasDisabled);
        Assert.AreEqual("Better Mod Menu", disabledPreview);
        Assert.IsTrue(reset);
        Assert.AreEqual("Tools & APIs", resetTag);
        Assert.IsFalse(settings.DisabledTags.Contains("Tools & APIs"));
        Assert.AreEqual("[color=#74a6ff]Better Mod Menu[/color]", resetPreview);
    }

    [TestMethod]
    public void TrySetModColor_BuildPreviewUsesModOverrideBeforeTags()
    {
        var settings = new ModNameStyleSettings();

        Assert.IsTrue(ModNameStyleEditorRules.TrySetTagColor(settings, "QoL", "#00FF00", out _, out _));
        bool setModColor = ModNameStyleEditorRules.TrySetModColor(
            settings,
            " Favorite.Mod ",
            "FF77CC",
            out string normalizedColor);

        string overridePreview = ModNameStyleEditorRules.BuildPreviewBbCode(
            "Favorite.Mod",
            "Favorite Mod",
            new[] { "QoL" },
            settings);
        bool removed = ModNameStyleEditorRules.RemoveModColor(settings, "favorite.mod");
        string tagPreview = ModNameStyleEditorRules.BuildPreviewBbCode(
            "Favorite.Mod",
            "Favorite Mod",
            new[] { "QoL" },
            settings);

        Assert.IsTrue(setModColor);
        Assert.AreEqual("#ff77cc", normalizedColor);
        Assert.AreEqual("[color=#ff77cc]Favorite Mod[/color]", overridePreview);
        Assert.IsTrue(removed);
        Assert.AreEqual("[color=#00ff00]Favorite Mod[/color]", tagPreview);
    }

    [TestMethod]
    public void TrySetColor_InvalidColorDoesNotMutateSettings()
    {
        var settings = new ModNameStyleSettings
        {
            Enabled = false,
            UseDefaultTagFormats = false,
            TagFormats = new Dictionary<string, string>
            {
                ["QoL"] = "#123456"
            },
            TagPriority = new List<string> { "QoL" },
            DisabledTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Misc"
            },
            ModFormats = new Dictionary<string, string>
            {
                ["Favorite.Mod"] = "#abcdef"
            }
        };
        var before = ModNameStyleEditorRules.Clone(settings);

        bool tagSet = ModNameStyleEditorRules.TrySetTagColor(settings, "QoL", "#12345g", out _, out _);
        bool modSet = ModNameStyleEditorRules.TrySetModColor(settings, "Favorite.Mod", "blue", out _);

        Assert.IsFalse(tagSet);
        Assert.IsFalse(modSet);
        AssertModNameStyleSettingsEqual(before, settings);
    }

    [TestMethod]
    public void TrySetTagColor_RejectsUnsupportedTagWithoutMutatingSettings()
    {
        var settings = new ModNameStyleSettings
        {
            TagFormats = new Dictionary<string, string>
            {
                ["QoL"] = "#123456"
            }
        };
        var before = ModNameStyleEditorRules.Clone(settings);

        bool set = ModNameStyleEditorRules.TrySetTagColor(settings, "Multiplayer", "#abcdef", out _, out _);

        Assert.IsFalse(set);
        AssertModNameStyleSettingsEqual(before, settings);
    }

    [TestMethod]
    public void ResetToDefaults_RestoresDefaultModNameStyleSettings()
    {
        var settings = new ModNameStyleSettings
        {
            Enabled = false,
            UseDefaultTagFormats = false,
            TagFormats = new Dictionary<string, string>
            {
                ["QoL"] = "#123456"
            },
            TagPriority = new List<string> { "QoL" },
            DisabledTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Misc"
            },
            ModFormats = new Dictionary<string, string>
            {
                ["Favorite.Mod"] = "#abcdef"
            }
        };

        ModNameStyleEditorRules.ResetToDefaults(settings);

        Assert.IsTrue(settings.Enabled);
        Assert.IsTrue(settings.UseDefaultTagFormats);
        Assert.AreEqual(0, settings.TagFormats.Count);
        Assert.AreEqual(0, settings.TagPriority.Count);
        Assert.AreEqual(0, settings.DisabledTags.Count);
        Assert.AreEqual(0, settings.ModFormats.Count);
        Assert.AreEqual(
            "[color=#b3ed5e]Better Mod Menu[/color]",
            ModNameStyleEditorRules.BuildPreviewBbCode(
                "BetterModMenu",
                "Better Mod Menu",
                new[] { "QoL" },
                settings));
    }

    [TestMethod]
    public void BuildBbCode_UsesDefaultPriorityForWorkshopTags()
    {
        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "QoL", "Tools & APIs", "Utility" },
            new ModNameStyleSettings());

        Assert.AreEqual("[color=#74a6ff]Better Mod Menu[/color]", bbCode);
    }

    [TestMethod]
    public void BuildBbCode_DoesNotUseVisibleGroupsAsDefaultTags()
    {
        bool resolved = ModNameStyleRules.TryBuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Libraries" },
            new ModNameStyleSettings(),
            out _);

        Assert.IsFalse(resolved);
    }

    [TestMethod]
    public void BuildBbCode_IgnoresCustomFormatsForUnsupportedWorkshopTags()
    {
        var settings = new ModNameStyleSettings
        {
            UseDefaultTagFormats = false,
            TagFormats = new Dictionary<string, string>
            {
                ["Multiplayer"] = "#ff8fb3"
            }
        };

        bool resolved = ModNameStyleRules.TryBuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Multiplayer" },
            settings,
            out _);

        Assert.IsFalse(resolved);
    }

    [TestMethod]
    public void BuildBbCode_UsesCustomFormatForSupportedWorkshopTag()
    {
        var settings = new ModNameStyleSettings
        {
            TagFormats = new Dictionary<string, string>
            {
                ["QoL"] = "[color=#80f0b0][b]{name}[/b][/color]"
            }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "QoL" },
            settings);

        Assert.AreEqual("[color=#80f0b0][b]Better Mod Menu[/b][/color]", bbCode);
    }

    [TestMethod]
    public void BuildBbCode_UsesDefaultPriorityForCustomOnlyTagFormats()
    {
        var settings = new ModNameStyleSettings
        {
            UseDefaultTagFormats = false,
            TagFormats = new Dictionary<string, string>
            {
                ["QoL"] = "#80f0b0",
                ["Tools & APIs"] = "#74a6ff"
            }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "QoL", "Tools & APIs" },
            settings);

        Assert.AreEqual("[color=#74a6ff]Better Mod Menu[/color]", bbCode);
    }

    [TestMethod]
    public void BuildBbCode_TrimsTagsAndConfigKeysBeforeAliasLookup()
    {
        Assert.AreEqual(
            "[color=#b3ed5e]Better Mod Menu[/color]",
            ModNameStyleRules.BuildBbCode(
                "BetterModMenu",
                "Better Mod Menu",
                new[] { " Quality of Life " },
                new ModNameStyleSettings()));

        Assert.AreEqual(
            "[color=#80f0b0]Better Mod Menu[/color]",
            ModNameStyleRules.BuildBbCode(
                "BetterModMenu",
                "Better Mod Menu",
                new[] { "QoL" },
                new ModNameStyleSettings
                {
                    TagFormats = new Dictionary<string, string>
                    {
                        [" Quality of Life "] = "#80f0b0"
                    }
                }));

        Assert.AreEqual(
            "[color=#eec46d]Better Mod Menu[/color]",
            ModNameStyleRules.BuildBbCode(
                "BetterModMenu",
                "Better Mod Menu",
                new[] { "Tools & APIs", "Utility" },
                new ModNameStyleSettings
                {
                    TagPriority = new List<string> { " Utilities " }
                }));

        Assert.AreEqual(
            "[color=#b8bec6]Better Mod Menu[/color]",
            ModNameStyleRules.BuildBbCode(
                "BetterModMenu",
                "Better Mod Menu",
                new[] { "QoL", "Misc" },
                new ModNameStyleSettings
                {
                    DisabledTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        " Quality of Life "
                    }
                }));
    }

    [TestMethod]
    public void BuildBbCode_AcceptsEveryWorkshopTagAlias()
    {
        var cases = new[]
        {
            ("none selected", "[color=#8e99a6]Alias Mod[/color]"),
            ("<none>", "[color=#8e99a6]Alias Mod[/color]"),
            ("none", "[color=#8e99a6]Alias Mod[/color]"),
            ("no tag", "[color=#8e99a6]Alias Mod[/color]"),
            ("no tags", "[color=#8e99a6]Alias Mod[/color]"),
            ("Act", "[color=#ffb257]Alias Mod[/color]"),
            ("Ancient", "[color=#dfd0a8]Alias Mod[/color]"),
            ("Card", "[color=#32d4ff]Alias Mod[/color]"),
            ("Character", "[color=#ff5ec7]Alias Mod[/color]"),
            ("Cosmetic", "[color=#f1a6ff]Alias Mod[/color]"),
            ("Event", "[color=#ff7a35]Alias Mod[/color]"),
            ("Expansions", "[color=#ff7894]Alias Mod[/color]"),
            ("Extension", "[color=#5fd6a1]Alias Mod[/color]"),
            ("Humour", "[color=#ffe066]Alias Mod[/color]"),
            ("Modifier", "[color=#a47cff]Alias Mod[/color]"),
            ("Monster", "[color=#ff4d3d]Alias Mod[/color]"),
            ("Potion", "[color=#32e1ca]Alias Mod[/color]"),
            ("Quality of Life", "[color=#b3ed5e]Alias Mod[/color]"),
            ("Quality-of-Life", "[color=#b3ed5e]Alias Mod[/color]"),
            ("Quality Of Life", "[color=#b3ed5e]Alias Mod[/color]"),
            ("Q.O.L.", "[color=#b3ed5e]Alias Mod[/color]"),
            ("Relic", "[color=#c99638]Alias Mod[/color]"),
            ("Room", "[color=#82bd5c]Alias Mod[/color]"),
            ("Tool", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tools", "[color=#74a6ff]Alias Mod[/color]"),
            ("API", "[color=#74a6ff]Alias Mod[/color]"),
            ("APIs", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tools & API", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tool & API", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tool & APIs", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tools and APIs", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tools and API", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tool and API", "[color=#74a6ff]Alias Mod[/color]"),
            ("Tool and APIs", "[color=#74a6ff]Alias Mod[/color]"),
            ("Utilities", "[color=#eec46d]Alias Mod[/color]"),
            ("Miscellaneous", "[color=#b8bec6]Alias Mod[/color]")
        };

        foreach ((string alias, string expectedBbCode) in cases)
        {
            string bbCode = ModNameStyleRules.BuildBbCode(
                "Alias.Mod",
                "Alias Mod",
                new[] { alias },
                new ModNameStyleSettings());

            Assert.AreEqual(expectedBbCode, bbCode, alias);
        }
    }

    [TestMethod]
    public void BuildBbCode_UsesQoLCustomFormatForQualityOfLifeAlias()
    {
        var settings = new ModNameStyleSettings
        {
            TagFormats = new Dictionary<string, string>
            {
                ["QoL"] = "#80f0b0"
            }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Quality of Life" },
            settings);

        Assert.AreEqual("[color=#80f0b0]Better Mod Menu[/color]", bbCode);
    }

    [TestMethod]
    public void BuildBbCode_UsesQualityOfLifeCustomFormatForQoLTag()
    {
        var settings = new ModNameStyleSettings
        {
            TagFormats = new Dictionary<string, string>
            {
                ["Quality of Life"] = "#80f0b0"
            }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "QoL" },
            settings);

        Assert.AreEqual("[color=#80f0b0]Better Mod Menu[/color]", bbCode);
    }

    [TestMethod]
    public void BuildBbCode_UsesCustomTagPriorityBeforeDefaultPriority()
    {
        var settings = new ModNameStyleSettings
        {
            TagPriority = new List<string> { "QoL", "Tools & APIs" }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Tools & APIs", "QoL" },
            settings);

        Assert.AreEqual("[color=#b3ed5e]Better Mod Menu[/color]", bbCode);
    }

    [TestMethod]
    public void BuildBbCode_IgnoresUnsupportedCustomPriorityTags()
    {
        var settings = new ModNameStyleSettings
        {
            TagPriority = new List<string> { "Multiplayer", "QoL" }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Tools & APIs", "QoL" },
            settings);

        Assert.AreEqual("[color=#b3ed5e]Better Mod Menu[/color]", bbCode);
    }

    [TestMethod]
    public void BuildBbCode_SkipsDisabledSupportedWorkshopTags()
    {
        var settings = new ModNameStyleSettings
        {
            DisabledTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Tools & APIs"
            }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Tools & APIs", "QoL" },
            settings);

        Assert.AreEqual("[color=#b3ed5e]Better Mod Menu[/color]", bbCode);
    }

    [TestMethod]
    public void TryBuildSimpleColor_ReturnsColorForPlainColorFormatting()
    {
        bool resolved = ModNameStyleRules.TryBuildSimpleColor(
            "BetterModMenu",
            "Better Mod Menu",
            new[] { "Tools & APIs" },
            new ModNameStyleSettings(),
            out string color);

        Assert.IsTrue(resolved);
        Assert.AreEqual("#74a6ff", color);
    }

    [TestMethod]
    public void BuildBbCode_UsesCustomModFormatBeforeTags()
    {
        var settings = new ModNameStyleSettings
        {
            ModFormats = new Dictionary<string, string>
            {
                ["Favorite.Mod"] = "[rainbow freq=0.8 sat=0.9 val=1.0]{name}[/rainbow]"
            }
        };

        string bbCode = ModNameStyleRules.BuildBbCode(
            "Favorite.Mod",
            "Favorite [Mod]",
            new[] { "QoL" },
            settings);

        Assert.AreEqual("[rainbow freq=0.8 sat=0.9 val=1.0]Favorite [lb]Mod[rb][/rainbow]", bbCode);
    }

    [TestMethod]
    public void RequiresWorkshopTags_ReturnsFalseWhenOnlyModFormatsAreEnabled()
    {
        var settings = new ModNameStyleSettings
        {
            UseDefaultTagFormats = false,
            ModFormats = new Dictionary<string, string>
            {
                ["Favorite.Mod"] = "#ff77cc"
            }
        };

        Assert.IsFalse(ModNameStyleRules.RequiresWorkshopTags(settings));
    }

    [TestMethod]
    public void ParseTagsByPublishedFileId_ReadsSteamTags()
    {
        string json = """
        {
          "response": {
            "publishedfiledetails": [
              {
                "publishedfileid": "3748029698",
                "tags": [
                  { "tag": "QoL" },
                  { "tag": "Tools & APIs" }
                ]
              }
            ]
          }
        }
        """;

        var tagsByFileId = SteamWorkshopTagService.ParseTagsByPublishedFileId(json);

        CollectionAssert.AreEqual(new[] { "QoL", "Tools & APIs" }, tagsByFileId["3748029698"]);
    }

    [TestMethod]
    public void BuildCandidatePaths_IncludesDirectAndNestedKnownLogLocationsWithoutDuplicates()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            var paths = LogViewerService.BuildCandidatePaths(new[] { tempDirectory, tempDirectory });

            CollectionAssert.Contains(paths.ToList(), Path.Combine(tempDirectory, "BetterModMenu.log"));
            CollectionAssert.Contains(paths.ToList(), Path.Combine(tempDirectory, "logs", "BetterModMenu.log"));
            CollectionAssert.Contains(paths.ToList(), Path.Combine(tempDirectory, "player.log"));
            Assert.AreEqual(paths.Count, paths.Distinct(StringComparer.Ordinal).Count());
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void BuildCandidatePaths_IncludesAncestorLogDirectoriesForRealSts2Layout()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string configDirectory = Path.Combine(tempDirectory, "SlayTheSpire2", "steam", "76561198307270194", "mod_data", "BetterModMenu");

            var paths = LogViewerService.BuildCandidatePaths(new[] { configDirectory });

            CollectionAssert.Contains(paths.ToList(), Path.Combine(tempDirectory, "SlayTheSpire2", "logs", "godot.log"));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void FitTutorialDialogToViewport_KeepsDialogInsideInitial1080pWindow()
    {
        TutorialDialogLayout layout = ModdingScreenDialogRules.FitTutorialDialogToViewport(
            ModdingScreenDialogRules.GetPreferredTutorialDialogLayout(),
            viewportWidth: 1080,
            viewportHeight: 720);

        Assert.IsTrue(layout.PopupWidth <= 1000);
        Assert.IsTrue(layout.PopupHeight <= 640);
        Assert.IsTrue(layout.ContentWidth < layout.PopupWidth);
        Assert.IsTrue(layout.ContentHeight < layout.PopupHeight);
        Assert.IsTrue(layout.BodyFontSize >= 22);
    }

    [TestMethod]
    public void FitTutorialDialogToViewport_ReservesRoomForDialogButtons()
    {
        TutorialDialogLayout layout = ModdingScreenDialogRules.FitTutorialDialogToViewport(
            ModdingScreenDialogRules.GetPreferredTutorialDialogLayout(),
            viewportWidth: 1080,
            viewportHeight: 720);

        Assert.IsTrue(layout.PopupHeight - layout.ContentHeight >= 180);
    }

    [TestMethod]
    public void GetPreferredLogDialogLayout_ReservesVisibleActionRowOutsideScroll()
    {
        LogDialogLayout layout = ModdingScreenDialogRules.GetPreferredLogDialogLayout();

        Assert.IsTrue(layout.ActionRowHeight >= 40);
        Assert.IsTrue(layout.ToolbarGap >= 6);
        Assert.IsTrue(layout.ScrollHeight < layout.PanelHeight);
        Assert.IsTrue(layout.ScrollHeight + layout.ActionRowHeight > layout.PanelHeight);
        Assert.IsTrue(layout.PanelHeight + layout.ActionRowHeight + layout.ToolbarGap < layout.PopupHeight);
        Assert.IsTrue(layout.PopupHeight > layout.PanelHeight);
    }

    [TestMethod]
    public void GetPreferredStyleEditorDialogLayout_UsesDenseRowsAndFixedControls()
    {
        StyleEditorDialogLayout layout = ModdingScreenDialogRules.GetPreferredStyleEditorDialogLayout();

        Assert.IsTrue(layout.SwatchSize <= layout.RowHeight);
        Assert.IsTrue(layout.SettingWidth >= 324);
        Assert.IsTrue(layout.LabelWidth + layout.SettingWidth < layout.PanelWidth);
        Assert.IsTrue(layout.ScrollHeight < layout.PopupHeight);
    }

    [TestMethod]
    public void FitStyleEditorDialogToViewport_KeepsEditorInsideInitial1080pWindow()
    {
        StyleEditorDialogLayout layout = ModdingScreenDialogRules.FitStyleEditorDialogToViewport(
            ModdingScreenDialogRules.GetPreferredStyleEditorDialogLayout(),
            viewportWidth: 1080,
            viewportHeight: 720);

        Assert.IsTrue(layout.PopupWidth <= 960);
        Assert.IsTrue(layout.PopupHeight <= 650);
        Assert.IsTrue(layout.PanelWidth < layout.PopupWidth);
        Assert.IsTrue(layout.ScrollHeight < layout.PopupHeight);
        Assert.IsTrue(layout.SettingWidth >= 420);
    }

    [TestMethod]
    public void ShouldCreateAutomaticBackup_RunsAutomaticReasonsOnceAndNeverForManual()
    {
        var completedReasons = new HashSet<ProfileBackupReason>();

        Assert.IsTrue(BackupTriggerRules.ShouldCreateAutomaticBackup(completedReasons, ProfileBackupReason.RunStart));

        BackupTriggerRules.MarkAutomaticBackupCreated(completedReasons, ProfileBackupReason.RunStart);

        Assert.IsFalse(BackupTriggerRules.ShouldCreateAutomaticBackup(completedReasons, ProfileBackupReason.RunStart));
        Assert.IsTrue(BackupTriggerRules.ShouldCreateAutomaticBackup(completedReasons, ProfileBackupReason.Resume));
        Assert.IsFalse(BackupTriggerRules.ShouldCreateAutomaticBackup(completedReasons, ProfileBackupReason.Manual));
    }

    [TestMethod]
    public void ShouldMirror_RequiresEnabledCloudDirectoryAndMatchingKind()
    {
        var settings = new CloudBackupSettings
        {
            Enabled = true,
            Directory = @"C:\Cloud\BetterModMenu",
            MirrorProfileBackups = true,
            MirrorModSettingsBackups = true,
            MirrorModListExports = false
        };

        Assert.IsTrue(CloudBackupService.ShouldMirror(settings, CloudBackupKind.ProfileSettings));
        Assert.IsTrue(CloudBackupService.ShouldMirror(settings, CloudBackupKind.ModSettings));
        Assert.IsFalse(CloudBackupService.ShouldMirror(settings, CloudBackupKind.ModList));

        settings.Directory = "";

        Assert.IsFalse(CloudBackupService.ShouldMirror(settings, CloudBackupKind.ProfileSettings));
    }

    [TestMethod]
    public void WithDirectory_TrimsAndEnablesCloudBackupsWhilePreservingMirrorChoices()
    {
        var current = new CloudBackupSettings
        {
            Enabled = false,
            Directory = "",
            MirrorProfileBackups = false,
            MirrorModSettingsBackups = true,
            MirrorModListExports = false
        };

        var updated = CloudBackupSettingsRules.WithDirectory(current, "  C:\\Users\\you\\OneDrive\\BetterModMenu  ");

        Assert.IsTrue(updated.Enabled);
        Assert.AreEqual("C:\\Users\\you\\OneDrive\\BetterModMenu", updated.Directory);
        Assert.IsFalse(updated.MirrorProfileBackups);
        Assert.IsTrue(updated.MirrorModSettingsBackups);
        Assert.IsFalse(updated.MirrorModListExports);
    }

    [TestMethod]
    public void WithDirectory_DisablesCloudBackupsWhenDirectoryIsBlank()
    {
        var updated = CloudBackupSettingsRules.WithDirectory(
            new CloudBackupSettings { Enabled = true, Directory = "C:\\Cloud" },
            "   ");

        Assert.IsFalse(updated.Enabled);
        Assert.AreEqual(string.Empty, updated.Directory);
    }

    [TestMethod]
    public void TryMirrorFile_CopiesFileIntoKindSpecificCloudDirectoryWithUniqueName()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string sourcePath = Path.Combine(tempDirectory, "mod_profiles.20260605-210000.manual.json5");
            File.WriteAllText(sourcePath, "backup");
            string cloudDirectory = Path.Combine(tempDirectory, "cloud");
            string categoryDirectory = Path.Combine(cloudDirectory, CloudBackupService.ProfileSettingsCategory);
            Directory.CreateDirectory(categoryDirectory);
            File.WriteAllText(Path.Combine(categoryDirectory, Path.GetFileName(sourcePath)), "existing");

            var settings = new CloudBackupSettings
            {
                Enabled = true,
                Directory = cloudDirectory
            };

            bool mirrored = CloudBackupService.TryMirrorFile(settings, CloudBackupKind.ProfileSettings, sourcePath, out string mirroredPath, out string? error);

            Assert.IsTrue(mirrored, error);
            Assert.AreEqual(Path.Combine(categoryDirectory, "mod_profiles.20260605-210000.manual-2.json5"), mirroredPath);
            Assert.AreEqual("backup", File.ReadAllText(mirroredPath));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    // ===== Tags + multi-select (P3) =====
    // Selection set/range ops live on ModdingScreenSession (Godot-dependent file, not
    // linked into this test project), so tag rules are the unit-tested pure part here.

    [TestMethod]
    public void NormalizeTags_SplitsTrimsAndDedupesCaseInsensitivelyPreservingFirstCasing()
    {
        var tags = ModAnnotationRules.NormalizeTags("  QoL, multiplayer ,QOL, , Keep-On ,multiplayer ,");

        CollectionAssert.AreEqual(new[] { "QoL", "multiplayer", "Keep-On" }, tags);
        Assert.AreEqual("QoL, multiplayer, Keep-On", ModAnnotationRules.FormatTags(tags));
        Assert.AreEqual(0, ModAnnotationRules.NormalizeTags((string?)null).Count);
        Assert.AreEqual(0, ModAnnotationRules.NormalizeTags((IEnumerable<string>?)null).Count);
        Assert.AreEqual(0, ModAnnotationRules.NormalizeTags(" , ,").Count);
    }

    [TestMethod]
    public void NormalizeTags_CapsCountAndPerTagLength()
    {
        string manyTags = string.Join(",", Enumerable.Range(0, 40).Select(index => "tag" + index));
        var capped = ModAnnotationRules.NormalizeTags(manyTags);

        Assert.AreEqual(ModAnnotationRules.MaxTagCount, capped.Count);
        Assert.AreEqual("tag0", capped[0]);
        Assert.AreEqual("tag31", capped[ModAnnotationRules.MaxTagCount - 1]);

        var longTags = ModAnnotationRules.NormalizeTags(new string('x', 50) + ",short");
        Assert.AreEqual(ModAnnotationRules.MaxTagLength, longTags[0].Length);
        Assert.AreEqual("short", longTags[1]);
    }

    [TestMethod]
    public void NormalizeTags_TruncationDoesNotSplitSurrogatePair()
    {
        string tag = new string('a', 39) + "\U0001F600" + "bbb";
        var tags = ModAnnotationRules.NormalizeTags(tag);

        Assert.AreEqual(39, tags[0].Length);
        Assert.IsFalse(char.IsHighSurrogate(tags[0][^1]));

        string exactFit = new string('a', 38) + "\U0001F600";
        var preserved = ModAnnotationRules.NormalizeTags(exactFit);
        Assert.AreEqual(40, preserved[0].Length);
    }

    [TestMethod]
    public void TryNormalize_WithTags_NormalizesTagsAndStillValidatesAliasAndNotes()
    {
        Assert.IsTrue(ModAnnotationRules.TryNormalize("  Helper ", " notes ", "QoL, qol, Multiplayer", out var annotation, out string? error), error);
        Assert.AreEqual("Helper", annotation.Alias);
        Assert.AreEqual("notes", annotation.Notes);
        CollectionAssert.AreEqual(new[] { "QoL", "Multiplayer" }, annotation.Tags);
        Assert.IsFalse(ModAnnotationRules.IsEmpty(annotation));

        string longAlias = new('x', ModAnnotationRules.MaxAliasLength + 1);
        Assert.IsFalse(ModAnnotationRules.TryNormalize(longAlias, "", "QoL", out _, out string? aliasError));
        Assert.IsFalse(string.IsNullOrWhiteSpace(aliasError));

        string longNotes = new('x', ModAnnotationRules.MaxNotesLength + 1);
        Assert.IsFalse(ModAnnotationRules.TryNormalize("", longNotes, "QoL", out _, out string? notesError));
        Assert.IsFalse(string.IsNullOrWhiteSpace(notesError));
    }

    [TestMethod]
    public void NormalizeDictionary_TagsKeepEntryAliveAndEmptyEntriesArePruned()
    {
        var annotations = ModAnnotationRules.NormalizeDictionary(new Dictionary<string, ModAnnotation>
        {
            ["TagsOnly.Mod"] = new() { Tags = new List<string> { " QoL ", "qol", "Multiplayer" } },
            ["BlankTags.Mod"] = new() { Tags = new List<string> { " ", "" } },
            ["NullTags.Mod"] = new() { Alias = "Helper", Tags = null! },
            ["Empty.Mod"] = new()
        });

        Assert.AreEqual(2, annotations.Count);
        CollectionAssert.AreEqual(new[] { "QoL", "Multiplayer" }, annotations["TagsOnly.Mod"].Tags);
        Assert.IsNotNull(annotations["NullTags.Mod"].Tags);
        Assert.AreEqual(0, annotations["NullTags.Mod"].Tags.Count);
    }

    [TestMethod]
    public void GetTags_ReturnsEmptyForNullAnnotationOrNullTags()
    {
        Assert.AreEqual(0, ModAnnotationRules.GetTags(null).Count);
        Assert.AreEqual(0, ModAnnotationRules.GetTags(new ModAnnotation { Tags = null! }).Count);
        Assert.IsFalse(ModAnnotationRules.HasTags(new ModAnnotation()));
        Assert.IsTrue(ModAnnotationRules.IsEmpty(new ModAnnotation()));
        Assert.IsTrue(ModAnnotationRules.IsEmpty(null));
    }

    [TestMethod]
    public void ProfileSaveStorage_RoundTripsAnnotationTags()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            var saveData = new ProfileSaveData
            {
                Profiles = new List<ModProfile> { new() { Name = "Default" } },
                ModAnnotations = new Dictionary<string, ModAnnotation>
                {
                    ["mod-a"] = new() { Alias = "Helper", Tags = new List<string> { "QoL", "Multiplayer" } }
                }
            };

            Assert.IsTrue(ProfileSaveStorage.TryWrite(savePath, saveData, out string? error), error);
            var loaded = ProfileSaveStorage.LoadOrDefault(savePath);

            CollectionAssert.AreEqual(new[] { "QoL", "Multiplayer" }, loaded.ModAnnotations["mod-a"].Tags);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void ProfileSaveStorage_LoadsLegacyAnnotationWithoutTagsAsEmpty()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            File.WriteAllText(savePath, """
            {
              "Profiles": [{ "Name": "Default", "DisabledMods": [] }],
              "CurrentProfileIndex": 0,
              "CustomGroups": [],
              "ModGroups": {},
              "CollapsedGroups": [],
              "ModAnnotations": { "Example.Mod": { "Alias": "Helper", "Notes": "" } }
            }
            """);

            var loaded = ProfileSaveStorage.LoadOrDefault(savePath);

            Assert.AreEqual("Helper", loaded.ModAnnotations["Example.Mod"].Alias);
            Assert.IsNotNull(loaded.ModAnnotations["Example.Mod"].Tags);
            Assert.AreEqual(0, loaded.ModAnnotations["Example.Mod"].Tags.Count);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    private static List<string> ApplyMove(IReadOnlyList<string> modIds, int fromIndex, int insertIndex)
    {
        var moved = new List<string>(modIds);
        string item = moved[fromIndex];
        moved.RemoveAt(fromIndex);
        moved.Insert(insertIndex, item);
        return moved;
    }

    private static string CreateTempDirectory()
    {
        string tempDirectory = Path.Combine(Path.GetTempPath(), "BetterModMenuTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        return tempDirectory;
    }

    private static string GetRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "BetterModMenu.csproj")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find BetterModMenu.csproj.");
    }

    private static int CountFormatArguments(string format)
    {
        int maxIndex = -1;
        for (int i = 0; i < format.Length; i++)
        {
            if (format[i] != '{')
                continue;

            if (i + 1 < format.Length && format[i + 1] == '{')
            {
                i++;
                continue;
            }

            int cursor = i + 1;
            int index = 0;
            bool hasDigit = false;
            while (cursor < format.Length && char.IsDigit(format[cursor]))
            {
                hasDigit = true;
                index = (index * 10) + (format[cursor] - '0');
                cursor++;
            }

            if (hasDigit)
                maxIndex = Math.Max(maxIndex, index);
        }

        return maxIndex + 1;
    }

    private static List<string> ReadJsonPropertyNames(string path)
    {
        var keys = new List<string>();
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(File.ReadAllText(path)));

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
                keys.Add(reader.GetString() ?? string.Empty);
        }

        return keys;
    }

    private static List<string> ReadDuplicateJsonPropertyNames(string path)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var duplicates = new List<string>();

        foreach (string key in ReadJsonPropertyNames(path))
        {
            if (!seen.Add(key))
                duplicates.Add(key);
        }

        return duplicates;
    }

    private static void AssertModNameStyleSettingsEqual(ModNameStyleSettings expected, ModNameStyleSettings actual)
    {
        Assert.AreEqual(expected.Enabled, actual.Enabled);
        Assert.AreEqual(expected.UseDefaultTagFormats, actual.UseDefaultTagFormats);
        CollectionAssert.AreEqual(expected.TagFormats.ToList(), actual.TagFormats.ToList());
        CollectionAssert.AreEqual(expected.TagPriority, actual.TagPriority);
        CollectionAssert.AreEqual(expected.DisabledTags.ToList(), actual.DisabledTags.ToList());
        CollectionAssert.AreEqual(expected.ModFormats.ToList(), actual.ModFormats.ToList());
    }

    // Dependency engine (ModDependencyRules) and manifest min-version retention.

    [TestMethod]
    public void DependencyCheck_ClassifiesMissingOffOldAndLoadsBefore()
    {
        var entries = new[]
        {
            DependencyEntry("Good", true, "1.2.3", 0),
            DependencyEntry("Old", true, "1.0.0", 1),
            DependencyEntry("Main", true, "1.0.0", 2,
                ("Good", "1.0.0"), ("Missing", null), ("OffMod", null), ("Old", "2.0.0"), ("Late", null)),
            DependencyEntry("OffMod", false, "1.0.0", 3),
            DependencyEntry("Late", true, "1.0.0", 4)
        };

        var evaluation = ModDependencyRules.Evaluate(entries);

        Assert.AreEqual(ModDependencyProblem.None, DependencyProblemFor(evaluation, "Main", "Good"));
        Assert.AreEqual(ModDependencyProblem.Missing, DependencyProblemFor(evaluation, "Main", "Missing"));
        Assert.AreEqual(ModDependencyProblem.Off, DependencyProblemFor(evaluation, "Main", "OffMod"));
        Assert.AreEqual(ModDependencyProblem.Old, DependencyProblemFor(evaluation, "Main", "Old"));
        Assert.AreEqual(ModDependencyProblem.LoadsBefore, DependencyProblemFor(evaluation, "Main", "Late"));
        CollectionAssert.AreEqual(new[] { "Good", "Old", "Main", "Late" }, evaluation.Loaded.Select(entry => entry.Id).ToList());
        CollectionAssert.AreEqual(new[] { "OffMod" }, evaluation.NeededOff.Select(entry => entry.Id).ToList());
        Assert.AreEqual(1, evaluation.UnmetCount);
        Assert.AreEqual(1, evaluation.OrderViolations.Count);
        Assert.AreEqual("Main", evaluation.OrderViolations[0].Mod.Id);
        Assert.AreEqual("Late", evaluation.OrderViolations[0].Dependency.Id);
    }

    [TestMethod]
    public void DependencyCheck_UnreadableVersionsCountAsOld()
    {
        var cases = new (string Version, string? MinVersion, ModDependencyProblem Expected)[]
        {
            ("abc", "1.0.0", ModDependencyProblem.Old),
            ("", "1.0.0", ModDependencyProblem.Old),
            ("1.2", "1.0.0", ModDependencyProblem.Old),
            ("9.9.9", "abc", ModDependencyProblem.Old),
            ("1.0.0-beta", "1.0.0", ModDependencyProblem.Old),
            ("v1.0.0+build", "1.0.0", ModDependencyProblem.None),
            ("1.0.0", "1.0.0", ModDependencyProblem.None),
            ("anything", null, ModDependencyProblem.None),
            ("2.0.0", "1.9.9", ModDependencyProblem.None)
        };

        foreach (var testCase in cases)
        {
            var entries = new[]
            {
                DependencyEntry("Dep", true, testCase.Version, 0),
                DependencyEntry("User", true, "1.0.0", 1, ("Dep", testCase.MinVersion))
            };

            var evaluation = ModDependencyRules.Evaluate(entries);

            Assert.AreEqual(
                testCase.Expected,
                DependencyProblemFor(evaluation, "User", "Dep"),
                $"version='{testCase.Version}' min='{testCase.MinVersion}'");
        }
    }

    [TestMethod]
    public void NeededOff_FollowsDependenciesTransitivelyThroughOffMods()
    {
        var entries = new[]
        {
            DependencyEntry("A", true, "1.0.0", 0, ("B", null)),
            DependencyEntry("B", false, "1.0.0", 1, ("C", null)),
            DependencyEntry("C", false, "1.0.0", 2, ("D", null)),
            DependencyEntry("D", false, "1.0.0", 3)
        };

        var evaluation = ModDependencyRules.Evaluate(entries);

        CollectionAssert.AreEqual(new[] { "B", "C", "D" }, evaluation.NeededOff.Select(entry => entry.Id).ToList());
        CollectionAssert.AreEqual(new[] { "A" }, evaluation.Loaded.Select(entry => entry.Id).ToList());
        Assert.AreEqual(1, evaluation.Checks.Count);
        Assert.AreEqual(1, evaluation.UnmetCount);
    }

    [TestMethod]
    public void DependencyCheck_DuplicateIds_LoadsFirstEnabledInOrder()
    {
        var firstEnabledIsOld = new[]
        {
            DependencyEntry("Dup", true, "1.0.0", 0),
            DependencyEntry("Dup", true, "9.0.0", 1),
            DependencyEntry("User", true, "1.0.0", 2, ("Dup", "2.0.0"))
        };

        var oldEvaluation = ModDependencyRules.Evaluate(firstEnabledIsOld);

        Assert.AreEqual(ModDependencyProblem.Old, DependencyProblemFor(oldEvaluation, "User", "Dup"));
        Assert.AreEqual(1, oldEvaluation.Loaded.Count(entry => entry.Id == "Dup"));

        var firstDisabledSecondEnabled = new[]
        {
            DependencyEntry("Dup", false, "1.0.0", 0),
            DependencyEntry("Dup", true, "9.0.0", 1),
            DependencyEntry("User", true, "1.0.0", 2, ("Dup", "2.0.0"))
        };

        var loadedEvaluation = ModDependencyRules.Evaluate(firstDisabledSecondEnabled);

        Assert.AreEqual(ModDependencyProblem.None, DependencyProblemFor(loadedEvaluation, "User", "Dup"));
        Assert.AreEqual(0, loadedEvaluation.NeededOff.Count);
    }

    [TestMethod]
    public void OrderViolations_OnlyCountLoadingDependenciesAfterTheMod()
    {
        var entries = new[]
        {
            DependencyEntry("A", true, "1.0.0", 0, ("Late", null)),
            DependencyEntry("B", true, "1.0.0", 1, ("OffMod", null)),
            DependencyEntry("Late", true, "1.0.0", 2),
            DependencyEntry("OffMod", false, "1.0.0", 3)
        };

        var evaluation = ModDependencyRules.Evaluate(entries);

        Assert.AreEqual(1, evaluation.OrderViolations.Count);
        Assert.AreEqual("A", evaluation.OrderViolations[0].Mod.Id);
        Assert.AreEqual("Late", evaluation.OrderViolations[0].Dependency.Id);
        Assert.AreEqual(1, evaluation.UnmetCount);
    }

    [TestMethod]
    public void Fixed_MovesDependenciesFirstStably()
    {
        var entries = new[]
        {
            DependencyEntry("A", true, "1.0.0", 0, ("B", null), ("C", null)),
            DependencyEntry("X", true, "1.0.0", 1),
            DependencyEntry("B", true, "1.0.0", 2, ("C", null)),
            DependencyEntry("C", true, "1.0.0", 3),
            DependencyEntry("Y", true, "1.0.0", 4)
        };

        var fixedEntries = ModDependencyRules.Fixed(entries);

        CollectionAssert.AreEqual(new[] { "X", "C", "B", "A", "Y" }, fixedEntries.Select(entry => entry.Id).ToList());
    }

    [TestMethod]
    public void Fixed_AppendsCycleMembersInOriginalOrder()
    {
        var entries = new[]
        {
            DependencyEntry("A", true, "1.0.0", 0, ("B", null)),
            DependencyEntry("B", true, "1.0.0", 1, ("A", null)),
            DependencyEntry("C", true, "1.0.0", 2),
            DependencyEntry("D", true, "1.0.0", 3, ("A", null))
        };

        var fixedEntries = ModDependencyRules.Fixed(entries);

        CollectionAssert.AreEqual(new[] { "C", "A", "B", "D" }, fixedEntries.Select(entry => entry.Id).ToList());
    }

    [TestMethod]
    public void Fixed_IgnoresSelfDependency()
    {
        var entries = new[]
        {
            DependencyEntry("S", true, "1.0.0", 0, ("S", "1.0.0")),
            DependencyEntry("T", false, "1.0.0", 1, ("S", null)),
            DependencyEntry("U", true, "1.0.0", 2)
        };

        var evaluation = ModDependencyRules.Evaluate(entries);
        var fixedEntries = ModDependencyRules.Fixed(entries);

        Assert.AreEqual(ModDependencyProblem.None, DependencyProblemFor(evaluation, "S", "S"));
        CollectionAssert.AreEqual(new[] { "S", "T", "U" }, fixedEntries.Select(entry => entry.Id).ToList());
    }

    [TestMethod]
    public void Fixed_SeededDagIsPermutationWithNoOrderViolations()
    {
        var random = new Random(20261208);
        for (int caseIndex = 0; caseIndex < 20; caseIndex++)
        {
            const int count = 24;
            var byId = new Dictionary<string, ModDependencyEntryInput>();
            for (int i = 0; i < count; i++)
            {
                var dependencies = new List<ModDependencyRequirementInput>();
                for (int j = 0; j < i; j++)
                {
                    if (random.Next(4) == 0)
                        dependencies.Add(new ModDependencyRequirementInput($"M{j}", null));
                }

                byId[$"M{i}"] = new ModDependencyEntryInput($"M{i}", "ModsDirectory", true, "1.0.0", dependencies, 0);
            }

            var shuffled = Enumerable.Range(0, count).OrderBy(_ => random.Next()).ToList();
            var entries = new List<ModDependencyEntryInput>();
            for (int position = 0; position < count; position++)
                entries.Add(byId[$"M{shuffled[position]}"] with { OrderIndex = position });

            var fixedEntries = ModDependencyRules.Fixed(entries).ToList();

            Assert.AreEqual(count, fixedEntries.Count, $"case {caseIndex}");
            CollectionAssert.AreEquivalent(
                entries.Select(entry => entry.Id).ToList(),
                fixedEntries.Select(entry => entry.Id).ToList(),
                $"case {caseIndex}");
            var positionById = fixedEntries.Select((entry, index) => (entry.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
            foreach (var entry in fixedEntries)
            {
                foreach (var dependency in entry.Dependencies)
                {
                    Assert.IsTrue(
                        positionById[dependency.Id] < positionById[entry.Id],
                        $"case {caseIndex}: {dependency.Id} must load before {entry.Id}; fixed={string.Join(",", fixedEntries.Select(placed => placed.Id))}");
                }
            }

            var reindexed = fixedEntries.Select((entry, index) => entry with { OrderIndex = index }).ToList();
            var evaluation = ModDependencyRules.Evaluate(reindexed);
            Assert.AreEqual(0, evaluation.OrderViolations.Count, $"case {caseIndex}");
            Assert.AreEqual(0, evaluation.UnmetCount, $"case {caseIndex}");
        }
    }

    [TestMethod]
    public void TryReadManifestInfo_RetainsDependencyMinVersions()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), "BetterModMenuTests_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(tempPath, """
            {
              "id": "Example.Mod",
              "version": "1.2.3",
              "dependencies": [
                "BaseLib",
                { "id": "RitsuLib", "min_version": "0.4.0" },
                { "id": "OtherLib", "minVersion": "1.2.3" },
                { "id": "NoMin" },
                { "id": "EmptyMin", "min_version": "" }
              ]
            }
            """);

            bool found = ManifestScanner.TryReadManifestInfo(tempPath, "Example.Mod", out var info);

            Assert.IsTrue(found);
            CollectionAssert.AreEqual(
                new[] { "BaseLib", "RitsuLib", "OtherLib", "NoMin", "EmptyMin" },
                info.Dependencies.ToList());
            CollectionAssert.AreEqual(
                info.Dependencies.ToList(),
                info.DependencyRequirements.Select(requirement => requirement.Id).ToList());
            CollectionAssert.AreEqual(
                new string?[] { null, "0.4.0", "1.2.3", null, "" },
                info.DependencyRequirements.Select(requirement => requirement.MinVersion).ToList());
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    private static ModDependencyEntryInput DependencyEntry(
        string id,
        bool enabled,
        string version,
        int orderIndex,
        params (string Id, string? MinVersion)[] dependencies) =>
        new(
            id,
            "ModsDirectory",
            enabled,
            version,
            dependencies.Select(dependency => new ModDependencyRequirementInput(dependency.Id, dependency.MinVersion)).ToArray(),
            orderIndex);

    private static ModDependencyProblem DependencyProblemFor(ModDependencyEvaluation evaluation, string modId, string dependencyId) =>
        evaluation.Checks.Single(check => check.Mod.Id == modId && check.DependencyId == dependencyId).Problem;
    // ===== P3 search grammar (swarm/search) =====

    private static ModSearchDocument[] SearchP3Documents()
    {
        return new[]
        {
            new ModSearchDocument("AlphaMod", "Alpha Mod")
            {
                Author = "Jane Doe",
                Description = "Adds cards",
                WorkshopId = "111",
                Tags = new[] { "Cards", "QoL" },
                AffectsGameplay = true,
                Notes = "daily driver",
                Alias = "alpha alias"
            },
            new ModSearchDocument("BetaMod", "Beta Mod")
            {
                Author = "Jane Smith",
                Description = "Adds relics",
                Tags = new[] { "Relics" },
                Enabled = false,
                Dependencies = new[] { "GammaLib" }
            },
            new ModSearchDocument("GammaLib", "Gamma Library")
            {
                Author = "Bob",
                IsLibrary = true,
                IsUncategorized = true
            }
        };
    }

    private static List<string> SearchP3SortedIds(IEnumerable<ModSearchResult> results)
    {
        return results.Select(result => result.ModId).OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    [TestMethod]
    public void SearchGrammar_OrBindsTighterThanSpaceAnd()
    {
        var documents = new[]
        {
            new ModSearchDocument("One", "One") { Tags = new[] { "a" } },
            new ModSearchDocument("Two", "Two") { Tags = new[] { "b", "c" } },
            new ModSearchDocument("Three", "Three") { Tags = new[] { "b" } },
            new ModSearchDocument("Four", "Four") { Tags = new[] { "a", "c" } }
        };

        // "(#a OR #b) #c", not "#a OR (#b #c)": One has #a but no #c, Three has #b but no #c.
        CollectionAssert.AreEqual(
            new[] { "Four", "Two" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "#a OR #b #c")));
        CollectionAssert.AreEqual(
            new[] { "Four", "Two" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "#a | #b #c")));
    }

    [TestMethod]
    public void SearchGrammar_NegatedTagGroupAndWord()
    {
        var documents = new[]
        {
            new ModSearchDocument("OnlyQol", "Only Qol") { Tags = new[] { "QoL" } },
            new ModSearchDocument("QolAndCards", "Qol And Cards") { Tags = new[] { "QoL", "Cards" } }
        };

        CollectionAssert.AreEqual(
            new[] { "OnlyQol" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "#QoL -#Cards")));

        CollectionAssert.AreEqual(
            new[] { "GammaLib" },
            SearchP3SortedIds(ModSearchRules.Search(SearchP3Documents(), "-(#cards OR #relics)")));

        CollectionAssert.AreEqual(
            new[] { "AlphaMod" },
            SearchP3SortedIds(ModSearchRules.Search(SearchP3Documents(), "mod -beta")));
    }

    [TestMethod]
    public void SearchGrammar_QuotedExactPrefersCaseSensitiveRawMatch()
    {
        var documents = new[]
        {
            new ModSearchDocument("ExactCaseMod", "ExactCase"),
            new ModSearchDocument("LowerCaseMod", "exactcase")
        };

        var results = ModSearchRules.Search(documents, "\"ExactCase\"");

        Assert.AreEqual(2, results.Count);
        Assert.AreEqual("ExactCaseMod", results[0].ModId);
        Assert.IsTrue(results[0].Score > results[1].Score, "case-sensitive raw hit should outscore the normalized fallback");
        CollectionAssert.Contains(results[0].MatchFields.ToList(), "name");
        CollectionAssert.Contains(results[1].MatchFields.ToList(), "name");

        var phraseResults = ModSearchRules.Search(SearchP3Documents(), "\"Alpha Mod\"");
        CollectionAssert.AreEqual(new[] { "AlphaMod" }, SearchP3SortedIds(phraseResults));
    }

    [TestMethod]
    public void SearchGrammar_AuthorIsWholeAuthorOnly()
    {
        var documents = SearchP3Documents();

        Assert.AreEqual(0, ModSearchRules.Search(documents, "@jane").Count);
        Assert.AreEqual(0, ModSearchRules.Search(documents, "@Jane").Count);
        CollectionAssert.AreEqual(
            new[] { "AlphaMod" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "@\"Jane Doe\"")));
        CollectionAssert.AreEqual(
            new[] { "GammaLib" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "@bob")));
    }

    [TestMethod]
    public void SearchGrammar_BareStateWordsArePredicates()
    {
        var documents = SearchP3Documents();

        CollectionAssert.AreEqual(new[] { "AlphaMod", "GammaLib" }, SearchP3SortedIds(ModSearchRules.Search(documents, "enabled")));
        CollectionAssert.AreEqual(new[] { "BetaMod" }, SearchP3SortedIds(ModSearchRules.Search(documents, "disabled")));
        CollectionAssert.AreEqual(new[] { "AlphaMod" }, SearchP3SortedIds(ModSearchRules.Search(documents, "workshop")));
        CollectionAssert.AreEqual(new[] { "BetaMod", "GammaLib" }, SearchP3SortedIds(ModSearchRules.Search(documents, "local")));
        CollectionAssert.AreEqual(new[] { "AlphaMod", "BetaMod", "GammaLib" }, SearchP3SortedIds(ModSearchRules.Search(documents, "installed")));
        CollectionAssert.AreEqual(new[] { "GammaLib" }, SearchP3SortedIds(ModSearchRules.Search(documents, "uncategorized")));
        CollectionAssert.AreEqual(new[] { "AlphaMod" }, SearchP3SortedIds(ModSearchRules.Search(documents, "note")));
        CollectionAssert.AreEqual(new[] { "AlphaMod" }, SearchP3SortedIds(ModSearchRules.Search(documents, "renamed")));
        CollectionAssert.AreEqual(new[] { "AlphaMod" }, SearchP3SortedIds(ModSearchRules.Search(documents, "gameplay")));
        CollectionAssert.AreEqual(new[] { "GammaLib" }, SearchP3SortedIds(ModSearchRules.Search(documents, "library")));

        var withDisabledNamedEnabled = SearchP3Documents().Concat(new[]
        {
            new ModSearchDocument("EnabledTweaks", "Enabled Tweaks") { Enabled = false }
        }).ToArray();
        CollectionAssert.AreEqual(
            new[] { "AlphaMod", "GammaLib" },
            SearchP3SortedIds(ModSearchRules.Search(withDisabledNamedEnabled, "enabled")));
    }

    [TestMethod]
    public void SearchGrammar_LowercaseOperatorsOnlyBetweenNonWordTerms()
    {
        var rockAndStone = new ModSearchDocument("RockAndStone", "Rock and Stone");
        var other = new ModSearchDocument("OtherMod", "Other Mod");
        CollectionAssert.AreEqual(
            new[] { "RockAndStone" },
            SearchP3SortedIds(ModSearchRules.Search(new[] { rockAndStone, other }, "rock and stone")));

        var documents = SearchP3Documents();
        CollectionAssert.AreEqual(
            new[] { "AlphaMod", "BetaMod" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "#cards or #relics")));
        CollectionAssert.AreEqual(
            new[] { "AlphaMod" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "#cards and #qol")));
        CollectionAssert.AreEqual(
            new[] { "AlphaMod" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "#cards not #relics")));
        CollectionAssert.AreEqual(
            new[] { "AlphaMod", "BetaMod" },
            SearchP3SortedIds(ModSearchRules.Search(documents, "alpha OR beta")));
    }

    [TestMethod]
    public void SearchGrammar_NeverThrowsOnGarbage()
    {
        var documents = SearchP3Documents();
        string[] garbage =
        {
            "!!!", "(", ")", "((", "OR", "AND NOT", "-", "--", "\"unclosed", "#", "@", "#\"", "()",
            "-(", "a OR", "OR b", "NOT", "#a OR", "((#a", "\"\"", "-#", "|", "|||", "a | | b", "#cards OR"
        };

        foreach (string query in garbage)
        {
            var results = ModSearchRules.Search(documents, query);
            Assert.IsNotNull(results, query);
            _ = ModSearchRules.HasTerms(query);
        }

        Assert.IsFalse(ModSearchRules.HasTerms("!!!"));
        Assert.IsFalse(ModSearchRules.HasTerms("("));
        Assert.IsFalse(ModSearchRules.HasTerms("\"\""));
        Assert.IsTrue(ModSearchRules.HasTerms("#cards"));
        Assert.AreEqual(0, ModSearchRules.Search(documents, "!!!").Count);
        Assert.AreEqual(0, ModSearchRules.Search(documents, "-").Count);
        CollectionAssert.Contains(
            SearchP3SortedIds(ModSearchRules.Search(documents, "(#cards")),
            "AlphaMod");
    }

    [TestMethod]
    public void SearchGrammar_FoundInCollectsAllPositiveFields()
    {
        var documents = SearchP3Documents();

        var results = ModSearchRules.Search(documents, "alpha jane");
        Assert.AreEqual(1, results.Count);
        Assert.AreEqual("AlphaMod", results[0].ModId);
        CollectionAssert.Contains(results[0].MatchFields.ToList(), "name");
        CollectionAssert.Contains(results[0].MatchFields.ToList(), "author");
        string formatted = ModSearchRules.FormatMatchFields(results[0]);
        StringAssert.Contains(formatted, "Matched mod name");
        StringAssert.Contains(formatted, "Matched author");

        var tagResults = ModSearchRules.Search(documents, "alpha #cards");
        Assert.AreEqual(1, tagResults.Count);
        CollectionAssert.Contains(tagResults[0].MatchFields.ToList(), "name");
        CollectionAssert.Contains(tagResults[0].MatchFields.ToList(), "tag");
    }

    [TestMethod]
    public void SearchGrammar_ShowFilterComposesWithSearch()
    {
        var documents = SearchP3Documents();

        CollectionAssert.AreEqual(
            new[] { "BetaMod" },
            ModSearchRules.Evaluate(documents, "mod", ModShowFilter.Disabled).Select(result => result.ModId).ToList());
        CollectionAssert.AreEqual(
            new[] { "AlphaMod", "GammaLib" },
            ModSearchRules.Evaluate(documents, string.Empty, ModShowFilter.Enabled).Select(result => result.ModId).ToList());
        CollectionAssert.AreEqual(
            new[] { "AlphaMod", "BetaMod", "GammaLib" },
            ModSearchRules.Evaluate(documents, string.Empty, ModShowFilter.All).Select(result => result.ModId).ToList());
    }

    // ===== Launch records + relaunch args (P2 slim, appended) =====

    private static LaunchEntry LE(string id, bool enabled, string? version = "1.0", string source = "Workshop") =>
        new(id, source, enabled, version);

    private static LaunchRecord LR(DateTime at, params LaunchEntry[] entries) =>
        new(at, "1", entries.ToList());

    private static void AssertLaunchRecordEqual(LaunchRecord expected, LaunchRecord? actual)
    {
        Assert.IsNotNull(actual);
        Assert.AreEqual(expected.At, actual!.At);
        Assert.AreEqual(expected.GameVersion, actual.GameVersion);
        CollectionAssert.AreEqual(expected.Entries, actual.Entries);
    }

    [TestMethod]
    public void RelaunchArgs_StripsWindowFlagsAndResolutionPositionValues()
    {
        var args = RelaunchArgsBuilder.Build(
            ["--fullscreen", "--resolution", "1920x1080", "--position", "10,20", "--seed", "ABC", "-w", "-f"],
            [],
            RelaunchWindowMode.Fullscreen, 800, 600, 0, 0);

        CollectionAssert.AreEqual(new[] { "--seed", "ABC", "--fullscreen" }, args);
    }

    [TestMethod]
    public void RelaunchArgs_AppendsWindowModeSizeAndPosition()
    {
        CollectionAssert.AreEqual(
            new[] { "--windowed", "--resolution", "1600x900", "--position", "40,30" },
            RelaunchArgsBuilder.Build([], [], RelaunchWindowMode.Windowed, 1600, 900, 40, 30));
        CollectionAssert.AreEqual(
            new[] { "--maximized" },
            RelaunchArgsBuilder.Build(["-m"], [], RelaunchWindowMode.Maximized, 1600, 900, 40, 30));
        CollectionAssert.AreEqual(
            Array.Empty<string>(),
            RelaunchArgsBuilder.Build([], [], RelaunchWindowMode.Windowed, 0, 0, 40, 30));
        CollectionAssert.AreEqual(
            Array.Empty<string>(),
            RelaunchArgsBuilder.Build([], [], RelaunchWindowMode.Minimized, 1600, 900, 40, 30));
    }

    [TestMethod]
    public void RelaunchArgs_StripsInlineResolutionAndPositionForms()
    {
        var args = RelaunchArgsBuilder.Build(
            ["--resolution=800x600", "--position=1,2", "--seed", "X"],
            [],
            RelaunchWindowMode.Minimized, 0, 0, 0, 0);

        CollectionAssert.AreEqual(new[] { "--seed", "X" }, args);
    }

    [TestMethod]
    public void RelaunchArgs_StripsConnectLobbyValueAndInlineForm()
    {
        CollectionAssert.AreEqual(
            new[] { "--seed", "ABC" },
            RelaunchArgsBuilder.Build(["+connect_lobby", "109775241000000001", "--seed", "ABC"], [], RelaunchWindowMode.Minimized, 0, 0, 0, 0));
        CollectionAssert.AreEqual(
            new[] { "--seed", "ABC" },
            RelaunchArgsBuilder.Build(["+connect_lobby=109775241000000001", "--seed", "ABC"], [], RelaunchWindowMode.Minimized, 0, 0, 0, 0));
        // A following flag is not the lobby id, so it stays.
        CollectionAssert.AreEqual(
            new[] { "--seed", "ABC" },
            RelaunchArgsBuilder.Build(["+connect_lobby", "--seed", "ABC"], [], RelaunchWindowMode.Minimized, 0, 0, 0, 0));
    }

    [TestMethod]
    public void RelaunchArgs_RecoversRendererFromProcessArgsOnce()
    {
        var recovered = RelaunchArgsBuilder.Build(
            [],
            ["SlayTheSpire2.exe", "--rendering-driver", "opengl3", "--rendering-method", "gl_compatibility"],
            RelaunchWindowMode.Maximized, 0, 0, 0, 0);
        CollectionAssert.AreEqual(
            new[] { "--rendering-driver", "opengl3", "--rendering-method", "gl_compatibility", "--maximized" },
            recovered);

        // Given renderer options are dropped and the process ones win, exactly once.
        var replaced = RelaunchArgsBuilder.Build(
            ["--rendering-driver", "d3d12"],
            ["SlayTheSpire2.exe", "--rendering-driver", "opengl3"],
            RelaunchWindowMode.Minimized, 0, 0, 0, 0);
        CollectionAssert.AreEqual(new[] { "--rendering-driver", "opengl3" }, replaced);

        // No value after the option: nothing recovered.
        CollectionAssert.AreEqual(
            Array.Empty<string>(),
            RelaunchArgsBuilder.Build([], ["SlayTheSpire2.exe", "--rendering-driver"], RelaunchWindowMode.Minimized, 0, 0, 0, 0));
    }

    [TestMethod]
    public void LaunchDiff_SameEntriesHaveNoChanges()
    {
        var entries = new[] { LE("A", true), LE("B", false) };

        Assert.AreEqual(0, LaunchRecordStore.Diff(entries, entries).Count);
    }

    [TestMethod]
    public void LaunchDiff_ReportsNewEnabledDisabledAndUpdated()
    {
        var working = new[] { LE("A", true, "1.0"), LE("B", true), LE("C", false) };
        var tried = new[] { LE("A", true, "2.0"), LE("B", false), LE("C", true), LE("D", true), LE("E", false) };

        var changes = LaunchRecordStore.Diff(tried, working);

        CollectionAssert.AreEqual(
            new[] { LaunchChangeKind.Updated, LaunchChangeKind.Disabled, LaunchChangeKind.Enabled, LaunchChangeKind.New },
            changes.Select(c => c.Kind).ToList());
        Assert.AreEqual("A", changes[0].Id);
        Assert.AreEqual("1.0", changes[0].From);
        Assert.AreEqual("2.0", changes[0].To);
        // A new mod that is off, and a mod missing from tried, are not changes.
        Assert.IsFalse(changes.Any(c => c.Id == "E"));
    }

    [TestMethod]
    public void LaunchDiff_ReportsOrderOnlyWhenBothEnabledOrderChanges()
    {
        var working = new[] { LE("A", true), LE("B", true) };
        var tried = new[] { LE("B", true), LE("A", true) };

        var changes = LaunchRecordStore.Diff(tried, working);

        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(LaunchChangeKind.Order, changes[0].Kind);
    }

    [TestMethod]
    public void LaunchDiff_ExcludesBetterModMenuItself()
    {
        var working = new[] { LE("BetterModMenu", true, "1.0"), LE("A", true) };
        var tried = new[] { LE("BetterModMenu", false, "9.9"), LE("A", true) };

        Assert.AreEqual(0, LaunchRecordStore.Diff(tried, working).Count);
    }

    [TestMethod]
    public void LaunchRecordStore_BeginDiscardsStalePendingAndWritesNewPending()
    {
        string directory = CreateTempDirectory();
        try
        {
            var at = new DateTime(2026, 1, 1, 12, 0, 0);
            LaunchRecordStore.WriteAtomic(
                Path.Combine(directory, LaunchRecordStore.WorkingFileName),
                LR(at, LE("A", true)));
            LaunchRecordStore.WriteAtomic(
                Path.Combine(directory, LaunchRecordStore.PendingFileName),
                LR(at, LE("A", false))); // no newer than working: stale

            var planned = LR(at.AddHours(1), LE("A", true));
            var (failed, working) = LaunchRecordStore.Begin(directory, planned);

            Assert.IsNull(failed);
            Assert.IsNotNull(working);
            Assert.AreEqual(at, working.At);
            AssertLaunchRecordEqual(planned, LaunchRecordStore.Read(Path.Combine(directory, LaunchRecordStore.PendingFileName)));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void LaunchRecordStore_RecordsWithMissingFieldsReadAsNone()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "bad.json");
            File.WriteAllText(path, """
            { "At": "2026-01-01T12:00:00", "GameVersion": "1", "Entries": [ { "Id": "A", "Enabled": true, "Version": "1.0" } ] }
            """);
            Assert.IsNull(LaunchRecordStore.Read(path));

            File.WriteAllText(path, """
            { "GameVersion": "1", "Entries": [ { "Id": "A", "Source": "Workshop", "Enabled": true } ] }
            """);
            Assert.IsNull(LaunchRecordStore.Read(path));

            File.WriteAllText(path, "{ not json");
            Assert.IsNull(LaunchRecordStore.Read(path));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void LaunchRecordStore_ReachedPromotesWorkingDeletesPendingAndDiffsFailedLaunch()
    {
        string directory = CreateTempDirectory();
        try
        {
            var at = new DateTime(2026, 1, 1, 12, 0, 0);
            var working = LR(at, LE("A", true), LE("B", true));
            LaunchRecordStore.WriteAtomic(Path.Combine(directory, LaunchRecordStore.WorkingFileName), working);

            var failedPlanned = LR(at.AddHours(1), LE("A", false), LE("B", true), LE("C", true));
            var (failed, readWorking) = LaunchRecordStore.Begin(directory, failedPlanned);
            Assert.IsNull(failed);
            AssertLaunchRecordEqual(working, readWorking);

            // This launch reached the menu after turning A back on, so it differs from the failed launch.
            var saved = LR(at.AddHours(2), LE("A", true), LE("B", true), LE("C", true));
            var changes = LaunchRecordStore.Reached(directory, saved, failedPlanned, working);

            CollectionAssert.AreEquivalent(
                new[] { LaunchChangeKind.Disabled, LaunchChangeKind.New },
                changes.Select(c => c.Kind).ToList());
            Assert.IsFalse(File.Exists(Path.Combine(directory, LaunchRecordStore.PendingFileName)));
            AssertLaunchRecordEqual(saved, LaunchRecordStore.Read(Path.Combine(directory, LaunchRecordStore.WorkingFileName)));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void LaunchRecordStore_ReachedReturnsNoNoticeForSameLoadOrUpdateOnly()
    {
        string directory = CreateTempDirectory();
        try
        {
            var at = new DateTime(2026, 1, 1, 12, 0, 0);
            var working = LR(at, LE("A", true, "1.0"));
            var failed = LR(at.AddHours(1), LE("A", true, "2.0"));

            // Only a version update since the working setup: no notice.
            Assert.AreEqual(0, LaunchRecordStore.Reached(directory, failed, failed, working).Count);

            // This launch loaded exactly what the failed launch tried: no notice.
            var failedDisabled = LR(at.AddHours(1), LE("A", false, "1.0"));
            Assert.AreEqual(0, LaunchRecordStore.Reached(directory, failedDisabled, failedDisabled, working).Count);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public void IsCompetingModEnabled_RequiresSpireModManagerEnabled()
    {
        Assert.IsTrue(LaunchRecordStore.IsCompetingModEnabled([LE("SpireModManager", true)]));
        Assert.IsFalse(LaunchRecordStore.IsCompetingModEnabled([LE("SpireModManager", false)]));
        Assert.IsFalse(LaunchRecordStore.IsCompetingModEnabled([LE("BetterModMenu", true), LE("A", true)]));
        Assert.IsFalse(LaunchRecordStore.IsCompetingModEnabled([]));
    }

    [TestMethod]
    public void BuildRestoreEntries_KeepsWorkingOrderForcesSelfOnAndTurnsNewModsOff()
    {
        var working = new[] { LE("A", true), LE("B", false), LE("BetterModMenu", false) };
        var installed = new[] { LE("A", false), LE("B", true), LE("BetterModMenu", true), LE("C", true) };

        var restored = LaunchRecordStore.BuildRestoreEntries(working, installed);

        CollectionAssert.AreEqual(new[] { "A", "B", "BetterModMenu", "C" }, restored.Select(e => e.Id).ToList());
        CollectionAssert.AreEqual(new[] { true, false, true, false }, restored.Select(e => e.Enabled).ToList());
    }

    [TestMethod]
    public void LaunchRecordStore_WriteAtomicRoundTripsRecord()
    {
        string directory = CreateTempDirectory();
        try
        {
            string path = Path.Combine(directory, "nested", "launch-pending.json");
            var record = new LaunchRecord(new DateTime(2026, 1, 1, 12, 0, 0), "1.2 (abc)", [LE("A", true, null)]);

            LaunchRecordStore.WriteAtomic(path, record);

            AssertLaunchRecordEqual(record, LaunchRecordStore.Read(path));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }


}

