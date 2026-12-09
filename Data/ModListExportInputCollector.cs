using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Saves;

namespace BetterModMenu.Data;

internal static class ModListExportInputCollector
{
    // Inputs in the game's ModList load order (the settings list is the truth for
    // order and enabled state); live mods the settings list does not name keep
    // their relative order after the listed ones.
    public static List<InstalledModExportInput> Collect(IEnumerable<string> manifestExtensions)
    {
        var enabledById = new Dictionary<string, bool>(System.StringComparer.Ordinal);
        var loadOrderById = new Dictionary<string, int>(System.StringComparer.Ordinal);
        var settingsMods = SaveManager.Instance?.SettingsSave?.ModSettings?.ModList;
        if (settingsMods != null)
        {
            for (int i = 0; i < settingsMods.Count; i++)
            {
                var mod = settingsMods[i];
                if (!string.IsNullOrWhiteSpace(mod.Id))
                {
                    enabledById[mod.Id] = mod.IsEnabled;
                    if (!loadOrderById.ContainsKey(mod.Id))
                        loadOrderById[mod.Id] = i;
                }
            }
        }

        var inputs = new List<InstalledModExportInput>();
        var liveMods = MegaCrit.Sts2.Core.Modding.ModManager.Mods;
        if (liveMods == null)
            return inputs;

        foreach (var mod in liveMods)
        {
            string modId = mod.manifest?.id ?? string.Empty;
            if (string.IsNullOrWhiteSpace(modId))
                continue;

            string manifestPath = ModInstallPathResolver.TryGetDirectoryFromPath(mod.path, out string directory)
                ? ManifestScanner.FindManifestPath(directory, modId, manifestExtensions) ?? string.Empty
                : string.Empty;
            SteamWorkshopLinkResolver.TryGetWorkshopUrl(mod.path, out string workshopUrl);

            inputs.Add(new InstalledModExportInput
            {
                ModId = modId,
                Enabled = !enabledById.TryGetValue(modId, out bool isEnabled) || isEnabled,
                ManifestPath = manifestPath,
                WorkshopUrl = workshopUrl,
                Source = workshopUrl.Length > 0 ? ModListExportBuilder.SourceWorkshop : ModListExportBuilder.SourceLocal
            });
        }

        return inputs
            .OrderBy(input => loadOrderById.TryGetValue(input.ModId, out int loadOrder) ? loadOrder : int.MaxValue)
            .ToList();
    }
}
