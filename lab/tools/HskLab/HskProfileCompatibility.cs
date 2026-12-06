using System.Reflection;
using System.Xml.Linq;

namespace HskLab;

internal static class HskProfileCompatibility
{
    internal const string FishSettingsFile = "Mod_Performance-Fish_PerformanceFishMod.xml";
    private const string FishPackage = "bs.performance";
    private const string FishSettingsClass = "PerformanceFish.FishSettings";
    private static readonly string[] ListerPatches =
    {
        "AddPatch", "RemovePatch", "ContainsPatch", "ClearPatch", "GetThingsOfTypePatch", "GetThingsOfTypeIntoListPatch",
    };

    internal static void Apply(string game, string config, string role)
    {
        if (role == "Solo" || !XDocument.Load(Path.Combine(config, "ModsConfig.xml"))
            .Descendants("activeMods").Elements("li").Any(item => string.Equals(item.Value, FishPackage, StringComparison.OrdinalIgnoreCase)))
            return;

        var assembly = Path.Combine(game, "Mods", "Performance-Fish", "1.5", "Assemblies", "PerformanceFish.dll");
        if (File.Exists(assembly))
            ConfigureFishLister(Path.Combine(config, FishSettingsFile), AssemblyName.GetAssemblyName(assembly).Version!);
    }

    internal static void ConfigureFishLister(string path, Version version)
    {
        bool exists = File.Exists(path);
        var document = exists ? XDocument.Load(path) : new XDocument(new XElement("SettingsBlock"));
        var original = exists ? document.ToString(SaveOptions.DisableFormatting) : null;
        var root = document.Root ?? throw new InvalidDataException("Performance Fish settings have no root element.");
        var settings = root.Element("ModSettings");
        if (root.Name != "SettingsBlock" || (settings != null && (string?)settings.Attribute("Class") != FishSettingsClass))
            throw new InvalidDataException($"Unrecognized Performance Fish settings in {path}.");
        if (settings == null)
        {
            settings = new XElement("ModSettings", new XAttribute("Class", FishSettingsClass));
            root.Add(settings);
        }

        // FishSettings ignores the patch flags in settings from an older assembly version.
        if (!Version.TryParse((string?)settings.Element("Version"), out var saved) || saved < version)
            settings.SetElementValue("Version", version.ToString());
        foreach (string patch in ListerPatches)
        {
            string name = $"Listers.ThingsPrepatches.{patch}";
            var entry = settings.Element(name);
            if (entry == null)
            {
                entry = new XElement(name);
                settings.Add(entry);
            }
            entry.SetElementValue("enabled", "False");
        }
        if (document.ToString(SaveOptions.DisableFormatting) != original)
            document.Save(path);
    }
}
