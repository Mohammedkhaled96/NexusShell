using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NexusShell.Core
{
    /// <summary>A step command and the interpreter that runs it in the background.</summary>
    public readonly record struct ResolvedCommand(string Text, ShellKind Interpreter);

    /// <summary>How one line of a step's output should be shown.</summary>
    public enum FlowOutputKind { Skip, Line, Progress, Error, Warning }

    /// <summary>
    /// Pure helpers for running flows: picking the interpreter, building the PowerShell wrapper,
    /// reading versions and cleaning installer output. Kept free of process code so it is unit-tested.
    /// </summary>
    public static class FlowCommands
    {
        // winget return codes (winget-cli: doc/windows/package-manager/winget/returnCodes.md).
        public const int WingetNoPackageFound      = unchecked((int)0x8A150014);
        public const int WingetNoApplicableUpgrade = unchecked((int)0x8A15002B);
        public const int WingetAlreadyInstalled    = unchecked((int)0x8A150061);

        /// <summary>cmd.exe's exit code when a command is not found.</summary>
        public const int CmdCommandNotFound = 9009;

        /// <summary>
        /// Picks the command and interpreter for a background run. Command Prompt users get the
        /// step's CmdCommand first, everyone else its PowerShellCommand. A shell-neutral Command runs
        /// through cmd.exe, which starts far faster than PowerShell. A step that only has a
        /// PowerShell command still runs (in PowerShell) for a Command Prompt user, and vice versa.
        /// </summary>
        public static ResolvedCommand? Resolve(FlowStep step, ShellKind activeShell)
        {
            bool hasPs = !string.IsNullOrWhiteSpace(step.PowerShellCommand);
            bool hasCmd = !string.IsNullOrWhiteSpace(step.CmdCommand);
            bool hasAny = !string.IsNullOrWhiteSpace(step.Command);

            if (activeShell == ShellKind.Cmd)
            {
                if (hasCmd) return new ResolvedCommand(step.CmdCommand!, ShellKind.Cmd);
                if (hasAny) return new ResolvedCommand(step.Command!, ShellKind.Cmd);
                if (hasPs) return new ResolvedCommand(step.PowerShellCommand!, ShellKind.PowerShell);
            }
            else
            {
                if (hasPs) return new ResolvedCommand(step.PowerShellCommand!, ShellKind.PowerShell);
                if (hasAny) return new ResolvedCommand(step.Command!, ShellKind.Cmd);
                if (hasCmd) return new ResolvedCommand(step.CmdCommand!, ShellKind.Cmd);
            }
            return null;
        }

        /// <summary>The command a user would type for this step in a terminal of the given shell,
        /// or null when the step has none that is valid there (WSL tabs never qualify).</summary>
        public static string? TerminalCommand(FlowStep step, ShellKind shell) => shell switch
        {
            ShellKind.PowerShell => FirstNonBlank(step.PowerShellCommand, step.Command),
            ShellKind.Cmd        => FirstNonBlank(step.CmdCommand, step.Command),
            _                    => null
        };

        /// <summary>All of a flow's steps as one line for the terminal, or null when any step
        /// has no command for that shell.</summary>
        public static string? TerminalScript(Flow flow, ShellKind shell)
        {
            if (flow.Steps.Count == 0) return null;
            var parts = new List<string>();
            foreach (var step in flow.Steps)
            {
                var cmd = TerminalCommand(step, shell);
                if (cmd == null || cmd.Contains('\n')) return null;
                parts.Add(cmd.Trim());
            }
            return string.Join(shell == ShellKind.Cmd ? " & " : "; ", parts);
        }

        private static readonly Regex SimpleCommand =
            new(@"^[A-Za-z0-9_.\-]+(?:[ \t]+[A-Za-z0-9_.\-=:/@,+]+)*$", RegexOptions.CultureInvariant);

        /// <summary>True for a plain "program arguments" command with no quoting, pipes, variables or
        /// redirection. Such detection commands run through cmd.exe, which is much faster than
        /// starting PowerShell; anything else runs in PowerShell.</summary>
        public static bool IsSimpleCommand(string? command) =>
            !string.IsNullOrWhiteSpace(command) && SimpleCommand.IsMatch(command.Trim());

        /// <summary>The interpreter used for detection commands (DetectCommand, RunIfCommand).</summary>
        public static ShellKind DetectionInterpreter(string command) =>
            IsSimpleCommand(command) ? ShellKind.Cmd : ShellKind.PowerShell;

        /// <summary>
        /// Wraps a PowerShell step so it runs fast and reports a real exit code: progress bars are
        /// off (they slow Invoke-WebRequest down a lot in Windows PowerShell), output is UTF-8, and
        /// a failing native program's exit code (for example winget's) is passed through.
        /// </summary>
        public static string BuildPowerShellScript(string command)
        {
            var sb = new StringBuilder();
            sb.Append("$ProgressPreference = 'SilentlyContinue'\n");
            sb.Append("try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }\n");
            sb.Append("$global:LASTEXITCODE = 0\n");
            sb.Append(command.Trim()).Append('\n');
            sb.Append("if (-not $?) { if ($global:LASTEXITCODE) { exit $global:LASTEXITCODE } else { exit 1 } }\n");
            sb.Append("exit 0\n");
            return sb.ToString();
        }

        /// <summary>Base64 of the UTF-16LE script, for powershell.exe -EncodedCommand (no quoting issues).</summary>
        public static string EncodePowerShell(string script) =>
            Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

        /// <summary>cmd.exe arguments: no AutoRun scripts (/d), and /s so the outer quotes are the only ones removed.</summary>
        public static string CmdArguments(string command) => "/d /s /c \"" + command.Trim() + "\"";

        private static readonly Regex VersionPattern =
            new(@"(?<![\d.])v?(\d+\.\d+(?:\.\d+){0,2})", RegexOptions.CultureInvariant);

        /// <summary>The first version number (like 2.47.1) found in the given output lines.</summary>
        public static string? ExtractVersion(IEnumerable<string>? lines)
        {
            if (lines == null) return null;
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#< CLIXML", StringComparison.Ordinal)) continue;
                var m = VersionPattern.Match(line);
                if (m.Success) return m.Groups[1].Value;
            }
            return null;
        }

        private static readonly Regex AnsiEscape =
            new(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)|[@-Z\\-_])", RegexOptions.CultureInvariant);
        private static readonly Regex SpinnerOnly = new(@"^[\s\-\\|/]+$", RegexOptions.CultureInvariant);
        private static readonly Regex ManySpaces = new(@"\s{2,}", RegexOptions.CultureInvariant);
        private static readonly char[] BarChars = { '█', '▓', '▒', '░', '■', '━' };

        /// <summary>
        /// Cleans one line of installer output: strips colour codes and control characters, drops
        /// spinner frames and PowerShell's CLIXML noise, and turns progress bars (winget's
        /// "████▒▒▒ 12 MB / 50 MB") into a short progress text instead of a log line.
        /// </summary>
        public static (FlowOutputKind Kind, string Text) CleanOutputLine(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return (FlowOutputKind.Skip, "");

            var s = AnsiEscape.Replace(raw, "");
            int cr = s.LastIndexOf('\r');
            if (cr >= 0 && cr < s.Length - 1) s = s.Substring(cr + 1);
            s = new string(s.Where(c => c == '\t' || !char.IsControl(c)).ToArray());

            var trimmed = s.Trim();
            if (trimmed.Length == 0) return (FlowOutputKind.Skip, "");
            if (trimmed.StartsWith("#< CLIXML", StringComparison.Ordinal) ||
                trimmed.StartsWith("<Objs ", StringComparison.Ordinal)) return (FlowOutputKind.Skip, "");
            if (SpinnerOnly.IsMatch(trimmed)) return (FlowOutputKind.Skip, "");

            if (trimmed.IndexOfAny(BarChars) >= 0)
            {
                var text = ManySpaces.Replace(new string(trimmed.Where(c => Array.IndexOf(BarChars, c) < 0).ToArray()), " ").Trim();
                return text.Length == 0 ? (FlowOutputKind.Skip, "") : (FlowOutputKind.Progress, text);
            }

            return (FlowOutputKind.Line, s.TrimEnd());
        }

        private static readonly Regex ClixmlString =
            new(@"<S S=""(?<stream>[A-Za-z]+)"">(?<text>[^<]*)</S>", RegexOptions.CultureInvariant);
        private static readonly Regex ClixmlEscape = new(@"_x(?<hex>[0-9A-Fa-f]{4})_", RegexOptions.CultureInvariant);

        /// <summary>True for the CLIXML block powershell.exe writes to stderr when it runs -EncodedCommand.</summary>
        public static bool IsClixml(string? raw) =>
            raw != null && raw.TrimStart().StartsWith("<Objs ", StringComparison.Ordinal);

        /// <summary>
        /// Reads the error and warning messages out of a CLIXML block. Windows PowerShell writes a
        /// script's errors this way when its output is redirected, so without this they would be lost.
        /// Each error ends with its position block ("At line:1 char:5", "+ ~~~", "+ CategoryInfo …",
        /// wrapped at the console width) and a blank line; the block is left out.
        /// </summary>
        public static IReadOnlyList<(FlowOutputKind Kind, string Text)> ParseClixml(string? raw)
        {
            var messages = new List<(FlowOutputKind, string)>();
            if (!IsClixml(raw)) return messages;

            bool inPosition = false;
            FlowOutputKind? lastKind = null;
            foreach (Match m in ClixmlString.Matches(raw!))
            {
                var stream = m.Groups["stream"].Value;
                FlowOutputKind kind;
                if (stream.Equals("Error", StringComparison.OrdinalIgnoreCase)) kind = FlowOutputKind.Error;
                else if (stream.Equals("Warning", StringComparison.OrdinalIgnoreCase)) kind = FlowOutputKind.Warning;
                else continue; // verbose, debug

                if (kind != lastKind) { inPosition = false; lastKind = kind; }

                // Every element ends with a line break; an element that is only a space is the blank line.
                var text = System.Net.WebUtility.HtmlDecode(m.Groups["text"].Value);
                text = ClixmlEscape.Replace(text, x => ((char)Convert.ToInt32(x.Groups["hex"].Value, 16)).ToString());
                foreach (var part in text.TrimEnd('\r', '\n').Split('\n'))
                {
                    var line = new string(part.Where(c => c == '\t' || !char.IsControl(c)).ToArray()).Trim();
                    if (line.Length == 0) { inPosition = false; continue; }
                    if (line.StartsWith('+') ||
                        line.StartsWith("At line:", StringComparison.Ordinal) ||
                        line.StartsWith("At char:", StringComparison.Ordinal)) inPosition = true;
                    if (!inPosition) messages.Add((kind, line));
                }
            }
            return messages;
        }

        /// <summary>True when the exit code means the step worked.</summary>
        public static bool IsSuccess(FlowStep step, int exitCode) =>
            exitCode == 0 || (step.SuccessExitCodes?.Contains(exitCode) ?? false);

        /// <summary>A plain-language meaning for well-known exit codes, or null.</summary>
        public static string? DescribeExitCode(int exitCode) => exitCode switch
        {
            WingetNoApplicableUpgrade => "Already up to date.",
            WingetAlreadyInstalled    => "Already installed.",
            WingetNoPackageFound      => "No matching installed package was found.",
            CmdCommandNotFound        => "Command not found. Is the tool installed and on PATH?",
            _ => null
        };

        /// <summary>A readable description of what a flow will run in the given shell.</summary>
        public static string Describe(Flow flow, ShellKind shell)
        {
            var sb = new StringBuilder();
            if (flow.RunInTerminal)
                sb.AppendLine("Runs in your terminal tab so you can answer its prompts.");
            if (flow.Prerequisites.Count > 0)
                sb.AppendLine("Needs: " + string.Join(", ", flow.Prerequisites.Select(p => p.ToolName)) + " (offered if missing)");

            int n = 1;
            foreach (var step in flow.Steps)
            {
                sb.AppendLine($"{n++}. {step.Title}");
                if (flow.RunInTerminal)
                {
                    AppendCommand(sb, "Terminal", TerminalCommand(step, shell) ?? "(not available in this shell)");
                }
                else
                {
                    var r = Resolve(step, shell);
                    if (r == null) AppendCommand(sb, "Command", "(none)");
                    else AppendCommand(sb, r.Value.Interpreter == ShellKind.Cmd ? "Command Prompt" : "PowerShell", r.Value.Text);
                }
                if (!string.IsNullOrWhiteSpace(step.RunIfCommand))
                    AppendCommand(sb, "Runs only if this succeeds", step.RunIfCommand!);
                if (!string.IsNullOrWhiteSpace(step.DetectCommand))
                    AppendCommand(sb, "Skipped if this succeeds", step.DetectCommand!);
                if (step.RequiresAdmin)
                    sb.AppendLine("   Needs administrator rights.");
                if (!string.IsNullOrWhiteSpace(step.Note))
                    sb.AppendLine("   Note: " + step.Note);
            }
            return sb.ToString().TrimEnd();
        }

        private static void AppendCommand(StringBuilder sb, string label, string command)
        {
            var lines = command.Replace("\r\n", "\n").Trim().Split('\n');
            sb.AppendLine($"   {label}: {lines[0]}");
            foreach (var extra in lines.Skip(1))
                sb.AppendLine("      " + extra.TrimEnd());
        }

        private static string? FirstNonBlank(params string?[] values) =>
            values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    }
}
