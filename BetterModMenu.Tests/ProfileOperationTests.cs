using BetterModMenu.Data;
using BetterModMenu.Patches;
using MegaCrit.Sts2.Core.Saves;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BetterModMenu.Tests;

[TestClass]
public class ProfileOperationTests
{
    [TestInitialize]
    public void SetUp()
    {
        ProfileManager.Profiles =
        [
            new() { Name = "First", DisabledMods = ["a"] },
            new() { Name = "Middle", DisabledMods = ["b"] },
            new() { Name = "Last", DisabledMods = ["a", "b"] }
        ];
        ProfileManager.FailSavesRemaining = 0;
        SaveManager.Instance = new SaveManager
        {
            SettingsSave = new FakeSettingsSave
            {
                ModSettings = new FakeModSettings
                {
                    ModList = [new() { Id = "a", IsEnabled = true }, new() { Id = "b", IsEnabled = false }]
                }
            }
        };
    }

    [TestMethod]
    [DataRow(0, "Middle")]
    [DataRow(1, "Last")]
    [DataRow(2, "Middle")]
    public void DeleteSelectsAndPersistsReplacement(int index, string replacement)
    {
        ProfileManager.CurrentProfileIndex = index;
        Assert.IsTrue(ModdingScreenProfileOps.TryDeleteCurrentProfile(out var selected));
        Assert.AreEqual(replacement, selected!.Name);
        Assert.AreEqual(replacement, ProfileManager.CurrentProfile.Name);
        CollectionAssert.AreEqual(ProfileManager.Profiles.Select(profile => profile.Name).ToArray(), ProfileManager.SavedProfileNames.ToArray());
        foreach (var mod in SaveManager.Instance!.SettingsSave!.ModSettings!.ModList)
            Assert.AreEqual(!selected.DisabledMods.Contains(mod.Id), mod.IsEnabled);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeleteRestoresProfilesAndModStatesWhenPersistenceFails(bool failGameSettings)
    {
        ProfileManager.CurrentProfileIndex = 1;
        if (failGameSettings)
            SaveManager.Instance!.FailSavesRemaining = 1;
        else
            ProfileManager.FailSavesRemaining = 1;

        Assert.IsFalse(ModdingScreenProfileOps.TryDeleteCurrentProfile(out _));
        CollectionAssert.AreEqual(new[] { "First", "Middle", "Last" }, ProfileManager.Profiles.Select(profile => profile.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "First", "Middle", "Last" }, ProfileManager.SavedProfileNames.ToArray());
        Assert.AreEqual(1, ProfileManager.CurrentProfileIndex);
        Assert.IsTrue(ProfileManager.CurrentProfile.DisabledMods.SetEquals(["b"]));
        CollectionAssert.AreEqual(new[] { true, false }, SaveManager.Instance!.SettingsSave!.ModSettings!.ModList.Select(mod => mod.IsEnabled).ToArray());
        CollectionAssert.AreEqual(new[] { true, false }, SaveManager.Instance.SavedEnabledStates.ToArray());
    }

    [TestMethod]
    public void SelectionSnapshotsCurrentModsBeforeSwitching()
    {
        ProfileManager.CurrentProfileIndex = 0;
        Assert.IsTrue(ModdingScreenProfileOps.TryApplyProfileSelection(1, true, out var selected));
        Assert.IsTrue(ProfileManager.Profiles[0].DisabledMods.SetEquals(["b"]));
        Assert.AreEqual("Middle", selected!.Name);
        CollectionAssert.AreEqual(new[] { true, false }, SaveManager.Instance!.SavedEnabledStates.ToArray());
    }

    [TestMethod]
    public void DeleteKeepsLastProfile()
    {
        ProfileManager.Profiles = [new ModProfile { Name = "Only" }];
        ProfileManager.CurrentProfileIndex = 0;
        Assert.IsFalse(ModdingScreenProfileOps.TryDeleteCurrentProfile(out _));
        Assert.AreEqual("Only", ProfileManager.CurrentProfile.Name);
    }

    [TestMethod]
    public void ApplyRespectsSourceSplitForSameModId()
    {
        ProfileManager.Profiles[0].Mods =
        [
            new() { Id = "a", Source = "ModsDirectory", Enabled = false },
            new() { Id = "a", Source = "SteamWorkshop", Enabled = true },
            new() { Id = "b", Source = "None", Enabled = true }
        ];
        SaveManager.Instance!.SettingsSave!.ModSettings!.ModList =
        [
            new() { Id = "a", Source = "ModsDirectory", IsEnabled = true },
            new() { Id = "a", Source = "SteamWorkshop", IsEnabled = false },
            new() { Id = "b", Source = "None", IsEnabled = false }
        ];

        Assert.IsTrue(ModdingScreenProfileOps.TryApplyProfileSelection(0, false, out _));
        CollectionAssert.AreEqual(new[] { false, true, true }, SaveManager.Instance.SavedEnabledStates.ToArray());
    }

    [TestMethod]
    public void ApplyLeavesUnseenCopiesAsTheyAreInTheGameList()
    {
        ProfileManager.Profiles[0].Mods =
        [
            new() { Id = "a", Source = "ModsDirectory", Enabled = false }
        ];
        SaveManager.Instance!.SettingsSave!.ModSettings!.ModList =
        [
            new() { Id = "a", Source = "ModsDirectory", IsEnabled = true },
            new() { Id = "a", Source = "SteamWorkshop", IsEnabled = false },
            new() { Id = "b", Source = "None", IsEnabled = false }
        ];

        Assert.IsTrue(ModdingScreenProfileOps.TryApplyProfileSelection(0, false, out _));
        // The Workshop copy and mod b are unseen by the profile: not flipped on.
        CollectionAssert.AreEqual(new[] { false, false, false }, SaveManager.Instance.SavedEnabledStates.ToArray());
    }

    [TestMethod]
    public void SnapshotOnSwitchCapturesSourceSplitAndKeepsUninstalledEntries()
    {
        ProfileManager.Profiles[0].Mods =
        [
            new() { Id = "ghost", Source = "ModsDirectory", Enabled = false }
        ];
        SaveManager.Instance!.SettingsSave!.ModSettings!.ModList =
        [
            new() { Id = "a", Source = "ModsDirectory", IsEnabled = true },
            new() { Id = "a", Source = "SteamWorkshop", IsEnabled = false },
            new() { Id = "b", Source = "None", IsEnabled = false }
        ];

        Assert.IsTrue(ModdingScreenProfileOps.TryApplyProfileSelection(1, true, out _));

        var snapshot = ProfileManager.Profiles[0];
        Assert.IsTrue(snapshot.Mods.Any(entry => entry.Id == "ghost" && !entry.Enabled));
        Assert.IsTrue(snapshot.Mods.Any(entry => entry.Id == "a" && entry.Source == "ModsDirectory" && entry.Enabled));
        Assert.IsTrue(snapshot.Mods.Any(entry => entry.Id == "a" && entry.Source == "SteamWorkshop" && !entry.Enabled));
        Assert.IsTrue(snapshot.DisabledMods.SetEquals(["a", "b", "ghost"]));
    }

    [TestMethod]
    public void NormalizeIssuesGuidsDropsBadProfilesDedupesAndResyncsLegacySet()
    {
        var knownId = Guid.NewGuid();
        var saveData = new ProfileSaveData
        {
            Profiles =
            [
                null!,
                new ModProfile { Name = "   " },
                new ModProfile
                {
                    Id = knownId,
                    Name = "One",
                    DisabledMods = ["stale"],
                    Mods =
                    [
                        null!,
                        new() { Id = " ", Source = "None", Enabled = true },
                        new() { Id = "a", Source = "SteamWorkshop", Enabled = false },
                        new() { Id = "a", Source = "SteamWorkshop", Enabled = true },
                        new() { Id = "ghost", Source = "ModsDirectory", Enabled = false }
                    ]
                },
                new ModProfile { Id = knownId, Name = "DuplicateGuid" },
                new ModProfile { Name = "Two" }
            ]
        };

        var normalized = ProfileSaveStorage.Normalize(saveData);

        Assert.AreEqual(2, normalized.Profiles.Count);
        Assert.AreEqual(knownId, normalized.Profiles[0].Id);
        Assert.AreNotEqual(Guid.Empty, normalized.Profiles[1].Id);
        Assert.AreEqual(2, normalized.Profiles[0].Mods.Count);
        Assert.IsTrue(normalized.Profiles[0].DisabledMods.SetEquals(["a", "ghost"]));
    }

    [TestMethod]
    public void NormalizeDerivesWildcardEntriesFromLegacyDisabledMods()
    {
        var saveData = new ProfileSaveData
        {
            Profiles = [new ModProfile { Name = "Legacy", DisabledMods = ["b", "a"] }]
        };

        var normalized = ProfileSaveStorage.Normalize(saveData);

        CollectionAssert.AreEqual(new[] { "a", "b" }, normalized.Profiles[0].Mods.Select(entry => entry.Id).ToArray());
        Assert.IsTrue(normalized.Profiles[0].Mods.All(entry => entry.Source == string.Empty && !entry.Enabled));
        Assert.IsTrue(normalized.Profiles[0].DisabledMods.SetEquals(["a", "b"]));
    }

    [TestMethod]
    public void DeriveFromLegacyDisabledPreservesGameSplitAndUninstalledDisabledIds()
    {
        var derived = ProfileStateRules.DeriveModsFromLegacyDisabled(
            ["off-mod"],
            [
                new() { Id = "x", Source = "ModsDirectory", Enabled = true },
                new() { Id = "x", Source = "SteamWorkshop", Enabled = false },
                new() { Id = "y", Source = "None", Enabled = false }
            ]);

        Assert.IsTrue(derived.Any(entry => entry.Id == "x" && entry.Source == "ModsDirectory" && entry.Enabled));
        Assert.IsTrue(derived.Any(entry => entry.Id == "x" && entry.Source == "SteamWorkshop" && !entry.Enabled));
        Assert.IsTrue(derived.Any(entry => entry.Id == "y" && entry.Enabled));
        Assert.IsTrue(derived.Any(entry => entry.Id == "off-mod" && entry.Source == string.Empty && !entry.Enabled));
    }

    [TestMethod]
    public void TryWritePersistsSourceEntriesAndLegacyDisabledSetTogether()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            var saveData = new ProfileSaveData
            {
                Profiles =
                [
                    new ModProfile
                    {
                        Id = Guid.NewGuid(),
                        Name = "Split",
                        Mods =
                        [
                            new() { Id = "a", Source = "ModsDirectory", Enabled = true },
                            new() { Id = "a", Source = "SteamWorkshop", Enabled = false }
                        ],
                        DisabledMods = ["a"]
                    }
                ]
            };

            Assert.IsTrue(ProfileSaveStorage.TryWrite(savePath, saveData, out string? error), error);
            string json = File.ReadAllText(savePath);
            StringAssert.Contains(json, "\"Mods\"");
            StringAssert.Contains(json, "\"SteamWorkshop\"");
            StringAssert.Contains(json, "\"DisabledMods\"");

            var loaded = ProfileSaveStorage.LoadOrDefault(savePath);
            Assert.AreEqual(2, loaded.Profiles[0].Mods.Count);
            Assert.IsTrue(loaded.Profiles[0].DisabledMods.Contains("a"));
            Assert.AreEqual(saveData.Profiles[0].Id, loaded.Profiles[0].Id);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void RenameRejectsEmptyAndDuplicateNames()
    {
        ProfileManager.CurrentProfileIndex = 0;
        Assert.IsFalse(ModdingScreenProfileOps.TryRenameCurrentProfile("   "));
        Assert.IsFalse(ModdingScreenProfileOps.TryRenameCurrentProfile("Middle"));
        Assert.AreEqual("First", ProfileManager.CurrentProfile.Name);
    }

    [TestMethod]
    public void RenameUsesOrdinalComparisonLikeGroupRules()
    {
        ProfileManager.CurrentProfileIndex = 0;
        Assert.IsTrue(ModdingScreenProfileOps.TryRenameCurrentProfile("first"));
        Assert.AreEqual("first", ProfileManager.CurrentProfile.Name);
        Assert.AreEqual("first", ProfileManager.SavedProfileNames[0]);
    }

    [TestMethod]
    public void RenameToOwnNameSucceedsWithoutSaving()
    {
        ProfileManager.CurrentProfileIndex = 0;
        ProfileManager.FailSavesRemaining = 1;

        Assert.IsTrue(ModdingScreenProfileOps.TryRenameCurrentProfile(" First "));
        Assert.AreEqual("First", ProfileManager.CurrentProfile.Name);
        Assert.AreEqual(1, ProfileManager.FailSavesRemaining);
    }

    [TestMethod]
    public void LoadWithRecoverySetsCorruptFileAsideAndLoadsNewestBackup()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            File.WriteAllText(savePath, "{broken");
            string backupDirectory = Path.Combine(tempDirectory, "backups");
            Directory.CreateDirectory(backupDirectory);
            File.WriteAllText(
                Path.Combine(backupDirectory, "mod_profiles.20260101-000000.manual.json5"),
                """{"Profiles":[{"Name":"Recovered","DisabledMods":["a"]}]}""");

            var loaded = ProfileSaveStorage.LoadWithRecovery(
                savePath, [".json5", ".json"], RecoveryTimestamp(),
                out bool recovered, out bool readOnly, out string? brokenPath);

            Assert.IsTrue(recovered);
            Assert.IsFalse(readOnly);
            Assert.AreEqual("Recovered", loaded.Profiles[0].Name);
            Assert.IsNotNull(brokenPath);
            Assert.AreEqual("{broken", File.ReadAllText(brokenPath!));
            Assert.IsFalse(File.Exists(savePath));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void LoadWithRecoveryWithoutBackupReturnsFreshAfterSetAside()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            File.WriteAllText(savePath, "{broken");

            var loaded = ProfileSaveStorage.LoadWithRecovery(
                savePath, [".json5", ".json"], RecoveryTimestamp(),
                out bool recovered, out bool readOnly, out string? brokenPath);

            Assert.IsFalse(recovered);
            Assert.IsFalse(readOnly);
            Assert.AreEqual(0, loaded.Profiles.Count);
            Assert.IsNotNull(brokenPath);
            Assert.IsTrue(File.Exists(brokenPath!));
            Assert.IsFalse(File.Exists(savePath));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void LoadWithRecoveryLeavesValidFileUntouched()
    {
        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            File.WriteAllText(savePath, """{"Profiles":[{"Name":"Fine","DisabledMods":[]}]}""");

            var loaded = ProfileSaveStorage.LoadWithRecovery(
                savePath, [".json5", ".json"], RecoveryTimestamp(),
                out bool recovered, out bool readOnly, out string? brokenPath);

            Assert.IsFalse(recovered);
            Assert.IsFalse(readOnly);
            Assert.IsNull(brokenPath);
            Assert.AreEqual("Fine", loaded.Profiles[0].Name);
            Assert.IsTrue(File.Exists(savePath));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [TestMethod]
    public void LoadWithRecoveryWhenSetAsideFailsLoadsBackupReadOnly()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("File locking semantics differ off Windows.");

        string tempDirectory = CreateTempDirectory();
        try
        {
            string savePath = Path.Combine(tempDirectory, "mod_profiles.json5");
            File.WriteAllText(savePath, "{broken");
            string backupDirectory = Path.Combine(tempDirectory, "backups");
            Directory.CreateDirectory(backupDirectory);
            File.WriteAllText(
                Path.Combine(backupDirectory, "mod_profiles.20260101-000000.manual.json5"),
                """{"Profiles":[{"Name":"Recovered","DisabledMods":[]}]}""");

            using var locked = new FileStream(savePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var loaded = ProfileSaveStorage.LoadWithRecovery(
                savePath, [".json5", ".json"], RecoveryTimestamp(),
                out bool recovered, out bool readOnly, out string? brokenPath);

            Assert.IsTrue(recovered);
            Assert.IsTrue(readOnly);
            Assert.IsNull(brokenPath);
            Assert.AreEqual("Recovered", loaded.Profiles[0].Name);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    private static DateTimeOffset RecoveryTimestamp() => new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static string CreateTempDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "bmm-profile-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
