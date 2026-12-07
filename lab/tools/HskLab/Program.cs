using System.Diagnostics;

namespace HskLab;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Usage: Lab.cmd Fetch | Review | Edit | ExportPatch | Build | Release | PublishRelease | Test | Prepare | Deploy | Start | Collect | CollectQuicktest");
                return 2;
            }
            var root = Path.GetFullPath(args[0]);
            var command = args[1].Equals("-Action", StringComparison.OrdinalIgnoreCase) && args.Length > 2 ? 2 : 1;
            var options = args[(command + 1)..];
            return args[command].ToLowerInvariant() switch
            {
                "quicktest" => Quicktest.Run(root, options),
                "launch" => Quicktest.StartPrepared(root, options),
                "smoke" => SmokeReport.Compare(Quicktest.RunPath(root), Console.Out),
                "collectquicktest" => Quicktest.RecoverCompletedFull(Quicktest.RunPath(root), Console.Out) ?? 2,
                _ => new LabCommands(root).Execute(args[command], options),
            };
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    internal static ProcessStartInfo ProcessInfo(string file, string directory, params string[] arguments)
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = directory, UseShellExecute = false };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        return info;
    }

    internal static int RunProcess(string file, string directory, params string[] arguments)
    {
        using var process = Process.Start(ProcessInfo(file, directory, arguments))
            ?? throw new InvalidOperationException($"Could not start {file}.");
        process.WaitForExit();
        return process.ExitCode;
    }
}
