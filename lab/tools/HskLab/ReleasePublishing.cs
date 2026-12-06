using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace HskLab;

internal sealed partial class LabCommands
{
    private void PublishRelease(Options options)
    {
        string version = ReleaseVersion(options);
        string tag = $"v{version}";
        string archive = ReleaseArchive(version);
        if (!File.Exists(archive))
            throw new FileNotFoundException($"Release ZIP is missing. Run lab\\Build-Release.cmd {version} first.", archive);

        string changesPath = Path.Combine(root, "lab", "release", "notes", $"{tag}.md");
        if (!File.Exists(changesPath))
            throw new FileNotFoundException($"Add the short patch notes at {changesPath}.", changesPath);
        string changes = File.ReadAllText(changesPath).Trim();
        if (changes.Length == 0)
            throw new InvalidDataException($"Patch notes are empty in {changesPath}.");

        string description = $"## Changes\n\n{changes}\n\n## Install\n\n{ReleaseInstallGuide(archive, version)}\n";
        string target = ReadReleaseTarget();
        bool prerelease = version.Contains('-');
        if (options.Flag("Dry-Run"))
        {
            Console.WriteLine($"Repository: {ReleaseRepository}");
            Console.WriteLine($"Release: {tag} ({(prerelease ? "prerelease" : "release")})");
            Console.WriteLine($"Target: {target}");
            Console.WriteLine($"Asset: {archive}");
            Console.WriteLine();
            Console.Write(description);
            return;
        }

        string scratch = Path.Combine(lab, "tmp");
        Directory.CreateDirectory(scratch);
        string notesFile = Path.Combine(scratch, $"release-notes-{Guid.NewGuid():N}.md");
        File.WriteAllText(notesFile, description);
        try
        {
            var arguments = new List<string>
            {
                "release", "create", tag, archive,
                "--repo", ReleaseRepository, "--target", target,
                "--title", $"HSK Multiplayer {tag}", "--notes-file", notesFile,
            };
            if (prerelease)
                arguments.Add("--prerelease");
            RequireSuccess("gh.exe", root, arguments.ToArray());
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode is 2 or 3)
        {
            throw new InvalidOperationException("Install GitHub CLI, add gh.exe to PATH, and run gh auth login.", exception);
        }
        finally
        {
            File.Delete(notesFile);
        }
    }

    private static string ReleaseInstallGuide(string archivePath, string version)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        using (var entry = OpenEntry("release-manifest.json"))
        using (var manifest = JsonDocument.Parse(entry))
        {
            if (manifest.RootElement.GetProperty("version").GetString() != version)
                throw new InvalidDataException($"The ZIP does not contain release {version}.");
        }

        using var reader = new StreamReader(OpenEntry("INSTALL.md"));
        string firstLine = reader.ReadLine() ?? "";
        string body = reader.ReadToEnd();
        return (firstLine.StartsWith("# ", StringComparison.Ordinal) ? body : firstLine + "\n" + body).Trim();

        Stream OpenEntry(string name) => archive.GetEntry(name)?.Open() ??
            throw new InvalidDataException($"The release ZIP is missing {name}.");
    }

    private string ReadReleaseTarget()
    {
        var info = Program.ProcessInfo("git.exe", root, "rev-parse", "--verify", "HEAD");
        info.RedirectStandardOutput = true;
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start Git.");
        string target = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        if (process.ExitCode != 0 || target.Length == 0)
            throw new InvalidOperationException("Could not resolve the current Git commit.");
        return target;
    }
}
