using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Xml.Linq;
using Multiplayer.Client.Patches;

namespace HskLab;

internal static class PerformanceOptimizerCompatibility
{
    internal const string Package = "taranchuk.performanceoptimizer";
    internal const string SettingsFile = "Mod_Performance Optimizer_PerformanceOptimizerMod.xml";
    private const string SettingsClass = "PerformanceOptimizer.PerformanceOptimizerSettings";
    private const string SpeedControls = "PerformanceOptimizer.Optimization_DoPlaySettings_DoTimespeedControls";
    private static readonly string[] SpeedFlags = { "hideSpeedButtons", "disableSpeedButtons" };

    internal sealed record Inventory(string Sha256, string[] Options)
    {
        internal bool Reviewed => Sha256 == HskPerformanceOptimizerPolicy.ReviewedSha256;
        internal bool Allows(string option) => Reviewed && HskPerformanceOptimizerPolicy.Allows(option);
    }

    internal static Inventory ReadInventory(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        string sha256 = Convert.ToHexString(sha.ComputeHash(stream));
        stream.Position = 0;
        using var image = new PEReader(stream);
        var metadata = image.GetMetadataReader();
        string Name(TypeDefinition definition) =>
            $"{metadata.GetString(definition.Namespace)}.{metadata.GetString(definition.Name)}";

        var parent = metadata.TypeDefinitions.FirstOrDefault(handle =>
            Name(metadata.GetTypeDefinition(handle)) == "PerformanceOptimizer.Optimization");
        if (parent.IsNil)
            throw new InvalidDataException($"Performance Optimizer has no Optimization base class in {path}.");

        bool Inherits(TypeDefinition definition)
        {
            while (!definition.BaseType.IsNil && definition.BaseType.Kind == HandleKind.TypeDefinition)
            {
                var handle = (TypeDefinitionHandle)definition.BaseType;
                if (handle == parent)
                    return true;
                definition = metadata.GetTypeDefinition(handle);
            }
            return false;
        }

        var options = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition)
            .Where(type => (type.Attributes & TypeAttributes.Abstract) == 0 && Inherits(type))
            .Select(Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        return new Inventory(sha256, options);
    }

    internal static void Configure(string path, Inventory inventory)
    {
        var document = File.Exists(path) ? XDocument.Load(path) : new XDocument(new XElement("SettingsBlock"));
        var original = document.ToString(SaveOptions.DisableFormatting);
        var root = document.Root!;
        var settings = root.Element("ModSettings");
        if (root.Name != "SettingsBlock" || (settings != null && Settings(root) == null))
            throw new InvalidDataException($"Unrecognized Performance Optimizer settings in {path}.");

        if (settings == null)
        {
            settings = new XElement("ModSettings", new XAttribute("Class", SettingsClass));
            root.Add(settings);
        }
        settings.SetElementValue("overviewLetterSent", "True");
        var optimizations = settings.Element("optimizations");
        if (optimizations == null)
        {
            optimizations = new XElement("optimizations");
            settings.Add(optimizations);
        }
        foreach (string option in ConfiguredOptions(inventory, optimizations).Where(option => !inventory.Allows(option)))
        {
            var entries = Entries(optimizations, option).ToArray();
            if (entries.Length == 0)
            {
                entries = new[] { new XElement("li", new XAttribute("Class", option)) };
                optimizations.Add(entries[0]);
            }
            foreach (var entry in entries)
            {
                entry.SetElementValue("enabled", "False");
                if (option == SpeedControls)
                    foreach (string flag in SpeedFlags.Where(flag => entry.Element(flag) != null))
                        entry.SetElementValue(flag, "False");
            }
        }
        if (document.ToString(SaveOptions.DisableFormatting) != original)
            document.Save(path);
    }

    internal static IEnumerable<string> UnsafeSettings(XElement? root, Inventory inventory)
    {
        var settings = Settings(root);
        if (!FlagIs(settings?.Element("overviewLetterSent"), true))
            yield return "overview letter suppression";
        var optimizations = settings?.Element("optimizations");
        foreach (string option in ConfiguredOptions(inventory, optimizations).Where(option => !inventory.Allows(option)))
            if (!Disabled(optimizations, option))
                yield return option;
    }

    internal static void WriteReport(string path, Inventory inventory, XElement? host, XElement? client)
    {
        using var writer = File.CreateText(path);
        writer.WriteLine("Option\tPolicy\tHost\tClient\tSource\tAssembly SHA-256");
        var left = Settings(host)?.Element("optimizations");
        var right = Settings(client)?.Element("optimizations");
        var installed = inventory.Options.ToHashSet(StringComparer.Ordinal);
        foreach (string name in ConfiguredOptions(inventory, left).Union(ConfiguredOptions(inventory, right), StringComparer.Ordinal))
        {
            bool allowed = inventory.Allows(name);
            string State(XElement? options) => Disabled(options, name) ? "Disabled" : allowed ? "Permitted by settings" : "Unsafe";
            string source = installed.Contains(name) ? "Assembly" : "Settings only";
            writer.WriteLine($"{name}\t{(allowed ? "Allow" : "Block")}\t{State(left)}\t{State(right)}\t{source}\t{inventory.Sha256}");
        }
    }

    private static XElement? Settings(XElement? root) =>
        root?.Name == "SettingsBlock" && root.Element("ModSettings") is { } settings &&
        (string?)settings.Attribute("Class") == SettingsClass ? settings : null;

    private static IEnumerable<string> ConfiguredOptions(Inventory inventory, XElement? optimizations) =>
        inventory.Options.Union((optimizations?.Elements("li") ?? Enumerable.Empty<XElement>())
            .Select(entry => (string?)entry.Attribute("Class")).OfType<string>(), StringComparer.Ordinal);

    private static IEnumerable<XElement> Entries(XElement? optimizations, string name) =>
        optimizations?.Elements("li").Where(entry => (string?)entry.Attribute("Class") == name) ?? Enumerable.Empty<XElement>();

    private static bool Disabled(XElement? optimizations, string name)
    {
        var entries = Entries(optimizations, name).ToArray();
        return entries.Length > 0 && entries.All(entry => FlagIs(entry.Element("enabled"), false) &&
            (name != SpeedControls || SpeedFlags.All(flag => entry.Element(flag) == null || FlagIs(entry.Element(flag), false))));
    }

    private static bool FlagIs(XElement? flag, bool expected) => bool.TryParse((string?)flag, out bool value) && value == expected;
}
