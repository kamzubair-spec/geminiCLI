using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace GeminiCliChatTester;

public sealed class SalesforceCliService
{
    private const string DefaultSfCliPath = @"C:\Program Files\sf\bin\sf.cmd";

    public async Task<List<OrgInfo>> GetOrgListAsync()
    {
        var result = await RunSfCommandAsync("org list --json");
        var orgs = new List<OrgInfo>();

        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            return orgs;
        }

        try
        {
            using var document = JsonDocument.Parse(result.StandardOutput);
            if (document.RootElement.TryGetProperty("result", out var resultNode))
            {
                AddOrgEntries(resultNode, "nonScratchOrgs", orgs, null);
                AddOrgEntries(resultNode, "scratchOrgs", orgs, true);
            }
        }
        catch
        {
            return new List<OrgInfo>();
        }

        return orgs;
    }

    public async Task<ProcessResult> DeployChangedFilesAsync(
        string repoPath,
        string targetOrg,
        IReadOnlyList<GitChangedFile> changedFiles,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(repoPath) || !Directory.Exists(repoPath))
        {
            return new ProcessResult(-1, string.Empty, $"Repository folder does not exist: {repoPath}");
        }

        if (string.IsNullOrWhiteSpace(targetOrg))
        {
            return new ProcessResult(-1, string.Empty, "Salesforce org is required.");
        }

        var deployableFiles = changedFiles
            .Select(file => file.Path)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => new
            {
                RelativePath = path,
                FullPath = Path.GetFullPath(Path.Combine(repoPath, path))
            })
            .Where(file => File.Exists(file.FullPath))
            .ToList();

        if (deployableFiles.Count == 0)
        {
            return new ProcessResult(-1, string.Empty, "No deployable changed files were found.");
        }

        var executable = ResolveSfExecutable();
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = repoPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        startInfo.ArgumentList.Add("project");
        startInfo.ArgumentList.Add("deploy");
        startInfo.ArgumentList.Add("start");
        startInfo.ArgumentList.Add("--target-org");
        startInfo.ArgumentList.Add(targetOrg.Trim());
        startInfo.ArgumentList.Add("--ignore-conflicts");
        startInfo.ArgumentList.Add("--wait");
        startInfo.ArgumentList.Add("30");

        foreach (var file in deployableFiles)
        {
            startInfo.ArgumentList.Add("--source-dir");
            startInfo.ArgumentList.Add(file.FullPath);
        }

        log($"Salesforce deploy command: sf project deploy start --target-org {targetOrg.Trim()} --ignore-conflicts --wait 30 --source-dir <{deployableFiles.Count} changed file(s)>");

        return await RunProcessAsync(startInfo, log, cancellationToken);
    }

    private static async Task<ProcessResult> RunSfCommandAsync(string arguments)
    {
        var (fileName, resolvedArguments) = ResolveSfCommand(arguments);
        return await RunProcessAsync(fileName, resolvedArguments);
    }

    private static string ResolveSfExecutable()
    {
        if (File.Exists(DefaultSfCliPath))
        {
            return DefaultSfCliPath;
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var localSfPath = Path.Combine(localAppData, "sf", "bin", "sf.cmd");
        if (File.Exists(localSfPath))
        {
            return localSfPath;
        }

        return "sf";
    }

    private static (string FileName, string Arguments) ResolveSfCommand(string arguments)
    {
        if (File.Exists(DefaultSfCliPath))
        {
            return (DefaultSfCliPath, arguments);
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var localSfPath = Path.Combine(localAppData, "sf", "bin", "sf.cmd");
        if (File.Exists(localSfPath))
        {
            return (localSfPath, arguments);
        }

        return ("cmd.exe", $"/c sf {arguments}");
    }

    private static async Task<ProcessResult> RunProcessAsync(
        ProcessStartInfo startInfo,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = startInfo };
        var output = new StringBuilder();
        var error = new StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                output.AppendLine(e.Data);
                log(e.Data);
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                error.AppendLine(e.Data);
                log(e.Data);
            }
        };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            return new ProcessResult(-1, string.Empty, ex.Message);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Best-effort cancellation cleanup.
            }

            throw;
        }

        return new ProcessResult(process.ExitCode, output.ToString().Trim(), error.ToString().Trim());
    }

    private static async Task<ProcessResult> RunProcessAsync(string fileName, string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = new Process { StartInfo = startInfo };
        var output = new StringBuilder();
        var error = new StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                output.AppendLine(e.Data);
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                error.AppendLine(e.Data);
            }
        };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            return new ProcessResult(-1, string.Empty, ex.Message);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();

        return new ProcessResult(process.ExitCode, output.ToString().Trim(), error.ToString().Trim());
    }

    private static void AddOrgEntries(JsonElement resultNode, string propertyName, List<OrgInfo> orgs, bool? sandboxOverride)
    {
        if (!resultNode.TryGetProperty(propertyName, out var orgArray))
        {
            return;
        }

        foreach (var org in orgArray.EnumerateArray())
        {
            var isSandbox = sandboxOverride ?? (org.TryGetProperty("isSandbox", out var sandboxProperty) && sandboxProperty.GetBoolean());
            orgs.Add(new OrgInfo
            {
                Alias = org.TryGetProperty("alias", out var alias) ? alias.GetString() ?? string.Empty : string.Empty,
                Username = org.TryGetProperty("username", out var username) ? username.GetString() ?? string.Empty : string.Empty,
                InstanceUrl = org.TryGetProperty("instanceUrl", out var url) ? url.GetString() ?? string.Empty : string.Empty,
                IsSandbox = isSandbox
            });
        }
    }
}

public sealed class OrgInfo
{
    public string Alias { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string InstanceUrl { get; set; } = string.Empty;
    public bool IsSandbox { get; set; }

    public override string ToString()
    {
        var alias = string.IsNullOrWhiteSpace(Alias) ? Username : Alias;
        var orgType = IsSandbox ? "Sandbox" : "Production";
        return $"{alias} - {Username} ({orgType})";
    }
}

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
