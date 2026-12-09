using System.Xml.Linq;

namespace HskLab;

internal static class QuicktestNativeControls
{
    internal const string Package = "hsk.lab.nativecontrols";
    internal const string Prefix = "HSKLabNative_";

    // Copy these controls from the installed game, after CE has replaced the playable turret definitions.
    internal static XElement Definitions(XElement turrets, XElement shells, XElement furniture)
    {
        string[] selected = { "BaseWeaponTurret", "BaseArtilleryWeapon", "BaseArtilleryBuilding", "Turret_Mortar",
            "Artillery_Mortar", "Turret_RocketswarmLauncher", "Gun_RocketswarmLauncher", "Proj_Rocket",
            "ShellBase", "MakeableShellBase", "Shell_HighExplosive", "Bullet_Shell_HighExplosive", "LampBase", "SunLamp" };
        var keys = selected.ToHashSet(StringComparer.Ordinal);
        var defs = turrets.Elements("ThingDef").Concat(shells.Elements("ThingDef")).Concat(furniture.Elements("ThingDef")).ToArray();
        var value = new XElement("value");
        foreach (string key in selected)
        {
            var def = new XElement(defs.Single(d => (string?)d.Element("defName") == key || (string?)d.Attribute("Name") == key));
            foreach (var attr in def.Attributes().Where(a => keys.Contains(a.Value))) attr.Value = Prefix + attr.Value;
            foreach (var leaf in def.Descendants().Where(node => !node.HasElements && keys.Contains(node.Value)))
                leaf.Value = Prefix + leaf.Value;
            foreach (string field in new[] { "designationCategory", "costList", "researchPrerequisites", "recipeMaker", "thingSetMakerTags" })
                def.Element(field)?.Remove();
            def.Element("building")?.Element("buildingTags")?.Remove();
            // The reload regression stocks the chamber directly. Its test mortar needs no replaceable barrel.
            if (key == "Turret_Mortar")
                def.Element("comps")?.Elements("li").Where(comp => (string?)comp.Attribute("Class") == "CompProperties_Refuelable").Remove();
            if (key == "Artillery_Mortar")
                def.Descendants("disallowedThingDefs").Remove();
            value.Add(def);
        }
        value.Add(new XElement("PreceptDef", new XAttribute("ParentName", "PreceptRoleSingleBase"),
            new XElement("defName", Prefix + "Role"), new XElement("label", "test coordinator"),
            // Empty single-holder roles always add ChooseRoleHint to the native confirmation dialog.
            new XElement("preceptClass", "Precept_RoleMulti"),
            new XElement("description", "Temporary role for the two-player assignment check."),
            new XElement("iconPath", "UI/Roles/Moralist"), new XElement("nameMaker", "NamerRoleMoralist"),
            new XElement("roleRequirements", new XAttribute("Inherit", "False"),
                new XElement("li", new XAttribute("Class", "RoleRequirement_SameIdeo"),
                    new XElement("labelKey", "RoleRequirementLabelSameIdeo"))),
            new XElement("activationBelieverCount", 0), new XElement("deactivationBelieverCount", -1),
            new XElement("canGenerateAsSpecialPrecept", false)));
        return new XElement("Patch", new XElement("Operation", new XAttribute("Class", "PatchOperationAdd"),
            new XElement("xpath", "Defs"), value));
    }

    internal static void Install(string run)
    {
        string game = Path.Combine(run, "game");
        string defs = Path.Combine(game, "Data", "Core", "Defs");
        var controls = Definitions(XElement.Load(Path.Combine(defs, "ThingDefs_Buildings", "Buildings_Security_Turrets.xml")),
            XElement.Load(Path.Combine(defs, "ThingDefs_Items", "Items_Resource_Shell.xml")),
            XElement.Load(Path.Combine(defs, "ThingDefs_Buildings", "Buildings_Furniture.xml")));
        string pack = Path.Combine(game, "Mods", "HSKLabNativeControls");
        Directory.CreateDirectory(Path.Combine(pack, "About"));
        Directory.CreateDirectory(Path.Combine(pack, "Patches"));
        new XElement("ModMetaData", new XElement("name", "HSK Quicktest native controls"), new XElement("author", "HSK Multiplayer Lab"),
            new XElement("packageId", Package), new XElement("supportedVersions", new XElement("li", "1.5")),
            new XElement("description", "Native controls used only by automated paired tests.")).Save(Path.Combine(pack, "About", "About.xml"));
        controls.Save(Path.Combine(pack, "Patches", "NativeControls.xml"));
        foreach (var role in new[] { "Host", "Client" }) SetActive(Path.Combine(run, role), true);
    }

    internal static void SetActive(string data, bool enabled)
    {
        string file = Path.Combine(data, "Config", "ModsConfig.xml");
        var config = XDocument.Load(file);
        if (config.Root?.Element("activeMods") is not { } active)
        {
            if (enabled) throw new InvalidDataException($"Missing activeMods in {file}.");
            return;
        }
        var existing = active.Elements("li").Where(mod => mod.Value.Equals(Package, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (enabled && existing.Length == 1 && existing[0] == active.Elements().Last() || !enabled && existing.Length == 0) return;
        existing.Remove();
        if (enabled) active.Add(new XElement("li", Package));
        string temp = file + ".native-controls.tmp";
        config.Save(temp);
        File.Move(temp, file, true);
    }
}
