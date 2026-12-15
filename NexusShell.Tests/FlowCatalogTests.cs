using System.Text.Json;
using System.Text.RegularExpressions;
using NexusShell.Core;

namespace NexusShell.Tests;

public class FlowCatalogTests
{
    private static readonly List<Flow> Catalog = FlowCatalog.Create();

    [Fact]
    public void Catalog_HasFlowsInEveryBuiltInCategory()
    {
        Assert.True(Catalog.Count >= 100, $"Expected a full catalog, got {Catalog.Count} flows.");
        foreach (var category in FlowCatalog.CategoryOrder.Where(c => c != FlowCatalog.UserCategory))
            Assert.Contains(Catalog, f => f.Category == category);
    }

    [Fact]
    public void EveryFlow_IsBuiltIn_AndHasIdNameToolCategoryAndSteps()
    {
        foreach (var f in Catalog)
        {
            Assert.True(f.IsBuiltIn, f.Id);
            Assert.False(string.IsNullOrWhiteSpace(f.Id));
            Assert.False(string.IsNullOrWhiteSpace(f.Name), f.Id);
            Assert.False(string.IsNullOrWhiteSpace(f.Description), f.Id);
            Assert.False(string.IsNullOrWhiteSpace(f.Tool), f.Id);
            Assert.Contains(f.Category, FlowCatalog.CategoryOrder);
            Assert.NotEmpty(f.Steps);
        }
    }

