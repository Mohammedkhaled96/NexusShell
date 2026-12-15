using System;
using System.Threading;
using System.Threading.Tasks;
using NexusShell.Core;

namespace NexusShell.App.Interfaces
{
    public enum FlowEventType
    {
        FlowStarted, StepStarted, StepOutput, StepProgress, StepSkipped, StepSucceeded,
        StepFailed, FlowCompleted, FlowFailed, FlowCancelled, Info, Warning,

        /// <summary>An error or warning the step's script printed (decoded from PowerShell's CLIXML).</summary>
        StepError, StepWarning
    }

    /// <summary>A single progress notification raised while a flow runs.</summary>
    public sealed class FlowProgressEvent
    {
        public FlowEventType Type { get; init; }
        public string? FlowName { get; init; }
        public string? StepTitle { get; init; }
        public string? Message { get; init; }

        /// <summary>1-based number of the step this event belongs to (0 when not about a step).</summary>
        public int StepNumber { get; init; }

        /// <summary>Number of steps in the flow that raised the event.</summary>
        public int StepCount { get; init; }
    }

    public sealed class FlowResult
    {
        public bool Success { get; init; }
        public bool Cancelled { get; init; }
        public string? Error { get; init; }

        public static FlowResult Ok()                 => new() { Success = true };
        public static FlowResult Fail(string error)   => new() { Success = false, Error = error };
        public static FlowResult Stopped()             => new() { Success = false, Cancelled = true };
    }

    /// <summary>
    /// Runs flow steps as background processes (exit-code aware), so detect-before-step and
    /// prerequisite checks are reliable — unlike the interactive ConPTY terminal.
    /// </summary>
    public interface IFlowRunner
    {
        /// <summary>
        /// Runs <paramref name="flow"/> for the active <paramref name="shell"/>, reporting via
        /// <paramref name="progress"/>. When a prerequisite is missing, <paramref name="onPrerequisiteMissing"/>
        /// is awaited to ask the user; returning true runs the prerequisite's install flow first.
        /// </summary>
        Task<FlowResult> RunAsync(
            Flow flow,
            ShellKind shell,
            IProgress<FlowProgressEvent> progress,
            Func<FlowPrerequisite, Task<bool>> onPrerequisiteMissing,
            CancellationToken ct);

        /// <summary>
        /// Runs a detection command and reports whether it exited 0 and the version it printed.
        /// With <paramref name="useCache"/> a result from earlier in this session is reused.
        /// </summary>
        Task<ToolProbe> ProbeAsync(string detectCommand, bool useCache = false, CancellationToken ct = default);

        /// <summary>Reloads PATH for this app from the registry, so terminal tabs opened
        /// afterwards find tools that a flow just installed.</summary>
        void RefreshProcessPath();
    }
}
