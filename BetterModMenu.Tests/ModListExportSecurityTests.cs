using BetterModMenu.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.IO;

namespace BetterModMenu.Tests;

[TestClass]
public class ModListExportSecurityTests
{
    [TestMethod]
    public void BuildCsv_NeutralizesFormulaPrefixes_when_ManifestAndGroupValuesStartWithFormulaTriggers()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string manifestPath = Path.Combine(tempDirectory, "Formula.Mod.json");
            File.WriteAllText(manifestPath, """
            {
              "id": "Formula.Mod",
              "name": "=HYPERLINK(\"https://example.invalid\")",
              "version": "+1.2.3"
            }
            """);

            var rows = ModListExportBuilder.BuildRows(
                new[]
                {
                    new InstalledModExportInput
                    {
                        ModId = "Formula.Mod",
                        Enabled = true,
                        ManifestPath = manifestPath
                    }
                },
                new Dictionary<string, string> { ["Formula.Mod"] = "-Injected Group" },
                "Unassigned");

            string csv = ModListExportBuilder.BuildCsv(rows);

            string expected = string.Join(Environment.NewLine,
                "Mod Id,Name,Version,Enabled,Group,Workshop Link,Alias,Notes,Source",
                "Formula.Mod,\"'=HYPERLINK(\"\"https://example.invalid\"\")\",'+1.2.3,TRUE,'-Injected Group,,,,ModsDirectory",
                string.Empty);
            Assert.AreEqual(expected, csv);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void BuildCsv_NeutralizesFormulaPrefixes_when_RawExportRowsStartWithControlTriggers()
    {
        string csv = ModListExportBuilder.BuildCsv(new[]
        {
            new ModListExportRow
            {
                ModId = "\tTabbed.Mod",
                Name = "\rCarriage Mod",
                Version = "1.0.0",
                Enabled = false,
                Group = "Safe Group",
                WorkshopUrl = "=HYPERLINK(\"https://example.invalid\")",
                Alias = "+Alias",
                Notes = "=cmd|'/C calc'!A0\nsecond line"
            }
        });

        string expected = string.Join(Environment.NewLine,
            "Mod Id,Name,Version,Enabled,Group,Workshop Link,Alias,Notes,Source",
            "'\tTabbed.Mod,\"'\rCarriage Mod\",1.0.0,FALSE,Safe Group,\"'=HYPERLINK(\"\"https://example.invalid\"\")\",'+Alias,\"'=cmd|'/C calc'!A0\nsecond line\",SteamWorkshop",
            string.Empty);
        Assert.AreEqual(expected, csv);
    }