    [Fact]
    public void FlowIds_AreUnique()
    {
        var duplicates = Catalog.GroupBy(f => f.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(duplicates);
    }

    [Fact]
    public void EveryStep_HasATitle_AndRunsInBothPowerShellAndCmd()
    {
        foreach (var f in Catalog)
        foreach (var step in f.Steps)
        {
            Assert.False(string.IsNullOrWhiteSpace(step.Title), f.Id);
            Assert.NotNull(FlowCommands.Resolve(step, ShellKind.PowerShell));
            Assert.NotNull(FlowCommands.Resolve(step, ShellKind.Cmd));
        }
    }

    [Fact]
    public void Prerequisites_PointAtExistingInstallFlows()
    {
        var ids = new HashSet<string>(Catalog.Select(f => f.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var pre in Catalog.SelectMany(f => f.Prerequisites))
        {
            Assert.False(string.IsNullOrWhiteSpace(pre.DetectCommand));
            Assert.NotNull(pre.InstallFlowId);
            Assert.Contains(pre.InstallFlowId!, ids);
        }
        Assert.Contains(FlowCatalog.NodeInstallFlowId, ids);
    }

    [Fact]
    public void WingetCommands_AreExact_UseTheWingetSource_AndNeverPrompt()
    {
        var wingetCommands = Catalog.SelectMany(f => f.Steps)
            .Select(s => s.Command)
            .Where(c => c != null && c.StartsWith("winget ", StringComparison.Ordinal)
                        && (c.StartsWith("winget install") || c.StartsWith("winget upgrade") || c.StartsWith("winget uninstall")))
            .ToList();

        Assert.NotEmpty(wingetCommands);
        foreach (var c in wingetCommands)
        {
            Assert.Contains("--source winget", c);
            Assert.Contains("--disable-interactivity", c);
            Assert.Contains("--accept-source-agreements", c);
            if (c!.Contains("--id ")) Assert.Contains("-e --id ", c);
            if (c.StartsWith("winget install")) Assert.Contains("--no-upgrade", c);
        }
    }

    [Fact]
    public void WingetSteps_TreatHarmlessExitCodesAsSuccess()
    {
        foreach (var step in Catalog.SelectMany(f => f.Steps).Where(s => s.Command?.StartsWith("winget install -e") == true))
            Assert.Contains(FlowCommands.WingetAlreadyInstalled, step.SuccessExitCodes!);
        foreach (var step in Catalog.SelectMany(f => f.Steps).Where(s => s.Command?.StartsWith("winget upgrade -e") == true))
            Assert.Contains(FlowCommands.WingetNoApplicableUpgrade, step.SuccessExitCodes!);
        foreach (var step in Catalog.SelectMany(f => f.Steps).Where(s => s.Command?.StartsWith("winget uninstall") == true))
            Assert.Contains(FlowCommands.WingetNoPackageFound, step.SuccessExitCodes!);
    }

    [Fact]
    public void ToolsHaveOneRecommendedInstall_AtMost_AndOneDetectCommand()
    {
        foreach (var tool in Catalog.GroupBy(f => f.Tool))
        {
            Assert.True(tool.Count(f => f.IsRecommended) <= 1, tool.Key);
            Assert.True(tool.Select(f => f.DetectCommand).Distinct().Count() == 1, $"{tool.Key} flows disagree on how to detect it.");
        }
    }

    [Fact]
    public void InteractiveFlows_HaveASingleLineTerminalCommandForPowerShell()
    {
        var interactive = Catalog.Where(f => f.RunInTerminal).ToList();
        Assert.NotEmpty(interactive);
        foreach (var f in interactive)
            Assert.NotNull(FlowCommands.TerminalScript(f, ShellKind.PowerShell));
    }

    [Fact]
    public void Websites_AreHttps()
    {
        foreach (var site in Catalog.Select(f => f.Website).Where(w => w != null).Distinct())
            Assert.StartsWith("https://", site);
    }

    [Fact]
    public void ExpectedTools_ArePresent()
    {
        var tools = Catalog.Select(f => f.Tool).ToHashSet();
        foreach (var name in new[] { "Claude Code", "OpenAI Codex CLI", "GitHub Copilot CLI", "Gemini CLI", "Antigravity CLI", "Ollama",
                                     "Node.js LTS", "Python 3.14", "Git", "GitHub CLI", "Docker Desktop", "Azure CLI", "WSL", "WinGet" })
            Assert.Contains(name, tools);
    }

    [Fact]
    public void DotNetSdk_HasNoUninstallFlow_BecauseNexusShellRunsOnIt()
    {
        Assert.DoesNotContain(Catalog, f => f.Tool == ".NET SDK 10" && f.Kind == FlowKind.Uninstall);
    }

    [Fact]
    public void VersionReport_ListsSimpleDetectTools()
    {
        var report = Catalog.Single(f => f.Id == "tools.versions").Steps.Single().PowerShellCommand!;
        Assert.Contains("Show-Version 'Git' 'git' @('--version')", report);
        Assert.Contains("Show-Version 'Python 3.14' 'py' @('-3.14', '--version')", report);
        Assert.Contains("Show-Version '.NET SDK' 'dotnet' @('--version')", report);
        Assert.Contains("$LASTEXITCODE -ne 0", report); // a failing version command means "not installed"
        Assert.DoesNotContain("winget list", report);
    }

    [Fact]
    public void EveryTool_HasOneDescription_SharedByAllItsFlows()
    {
        foreach (var tool in Catalog.GroupBy(f => f.Tool))
        {
            var descriptions = tool.Select(f => f.ToolDescription).Distinct().ToList();
            Assert.Single(descriptions);
            Assert.False(string.IsNullOrWhiteSpace(descriptions[0]), tool.Key);
        }
    }

    [Fact]
    public void ScriptCommands_DoNotCallMathMaxWithAnIntLiteral()
    {
        // [math]::Max(1, $bigNumber) picks the Int32 overload in PowerShell and throws for disk sizes.
        foreach (var step in Catalog.SelectMany(f => f.Steps))
            Assert.DoesNotMatch(@"\[math\]::(Max|Min)\(\s*\d+\s*,", step.PowerShellCommand ?? "");
    }

    [Fact]
    public void Merge_DropsOldBuiltInsAndDuplicates_AndKeepsUserFlows()
    {
        var stored = new List<Flow?>
        {
            new() { Id = "node.install", Name = "Install Node.js (old)", IsBuiltIn = true, Steps = { new FlowStep { Title = "x", Command = "x" } } },
            new() { Id = "my.flow", Name = "My flow", Steps = { new FlowStep { Title = "Hi", Command = "echo hi" } } },
            new() { Id = "MY.FLOW", Name = "Duplicate", Steps = { new FlowStep { Title = "Hi", Command = "echo hi" } } },
            new() { Id = "git.install", Name = "Shadows a built-in", Steps = { new FlowStep { Title = "x", Command = "x" } } },
            new() { Id = "", Name = "No id" },
            null,
        };

        var merged = FlowCatalog.Merge(stored, out int dropped);

        Assert.Equal(5, dropped);
        Assert.Equal(Catalog.Count + 1, merged.Count);
        Assert.Single(merged, f => f.Id == "my.flow" && !f.IsBuiltIn);
        Assert.Equal("Install Node.js LTS", merged.Single(f => f.Id == "node.install").Name);
    }

    [Fact]
    public void Catalog_RoundTripsThroughJson()
    {
        var json = JsonSerializer.Serialize(Catalog, FlowJson.Options);
        var back = JsonSerializer.Deserialize<List<Flow>>(json, FlowJson.Options)!;
        Assert.Equal(Catalog.Count, back.Count);
        Assert.Equal(Catalog.Select(f => f.Id), back.Select(f => f.Id));
        Assert.Contains("\"Kind\": \"Uninstall\"", json);
        Assert.DoesNotContain("\"KindLabel\"", json);
    }

    [Fact]
    public void OldFlowsJson_StillDeserializes()
    {
        const string old = """
            [ { "Id": "user.x", "Name": "Old style", "Tool": "X", "Kind": "Install", "IsBuiltIn": false,
                "Prerequisites": [], "Steps": [ { "Title": "Run", "DetectCommand": null, "PowerShellCommand": "Write-Host hi",
                "CmdCommand": "echo hi", "RequiresAdmin": false, "ContinueOnError": false, "Note": null } ] } ]
            """;
        var flows = JsonSerializer.Deserialize<List<Flow>>(old, FlowJson.Options)!;
        var step = Assert.Single(Assert.Single(flows).Steps);
        Assert.Equal(new ResolvedCommand("echo hi", ShellKind.Cmd), FlowCommands.Resolve(step, ShellKind.Cmd));
        Assert.Equal(new ResolvedCommand("Write-Host hi", ShellKind.PowerShell), FlowCommands.Resolve(step, ShellKind.PowerShell));
    }

    [Fact]
    public void WingetIds_LookLikePublisherDotPackage()
    {
        var id = new Regex(@"--id ([^\s]+)");
        foreach (var c in Catalog.SelectMany(f => f.Steps).Select(s => s.Command ?? "").Where(c => c.StartsWith("winget ")))
        {
            var m = id.Match(c);
            if (m.Success) Assert.Matches(@"^[A-Za-z0-9\-]+\.[A-Za-z0-9.\-]+$", m.Groups[1].Value);
        }
    }
}
