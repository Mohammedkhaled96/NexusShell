using System.Text;
using NexusShell.Core;

namespace NexusShell.Tests;

public class FlowCommandsTests
{
    [Theory]
    [InlineData("git --version", true)]
    [InlineData("py -3.14 --version", true)]
    [InlineData("kubectl version --client", true)]
    [InlineData("npm ls -g @openai/codex --depth=0", true)]
    [InlineData("winget list -e --id Microsoft.OpenJDK.25 --source winget", true)]
    [InlineData("if (Test-Path x) { exit 0 }", false)]
    [InlineData("dotnet --list-sdks | findstr 10.", false)]
    [InlineData("echo %PATH%", false)]
    [InlineData("where git >nul", false)]
    [InlineData("$v = 1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSimpleCommand(string? command, bool expected) =>
        Assert.Equal(expected, FlowCommands.IsSimpleCommand(command));

    [Fact]
    public void DetectionInterpreter_UsesCmdForSimpleCommands_PowerShellOtherwise()
    {
        Assert.Equal(ShellKind.Cmd, FlowCommands.DetectionInterpreter("node --version"));
        Assert.Equal(ShellKind.PowerShell, FlowCommands.DetectionInterpreter("if (Test-Path x) { exit 0 } else { exit 1 }"));
    }

    [Fact]
    public void Resolve_PrefersTheShellSpecificCommand_ThenTheNeutralOne_ThenTheOther()
    {
        var both = new FlowStep { PowerShellCommand = "ps", CmdCommand = "cmd" };
        Assert.Equal(new ResolvedCommand("ps", ShellKind.PowerShell), FlowCommands.Resolve(both, ShellKind.PowerShell));
        Assert.Equal(new ResolvedCommand("cmd", ShellKind.Cmd), FlowCommands.Resolve(both, ShellKind.Cmd));
        Assert.Equal(new ResolvedCommand("ps", ShellKind.PowerShell), FlowCommands.Resolve(both, ShellKind.Wsl));

        var neutral = new FlowStep { Command = "winget --version" };
        Assert.Equal(new ResolvedCommand("winget --version", ShellKind.Cmd), FlowCommands.Resolve(neutral, ShellKind.PowerShell));
        Assert.Equal(new ResolvedCommand("winget --version", ShellKind.Cmd), FlowCommands.Resolve(neutral, ShellKind.Cmd));

        // A PowerShell-only step still runs, in PowerShell, for a Command Prompt user.
        var psOnly = new FlowStep { PowerShellCommand = "Get-Date" };
        Assert.Equal(new ResolvedCommand("Get-Date", ShellKind.PowerShell), FlowCommands.Resolve(psOnly, ShellKind.Cmd));

        Assert.Null(FlowCommands.Resolve(new FlowStep(), ShellKind.PowerShell));
    }

    [Fact]
    public void TerminalScript_JoinsStepsForTheShell_AndRefusesWslOrMissingCommands()
    {
        var flow = new Flow
        {
            Steps =
            {
                new FlowStep { Command = "gh auth login" },
                new FlowStep { PowerShellCommand = "Write-Host done", CmdCommand = "echo done" },
            }
        };
        Assert.Equal("gh auth login; Write-Host done", FlowCommands.TerminalScript(flow, ShellKind.PowerShell));
        Assert.Equal("gh auth login & echo done", FlowCommands.TerminalScript(flow, ShellKind.Cmd));
        Assert.Null(FlowCommands.TerminalScript(flow, ShellKind.Wsl));

        var psOnly = new Flow { Steps = { new FlowStep { PowerShellCommand = "Read-Host 'Name'" } } };
        Assert.Null(FlowCommands.TerminalScript(psOnly, ShellKind.Cmd));
        Assert.Null(FlowCommands.TerminalScript(new Flow(), ShellKind.PowerShell));
    }

    [Theory]
    [InlineData("git version 2.47.1.windows.1", "2.47.1")]
    [InlineData("v22.11.0", "22.11.0")]
    [InlineData("Python 3.14.0", "3.14.0")]
    [InlineData("go version go1.23.4 windows/amd64", "1.23.4")]
    [InlineData("aws-cli/2.17.0 Python/3.11.9 Windows/10 exe/AMD64", "2.17.0")]
    [InlineData("jq-1.7.1", "1.7.1")]
    [InlineData("Client Version: v1.31.2", "1.31.2")]
    [InlineData("version.BuildInfo{Version:\"v3.16.3\", GitCommit:\"x\"}", "3.16.3")]
    [InlineData("2.0.14 (Claude Code)", "2.0.14")]
    [InlineData("10.0.405 [C:\\Program Files\\dotnet\\sdk]", "10.0.405")]
    [InlineData("Microsoft Build of OpenJDK with Hotspot 25  Microsoft.OpenJDK.25  25.0.5.103  winget", "25.0.5.103")]
    [InlineData("24.08", "24.08")]
    public void ExtractVersion_FindsTheFirstVersionNumber(string line, string expected) =>
        Assert.Equal(expected, FlowCommands.ExtractVersion(new[] { line }));

    [Fact]
    public void ExtractVersion_SkipsBlankAndNoiseLines_AndReturnsNullWhenThereIsNone()
    {
        Assert.Equal("1.2.3", FlowCommands.ExtractVersion(new[] { "", "#< CLIXML <Objs Version=\"1.1.0.1\">", "tool 1.2.3" }));
        Assert.Null(FlowCommands.ExtractVersion(new[] { "no version here" }));
        Assert.Null(FlowCommands.ExtractVersion(null));
    }

    [Theory]
    [InlineData("   -  ", FlowOutputKind.Skip, "")]
    [InlineData("  \\ ", FlowOutputKind.Skip, "")]
    [InlineData("", FlowOutputKind.Skip, "")]
    [InlineData("#< CLIXML", FlowOutputKind.Skip, "")]
    [InlineData("  ██████████████▒▒▒▒▒▒▒▒▒▒  12.0 MB / 50.3 MB", FlowOutputKind.Progress, "12.0 MB / 50.3 MB")]
    [InlineData("  ████████████████████████████  100%", FlowOutputKind.Progress, "100%")]
    [InlineData("Found Git [Git.Git] Version 2.56.1", FlowOutputKind.Line, "Found Git [Git.Git] Version 2.56.1")]
    [InlineData("\u001b[32madded 1 package\u001b[0m in 3s", FlowOutputKind.Line, "added 1 package in 3s")]
    [InlineData("old text\rnew text", FlowOutputKind.Line, "new text")]
    public void CleanOutputLine(string raw, FlowOutputKind kind, string text)
    {
        var result = FlowCommands.CleanOutputLine(raw);
        Assert.Equal(kind, result.Kind);
        Assert.Equal(text, result.Text);
    }

    [Fact]
    public void PowerShellScript_PassesNativeExitCodesThrough_AndTurnsProgressOff()
    {
        var script = FlowCommands.BuildPowerShellScript("winget upgrade -e --id Git.Git");
        Assert.StartsWith("$ProgressPreference = 'SilentlyContinue'", script);
        Assert.Contains("winget upgrade -e --id Git.Git\n", script);
        Assert.Contains("exit $global:LASTEXITCODE", script);
        Assert.EndsWith("exit 0\n", script);

        var encoded = FlowCommands.EncodePowerShell(script);
        Assert.Equal(script, Encoding.Unicode.GetString(Convert.FromBase64String(encoded)));
    }

    [Fact]
    public void CmdArguments_SkipAutoRunAndQuoteTheWholeCommand() =>
        Assert.Equal("/d /s /c \"echo \"a b\" & echo c\"", FlowCommands.CmdArguments("echo \"a b\" & echo c"));

    [Fact]
    public void WingetExitCodes_MatchTheDocumentedValues()
    {
        Assert.Equal(-1978335212, FlowCommands.WingetNoPackageFound);
        Assert.Equal(-1978335189, FlowCommands.WingetNoApplicableUpgrade);
        Assert.Equal(-1978335135, FlowCommands.WingetAlreadyInstalled);
    }

    [Fact]
    public void IsSuccess_AcceptsZeroAndListedCodes()
    {
        var step = new FlowStep { SuccessExitCodes = new List<int> { FlowCommands.WingetNoApplicableUpgrade } };
        Assert.True(FlowCommands.IsSuccess(step, 0));
        Assert.True(FlowCommands.IsSuccess(step, FlowCommands.WingetNoApplicableUpgrade));
        Assert.False(FlowCommands.IsSuccess(step, 1));
        Assert.False(FlowCommands.IsSuccess(new FlowStep(), 1));
    }

    [Fact]
    public void DescribeExitCode_ExplainsKnownCodes()
    {
        Assert.Equal("Already up to date.", FlowCommands.DescribeExitCode(FlowCommands.WingetNoApplicableUpgrade));
        Assert.Equal("Already installed.", FlowCommands.DescribeExitCode(FlowCommands.WingetAlreadyInstalled));
        Assert.NotNull(FlowCommands.DescribeExitCode(FlowCommands.CmdCommandNotFound));
        Assert.Null(FlowCommands.DescribeExitCode(5));
    }

    [Fact]
    public void Describe_ListsStepsWithTheirCommandsAndConditions()
    {
        var flow = FlowCatalog.Create().Single(f => f.Id == "claude.update");
        var text = FlowCommands.Describe(flow, ShellKind.PowerShell);
        Assert.Contains("1. Update the winget package", text);
        Assert.Contains("Command Prompt: winget upgrade -e --id Anthropic.ClaudeCode", text);
        Assert.Contains("Runs only if this succeeds: winget list -e --id Anthropic.ClaudeCode", text);
        Assert.Contains("2. Run claude update", text);
        Assert.Contains("Skipped if this succeeds:", text);
    }

    [Fact]
    public void ParseClixml_ReturnsErrorsAndWarnings_WithoutPositionLines()
    {
        // What powershell.exe -EncodedCommand writes to redirected stderr (captured from Windows PowerShell 5.1).
        const string raw =
            "<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">" +
            "<Obj S=\"progress\" RefId=\"0\"><MS><PR N=\"Record\"><AV>Preparing modules for first use.</AV></PR></MS></Obj>" +
            "<S S=\"Error\">Cannot convert argument \"val2\" to type &quot;System.Int32&quot;_x000D__x000A_</S>" +
            "<S S=\"Error\">At line:1 char:76_x000D__x000A_</S>" +
            "<S S=\"Error\">+ ... ch-Object { '{0}' -f $ ..._x000D__x000A_</S>" +
            "<S S=\"Error\">+                 ~~~~~~~~~~_x000D__x000A_</S>" +
            "<S S=\"Error\">    + CategoryInfo          : NotSpecified: (:) [], MethodException_x000D__x000A_</S>" +
            "<S S=\"Error\">    + FullyQualifiedErrorId : MethodArgumentConversionInvalidCastArgument_x000D__x000A_</S>" +
            "<S S=\"Error\"> _x000D__x000A_</S>" +
            "<S S=\"warning\">Disk &lt;C:&gt; is nearly full</S>" +
            "<S S=\"verbose\">ignored</S></Objs>";

        Assert.True(FlowCommands.IsClixml(raw));
        var messages = FlowCommands.ParseClixml(raw);
        Assert.Equal(2, messages.Count);
        Assert.Equal((FlowOutputKind.Error, "Cannot convert argument \"val2\" to type \"System.Int32\""), messages[0]);
        Assert.Equal((FlowOutputKind.Warning, "Disk <C:> is nearly full"), messages[1]);
    }

    [Fact]
    public void ParseClixml_SkipsWrappedPositionLines_AndKeepsTheNextError()
    {
        // Captured from Get-Item on a missing path: the CategoryInfo line wraps, leaving "   n" on its own line.
        const string raw =
            "<Objs Version=\"1.1.0.1\" xmlns=\"http://schemas.microsoft.com/powershell/2004/04\">" +
            "<S S=\"Error\">Get-Item : Cannot find path 'C:\\nexusshell-missing-file.txt' because it does not exist._x000D__x000A_</S>" +
            "<S S=\"Error\">At line:2 char:1_x000D__x000A_</S>" +
            "<S S=\"Error\">+ Get-Item 'C:\\nexusshell-missing-file.txt'; Write-Warning 'This is a t ..._x000D__x000A_</S>" +
            "<S S=\"Error\">+ ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~_x000D__x000A_</S>" +
            "<S S=\"Error\">    + CategoryInfo          : ObjectNotFound: (C:\\nexusshell-missing-file.txt:String) [Get-Item], ItemNotFoundExceptio _x000D__x000A_</S>" +
            "<S S=\"Error\">   n_x000D__x000A_</S>" +
            "<S S=\"Error\">    + FullyQualifiedErrorId : PathNotFound,Microsoft.PowerShell.Commands.GetItemCommand_x000D__x000A_</S>" +
            "<S S=\"Error\"> _x000D__x000A_</S>" +
            "<S S=\"Error\">Second error_x000D__x000A_</S>" +
            "<S S=\"Error\">At line:3 char:1_x000D__x000A_</S>" +
            "<S S=\"Error\"> _x000D__x000A_</S>" +
            "<S S=\"warning\">This is a test warning</S></Objs>";

        var messages = FlowCommands.ParseClixml(raw);
        Assert.Equal(new[]
        {
            (FlowOutputKind.Error, "Get-Item : Cannot find path 'C:\\nexusshell-missing-file.txt' because it does not exist."),
            (FlowOutputKind.Error, "Second error"),
            (FlowOutputKind.Warning, "This is a test warning"),
        }, messages);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#< CLIXML")]
    [InlineData("plain output line")]
    public void ParseClixml_IgnoresOtherLines(string? raw)
    {
        Assert.False(FlowCommands.IsClixml(raw));
        Assert.Empty(FlowCommands.ParseClixml(raw));
    }

    [Fact]
    public void Flow_Labels()
    {
        Assert.Equal("Check", new Flow { Kind = FlowKind.Status }.KindLabel);
        Assert.Equal("Update Git", new Flow { Kind = FlowKind.Update, Tool = "Git" }.DisplayName);
        Assert.Equal("Custom", new Flow { Name = "Custom" }.ToString());
        Assert.True(new Flow { Steps = { new FlowStep { RequiresAdmin = true } } }.RequiresAdmin);
    }
}
