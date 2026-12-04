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
        if (!string.Equals(packageId, "unlimitedhugs.hugslib", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(fileName, "ModSettings", StringComparison.Ordinal) ||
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

    private static bool IsEmpty(XElement element) => !element.HasAttributes && element.FirstNode == null;
}
