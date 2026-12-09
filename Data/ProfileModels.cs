namespace BetterModMenu.Data;

public class ModProfile
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "Default";
    // Source-aware snapshot: one entry per (mod id, source). Source is the game ModSource enum
    // name ("None", "ModsDirectory", "SteamWorkshop"); "" is a legacy wildcard matching any source.
    // Uninstalled mods keep their entries so reinstalling restores the saved on/off state.
    public List<ProfileModEntry> Mods { get; set; } = new();
    // Legacy view, still written for downgrade/competitor-importer compatibility:
    // ids disabled in any source. Kept in sync from Mods by snapshot/normalize.
    public HashSet<string> DisabledMods { get; set; } = new();
}

public class ProfileModEntry
{
    public string Id { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

public class ProfileSaveData
{
    public List<ModProfile> Profiles { get; set; } = new();
    public int CurrentProfileIndex { get; set; } = 0;

    public List<string> CustomGroups { get; set; } = new();
    public Dictionary<string, string> ModGroups { get; set; } = new();
    public HashSet<string> CollapsedGroups { get; set; } = new();
    public TutorialState Tutorial { get; set; } = new();
    public CloudBackupSettings CloudBackups { get; set; } = new();
    public ModNameStyleSettings ModNameStyles { get; set; } = new();
    public Dictionary<string, ModAnnotation> ModAnnotations { get; set; } = new();
}

public class ModAnnotation
{
    public string Alias { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    // Additive: old save files without Tags load as empty (null from JSON is treated as empty).
    public List<string> Tags { get; set; } = new();
}

public class ModNameStyleSettings
{
    public bool Enabled { get; set; } = true;
    public bool UseDefaultTagFormats { get; set; } = true;
    public Dictionary<string, string> TagFormats { get; set; } = new();
    public List<string> TagPriority { get; set; } = new();
    public HashSet<string> DisabledTags { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ModFormats { get; set; } = new();
}
