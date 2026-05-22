using System.Diagnostics;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace GeminiCliChatTester;

public sealed class GeminiCliRunner
{
    public void OpenInteractive(string repoPath, Action<string> log)
    {
        OpenInteractive(repoPath, log, initialCommand: null);
    }

    public void OpenAuthentication(string repoPath, Action<string> log)
    {
        OpenInteractive(repoPath, log, initialCommand: "/auth");
    }

    private void OpenInteractive(string repoPath, Action<string> log, string? initialCommand)
    {
        EnsureRepo(repoPath);

        var executable = Settings.Get("GEMINI_CLI_PATH", "gemini.cmd");
        var command = $"cd /d \"{repoPath}\" && \"{executable}\" --skip-trust";

        var process = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/k " + command,
            UseShellExecute = true,
            WorkingDirectory = repoPath,
            WindowStyle = ProcessWindowStyle.Normal
        });

        if (!string.IsNullOrWhiteSpace(initialCommand) && process is not null)
        {
            SendInteractiveCommandAfterStartup(process, initialCommand, log);
        }
    }

    private static void SendInteractiveCommandAfterStartup(Process process, string command, Action<string> log)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(3500);
                process.Refresh();

                var handle = process.MainWindowHandle;
                for (var attempt = 0; handle == IntPtr.Zero && attempt < 10; attempt++)
                {
                    await Task.Delay(500);
                    process.Refresh();
                    handle = process.MainWindowHandle;
                }

                if (handle == IntPtr.Zero || !SetForegroundWindow(handle))
                {
                    log("Gemini CLI opened. If the auth dialog did not appear, type /auth and press Enter.");
                    return;
                }

                await Task.Delay(300);
                SendKeys.SendWait(command);
                SendKeys.SendWait("{ENTER}");
            }
            catch (Exception ex)
            {
                log("Gemini CLI opened, but /auth could not be sent automatically: " + ex.Message);
            }
        });
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    public async Task<string> GetQuotaSummaryAsync(string repoPath, string model, CancellationToken cancellationToken)
    {
        EnsureRepo(repoPath);

        var nodePtyIndex = Settings.Get(
            "GEMINI_NODE_PTY_INDEX",
            @"C:\Users\s.zubair\AppData\Roaming\npm\node_modules\@google\gemini-cli\node_modules\node-pty\lib\index.js");

        if (!File.Exists(nodePtyIndex))
        {
            return "Quota unavailable: node-pty was not found under the Gemini CLI installation.";
        }

        var executable = Settings.Get("GEMINI_CLI_PATH", "gemini.cmd");
        var scriptPath = Path.Combine(Path.GetTempPath(), $"gemini-quota-{Guid.NewGuid():N}.mjs");
        var script = BuildQuotaScript(nodePtyIndex, executable, repoPath, model);
        await File.WriteAllTextAsync(scriptPath, script, Encoding.UTF8, cancellationToken);

        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = "node",
                WorkingDirectory = repoPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            process.StartInfo.ArgumentList.Add(scriptPath);

            if (!process.Start())
            {
                return "Quota unavailable: failed to start Node quota helper.";
            }

            var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var output = (await outputTask).Trim();

            return string.IsNullOrWhiteSpace(output)
                ? "Quota unavailable: Gemini CLI did not return a quota footer."
                : output;
        }
        finally
        {
            try
            {
                File.Delete(scriptPath);
            }
            catch
            {
                // Best-effort cleanup only.
            }
        }
    }

    public async Task<int> SendAsync(
        string repoPath,
        string prompt,
        string model,
        string approvalMode,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        EnsureRepo(repoPath);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            throw new ArgumentException("Enter a prompt first.", nameof(prompt));
        }

        var executable = Settings.Get("GEMINI_CLI_PATH", "gemini.cmd");
        var sessionId = Guid.NewGuid().ToString();
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = repoPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        process.StartInfo.ArgumentList.Add("--skip-trust");
        process.StartInfo.ArgumentList.Add("--session-id");
        process.StartInfo.ArgumentList.Add(sessionId);
        if (!string.IsNullOrWhiteSpace(model))
        {
            process.StartInfo.ArgumentList.Add("--model");
            process.StartInfo.ArgumentList.Add(model.Trim());
        }

        process.StartInfo.ArgumentList.Add("--approval-mode");
        process.StartInfo.ArgumentList.Add(string.IsNullOrWhiteSpace(approvalMode) ? "plan" : approvalMode.Trim());
        process.StartInfo.ArgumentList.Add("--prompt");
        process.StartInfo.ArgumentList.Add(prompt.Trim());

        var errorBuilder = new StringBuilder();
        process.OutputDataReceived += (_, args) =>
        {
            LogGeminiLine(args.Data, log);
        };
        process.ErrorDataReceived += (_, args) =>
        {
            var clean = CleanGeminiLine(args.Data);
            if (!string.IsNullOrWhiteSpace(clean))
            {
                errorBuilder.AppendLine(clean);
            }
        };

        if (!process.Start())
        {
            throw new InvalidOperationException("Gemini CLI process did not start.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            var errorSummary = SummarizeGeminiError(errorBuilder.ToString());
            if (!string.IsNullOrWhiteSpace(errorSummary))
            {
                log("Gemini CLI error: " + errorSummary);
            }
        }

        return process.ExitCode;
    }

    private static void LogGeminiLine(string? line, Action<string> log)
    {
        var clean = CleanGeminiLine(line);
        if (string.IsNullOrWhiteSpace(clean))
        {
            return;
        }

        log(clean);
    }

    private static string CleanGeminiLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return string.Empty;
        }

        return StripAnsi(line)
            .Replace("\r", string.Empty)
            .Replace("\u001b", string.Empty)
            .Trim();
    }

    private static string SummarizeGeminiError(string errorText)
    {
        if (string.IsNullOrWhiteSpace(errorText))
        {
            return string.Empty;
        }

        var quotaMatch = Regex.Match(
            errorText,
            @"You have exhausted your capacity on this model\.\s*Your quota will reset after\s*([^.]+)\.",
            RegexOptions.IgnoreCase);
        if (quotaMatch.Success)
        {
            return "Quota exhausted for this model. Reset after " + quotaMatch.Groups[1].Value.Trim() + ".";
        }

        var lines = errorText
            .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();

        var importantLine = lines.FirstOrDefault(line =>
            line.Contains("Error", StringComparison.OrdinalIgnoreCase)
            || line.Contains("quota", StringComparison.OrdinalIgnoreCase)
            || line.Contains("failed", StringComparison.OrdinalIgnoreCase));

        return importantLine ?? lines.FirstOrDefault() ?? string.Empty;
    }

    private static string StripAnsi(string value)
    {
        return Regex.Replace(
            value,
            @"\x1B(?:[@-Z\\-_]|\[[0-?]*[ -/]*[@-~]|\][^\x07]*(?:\x07|\x1B\\))",
            string.Empty);
    }

    private static void EnsureRepo(string repoPath)
    {
        if (string.IsNullOrWhiteSpace(repoPath) || !Directory.Exists(repoPath))
        {
            throw new DirectoryNotFoundException($"Repo folder does not exist: {repoPath}");
        }
    }

    private static string BuildQuotaScript(string nodePtyIndex, string executable, string repoPath, string model)
    {
        var nodePtyUrl = new Uri(nodePtyIndex).AbsoluteUri;
        var executableLiteral = ToJsLiteral(executable);
        var repoLiteral = ToJsLiteral(repoPath);
        var modelLiteral = ToJsLiteral(model.Trim());

        return $$"""
            import pty from '{{nodePtyUrl}}';
            import { spawnSync } from 'node:child_process';
            import fs from 'node:fs';
            import os from 'node:os';
            import path from 'node:path';

            async function capture(args, waitMs) {
              let output = '';
              const term = pty.spawn({{executableLiteral}}, args, {
                name: 'xterm-256color',
                cols: 160,
                rows: 50,
                cwd: {{repoLiteral}},
                env: { ...process.env, TERM: 'xterm-256color' }
              });

              term.onData(data => { output += data; });
              await new Promise(resolve => setTimeout(resolve, waitMs));
              try { term.kill(); } catch {}
              return output;
            }

            async function getAccessToken() {
              const credentialsPath = path.join(os.homedir(), '.gemini', 'oauth_creds.json');
              if (!fs.existsSync(credentialsPath)) return '';

              const credentials = JSON.parse(fs.readFileSync(credentialsPath, 'utf8'));
              if (credentials.access_token && credentials.expiry_date && credentials.expiry_date > Date.now() + 60000) {
                return credentials.access_token;
              }

              if (!credentials.refresh_token) return credentials.access_token || '';

              const googleClientId = process.env.GEMINI_GOOGLE_OAUTH_CLIENT_ID;
              const googleClientSecret = process.env.GEMINI_GOOGLE_OAUTH_CLIENT_SECRET;
              if (!googleClientSecret) return credentials.access_token || '';

              const body = new URLSearchParams({
                client_id: googleClientId,
                client_secret: googleClientSecret,
                refresh_token: credentials.refresh_token,
                grant_type: 'refresh_token'
              });

              const response = await fetch('https://oauth2.googleapis.com/token', {
                method: 'POST',
                headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
                body
              });

              if (!response.ok) return credentials.access_token || '';

              const refreshed = await response.json();
              credentials.access_token = refreshed.access_token || credentials.access_token;
              credentials.expiry_date = Date.now() + ((refreshed.expires_in || 3600) * 1000);
              fs.writeFileSync(credentialsPath, JSON.stringify(credentials, null, 2));
              return credentials.access_token || '';
            }

            function getProjectId() {
              const projectsPath = path.join(os.homedir(), '.gemini', 'projects.json');
              if (!fs.existsSync(projectsPath)) return '';

              const projects = JSON.parse(fs.readFileSync(projectsPath, 'utf8')).projects || {};
              return projects[{{repoLiteral}}.toLowerCase()] || '';
            }

            async function getPlanName() {
              try {
                const accessToken = await getAccessToken();
                const projectId = getProjectId();
                if (!accessToken || !projectId) return '';

                const response = await fetch('https://cloudcode-pa.googleapis.com/v1internal:loadCodeAssist', {
                  method: 'POST',
                  headers: {
                    'Authorization': `Bearer ${accessToken}`,
                    'Content-Type': 'application/json'
                  },
                  body: JSON.stringify({
                    cloudaicompanionProject: projectId,
                    metadata: {
                      ideType: 'IDE_UNSPECIFIED',
                      platform: 'PLATFORM_UNSPECIFIED',
                      pluginType: 'GEMINI',
                      duetProject: projectId
                    }
                  })
                });

                if (!response.ok) return '';

                const data = await response.json();
                return (data.paidTier?.name || data.currentTier?.name || '').trim();
              } catch {
                return '';
              }
            }

            function getCliVersion() {
              try {
                const result = spawnSync({{executableLiteral}}, ['--version'], {
                  cwd: {{repoLiteral}},
                  encoding: 'utf8',
                  shell: process.platform === 'win32'
                });

                const text = `${result.stdout || ''}\n${result.stderr || ''}`.trim();
                const match = text.match(/(?:Gemini CLI\s*)?v?(\d+(?:\.\d+){1,3})/i);
                return match ? `v${match[1]}` : text;
              } catch {
                return '';
              }
            }

            function stripAnsi(value) {
              return value.replace(/\x1B(?:[@-Z\\-_]|\[[0-?]*[ -/]*[@-~]|\][^\x07]*(?:\x07|\x1B\\))/g, '');
            }

            const quotaArgs = ['--skip-trust', '--approval-mode', 'plan', '--screen-reader'];
            if ({{modelLiteral}}) {
              quotaArgs.push('--model', {{modelLiteral}});
            }

            const quotaOutput = await capture(quotaArgs, 12000);
            const clean = stripAnsi(quotaOutput).replace(/\r/g, '');
            const percentMatches = [...clean.matchAll(/quota\s+(\d+(?:\.\d+)?)%\s+used/gi)];
            const percent = percentMatches.length ? Number(percentMatches.at(-1)[1]) : NaN;
            const modelMatches = [...clean.matchAll(/\/model\s*\n\s*([^\n]+)/gi)];
            const model = modelMatches.length ? modelMatches.at(-1)[1].replace(/\s+quota.*$/i, '').trim() : '';
            const userMatches = [...clean.matchAll(/Signed in with Google\s+(?:\(([^)]+)\)|([^\s]+))/gi)];
            const user = userMatches.length ? (userMatches.at(-1)[1] || userMatches.at(-1)[2] || '').trim() : {{ToJsLiteral(GetConfiguredGeminiUser())}};
            const planMatches = [...clean.matchAll(/(?:Plan|Tier):\s*([^\n\/]+(?:\s+[^\n\/]+)*)/gi)];
            const plan = planMatches.length ? planMatches.at(-1)[1].trim() : await getPlanName();
            const version = getCliVersion();

            if (Number.isFinite(percent)) {
              const remaining = Math.max(0, 100 - percent);
              const parts = [`Gemini quota: ${remaining.toFixed(0)}% remaining (${percent.toFixed(0)}% used)`];
              if (user) parts.push(`User: ${user}`);
              if (plan) parts.push(`Plan: ${plan}`);
              if (model) parts.push(`Model: ${model}`);
              if (version) parts.push(`Version: ${version}`);
              parts.push('Renewal: daily Gemini CLI quota. Exact reset time is only shown by Gemini in interactive stats output.');
              console.log(parts.join('\n'));
            } else {
              console.log('Quota unavailable: could not find the Gemini CLI quota footer.');
            }
            """;
    }

    private static string ToJsLiteral(string value)
    {
        return "'" + value.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
    }

    private static string GetConfiguredGeminiUser()
    {
        try
        {
            var accountFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini",
                "google_accounts.json");

            if (!File.Exists(accountFile))
            {
                return string.Empty;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(accountFile));
            return document.RootElement.TryGetProperty("active", out var active)
                ? active.GetString() ?? string.Empty
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
