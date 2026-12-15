using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NexusShell.Core
{
    /// <summary>What a flow does. Drives the label, the order of actions and confirmation prompts.</summary>
    public enum FlowKind { Install, Update, Uninstall, Status, Task }

    /// <summary>The active shell, derived from the selected shell profile.</summary>
    public enum ShellKind { PowerShell, Cmd, Wsl }

    /// <summary>A tool that must be present before a flow runs.</summary>
    public class FlowPrerequisite
    {
        public string ToolName { get; set; } = "";        // e.g. "Node.js"
        public string DetectCommand { get; set; } = "";   // exit 0 means present (e.g. "node --version")
        public string? InstallFlowId { get; set; }        // flow to offer when missing (optional)
    }

    /// <summary>One step of a flow.</summary>
    public class FlowStep
    {
        public string Title { get; set; } = "";

        /// <summary>Optional. When this command exits 0 the step is already satisfied and is skipped.</summary>
        public string? DetectCommand { get; set; }

        /// <summary>Optional. The step runs only when this command exits 0
        /// (for example "only when the tool was installed with npm").</summary>
        public string? RunIfCommand { get; set; }

        /// <summary>A command that is valid in both PowerShell and Command Prompt (winget, npm, …).</summary>
        public string? Command { get; set; }

        public string? PowerShellCommand { get; set; }
        public string? CmdCommand { get; set; }

        /// <summary>Non-zero exit codes that still mean success, such as winget's "no newer version".</summary>
        public List<int>? SuccessExitCodes { get; set; }

        /// <summary>How long the step may run before it is stopped. Defaults to 15 minutes.</summary>
        public int? TimeoutMinutes { get; set; }

        public bool RequiresAdmin { get; set; }
        public bool ContinueOnError { get; set; }
        public string? Note { get; set; }

        /// <summary>The command a user would type in the given shell, or null when the step has none for it.</summary>
        public string? CommandFor(ShellKind shell) => FlowCommands.TerminalCommand(this, shell);
    }

    /// <summary>A named, runnable workflow: install, update or remove a tool, or a maintenance task.</summary>
    public class Flow
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";

        /// <summary>The tool the flow belongs to. Flows with the same tool are shown together.</summary>
        public string Tool { get; set; } = "";

        /// <summary>Optional. What the tool itself is, shown above its actions.</summary>
        public string? ToolDescription { get; set; }

        /// <summary>The group the tool is listed under, e.g. "AI coding assistants".</summary>
        public string Category { get; set; } = "";

        public FlowKind Kind { get; set; } = FlowKind.Install;

        /// <summary>Optional. Exits 0 when the tool is installed; its first output line carries the version.</summary>
        public string? DetectCommand { get; set; }

        /// <summary>Optional. The tool's home page.</summary>
        public string? Website { get; set; }

        /// <summary>Optional. Asked before the flow runs. Uninstall flows always ask.</summary>
        public string? ConfirmMessage { get; set; }

        /// <summary>Optional. Shown after the flow succeeds, e.g. how to start using the tool.</summary>
        public string? AfterRunMessage { get; set; }

        /// <summary>Interactive flows (sign-ins, prompts) are typed into the active terminal tab
        /// instead of running in the background.</summary>
        public bool RunInTerminal { get; set; }

        /// <summary>Marks the preferred way to install a tool that offers several.</summary>
        public bool IsRecommended { get; set; }

        public List<FlowPrerequisite> Prerequisites { get; set; } = new();
        public List<FlowStep> Steps { get; set; } = new();

        /// <summary>Built-in flows ship with the app and are rebuilt on every start; they are never
        /// saved to flows.json. Entries marked built-in in an older flows.json are dropped.</summary>
        public bool IsBuiltIn { get; set; }

        [JsonIgnore]
        public string KindLabel => Kind switch
        {
            FlowKind.Install   => "Install",
            FlowKind.Update    => "Update",
            FlowKind.Uninstall => "Uninstall",
            FlowKind.Status    => "Check",
            _                  => "Task"
        };

        [JsonIgnore]
        public string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"{KindLabel} {Tool}".Trim() : Name;

        [JsonIgnore]
        public bool RequiresAdmin => Steps.Any(s => s.RequiresAdmin);

        // Lists and screen readers name an item by its ToString().
        public override string ToString() => DisplayName;
    }

    /// <summary>Result of running a tool's detection command.</summary>
    public sealed record ToolProbe(bool IsPresent, string? Version);

    /// <summary>JSON settings shared by flows.json, import and export.</summary>
    public static class FlowJson
    {
        public static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() }
        };
    }
}
