using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Linq;

// Compiled with the Windows .NET Framework compiler so players need no SDK.
internal static class Updater
{
    const string Repo = "Vindicatory/RimWorld-HSK-Multiplayer-Mod";
    const string Hsk = "501201033c53e758396c10df6e4ec354de327aa5";
    const string Dll = "1.5/AssembliesCustom/Multiplayer.dll";
    const string Prefix = "Mods/Multiplayer/";
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    public class Release
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public Asset[] assets { get; set; }
    }

    public class Asset
    {
        public string name { get; set; }
        public string digest { get; set; }
    }

    static int Main(string[] args)
    {
        Console.Title = "HSK Multiplayer Update";
        bool automatic = args.Contains("--silent") || args.Contains("--play");
        try
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string game = Path.Combine(root, "RimWorldWin64.exe");
            if (!File.Exists(game))
                throw new IOException("Place Update-HSK.exe next to RimWorldWin64.exe.");
            using (new FileStream(Path.Combine(root, ".hsk-update.lock"), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                Update(root);
                if (args.Contains("--play"))
                    Process.Start(new ProcessStartInfo(game) { WorkingDirectory = root });
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Update failed. " + error.Message);
            Console.ResetColor();
            automatic = args.Contains("--silent");
            return 1;
        }
        finally
        {
            if (!automatic && !Console.IsInputRedirected)
            {
                Console.WriteLine("Press any key to close.");
                Console.ReadKey(true);
            }
        }
    }

    static void EnsureClosed()
    {
        if (Process.GetProcessesByName("RimWorldWin64").Length != 0)
            throw new IOException("Close RimWorld first.");
    }

    static void Update(string root)
    {
        EnsureClosed();
        string mod = Path.Combine(root, "Mods", "Multiplayer");
        string backup = Path.Combine(root, "HSK-Backup", "Multiplayer");
        if (!Directory.Exists(mod) && Directory.Exists(backup))
        {
            VersionOf(backup);
            Directory.Move(backup, mod);
        }
        string installed = VersionOf(mod);
        Console.WriteLine("HSK Multiplayer  v" + installed + "  |  Checking GitHub...");
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        using (var client = new WebClient())
        {
            client.Headers["User-Agent"] = "HSK-Multiplayer-Updater";
            string data = client.DownloadString("https://api.github.com/repos/" + Repo + "/releases?per_page=100");
            var latest = Newest(Json.Deserialize<Release[]>(data));
            if (latest == null) throw new InvalidDataException("No compatible release found.");
            if (Number(latest.tag_name.Substring(1)) <= Number(installed))
            {
                Console.WriteLine("Already up to date.");
                return;
            }
            string name = ArchiveName(latest);
            var asset = latest.assets.Single(a => a.name == name);
            Console.WriteLine("Downloading " + latest.tag_name + "...");
            string temp = Path.Combine(root, ".hsk-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string archive = Path.Combine(temp, name);
                client.DownloadFile("https://github.com/" + Repo + "/releases/download/" + latest.tag_name + "/" + name, archive);
                Install(archive, asset.digest, latest.tag_name.Substring(1), temp, mod, backup);
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("Installed " + latest.tag_name + ". Previous mod saved in HSK-Backup.");
                Console.ResetColor();
            }
            finally { Directory.Delete(temp, true); }
        }
    }

    static string ArchiveName(Release release) { return "HSK-Multiplayer-" + release.tag_name + ".zip"; }

    internal static Release Newest(IEnumerable<Release> releases)
    {
        return releases.Where(r => !r.draft && r.tag_name != null && r.tag_name.StartsWith("v") &&
            Number(r.tag_name.Substring(1)) != null && r.assets != null && r.assets.Any(a => a.name == ArchiveName(r)))
            .OrderByDescending(r => Number(r.tag_name.Substring(1))).FirstOrDefault();
    }

    static Version Number(string value)
    {
        var match = Regex.Match(value, @"\A([0-9]{1,8}\.[0-9]{1,8}\.[0-9]{1,8})(?:-alpha\.([0-9]{1,8}))?\z");
        if (!match.Success) return null;
        return new Version(match.Groups[1].Value + "." + (match.Groups[2].Success ? match.Groups[2].Value : "2147483647"));
    }

    static string VersionOf(string mod)
    {
        string path = Path.Combine(mod, "About", "About.xml");
        if (!File.Exists(path)) throw new IOException("Install HSK Multiplayer first. Missing " + path);
        var about = XDocument.Load(path).Root;
        string version = (string)about.Element("modVersion") ?? "";
        if ((string)about.Element("packageId") != "rwmt.Multiplayer" ||
            (string)about.Element("name") != "HSK Multiplayer" || Number(version) == null ||
            (File.GetAttributes(mod) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Expected a regular HSK Multiplayer folder at " + mod);
        return version;
    }

    static string Hash(string file)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    internal static void Install(string archive, string digest, string version, string temp, string mod, string backup)
    {
        if ("sha256:" + Hash(archive) != digest)
            throw new InvalidDataException("The download does not match the GitHub SHA-256 digest.");
        string stage = Path.Combine(temp, "Multiplayer");
        Directory.CreateDirectory(stage);
        using (var zip = ZipFile.OpenRead(archive))
        {
            Dictionary<string, object> manifest;
            using (var reader = new StreamReader(zip.GetEntry("release-manifest.json").Open()))
                manifest = Json.Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
            if ((string)manifest["version"] != version || (string)manifest["hskCommit"] != Hsk ||
                (string)manifest["rimworld"] != "1.5.4409 rev1118")
                throw new InvalidDataException("This release needs a different game or HSK setup. See GitHub.");
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(Prefix, StringComparison.Ordinal) || entry.Name == "") continue;
                string relative = entry.FullName.Substring(Prefix.Length);
                string target = Path.GetFullPath(Path.Combine(stage, relative));
                if (relative.Contains(":") || !target.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Invalid ZIP path.");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                entry.ExtractToFile(target);
            }
            if (VersionOf(stage) != version || Hash(Path.Combine(stage, Dll)) !=
                ((string)manifest["multiplayerSha256"]).ToLowerInvariant())
                throw new InvalidDataException("Invalid Multiplayer files.");
        }
        EnsureClosed();
        VersionOf(mod);
        Directory.CreateDirectory(Path.GetDirectoryName(backup));
        if (Directory.Exists(backup))
        {
            VersionOf(backup);
            Directory.Move(backup, Path.Combine(temp, "previous"));
        }
        Directory.Move(mod, backup);
        try { Directory.Move(stage, mod); }
        catch
        {
            Directory.Move(backup, mod);
            throw;
        }
    }
}
