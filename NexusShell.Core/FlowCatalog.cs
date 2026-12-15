using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace NexusShell.Core
{
    /// <summary>
    /// The built-in flow library. It is rebuilt on every start and never written to flows.json, so
    /// an app update always brings the current commands and old built-in copies cannot linger.
    /// winget IDs were checked with "winget show"; installer URLs and npm packages are the vendors'.
    /// </summary>
    public static class FlowCatalog
    {
        public const string AiCategory        = "AI coding assistants";
        public const string RuntimesCategory  = "Languages & runtimes";
        public const string DevToolsCategory  = "Developer tools";
        public const string CloudCategory     = "Cloud & DevOps";
        public const string UtilitiesCategory = "Command-line utilities";
        public const string SystemCategory    = "Windows & maintenance";
        public const string UserCategory      = "My flows";

        /// <summary>The order categories are listed in.</summary>
        public static readonly IReadOnlyList<string> CategoryOrder = new[]
        {
            AiCategory, RuntimesCategory, DevToolsCategory, CloudCategory, UtilitiesCategory, SystemCategory, UserCategory
        };

        /// <summary>The Node.js install flow, offered when an npm-based flow finds Node.js missing.</summary>
        public const string NodeInstallFlowId = "node.install";

        private const string WingetAgreements = "--accept-source-agreements --accept-package-agreements --disable-interactivity";

        public static string WingetInstall(string id)   => $"winget install -e --id {id} --source winget --no-upgrade {WingetAgreements}";
        public static string WingetUpgrade(string id)   => $"winget upgrade -e --id {id} --source winget {WingetAgreements}";
        public static string WingetUninstall(string id) => $"winget uninstall -e --id {id} --source winget --accept-source-agreements --disable-interactivity";
        public static string WingetIsInstalled(string id) => $"winget list -e --id {id} --source winget --accept-source-agreements --disable-interactivity";
        public static string NpmIsInstalled(string package) => $"npm ls -g {package} --depth=0";

        private sealed record ToolInfo(string Key, string Name, string Category, string Description, string? Detect, string? Website);

        // ── Public API ─────────────────────────────────────────────────────────────

        /// <summary>Builds a fresh copy of every built-in flow (callers may modify it).</summary>
        public static List<Flow> Create()
        {
            var flows = new List<Flow>();
            AddAiAssistants(flows);
            AddRuntimes(flows);
            AddDeveloperTools(flows);
            AddCloudTools(flows);
            AddUtilities(flows);
            AddMaintenance(flows); // last: its version report lists the tools added above

            foreach (var f in flows) f.IsBuiltIn = true;
            return flows;
        }

        /// <summary>
        /// Combines the built-in flows with the user's saved flows. Entries that an older version
        /// saved as built-in, user flows that reuse a built-in Id, duplicates and empty entries are
        /// dropped; <paramref name="dropped"/> counts them so the caller can rewrite flows.json.
        /// </summary>
        public static List<Flow> Merge(IEnumerable<Flow?>? stored, out int dropped)
        {
            var builtIns = Create();
            var builtInIds = new HashSet<string>(builtIns.Select(f => f.Id), StringComparer.OrdinalIgnoreCase);
            var userIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var user = new List<Flow>();
            dropped = 0;

            foreach (var f in stored ?? Enumerable.Empty<Flow?>())
            {
                if (f == null || string.IsNullOrWhiteSpace(f.Id) || f.IsBuiltIn ||
                    builtInIds.Contains(f.Id) || !userIds.Add(f.Id))
                {
                    dropped++;
                    continue;
                }
                user.Add(f);
            }

            builtIns.AddRange(user);
            return builtIns;
        }

        // ── AI coding assistants ───────────────────────────────────────────────────

        private static void AddAiAssistants(List<Flow> flows)
        {
            // Claude Code: native installer (recommended), winget or npm.
            var claude = new ToolInfo("claude", "Claude Code", AiCategory,
                "Anthropic's AI coding agent for the terminal (command: claude).",
                "claude --version", "https://www.anthropic.com/claude-code");
            const string claudeWinget = "Anthropic.ClaudeCode";
            const string claudeNpm = "@anthropic-ai/claude-code";
            const string claudeAfter = "Claude Code is installed. Open a new terminal tab (Ctrl+T) and run claude to sign in.";
            const string nativeClaudeExists = "if (Test-Path \"$env:USERPROFILE\\.local\\bin\\claude.exe\") { exit 0 } else { exit 1 }";

            var native = NewFlow(claude, "install", FlowKind.Install, "Install Claude Code (recommended)",
                "Installs Claude Code with Anthropic's native installer. It keeps itself up to date and does not need Node.js.");
            native.IsRecommended = true;
            native.AfterRunMessage = claudeAfter;
            native.Steps.Add(new FlowStep
            {
                Title = "Run the Claude Code installer",
                DetectCommand = claude.Detect,
                PowerShellCommand = "irm https://claude.ai/install.ps1 | iex",
                CmdCommand = "curl -fsSL https://claude.ai/install.cmd -o \"%TEMP%\\claude-install.cmd\" && call \"%TEMP%\\claude-install.cmd\" && del \"%TEMP%\\claude-install.cmd\"",
            });
            flows.Add(native);

            flows.Add(WingetInstallFlow(claude, claudeWinget, "install.winget", "Install Claude Code with winget",
                "Installs the Anthropic.ClaudeCode winget package. Use the Update flow to get new versions.", claudeAfter));
            flows.Add(NpmInstallFlow(claude, claudeNpm, "install.npm", "Install Claude Code with npm",
                "Older install method through npm. Needs Node.js 18 or later.", claudeAfter));

            var update = NewFlow(claude, "update", FlowKind.Update, "Update Claude Code",
                "Updates Claude Code: with winget when winget installed it, otherwise with claude update.");
            update.Steps.Add(WingetUpgradeStep(claude.Name, claudeWinget, onlyIfInstalledWithWinget: true));
            update.Steps.Add(new FlowStep
            {
                Title = "Run claude update",
                RunIfCommand = claude.Detect,
                DetectCommand = WingetIsInstalled(claudeWinget),
                Command = "claude update",
            });
            flows.Add(update);

            var remove = NewFlow(claude, "uninstall", FlowKind.Uninstall, "Uninstall Claude Code",
                "Removes Claude Code however it was installed (winget, npm or the native installer). Your settings in %USERPROFILE%\\.claude are kept.");
            remove.Steps.Add(WingetUninstallStep(claude.Name, claudeWinget, onlyIfInstalledWithWinget: true));
            remove.Steps.Add(NpmUninstallStep(claudeNpm));
            remove.Steps.Add(new FlowStep
            {
                Title = "Remove the native installation",
                RunIfCommand = nativeClaudeExists,
                PowerShellCommand = "Remove-Item -Force \"$env:USERPROFILE\\.local\\bin\\claude.exe\"; Remove-Item -Recurse -Force \"$env:USERPROFILE\\.local\\share\\claude\" -ErrorAction SilentlyContinue; 'Removed the native Claude Code files.'",
            });
            flows.Add(remove);

            // OpenAI Codex CLI and GitHub Copilot CLI: winget (recommended) or npm.
            AddWingetOrNpmTool(flows,
                new ToolInfo("codex", "OpenAI Codex CLI", AiCategory,
                    "OpenAI's coding agent for the terminal (command: codex).",
                    "codex --version", "https://github.com/openai/codex"),
                "OpenAI.Codex", "@openai/codex",
                "Codex CLI is installed. Open a new terminal tab (Ctrl+T) and run codex to sign in.");

            AddWingetOrNpmTool(flows,
                new ToolInfo("copilot", "GitHub Copilot CLI", AiCategory,
                    "GitHub's Copilot coding agent for the terminal (command: copilot).",
                    "copilot --version", "https://github.com/features/copilot/cli"),
                "GitHub.Copilot", "@github/copilot",
                "Copilot CLI is installed. Open a new terminal tab (Ctrl+T), run copilot, then type /login to sign in.");

            // Gemini CLI: npm only.
            AddNpmTool(flows,
                new ToolInfo("gemini", "Gemini CLI", AiCategory,
                    "Google's Gemini agent for the terminal (command: gemini). Needs Node.js 20 or later.",
                    "gemini --version", "https://github.com/google-gemini/gemini-cli"),
                "@google/gemini-cli",
                "Gemini CLI is installed. Open a new terminal tab (Ctrl+T) and run gemini to sign in.");

            // Antigravity CLI: Google's installer script; updates itself with "agy update".
            var agy = new ToolInfo("agy", "Antigravity CLI", AiCategory,
                "Google's Antigravity agent for the terminal (command: agy).",
                "agy --version", "https://antigravity.google");
            var agyInstall = NewFlow(agy, "install", FlowKind.Install, "Install Antigravity CLI",
                "Installs the agy command with Google's installer.");
            agyInstall.AfterRunMessage = "Antigravity CLI is installed. Open a new terminal tab (Ctrl+T) and run agy to sign in.";
            agyInstall.Steps.Add(new FlowStep
            {
                Title = "Run the Antigravity installer",
                DetectCommand = agy.Detect,
                PowerShellCommand = "irm https://antigravity.google/cli/install.ps1 | iex",
                CmdCommand = "curl -fsSL https://antigravity.google/cli/install.cmd -o \"%TEMP%\\agy-install.cmd\" && call \"%TEMP%\\agy-install.cmd\" && del \"%TEMP%\\agy-install.cmd\"",
            });
            flows.Add(agyInstall);

            var agyUpdate = NewFlow(agy, "update", FlowKind.Update, "Update Antigravity CLI",
                "Updates the agy command to the latest version.");
            agyUpdate.Steps.Add(new FlowStep { Title = "Run agy update", RunIfCommand = agy.Detect, Command = "agy update" });
            flows.Add(agyUpdate);

            var agyRemove = NewFlow(agy, "uninstall", FlowKind.Uninstall, "Uninstall Antigravity CLI",
                "Removes the agy program folder (%LOCALAPPDATA%\\agy). Antigravity settings and the Antigravity app are kept.");
            agyRemove.Steps.Add(new FlowStep
            {
                Title = "Remove the agy program folder",
                RunIfCommand = "if (Test-Path \"$env:LOCALAPPDATA\\agy\") { exit 0 } else { exit 1 }",
                PowerShellCommand = "Remove-Item -Recurse -Force \"$env:LOCALAPPDATA\\agy\"; 'Removed the Antigravity CLI.'",
                CmdCommand = "rmdir /s /q \"%LOCALAPPDATA%\\agy\" && echo Removed the Antigravity CLI.",
            });
            flows.Add(agyRemove);

            AddWingetTool(flows,
                new ToolInfo("ollama", "Ollama", AiCategory,
                    "Runs open AI models on your own computer (command: ollama).",
                    "ollama --version", "https://ollama.com"),
                "Ollama.Ollama",
                after: "Ollama is installed. Open a new terminal tab (Ctrl+T) and run ollama pull with a model name from ollama.com/library.");
        }

        // ── Languages & runtimes ───────────────────────────────────────────────────

        private static void AddRuntimes(List<Flow> flows)
        {
            AddWingetTool(flows,
                new ToolInfo("node", "Node.js LTS", RuntimesCategory,
                    "JavaScript runtime with npm. npm-based tools such as Gemini CLI need it.",
                    "node --version", "https://nodejs.org"),
                "OpenJS.NodeJS.LTS");

            AddWingetTool(flows,
                new ToolInfo("python", "Python 3.14", RuntimesCategory,
                    "The Python 3.14 interpreter and the py launcher.",
                    "py -3.14 --version", "https://www.python.org"),
                "Python.Python.3.14",
                after: "Python 3.14 is installed. Open a new terminal tab (Ctrl+T) and run py -3.14.");

            AddWingetTool(flows,
                new ToolInfo("uv", "uv", RuntimesCategory,
                    "Fast Python package and project manager from Astral (command: uv).",
                    "uv --version", "https://docs.astral.sh/uv/"),
                "astral-sh.uv");

            // NexusShell itself runs on .NET 10, so there is no uninstall flow for the SDK.
            AddWingetTool(flows,
                new ToolInfo("dotnet", ".NET SDK 10", RuntimesCategory,
                    "Microsoft's SDK for building .NET apps (command: dotnet).",
                    "$v = dotnet --list-sdks 2>$null | Where-Object { $_ -match '^10\\.' } | Select-Object -Last 1; if ($v) { $v; exit 0 } else { exit 1 }",
                    "https://dotnet.microsoft.com"),
                "Microsoft.DotNet.SDK.10", uninstall: false);

            AddWingetTool(flows,
                new ToolInfo("go", "Go", RuntimesCategory,
                    "The Go programming language toolchain (command: go).",
                    "go version", "https://go.dev"),
                "GoLang.Go");

            // Rust: rustup manages its own updates and removal.
            var rust = new ToolInfo("rust", "Rust (rustup)", RuntimesCategory,
                "The Rust toolchain installer with cargo and rustc (command: rustup).",
                "rustup --version", "https://www.rust-lang.org");
            flows.Add(WingetInstallFlow(rust, "Rustlang.Rustup", "install", "Install Rust (rustup)", rust.Description,
                "Rust is installed. Open a new terminal tab (Ctrl+T). Compiling on Windows also needs the Visual Studio C++ Build Tools."));
            var rustUpdate = NewFlow(rust, "update", FlowKind.Update, "Update Rust", "Updates rustup and the installed Rust toolchains.");
            rustUpdate.Steps.Add(new FlowStep { Title = "Run rustup update", RunIfCommand = rust.Detect, Command = "rustup update", TimeoutMinutes = 30 });
            flows.Add(rustUpdate);
            var rustRemove = NewFlow(rust, "uninstall", FlowKind.Uninstall, "Uninstall Rust", "Removes rustup, cargo and every installed Rust toolchain.");
            rustRemove.Steps.Add(new FlowStep { Title = "Run rustup self uninstall", RunIfCommand = rust.Detect, Command = "rustup self uninstall -y" });
            flows.Add(rustRemove);

            AddWingetTool(flows,
                new ToolInfo("java", "Java (OpenJDK 25)", RuntimesCategory,
                    "Microsoft Build of OpenJDK 25, a long-term support Java release (commands: java, javac).",
                    WingetIsInstalled("Microsoft.OpenJDK.25"), "https://learn.microsoft.com/java/openjdk/"),
                "Microsoft.OpenJDK.25");

            AddWingetTool(flows,
                new ToolInfo("bun", "Bun", RuntimesCategory,
                    "Fast JavaScript runtime, bundler and package manager (command: bun).",
                    "bun --version", "https://bun.sh"),
                "Oven-sh.Bun");

            AddWingetTool(flows,
                new ToolInfo("pnpm", "pnpm", RuntimesCategory,
                    "Fast, disk-efficient package manager for Node.js (command: pnpm).",
                    "pnpm --version", "https://pnpm.io"),
                "pnpm.pnpm");
        }

        // ── Developer tools ────────────────────────────────────────────────────────

        private static void AddDeveloperTools(List<Flow> flows)
        {
            var git = new ToolInfo("git", "Git", DevToolsCategory,
                "Version control, with Git Bash and Git Credential Manager (command: git).",
                "git --version", "https://git-scm.com");
            AddWingetTool(flows, git, "Git.Git");

            var gitShow = NewFlow(git, "config.show", FlowKind.Status, "Show your Git settings",
                "Lists your global Git settings, such as your name and email.");
            gitShow.Steps.Add(new FlowStep
            {
                Title = "Read global Git settings",
                PowerShellCommand = "$c = git config --global --list 2>$null; if ($c) { $c } else { 'No global Git settings yet. Run \"Set your Git name and email\" first.' }",
            });
            flows.Add(gitShow);

            var gitIdentity = NewFlow(git, "config.identity", FlowKind.Task, "Set your Git name and email",
                "Asks for the name and email Git puts on your commits, then saves them globally. Runs in a PowerShell tab.");
            gitIdentity.RunInTerminal = true;
            gitIdentity.Steps.Add(new FlowStep
            {
                Title = "Ask for your name and email, then save them",
                PowerShellCommand = "$name = Read-Host 'Your name for Git commits'; $email = Read-Host 'Your email for Git commits'; git config --global user.name \"$name\"; git config --global user.email \"$email\"; Write-Host \"Git will sign commits as $name <$email>.\"",
            });
            flows.Add(gitIdentity);

            var gh = new ToolInfo("gh", "GitHub CLI", DevToolsCategory,
                "Work with GitHub pull requests, issues and repositories (command: gh).",
                "gh --version", "https://cli.github.com");
            AddWingetTool(flows, gh, "GitHub.cli",
                after: "GitHub CLI is installed. Open a new terminal tab (Ctrl+T) and use \"Sign in to GitHub\".");

            var ghLogin = NewFlow(gh, "login", FlowKind.Task, "Sign in to GitHub",
                "Starts gh auth login in your terminal tab. Answer its questions there; it can open your browser to finish.");
            ghLogin.RunInTerminal = true;
            ghLogin.Steps.Add(new FlowStep { Title = "Run gh auth login", Command = "gh auth login" });
            flows.Add(ghLogin);

            var ghStatus = NewFlow(gh, "status", FlowKind.Status, "Check your GitHub sign-in",
                "Shows which GitHub accounts the GitHub CLI is signed in to.");
            ghStatus.Steps.Add(new FlowStep { Title = "Run gh auth status", Command = "gh auth status", SuccessExitCodes = new List<int> { 1 } });
            flows.Add(ghStatus);

            AddWingetTool(flows,
                new ToolInfo("vscode", "Visual Studio Code", DevToolsCategory,
                    "Microsoft's code editor (command: code).",
                    "code --version", "https://code.visualstudio.com"),
                "Microsoft.VisualStudioCode");

            AddWingetTool(flows,
                new ToolInfo("pwsh", "PowerShell 7", DevToolsCategory,
                    "The latest cross-platform PowerShell (command: pwsh).",
                    "pwsh --version", "https://learn.microsoft.com/powershell/"),
                "Microsoft.PowerShell",
                after: "PowerShell 7 is installed. To use it here, add a shell profile that runs pwsh.exe in Settings.");

            AddWingetTool(flows,
                new ToolInfo("docker", "Docker Desktop", DevToolsCategory,
                    "Build and run containers. Uses WSL 2 (command: docker).",
                    "docker --version", "https://www.docker.com/products/docker-desktop/"),
                "Docker.DockerDesktop", timeoutMinutes: 45,
                after: "Docker Desktop is installed. Start it once from the Start menu to finish setup; Windows may ask you to restart.");
        }

        // ── Cloud & DevOps ─────────────────────────────────────────────────────────

        private static void AddCloudTools(List<Flow> flows)
        {
            var az = new ToolInfo("az", "Azure CLI", CloudCategory,
                "Manage Azure resources from the terminal (command: az).",
                "az version", "https://learn.microsoft.com/cli/azure/");
            AddWingetTool(flows, az, "Microsoft.AzureCLI", timeoutMinutes: 30,
                after: "Azure CLI is installed. Open a new terminal tab (Ctrl+T) and use \"Sign in to Azure\".");
            flows.Add(TerminalFlow(az, "login", "Sign in to Azure",
                "Starts az login in your terminal tab. It opens your browser to finish signing in.", "az login"));

            var aws = new ToolInfo("aws", "AWS CLI", CloudCategory,
                "Manage Amazon Web Services from the terminal (command: aws).",
                "aws --version", "https://aws.amazon.com/cli/");
            AddWingetTool(flows, aws, "Amazon.AWSCLI",
                after: "AWS CLI is installed. Open a new terminal tab (Ctrl+T) and use \"Set up AWS credentials\".");
            flows.Add(TerminalFlow(aws, "configure", "Set up AWS credentials",
                "Starts aws configure in your terminal tab. It asks for your access key, secret key, region and output format.", "aws configure"));

            var gcloud = new ToolInfo("gcloud", "Google Cloud CLI", CloudCategory,
                "Manage Google Cloud from the terminal (command: gcloud).",
                "gcloud --version", "https://cloud.google.com/sdk");
            AddWingetTool(flows, gcloud, "Google.CloudSDK", timeoutMinutes: 30,
                after: "Google Cloud CLI is installed. Open a new terminal tab (Ctrl+T) and use \"Set up Google Cloud CLI\".");
            flows.Add(TerminalFlow(gcloud, "init", "Set up Google Cloud CLI",
                "Starts gcloud init in your terminal tab. It signs you in and picks a default project.", "gcloud init"));

            AddWingetTool(flows,
                new ToolInfo("kubectl", "kubectl", CloudCategory,
                    "The Kubernetes command-line tool.",
                    "kubectl version --client", "https://kubernetes.io/docs/reference/kubectl/"),
                "Kubernetes.kubectl");

            AddWingetTool(flows,
                new ToolInfo("helm", "Helm", CloudCategory,
                    "Package manager for Kubernetes (command: helm).",
                    "helm version", "https://helm.sh"),
                "Helm.Helm");

            AddWingetTool(flows,
                new ToolInfo("terraform", "Terraform", CloudCategory,
                    "Infrastructure as code from HashiCorp (command: terraform).",
                    "terraform -version", "https://developer.hashicorp.com/terraform"),
                "Hashicorp.Terraform");
        }

        // ── Command-line utilities ─────────────────────────────────────────────────

        private static void AddUtilities(List<Flow> flows)
        {
            AddWingetTool(flows,
                new ToolInfo("jq", "jq", UtilitiesCategory,
                    "Slice, filter and format JSON on the command line.",
                    "jq --version", "https://jqlang.org"),
                "jqlang.jq");

            AddWingetTool(flows,
                new ToolInfo("ripgrep", "ripgrep", UtilitiesCategory,
                    "Very fast text search across files (command: rg).",
                    "rg --version", "https://github.com/BurntSushi/ripgrep"),
                "BurntSushi.ripgrep.MSVC");

            AddWingetTool(flows,
                new ToolInfo("fzf", "fzf", UtilitiesCategory,
                    "Interactive fuzzy finder for files, command history and more.",
                    "fzf --version", "https://github.com/junegunn/fzf"),
                "junegunn.fzf");

            AddWingetTool(flows,
                new ToolInfo("7zip", "7-Zip", UtilitiesCategory,
                    "Open and create zip, 7z, tar and other archives.",
                    "$p = Join-Path $env:ProgramFiles '7-Zip\\7z.exe'; if (Test-Path $p) { (Get-Item $p).VersionInfo.ProductVersion; exit 0 } else { exit 1 }",
                    "https://www.7-zip.org"),
                "7zip.7zip", after: "7-Zip is installed. Find it in the Start menu or the File Explorer context menu.");
        }

        // ── Windows & maintenance ──────────────────────────────────────────────────

        private static void AddMaintenance(List<Flow> flows)
        {
            var tools = new ToolInfo("tools", "Installed tools", SystemCategory,
                "Reports on the tools in this catalog and your PATH.", null, null);

            var versions = NewFlow(tools, "versions", FlowKind.Status, "Check installed tool versions",
                "Lists the version of every tool in this catalog, or shows that it is not installed.");
            versions.Steps.Add(new FlowStep { Title = "Read tool versions", PowerShellCommand = BuildVersionReport(flows) });
            flows.Add(versions);

            var path = NewFlow(tools, "path", FlowKind.Status, "Show PATH folders",
                "Lists every folder on your PATH and flags folders that are missing or listed twice.");
            path.Steps.Add(new FlowStep
            {
                Title = "Read PATH",
                PowerShellCommand =
                    "$seen = @{}\n" +
                    "$all = ([Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')) -split ';' | Where-Object { $_ }\n" +
                    "foreach ($p in $all) { $x = [Environment]::ExpandEnvironmentVariables($p).TrimEnd('\\'); $k = $x.ToLowerInvariant(); $state = if ($seen.ContainsKey($k)) { 'duplicate' } elseif (Test-Path -LiteralPath $x) { 'ok' } else { 'missing' }; $seen[$k] = $true; '{0,-10} {1}' -f $state, $x }",
            });
            flows.Add(path);

            var winget = new ToolInfo("winget", "WinGet", SystemCategory,
                "Windows Package Manager. Most install flows use it (command: winget).",
                "winget --version", "https://learn.microsoft.com/windows/package-manager/winget/");
            var wingetList = NewFlow(winget, "updates", FlowKind.Status, "List available app updates",
                "Shows installed apps that have a newer version available. Nothing is changed.");
            wingetList.Steps.Add(new FlowStep
            {
                Title = "Check for app updates",
                Command = "winget upgrade --source winget --accept-source-agreements --disable-interactivity",
                SuccessExitCodes = new List<int> { FlowCommands.WingetNoPackageFound },
            });
            flows.Add(wingetList);

            var wingetAll = NewFlow(winget, "upgrade-all", FlowKind.Update, "Update all apps",
                "Updates every app that winget can update, one after another.");
            wingetAll.ConfirmMessage = "This updates every app that winget can update. Apps that are being updated may close.";
            wingetAll.Steps.Add(new FlowStep
            {
                Title = "Update all apps with winget",
                Command = "winget upgrade --all --source winget " + WingetAgreements,
                SuccessExitCodes = new List<int> { FlowCommands.WingetNoApplicableUpgrade, FlowCommands.WingetNoPackageFound },
                TimeoutMinutes = 90,
            });
            flows.Add(wingetAll);

            var wsl = new ToolInfo("wsl", "WSL", SystemCategory,
                "Windows Subsystem for Linux: run Linux distributions such as Ubuntu (command: wsl).",
                "wsl --version", "https://learn.microsoft.com/windows/wsl/");
            var wslInstall = NewFlow(wsl, "install", FlowKind.Install, "Install WSL with Ubuntu",
                "Turns on WSL and installs Ubuntu. Windows may need a restart.");
            wslInstall.AfterRunMessage = "WSL is installed. Restart Windows if asked, then open Ubuntu once from the Start menu to create your Linux user.";
            wslInstall.Steps.Add(new FlowStep
            {
                Title = "Install WSL and Ubuntu",
                Command = "wsl --install -d Ubuntu --no-launch",
                RequiresAdmin = true,
                TimeoutMinutes = 45,
            });
            flows.Add(wslInstall);

            var wslUpdate = NewFlow(wsl, "update", FlowKind.Update, "Update WSL", "Updates WSL to the latest version.");
            wslUpdate.Steps.Add(new FlowStep { Title = "Run wsl --update", Command = "wsl --update", TimeoutMinutes = 30 });
            flows.Add(wslUpdate);

            var wslList = NewFlow(wsl, "list", FlowKind.Status, "List Linux distributions",
                "Shows installed Linux distributions, whether they are running, and their WSL version.");
            wslList.Steps.Add(new FlowStep { Title = "Run wsl --list --verbose", Command = "wsl --list --verbose" });
            flows.Add(wslList);

            var wslStop = NewFlow(wsl, "shutdown", FlowKind.Task, "Shut down WSL",
                "Stops every running Linux distribution to free memory.");
            wslStop.ConfirmMessage = "This stops every running Linux distribution, including open WSL tabs in NexusShell.";
            wslStop.Steps.Add(new FlowStep { Title = "Run wsl --shutdown", Command = "wsl --shutdown" });
            flows.Add(wslStop);

            var npm = new ToolInfo("npm", "npm global packages", SystemCategory,
                "Command-line tools installed with npm install -g.", "npm --version", "https://docs.npmjs.com");
            var npmList = NewFlow(npm, "list", FlowKind.Status, "List global npm packages",
                "Shows the command-line tools installed with npm.");
            npmList.Prerequisites.Add(NodePrerequisite());
            npmList.Steps.Add(new FlowStep { Title = "Run npm ls -g", Command = "npm ls -g --depth=0", SuccessExitCodes = new List<int> { 1 } });
            flows.Add(npmList);

            var npmUpdate = NewFlow(npm, "update", FlowKind.Update, "Update global npm packages",
                "Updates every npm package installed with -g to the newest version its range allows.");
            npmUpdate.Prerequisites.Add(NodePrerequisite());
            npmUpdate.Steps.Add(new FlowStep { Title = "Run npm update -g", Command = "npm update -g", TimeoutMinutes = 30 });
            flows.Add(npmUpdate);

            var network = new ToolInfo("network", "Network", SystemCategory,
                "Check and fix network settings.", null, null);
            var netInfo = NewFlow(network, "addresses", FlowKind.Status, "Show network addresses",
                "Shows each network adapter with its IP address, gateway and DNS servers.");
            netInfo.Steps.Add(new FlowStep { Title = "Run ipconfig", Command = "ipconfig" });
            flows.Add(netInfo);

            var netTest = NewFlow(network, "test", FlowKind.Status, "Test internet connection",
                "Checks that DNS works and that an HTTPS site answers, and shows how long it took.");
            netTest.Steps.Add(new FlowStep
            {
                Title = "Reach www.microsoft.com",
                PowerShellCommand =
                    "$sw = [Diagnostics.Stopwatch]::StartNew()\n" +
                    "try { $ip = [Net.Dns]::GetHostAddresses('www.microsoft.com') | Select-Object -First 1; \"DNS:      www.microsoft.com is $ip ($($sw.ElapsedMilliseconds) ms)\" } catch { \"DNS:      failed - $($_.Exception.Message)\"; exit 1 }\n" +
                    "$sw.Restart()\n" +
                    "try { $r = Invoke-WebRequest -Uri 'https://www.microsoft.com' -Method Head -UseBasicParsing -TimeoutSec 15; \"HTTPS:    answered $([int]$r.StatusCode) ($($sw.ElapsedMilliseconds) ms)\"; 'Internet: connected' } catch { \"HTTPS:    failed - $($_.Exception.Message)\"; 'Internet: not reachable'; exit 1 }",
            });
            flows.Add(netTest);

            var flush = NewFlow(network, "flushdns", FlowKind.Task, "Flush the DNS cache",
                "Clears remembered DNS lookups. Helps when a site moved or will not load.");
            flush.Steps.Add(new FlowStep { Title = "Run ipconfig /flushdns", Command = "ipconfig /flushdns" });
            flows.Add(flush);

            var system = new ToolInfo("system", "System", SystemCategory,
                "Quick reports about this computer.", null, null);
            var sysInfo = NewFlow(system, "info", FlowKind.Status, "Show system information",
                "Shows the Windows version, processor, memory and how long Windows has been running.");
            sysInfo.Steps.Add(new FlowStep
            {
                Title = "Read system information",
                PowerShellCommand =
                    "$os = Get-CimInstance Win32_OperatingSystem; $cs = Get-CimInstance Win32_ComputerSystem; $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1\n" +
                    "'Computer:  {0}' -f $cs.Name\n" +
                    "'Windows:   {0} {1} (build {2})' -f $os.Caption, $os.Version, $os.BuildNumber\n" +
                    "'Processor: {0} ({1} threads)' -f $cpu.Name.Trim(), $cpu.NumberOfLogicalProcessors\n" +
                    "'Memory:    {0:N1} GB total, {1:N1} GB free' -f ($os.TotalVisibleMemorySize / 1MB), ($os.FreePhysicalMemory / 1MB)\n" +
                    "function Count([int]$n, [string]$unit) { if ($n -eq 1) { \"1 $unit\" } else { \"$n ${unit}s\" } }\n" +
                    "$up = (Get-Date) - $os.LastBootUpTime\n" +
                    "'Uptime:    {0}, {1}, {2}' -f (Count $up.Days 'day'), (Count $up.Hours 'hour'), (Count $up.Minutes 'minute')",
            });
            flows.Add(sysInfo);

            var disks = NewFlow(system, "disks", FlowKind.Status, "Show free disk space",
                "Shows free and total space on each drive.");
            disks.Steps.Add(new FlowStep
            {
                Title = "Read drive space",
                PowerShellCommand = "Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object { '{0}  {1,8:N1} GB free of {2,8:N1} GB ({3:P0} free)' -f $_.DeviceID, ($_.FreeSpace / 1GB), ($_.Size / 1GB), $(if ($_.Size) { $_.FreeSpace / $_.Size } else { 0 }) }",
            });
            flows.Add(disks);

            var memory = NewFlow(system, "memory", FlowKind.Status, "Show apps using the most memory",
                "Lists the 10 processes using the most memory.");
            memory.Steps.Add(new FlowStep
            {
                Title = "Read process memory",
                PowerShellCommand = "Get-Process | Sort-Object WorkingSet64 -Descending | Select-Object -First 10 | ForEach-Object { '{0,-32} {1,8:N0} MB' -f $_.ProcessName, ($_.WorkingSet64 / 1MB) }",
            });
            flows.Add(memory);

            var ssh = new ToolInfo("ssh", "SSH keys", SystemCategory,
                "Create and view the SSH keys used by Git hosts and servers.", null,
                "https://docs.github.com/authentication/connecting-to-github-with-ssh");
            var sshNew = NewFlow(ssh, "generate", FlowKind.Task, "Create an SSH key",
                "Starts ssh-keygen in your terminal tab to create an ed25519 key. Press Enter for the default file, then choose a passphrase.");
            sshNew.RunInTerminal = true;
            sshNew.Steps.Add(new FlowStep { Title = "Run ssh-keygen", Command = "ssh-keygen -t ed25519" });
            flows.Add(sshNew);

            var sshShow = NewFlow(ssh, "show", FlowKind.Status, "Show your SSH public keys",
                "Prints your public keys (the .pub files) so you can add them to GitHub or a server.");
            sshShow.Steps.Add(new FlowStep
            {
                Title = "Read public keys",
                PowerShellCommand = "$keys = Get-ChildItem \"$env:USERPROFILE\\.ssh\\*.pub\" -ErrorAction SilentlyContinue; if (-not $keys) { 'No SSH public key found. Run \"Create an SSH key\" first.'; exit 0 }; foreach ($k in $keys) { \"$($k.Name):\"; Get-Content -LiteralPath $k.FullName }",
            });
            flows.Add(sshShow);
        }

        // ── Builders ───────────────────────────────────────────────────────────────

        private static Flow NewFlow(ToolInfo tool, string action, FlowKind kind, string name, string description) => new()
        {
            Id = $"{tool.Key}.{action}",
            Name = name,
            Description = description,
            Tool = tool.Name,
            ToolDescription = tool.Description,
            Category = tool.Category,
            Kind = kind,
            DetectCommand = tool.Detect,
            Website = tool.Website,
        };

        private static string NewTabTip(string toolName) =>
            $"{toolName} is installed. Open a new terminal tab (Ctrl+T) to start using it.";

        private static FlowPrerequisite NodePrerequisite() => new()
        {
            ToolName = "Node.js",
            DetectCommand = "node --version",
            InstallFlowId = NodeInstallFlowId,
        };

        /// <summary>Install, Update and (optionally) Uninstall flows for a winget package.</summary>
        private static void AddWingetTool(List<Flow> flows, ToolInfo tool, string wingetId,
            string? after = null, int? timeoutMinutes = null, bool uninstall = true)
        {
            flows.Add(WingetInstallFlow(tool, wingetId, "install", $"Install {tool.Name}", tool.Description,
                after ?? NewTabTip(tool.Name), timeoutMinutes));

            var update = NewFlow(tool, "update", FlowKind.Update, $"Update {tool.Name}",
                $"Updates {tool.Name} to the latest version with winget.");
            update.Steps.Add(WingetUpgradeStep(tool.Name, wingetId, onlyIfInstalledWithWinget: false, timeoutMinutes));
            flows.Add(update);

            if (!uninstall) return;
            var remove = NewFlow(tool, "uninstall", FlowKind.Uninstall, $"Uninstall {tool.Name}",
                $"Removes {tool.Name} with winget.");
            remove.Steps.Add(WingetUninstallStep(tool.Name, wingetId, onlyIfInstalledWithWinget: false));
            flows.Add(remove);
        }

        /// <summary>Flows for a tool published both on winget (recommended) and npm.</summary>
        private static void AddWingetOrNpmTool(List<Flow> flows, ToolInfo tool, string wingetId, string npmPackage, string after)
        {
            var install = WingetInstallFlow(tool, wingetId, "install", $"Install {tool.Name} (recommended)",
                tool.Description + " Installed with winget; no Node.js needed.", after);
            install.IsRecommended = true;
            flows.Add(install);
            flows.Add(NpmInstallFlow(tool, npmPackage, "install.npm", $"Install {tool.Name} with npm",
                $"Installs the {npmPackage} npm package. Needs Node.js.", after));

            var update = NewFlow(tool, "update", FlowKind.Update, $"Update {tool.Name}",
                $"Updates {tool.Name} with winget or npm, whichever installed it.");
            update.Steps.Add(WingetUpgradeStep(tool.Name, wingetId, onlyIfInstalledWithWinget: true));
            update.Steps.Add(NpmUpdateStep(npmPackage));
            flows.Add(update);

            var remove = NewFlow(tool, "uninstall", FlowKind.Uninstall, $"Uninstall {tool.Name}",
                $"Removes {tool.Name}, whether winget or npm installed it.");
            remove.Steps.Add(WingetUninstallStep(tool.Name, wingetId, onlyIfInstalledWithWinget: true));
            remove.Steps.Add(NpmUninstallStep(npmPackage));
            flows.Add(remove);
        }

        /// <summary>Flows for a tool published only on npm.</summary>
        private static void AddNpmTool(List<Flow> flows, ToolInfo tool, string npmPackage, string after)
        {
            flows.Add(NpmInstallFlow(tool, npmPackage, "install", $"Install {tool.Name}", tool.Description, after));

            var update = NewFlow(tool, "update", FlowKind.Update, $"Update {tool.Name}",
                $"Updates {tool.Name} to the latest version with npm.");
            update.Prerequisites.Add(NodePrerequisite());
            update.Steps.Add(NpmUpdateStep(npmPackage));
            flows.Add(update);

            var remove = NewFlow(tool, "uninstall", FlowKind.Uninstall, $"Uninstall {tool.Name}",
                $"Removes {tool.Name} with npm.");
            remove.Steps.Add(NpmUninstallStep(npmPackage));
            flows.Add(remove);
        }

        private static Flow WingetInstallFlow(ToolInfo tool, string wingetId, string action, string name,
            string description, string after, int? timeoutMinutes = null)
        {
            var flow = NewFlow(tool, action, FlowKind.Install, name, description);
            flow.AfterRunMessage = after;
            flow.Steps.Add(new FlowStep
            {
                Title = $"Install {tool.Name} with winget",
                DetectCommand = tool.Detect,
                Command = WingetInstall(wingetId),
                SuccessExitCodes = new List<int> { FlowCommands.WingetAlreadyInstalled, FlowCommands.WingetNoApplicableUpgrade },
                TimeoutMinutes = timeoutMinutes,
            });
            return flow;
        }

        private static Flow NpmInstallFlow(ToolInfo tool, string npmPackage, string action, string name, string description, string after)
        {
            var flow = NewFlow(tool, action, FlowKind.Install, name, description);
            flow.AfterRunMessage = after;
            flow.Prerequisites.Add(NodePrerequisite());
            flow.Steps.Add(new FlowStep
            {
                Title = $"Install {tool.Name} with npm",
                DetectCommand = tool.Detect,
                Command = $"npm install -g {npmPackage}",
            });
            return flow;
        }

        private static FlowStep WingetUpgradeStep(string toolName, string wingetId, bool onlyIfInstalledWithWinget, int? timeoutMinutes = null) => new()
        {
            Title = onlyIfInstalledWithWinget ? "Update the winget package" : $"Update {toolName} with winget",
            RunIfCommand = onlyIfInstalledWithWinget ? WingetIsInstalled(wingetId) : null,
            Command = WingetUpgrade(wingetId),
            SuccessExitCodes = new List<int> { FlowCommands.WingetNoApplicableUpgrade },
            TimeoutMinutes = timeoutMinutes,
        };

        private static FlowStep WingetUninstallStep(string toolName, string wingetId, bool onlyIfInstalledWithWinget) => new()
        {
            Title = onlyIfInstalledWithWinget ? "Remove the winget package" : $"Uninstall {toolName} with winget",
            RunIfCommand = onlyIfInstalledWithWinget ? WingetIsInstalled(wingetId) : null,
            Command = WingetUninstall(wingetId),
            SuccessExitCodes = new List<int> { FlowCommands.WingetNoPackageFound },
        };

        private static FlowStep NpmUpdateStep(string npmPackage) => new()
        {
            Title = "Update the npm package",
            RunIfCommand = NpmIsInstalled(npmPackage),
            Command = $"npm install -g {npmPackage}@latest",
        };

        private static FlowStep NpmUninstallStep(string npmPackage) => new()
        {
            Title = "Remove the npm package",
            RunIfCommand = NpmIsInstalled(npmPackage),
            Command = $"npm uninstall -g {npmPackage}",
        };

        private static Flow TerminalFlow(ToolInfo tool, string action, string name, string description, string command)
        {
            var flow = NewFlow(tool, action, FlowKind.Task, name, description);
            flow.RunInTerminal = true;
            flow.Steps.Add(new FlowStep { Title = $"Run {command}", Command = command });
            return flow;
        }

        /// <summary>
        /// One PowerShell script that prints the version of every catalog tool with a plain
        /// "program --version" style check. One process instead of one per tool keeps it quick.
        /// </summary>
        private static string BuildVersionReport(IEnumerable<Flow> flows)
        {
            var sb = new StringBuilder();
            // A tool counts as installed only when its version command exits 0; the line shown is the
            // first one with a version number in it (az prints JSON, java prints to stderr).
            sb.Append("function Show-Version([string]$Name, [string]$Exe, [string[]]$Arguments) {\n");
            sb.Append("  if (-not (Get-Command $Exe -ErrorAction SilentlyContinue)) { '{0,-22} not installed' -f $Name; return }\n");
            sb.Append("  $global:LASTEXITCODE = 0\n");
            sb.Append("  $out = @(& $Exe @Arguments 2>&1 | ForEach-Object { \"$_\".Trim() } | Where-Object { $_ })\n");
            sb.Append("  if ($LASTEXITCODE -ne 0 -or $out.Count -eq 0) { '{0,-22} not installed' -f $Name; return }\n");
            sb.Append("  $line = $out | Where-Object { $_ -match '\\d+\\.\\d+' } | Select-Object -First 1\n");
            sb.Append("  if (-not $line) { $line = $out[0] }\n");
            sb.Append("  '{0,-22} {1}' -f $Name, $line\n");
            sb.Append("}\n");

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in flows)
            {
                if (!FlowCommands.IsSimpleCommand(f.DetectCommand) || !seen.Add(f.Tool)) continue;
                var parts = f.DetectCommand!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts[0].Equals("winget", StringComparison.OrdinalIgnoreCase) && parts.Length > 1 &&
                    parts[1].Equals("list", StringComparison.OrdinalIgnoreCase)) continue;
                var args = string.Join(", ", parts.Skip(1).Select(Quote));
                sb.Append($"Show-Version {Quote(f.Tool)} {Quote(parts[0])} @({args})\n");
            }

            // .NET and Java are detected with scripts, so report the commands they install instead.
            sb.Append("Show-Version '.NET SDK' 'dotnet' @('--version')\n");
            sb.Append("Show-Version 'Java' 'java' @('-version')\n");
            return sb.ToString().TrimEnd();
        }

        private static string Quote(string s) => "'" + s.Replace("'", "''") + "'";
    }
}
