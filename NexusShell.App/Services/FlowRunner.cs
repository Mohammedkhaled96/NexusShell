using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NexusShell.App.Interfaces;
using NexusShell.Core;

namespace NexusShell.App.Services
{
    /// <summary>
    /// Runs flow steps as background processes and reads each step's exit code, so detection,
    /// "run only if" conditions and prerequisite checks are reliable.
    /// <list type="bullet">
    /// <item>Shell-neutral commands and simple detection checks run through cmd.exe, which starts
    /// much faster than PowerShell; PowerShell steps run with -EncodedCommand (no quoting problems).</item>
    /// <item>Standard input is closed, so a command that unexpectedly asks a question fails at once
    /// instead of hanging until the timeout.</item>
    /// <item>PATH is re-read from the registry for every process, so a tool installed by an earlier
    /// step is found, and refreshed for the app afterwards so new terminal tabs find it too.</item>
    /// <item>Installer output is cleaned: colour codes and spinners are dropped and progress bars
    /// become a short progress text.</item>
    /// </list>
    /// </summary>
    public sealed class FlowRunner : IFlowRunner
    {
        private readonly IFlowLibrary _library;
        private readonly ILogger<FlowRunner> _logger;
        private readonly ConcurrentDictionary<string, ToolProbe> _probeCache = new(StringComparer.OrdinalIgnoreCase);

        private static readonly TimeSpan DefaultStepTimeout = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan OutputDrainTimeout = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(300);
        private const int MaxPrerequisiteDepth = 3;

        // NexusShell runs elevated and can be started in any folder (Explorer's context menu),
        // so the interpreters are started by absolute path and flows run in the user's profile
        // folder, never in whatever folder the app was opened in (Sonar S4036).
        private static readonly string CmdPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        private static readonly string PowerShellPath =
            Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

        private static readonly Lazy<bool> IsElevated = new(() =>
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        });

        public FlowRunner(IFlowLibrary library, ILogger<FlowRunner> logger)
        {
            _library = library;
            _logger = logger;
        }

        public async Task<FlowResult> RunAsync(
            Flow flow, ShellKind shell, IProgress<FlowProgressEvent> progress,
            Func<FlowPrerequisite, Task<bool>> onPrerequisiteMissing, CancellationToken ct)
        {
            try
            {
                return await RunCoreAsync(flow, shell, progress, onPrerequisiteMissing, depth: 0, ct).ConfigureAwait(false);
            }
            finally
            {
                // A flow may have installed or removed tools: let new terminal tabs see the new PATH.
                RefreshProcessPath();
            }
        }