    [TestMethod]
    public void BuildRows_PreservesInputLoadOrder_instead_of_sorting_by_group_or_name()
    {
        var rows = ModListExportBuilder.BuildRows(
            new[]
            {
                new InstalledModExportInput { ModId = "Zeta.Mod", Enabled = true, WorkshopUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=111" },
                new InstalledModExportInput { ModId = "Alpha.Mod", Enabled = false }
            },
            new Dictionary<string, string> { ["Zeta.Mod"] = "Zulu", ["Alpha.Mod"] = "Able" },
            "Unassigned");

        CollectionAssert.AreEqual(new[] { "Zeta.Mod", "Alpha.Mod" }, rows.Select(row => row.ModId).ToList());
        Assert.AreEqual(ModListExportBuilder.SourceWorkshop, rows[0].Source);
        Assert.AreEqual(ModListExportBuilder.SourceLocal, rows[1].Source);
    }

    [TestMethod]
    public void ParseImport_ReadsBomSemicolonsAndReorderedHeaders()
    {
        var result = ModListExportBuilder.ParseImport(
            "\uFEFFEnabled;Mod Id;Group;Workshop Id\r\nTRUE;Example.Mod;Core;12345\r\nFALSE;Other.Mod;;not-a-link\r\n");

        Assert.IsTrue(result.Success, result.Error);
        Assert.AreEqual(2, result.Entries.Count);

        var first = result.Entries[0];
        Assert.AreEqual("Example.Mod", first.ModId);
        Assert.IsTrue(first.Enabled);
        Assert.AreEqual("Core", first.Group);
        Assert.AreEqual("https://steamcommunity.com/sharedfiles/filedetails/?id=12345", first.WorkshopUrl);
        Assert.AreEqual(ModListExportBuilder.SourceWorkshop, first.Source);

        var second = result.Entries[1];
        Assert.IsFalse(second.Enabled);
        Assert.AreEqual(string.Empty, second.WorkshopUrl);
        Assert.AreEqual(ModListExportBuilder.SourceLocal, second.Source);
    }

    [TestMethod]
    public void ParseImport_AcceptsAliasesAnyCaseBlankEnabledAndTabSeparator()
    {
        var result = ModListExportBuilder.ParseImport(
            "id\tENABLED\tcategory\tnote\ttag\tWorkshop Link\nX.Mod\t\tTools\thello notes\tone, two\thttps://steamcommunity.com/sharedfiles/filedetails/?id=42&from=share\n");

        Assert.IsTrue(result.Success, result.Error);
        var entry = result.Entries[0];
        Assert.IsTrue(entry.Enabled, "blank Enabled means enabled");
        Assert.AreEqual("Tools", entry.Group);
        Assert.AreEqual("hello notes", entry.Notes);
        Assert.AreEqual("one, two", entry.Tags);
        Assert.AreEqual("https://steamcommunity.com/sharedfiles/filedetails/?id=42", entry.WorkshopUrl);
    }

    [TestMethod]
    public void ParseImport_RequiresIdAndEnabledColumns()
    {
        var noId = ModListExportBuilder.ParseImport("Name,Enabled\nThing,TRUE\n");
        Assert.IsFalse(noId.Success);
        Assert.IsTrue(noId.Error!.Contains("Mod Id"), noId.Error);

        var noEnabled = ModListExportBuilder.ParseImport("Mod Id,Name\nThing.Mod,Thing\n");
        Assert.IsFalse(noEnabled.Success);
        Assert.IsTrue(noEnabled.Error!.Contains("Enabled"), noEnabled.Error);

        var empty = ModListExportBuilder.ParseImport("  \r\n ");
        Assert.IsFalse(empty.Success);
    }

    [TestMethod]
    public void ParseImport_BadEnabledValue_NamesModAndValue()
    {
        var result = ModListExportBuilder.ParseImport("Mod Id,Enabled\nBad.Mod,maybe\n");

        Assert.IsFalse(result.Success);
        Assert.IsTrue(result.Error!.Contains("Bad.Mod"), result.Error);
        Assert.IsTrue(result.Error.Contains("maybe"), result.Error);
        Assert.AreEqual(0, result.Entries.Count);
    }

    [TestMethod]
    public void ParseImport_QuotedCellsKeepCommasAndNewlines_andUnguardsFormulaPrefix()
    {
        string csv = "Mod Id,Enabled,Notes,Alias\n" +
            "M.Mod,TRUE,\"line, one\nline two\",'=HYPERLINK(x)\n";

        var result = ModListExportBuilder.ParseImport(csv);

        Assert.IsTrue(result.Success, result.Error);
        Assert.AreEqual("line, one\nline two", result.Entries[0].Notes);
        Assert.AreEqual("=HYPERLINK(x)", result.Entries[0].Alias);
    }

    [TestMethod]
    public void ParseImport_EnforcesRowAndFieldCaps_andReportsThem()
    {
        string header = "Mod Id,Enabled,Group,Alias,Tags\n";
        string manyRows = header + string.Concat(Enumerable.Range(0, ModListExportBuilder.MaxImportRows + 1).Select(i => $"M{i},TRUE\n"));
        var tooMany = ModListExportBuilder.ParseImport(manyRows);
        Assert.IsFalse(tooMany.Success);
        Assert.IsTrue(tooMany.Error!.Contains(ModListExportBuilder.MaxImportRows.ToString()), tooMany.Error);

        string longGroup = new string('g', ModListExportBuilder.MaxGroupLength + 10);
        string longAlias = new string('a', ModListExportBuilder.MaxAliasLength + 10);
        string manyTags = string.Join(",", Enumerable.Range(0, ModListExportBuilder.MaxTagsPerMod + 5).Select(i => $"tag{i}"));
        var capped = ModListExportBuilder.ParseImport($"{header}Cap.Mod,TRUE,{longGroup},{longAlias},\"{manyTags}\"\n");

        Assert.IsTrue(capped.Success, capped.Error);
        var entry = capped.Entries[0];
        Assert.AreEqual(ModListExportBuilder.MaxGroupLength, entry.Group.Length);
        Assert.AreEqual(ModListExportBuilder.MaxAliasLength, entry.Alias.Length);
        Assert.AreEqual(ModListExportBuilder.MaxTagsPerMod, entry.Tags.Split(", ").Length);
        Assert.IsTrue(capped.Warnings.Count >= 3, string.Join(" | ", capped.Warnings));
    }

    [TestMethod]
    public void ParseImport_RejectsOverLongText()
    {
        string text = new string('x', ModListExportBuilder.MaxImportTextLength + 1);
        var result = ModListExportBuilder.ParseImport(text);

        Assert.IsFalse(result.Success);
        Assert.IsTrue(result.Error!.Contains("over"), result.Error);
    }

    [TestMethod]
    public void CanonicalizeWorkshopUrl_rebuilds_digits_only_or_returns_empty()
    {
        const string prefix = "https://steamcommunity.com/sharedfiles/filedetails/?id=";
        Assert.AreEqual(prefix + "999", ModListExportBuilder.CanonicalizeWorkshopUrl("999"));
        Assert.AreEqual(prefix + "42", ModListExportBuilder.CanonicalizeWorkshopUrl(prefix + "42"));
        Assert.AreEqual(prefix + "42", ModListExportBuilder.CanonicalizeWorkshopUrl("https://example.invalid/page?foo=1&id=42"));
        Assert.AreEqual(string.Empty, ModListExportBuilder.CanonicalizeWorkshopUrl("https://example.invalid/no-id-here"));
        Assert.AreEqual(string.Empty, ModListExportBuilder.CanonicalizeWorkshopUrl("0"));
        Assert.AreEqual(string.Empty, ModListExportBuilder.CanonicalizeWorkshopUrl("12a3"));
        Assert.AreEqual(string.Empty, ModListExportBuilder.CanonicalizeWorkshopUrl(new string('9', 25)));
        Assert.AreEqual(string.Empty, ModListExportBuilder.CanonicalizeWorkshopUrl(""));
        Assert.AreEqual(string.Empty, ModListExportBuilder.CanonicalizeWorkshopUrl(null));
    }

    [TestMethod]
    public void EscapeBbCode_neutralizes_user_brackets()
    {
        Assert.AreEqual("[lb]b]Evil[lb]/b]", ModListExportBuilder.EscapeBbCode("[b]Evil[/b]"));
        Assert.AreEqual("plain", ModListExportBuilder.EscapeBbCode("plain"));
    }

    [TestMethod]
    public void PlanImport_counts_and_fills_only_empty_unless_replaced()
    {
        var installed = new List<InstalledModExportInput>
        {
            new() { ModId = "A.Mod", Enabled = true },
            new() { ModId = "B.Mod", Enabled = false },
            new() { ModId = "C.Mod", Enabled = true }
        };
        var entries = new List<ModListImportEntry>
        {
            new() { ModId = "A.Mod", Enabled = false, Group = "Tools", Alias = "Imported alias" },
            new() { ModId = "B.Mod", Enabled = true },
            new() { ModId = "D.Mod", Enabled = true, Group = "NewGrp", Alias = "Dee", WorkshopUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=777" }
        };
        var customGroups = new List<string> { "Core" };
        var assigned = new Dictionary<string, string> { ["A.Mod"] = "Core" };
        var annotations = new Dictionary<string, ModAnnotation>
        {
            ["A.Mod"] = new() { Alias = "Mine", Notes = "keep me" }
        };

        var plan = ModListExportBuilder.PlanImport(entries, installed, assigned, customGroups, annotations, "Unassigned");

        Assert.AreEqual(2, plan.EnabledCount);
        Assert.AreEqual(1, plan.DisabledCount);
        Assert.AreEqual(0, plan.SameCount);
        Assert.AreEqual(1, plan.WillEnableCount);
        Assert.AreEqual(1, plan.WillDisableCount);
        Assert.AreEqual(1, plan.UnlistedCount);
        Assert.AreEqual(1, plan.MissingCount);
        Assert.AreEqual("https://steamcommunity.com/sharedfiles/filedetails/?id=777", plan.Missing[0].WorkshopUrl);
        Assert.AreEqual(ModListExportBuilder.SourceWorkshop, plan.Missing[0].Source);
        Assert.AreEqual(4, plan.ProfileEntries.Count, "every installed mod plus the missing one");
        Assert.IsFalse(plan.ProfileEntries.Single(entry => entry.ModId == "A.Mod").Enabled);
        Assert.IsTrue(plan.ProfileEntries.Single(entry => entry.ModId == "C.Mod").Enabled, "unlisted keeps current state");
        Assert.IsFalse(plan.GroupAssignments.ContainsKey("A.Mod"), "existing group is not overwritten without replace");
        Assert.AreEqual("NewGrp", plan.GroupAssignments["D.Mod"]);
        CollectionAssert.AreEqual(new[] { "NewGrp" }, plan.NewGroups);
        Assert.AreEqual(1, plan.AnnotationChanges.Count, "only the missing mod's alias fills in");
        Assert.AreEqual("D.Mod", plan.AnnotationChanges[0].ModId);
        Assert.AreEqual("Dee", plan.AnnotationChanges[0].Alias);
        Assert.IsNull(plan.AnnotationChanges[0].Notes);

        var replaced = ModListExportBuilder.PlanImport(
            entries, installed, assigned, customGroups, annotations, "Unassigned",
            new ModListImportReplaceOptions { Group = true, Alias = true, Notes = true, Tags = true });

        Assert.AreEqual("Tools", replaced.GroupAssignments["A.Mod"]);
        var aChange = replaced.AnnotationChanges.Single(change => change.ModId == "A.Mod");
        Assert.AreEqual("Imported alias", aChange.Alias);
        Assert.IsNull(aChange.Notes, "blank never clears, even with replace");
    }

    [TestMethod]
    public void PlanImport_duplicate_rows_enable_when_any_row_is_on()
    {
        var installed = new List<InstalledModExportInput> { new() { ModId = "A.Mod", Enabled = false } };
        var entries = new List<ModListImportEntry>
        {
            new() { ModId = "A.Mod", Enabled = false },
            new() { ModId = "A.Mod", Enabled = true }
        };

        var plan = ModListExportBuilder.PlanImport(
            entries, installed, new Dictionary<string, string>(), Array.Empty<string>(), null, "Unassigned");

        Assert.AreEqual(1, plan.WillEnableCount);
        Assert.AreEqual(0, plan.SameCount);
    }

    [TestMethod]
    public void BuildImportPreviewText_escapes_user_mod_names()
    {
        var plan = new ModListImportPlan
        {
            Missing = new List<ModListImportEntry>
            {
                new() { ModId = "Evil.Mod", Name = "[b]Evil[/b]", Enabled = false, WorkshopUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=5" }
            }
        };

        string preview = ModListExportBuilder.BuildImportPreviewText(plan, "Imported [x]");

        Assert.IsTrue(preview.Contains("[lb]b]Evil[lb]/b] (5)"), preview);
        Assert.IsTrue(preview.Contains("Imported [lb]x]"), preview);
        Assert.IsTrue(preview.Contains("(off)"), preview);
    }

    [TestMethod]
    public void BuildImportProfileName_uniquifies_and_strips_old_numbers()
    {
        Assert.AreEqual("Imported profile", ModListExportBuilder.BuildImportProfileName("", Array.Empty<string>()));
        Assert.AreEqual("Imported profile (1)", ModListExportBuilder.BuildImportProfileName(null, new[] { "Imported profile" }));
        Assert.AreEqual("Cool (1)", ModListExportBuilder.BuildImportProfileName("Cool (3)", new[] { "Cool" }));
        Assert.AreEqual("Mine", ModListExportBuilder.BuildImportProfileName("  Mine  ", new[] { "Other" }));
    }

    [TestMethod]
    public void Export_then_import_round_trips_ids_states_groups_and_aliases()
    {
        string csv = ModListExportBuilder.BuildCsv(new[]
        {
            new ModListExportRow
            {
                ModId = "One.Mod", Name = "One", Version = "1.0", Enabled = true,
                Group = "Core", WorkshopUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=10",
                Alias = "uno", Notes = "first"
            },
            new ModListExportRow
            {
                ModId = "Two.Mod", Name = "Two", Version = "2.0", Enabled = false,
                Group = "Unassigned", Alias = string.Empty, Notes = string.Empty
            }
        });

        var result = ModListExportBuilder.ParseImport(csv);

        Assert.IsTrue(result.Success, result.Error);
        Assert.AreEqual(2, result.Entries.Count);
        Assert.AreEqual("One.Mod", result.Entries[0].ModId);
        Assert.IsTrue(result.Entries[0].Enabled);
        Assert.AreEqual("Core", result.Entries[0].Group);
        Assert.AreEqual("uno", result.Entries[0].Alias);
        Assert.AreEqual("first", result.Entries[0].Notes);
        Assert.AreEqual(ModListExportBuilder.SourceWorkshop, result.Entries[0].Source);
        Assert.IsFalse(result.Entries[1].Enabled);
        Assert.AreEqual(string.Empty, result.Entries[1].Group, "exported Unassigned reads back as no group");
    }

    private static string CreateTempDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "BetterModMenuTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
