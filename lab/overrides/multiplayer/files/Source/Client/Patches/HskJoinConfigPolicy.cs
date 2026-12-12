using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Multiplayer.Client.Patches;

internal static class HskJoinConfigPolicy
{
    internal static bool IsLocalAppearance(string packageId) =>
        string.Equals(packageId, "skyarkhangel.rimthemeslite", StringComparison.OrdinalIgnoreCase);

    internal static string NormalizeForComparison(string packageId, string fileName, string contents)
    {
        bool preview = string.Equals(packageId, "m00nl1ght.mappreview", StringComparison.OrdinalIgnoreCase) && fileName == "MapPreviewMod";
        bool analyzer = string.Equals(packageId, "dubwise.dubsperformanceanalyzer.steam", StringComparison.OrdinalIgnoreCase) && fileName == "Modbase";
        bool combat = string.Equals(packageId, "ceteam.combatextended", StringComparison.OrdinalIgnoreCase) && fileName == "Controller";
        if ((!preview && !analyzer && !combat && (!string.Equals(packageId, "unlimitedhugs.hugslib", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(fileName, "ModSettings", StringComparison.Ordinal))) ||
            string.IsNullOrWhiteSpace(contents))
            return contents;

        try
        {
            using var input = new StringReader(contents);
            using var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 8 * 1024 * 1024,
            });
            var settings = XElement.Load(reader);
            // XmlReader retains indentation after an ignored setting is removed.
            // Strip only container formatting, preserving text inside individual settings.
            foreach (var container in settings.DescendantsAndSelf().Where(node => node.HasElements).ToList())
            {
                var text = container.Nodes().OfType<XText>().ToList();
                if (text.All(node => node is not XCData && string.IsNullOrWhiteSpace(node.Value)))
                    text.Remove();
            }
            if (combat)
            {
                var block = settings.Element("ModSettings");
                if (settings.Name != "SettingsBlock" || (string)block?.Attribute("Class") != "CombatExtended.Settings")
                    return contents;
                block.Elements("ShowTutorialPopup").Remove();
                // CE writes these defaults explicitly after opening the settings window.
                foreach (var field in new[] { "explosionPenMultiplier", "explosionFalloffFactor", "medicineSearchRadius" })
                {
                    var value = block.Element(field);
                    if (value == null || value.HasAttributes || value.HasElements || block.Elements(field).Skip(1).Any())
                        continue;
                    if (decimal.TryParse(value.Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out decimal number) &&
                        number == (field == "medicineSearchRadius" ? 5 : 1))
                        value.Remove();
                }
                return settings.ToString(SaveOptions.DisableFormatting);
            }
            if (preview)
            {
                var block = settings.Element("ModSettings");
                if (settings.Name != "SettingsBlock" || (string)block?.Attribute("Class") != "MapPreview.MapPreviewSettings")
                    return contents;
                block.Elements("PreviewWindowSize").Remove();
                block.Elements("PreviewWindowPos").Remove();
                block.Elements("ToolbarWindowPos").Remove();
                if (block.Attributes().Count() == 1 && OnlyIndentation(block)) block.Remove();
                return IsEmpty(settings) ? null : settings.ToString(SaveOptions.DisableFormatting);
            }
            if (analyzer)
            {
                var block = settings.Element("ModSettings");
                if (settings.Name != "SettingsBlock" || (string)block?.Attribute("Class") != "Analyzer.Settings")
                    return contents;
                foreach (string field in new[] { "showMax", "showAxis", "showGrid", "columnSettings", "timeColour",
                    "callsColour", "GraphCol", "dnspyPath", "updatesPerSecond", "showMainTabIcon", "longFormNames" })
                    block.Elements(field).Remove();
                foreach (string field in new[] { "SavedPatches_Update", "SavedPatches_Tick" })
                    block.Elements(field).Where(IsEmpty).Remove();
                block.Elements("allEnabled").Where(flags => !flags.HasAttributes &&
                    flags.Nodes().All(node => node is XElement item
                        ? item.Name == "li" && !item.HasAttributes && !item.HasElements &&
                            bool.TryParse(item.Value, out var enabled) && !enabled
                        : node is XText text && string.IsNullOrWhiteSpace(text.Value))).Remove();
                if (block.Attributes().Count() == 1 && OnlyIndentation(block)) block.Remove();
                return IsEmpty(settings) ? null : settings.ToString(SaveOptions.DisableFormatting);
            }
            if (settings.Name != "settings")
                return contents;

            // HugsLib also stores settings owned by other mods in this file.
            foreach (var hugsLib in settings.Elements("HugsLib"))
            {
                hugsLib.Elements("quickstartSettings").Remove();
                hugsLib.Elements("logPublisherSettings").Remove();
            }
            settings.Elements("HugsLib").Where(IsEmpty).Remove();
            return settings.ToString(SaveOptions.DisableFormatting);
        }
        catch (XmlException)
        {
            return contents;
        }
    }

    private static bool OnlyIndentation(XElement element) =>
        element.Nodes().All(node => node is XText text && string.IsNullOrWhiteSpace(text.Value));
    private static bool IsEmpty(XElement element) => !element.HasAttributes && OnlyIndentation(element);
}