        private async Task<FlowResult> RunCoreAsync(
            Flow flow, ShellKind shell, IProgress<FlowProgressEvent> progress,
            Func<FlowPrerequisite, Task<bool>> onPrerequisiteMissing, int depth, CancellationToken ct)
        {
            int count = flow.Steps.Count;
            progress.Report(new FlowProgressEvent
            {
                Type = FlowEventType.FlowStarted, FlowName = flow.DisplayName, Message = flow.DisplayName, StepCount = count
            });

            // 1. Prerequisites: detect, and offer to install the missing ones first.
            foreach (var pre in flow.Prerequisites)
            {
                if (ct.IsCancellationRequested) return FlowResult.Stopped();

                Info(progress, flow, $"Checking for {pre.ToolName}…");
                ToolProbe found;
                try { found = await ProbeAsync(pre.DetectCommand, useCache: false, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return FlowResult.Stopped(); }

                if (found.IsPresent)
                {
                    Info(progress, flow, found.Version != null ? $"{pre.ToolName} {found.Version} is installed." : $"{pre.ToolName} is installed.");
                    continue;
                }

                Info(progress, flow, $"{pre.ToolName} is not installed.");
                if (!await onPrerequisiteMissing(pre).ConfigureAwait(false))
                    return FlowResult.Fail($"{pre.ToolName} is needed but was not installed.");

                var preFlow = pre.InstallFlowId != null ? _library.GetById(pre.InstallFlowId) : null;
                if (preFlow == null)
                    return FlowResult.Fail($"There is no install flow for {pre.ToolName}.");
                if (depth >= MaxPrerequisiteDepth)
                    return FlowResult.Fail($"Prerequisites are nested too deeply to install {pre.ToolName}.");

                var preResult = await RunCoreAsync(preFlow, shell, progress, onPrerequisiteMissing, depth + 1, ct).ConfigureAwait(false);
                if (!preResult.Success)
                    return preResult.Cancelled ? preResult : FlowResult.Fail($"Installing {pre.ToolName} failed. {preResult.Error}");

                progress.Report(new FlowProgressEvent
                {
                    Type = FlowEventType.FlowStarted, FlowName = flow.DisplayName, Message = flow.DisplayName, StepCount = count
                });
            }

            // 2. Steps: check conditions, then run.
            for (int i = 0; i < count; i++)
            {
                var step = flow.Steps[i];
                int number = i + 1;
                if (ct.IsCancellationRequested) return FlowResult.Stopped();

                progress.Report(Event(FlowEventType.StepStarted, flow, step, number, count));

                try
                {
                    if (!string.IsNullOrWhiteSpace(step.RunIfCommand) &&
                        !(await ProbeAsync(step.RunIfCommand!, useCache: false, ct).ConfigureAwait(false)).IsPresent)
                    {
                        progress.Report(Event(FlowEventType.StepSkipped, flow, step, number, count, "Does not apply on this computer, skipped."));
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(step.DetectCommand) &&
                        (await ProbeAsync(step.DetectCommand!, useCache: false, ct).ConfigureAwait(false)).IsPresent)
                    {
                        progress.Report(Event(FlowEventType.StepSkipped, flow, step, number, count, "Already done, skipped."));
                        continue;
                    }
                }
                catch (OperationCanceledException)
                {
                    return FlowResult.Stopped();
                }

                var command = FlowCommands.Resolve(step, shell);
                if (command == null)
                {
                    progress.Report(Event(FlowEventType.StepSkipped, flow, step, number, count, "No command for this shell, skipped."));
                    continue;
                }

                if (step.RequiresAdmin && !IsElevated.Value)
                    progress.Report(Event(FlowEventType.Warning, flow, step, number, count,
                        "This step needs administrator rights and NexusShell is not running as administrator. Windows may ask for permission, or the step may fail."));

                var timeout = step.TimeoutMinutes is > 0 ? TimeSpan.FromMinutes(step.TimeoutMinutes.Value) : DefaultStepTimeout;
                var output = new StepOutputSink(progress, flow, step, number, count);
                int exit;
                try
                {
                    exit = await ExecAsync(command.Value, output.OnLine, output.OnLine, timeout, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return FlowResult.Stopped();
                }
                catch (TimeoutException)
                {
                    var message = $"Stopped after {timeout.TotalMinutes:0} minutes without finishing.";
                    progress.Report(Event(FlowEventType.StepFailed, flow, step, number, count, message));
                    if (step.ContinueOnError) continue;
                    return FlowResult.Fail($"{step.Title}: {message}");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Flow step '{Step}' could not start.", step.Title);
                    progress.Report(Event(FlowEventType.StepFailed, flow, step, number, count, ex.Message));
                    if (step.ContinueOnError) continue;
                    return FlowResult.Fail($"{step.Title}: {ex.Message}");
                }

                var meaning = FlowCommands.DescribeExitCode(exit);
                if (FlowCommands.IsSuccess(step, exit))
                {
                    var note = exit != 0 ? meaning
                             : output.ErrorCount > 0 ? "Finished, but printed the errors shown above."
                             : null;
                    progress.Report(Event(FlowEventType.StepSucceeded, flow, step, number, count, note));
                    continue;
                }

                var detail = meaning != null ? $"{meaning} (exit code {FormatExitCode(exit)})" : $"Exit code {FormatExitCode(exit)}.";
                progress.Report(Event(FlowEventType.StepFailed, flow, step, number, count, detail));
                if (!step.ContinueOnError)
                    return FlowResult.Fail($"{step.Title} failed. {detail}");
            }

            progress.Report(new FlowProgressEvent
            {
                Type = FlowEventType.FlowCompleted, FlowName = flow.DisplayName, Message = flow.DisplayName, StepCount = count, StepNumber = count
            });
            return FlowResult.Ok();
        }

        public async Task<ToolProbe> ProbeAsync(string detectCommand, bool useCache = false, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(detectCommand)) return new ToolProbe(false, null);
            var key = detectCommand.Trim();
            if (useCache && _probeCache.TryGetValue(key, out var cached)) return cached;

            var stdout = new List<string>();
            var stderr = new List<string>();
            int exit;
            try
            {
                var command = new ResolvedCommand(key, FlowCommands.DetectionInterpreter(key));
                exit = await ExecAsync(command, line => Collect(stdout, line), line => Collect(stderr, line), ProbeTimeout, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Detection command failed: {Command}", key);
                exit = -1;
            }

            ToolProbe result;
            lock (stdout)
            lock (stderr)
            {
                result = exit == 0
                    ? new ToolProbe(true, FlowCommands.ExtractVersion(stdout) ?? FlowCommands.ExtractVersion(stderr))
                    : new ToolProbe(false, null);
            }
            _probeCache[key] = result;
            return result;
        }

        public void RefreshProcessPath()
        {
            var path = BuildFreshPath();
            if (path == null) return;
            try { Environment.SetEnvironmentVariable("PATH", path); }
            catch (Exception ex) { _logger.LogDebug(ex, "Could not refresh PATH."); }
        }

        // ── Process plumbing ────────────────────────────────────────────────────────

        private static async Task<int> ExecAsync(
            ResolvedCommand command, Action<string> onStdout, Action<string> onStderr, TimeSpan timeout, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                RedirectStandardInput  = true,
                UseShellExecute        = false,
                CreateNoWindow         = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding  = Encoding.UTF8,
                WorkingDirectory       = SafeWorkingDirectory(),
            };

            if (command.Interpreter == ShellKind.Cmd)
            {
                psi.FileName = CmdPath;
                psi.Arguments = FlowCommands.CmdArguments(command.Text);
            }
            else
            {
                psi.FileName = PowerShellPath;
                psi.ArgumentList.Add("-NoProfile");
                psi.ArgumentList.Add("-NonInteractive");
                psi.ArgumentList.Add("-ExecutionPolicy");
                psi.ArgumentList.Add("Bypass");
                psi.ArgumentList.Add("-EncodedCommand");
                psi.ArgumentList.Add(FlowCommands.EncodePowerShell(FlowCommands.BuildPowerShellScript(command.Text)));
            }

            var path = BuildFreshPath();
            if (path != null) psi.Environment["PATH"] = path;
            psi.Environment["NoDefaultCurrentDirectoryInExePath"] = "1"; // cmd.exe: don't run programs from the current folder
            psi.Environment["WSL_UTF8"] = "1";                     // wsl.exe prints UTF-16 otherwise
            psi.Environment["NO_COLOR"] = "1";
            psi.Environment["npm_config_fund"] = "false";          // quieter, faster npm
            psi.Environment["npm_config_audit"] = "false";
            psi.Environment["npm_config_update_notifier"] = "false";

            using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var stdoutDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var stderrDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            proc.Exited += (_, _) => exited.TrySetResult();
            proc.OutputDataReceived += (_, e) => { if (e.Data == null) stdoutDone.TrySetResult(); else onStdout(e.Data); };
            proc.ErrorDataReceived  += (_, e) => { if (e.Data == null) stderrDone.TrySetResult(); else onStderr(e.Data); };

            proc.Start();
            try { proc.StandardInput.Close(); } catch { /* the process may already be gone */ }
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            using var timeoutCts = new CancellationTokenSource(timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
            try
            {
                await exited.Task.WaitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                TryKill(proc);
                if (!ct.IsCancellationRequested && timeoutCts.IsCancellationRequested)
                    throw new TimeoutException();
                throw;
            }

            // Let the last lines arrive, but don't wait forever: a program the step started
            // (an app launched by its installer) can keep the output pipe open.
            try
            {
                await Task.WhenAll(stdoutDone.Task, stderrDone.Task).WaitAsync(OutputDrainTimeout, ct).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // A child process still holds the output pipes open. The exit code is
                // already known, so stop waiting for the rest of the output.
            }

            return proc.ExitCode;
        }

        /// <summary>Machine + user PATH from the registry, then any entries only this process has
        /// (for example ones added in the Environment Variables manager). Null when unavailable.</summary>
        private static string? BuildFreshPath()
        {
            try
            {
                var parts = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Add(string? list)
                {
                    if (string.IsNullOrEmpty(list)) return;
                    foreach (var entry in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        if (seen.Add(entry.TrimEnd('\\'))) parts.Add(entry);
                }
                Add(Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine));
                Add(Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User));
                Add(Environment.GetEnvironmentVariable("PATH"));
                return parts.Count > 0 ? string.Join(";", parts) : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>The user's profile folder (where a new terminal starts), or System32 as a fallback.</summary>
        private static string SafeWorkingDirectory()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return !string.IsNullOrEmpty(home) && Directory.Exists(home) ? home : Environment.SystemDirectory;
        }

        private static void TryKill(Process proc)
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
        }

        private static void Collect(List<string> lines, string raw)
        {
            var (kind, text) = FlowCommands.CleanOutputLine(raw);
            if (kind != FlowOutputKind.Line) return;
            lock (lines) { if (lines.Count < 50) lines.Add(text); }
        }

        private static string FormatExitCode(int code) =>
            code is < 0 or > 0xFFFF ? $"0x{code:X8}" : code.ToString();

        private static void Info(IProgress<FlowProgressEvent> progress, Flow flow, string message) =>
            progress.Report(new FlowProgressEvent { Type = FlowEventType.Info, FlowName = flow.DisplayName, Message = message, StepCount = flow.Steps.Count });

        private static FlowProgressEvent Event(FlowEventType type, Flow flow, FlowStep step, int number, int count, string? message = null) => new()
        {
            Type = type, FlowName = flow.DisplayName, StepTitle = step.Title, StepNumber = number, StepCount = count, Message = message
        };

        /// <summary>Turns a step's raw output into log lines and throttled progress updates.</summary>
        private sealed class StepOutputSink
        {
            private readonly IProgress<FlowProgressEvent> _progress;
            private readonly Flow _flow;
            private readonly FlowStep _step;
            private readonly int _number, _count;
            private readonly Stopwatch _sinceProgress = Stopwatch.StartNew();
            private readonly object _gate = new();
            private string _lastProgress = "";

            public StepOutputSink(IProgress<FlowProgressEvent> progress, Flow flow, FlowStep step, int number, int count)
            {
                _progress = progress; _flow = flow; _step = step; _number = number; _count = count;
            }

            private int _errorCount;

            /// <summary>How many error lines the step printed.</summary>
            public int ErrorCount => Volatile.Read(ref _errorCount);

            public void OnLine(string raw)
            {
                if (FlowCommands.IsClixml(raw))
                {
                    foreach (var (messageKind, message) in FlowCommands.ParseClixml(raw))
                    {
                        if (messageKind == FlowOutputKind.Error) Interlocked.Increment(ref _errorCount);
                        _progress.Report(Event(messageKind == FlowOutputKind.Error ? FlowEventType.StepError : FlowEventType.StepWarning,
                            _flow, _step, _number, _count, message));
                    }
                    return;
                }

                var (kind, text) = FlowCommands.CleanOutputLine(raw);
                if (kind == FlowOutputKind.Line)
                {
                    _progress.Report(Event(FlowEventType.StepOutput, _flow, _step, _number, _count, text));
                    return;
                }
                if (kind != FlowOutputKind.Progress) return;

                lock (_gate)
                {
                    if (text == _lastProgress || _sinceProgress.Elapsed < ProgressInterval) return;
                    _lastProgress = text;
                    _sinceProgress.Restart();
                }
                _progress.Report(Event(FlowEventType.StepProgress, _flow, _step, _number, _count, text));
            }
        }
    }
}
