<#
.SYNOPSIS
    NexusShell local quality gate.

.DESCRIPTION
    Runs the checks every change must pass (docs/agents/quality.md):

      1. Release build with 0 warnings and 0 errors.
      2. Unit tests (NexusShell.Tests).
      3. Repository rules:
           - NexusShell.App/packages.lock.json is unchanged,
           - app.manifest still asks for requireAdministrator,
           - Directory.Build.props and packaging/installer/version.iss agree on the version,
           - every NexusShell.Core source file is linked into NexusShell.App,
           - NexusShell.Core uses no WPF or Windows-only APIs,
           - relative links (and #anchors) in the Markdown docs resolve.
      4. Smell scan of the C# lines you changed (advisory unless -Strict):
         async void, blocking waits, Thread.Sleep, empty catch, suppressed warnings,
         TODO, clear-text URLs, disabled TLS checks, unsafe JSON type handling.

    Works in Windows PowerShell 5.1 and PowerShell 7. Exit code 0 = passed, 1 = failed.

.PARAMETER SkipBuild
    Don't build (for example when only docs changed). Tests then build on their own.

.PARAMETER SkipTests
    Don't run the unit tests.

.PARAMETER BaseRef
    Git ref that the lock-file check and the smell scan compare against. Default: HEAD
    (your uncommitted changes). Use origin/NexusShell_master to check a whole branch.

.PARAMETER Strict
    Treat smell-scan findings as failures.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File eng\quality-check.ps1

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File eng\quality-check.ps1 -SkipBuild -SkipTests
#>
[CmdletBinding()]
param(
    [switch]$SkipBuild,
    [switch]$SkipTests,
    [string]$BaseRef = 'HEAD',
    [switch]$Strict
)

Set-StrictMode -Version 2.0
# Native tools (dotnet, git) report failure through exit codes, which are checked
# explicitly; 'Continue' keeps a stray stderr line from aborting the script.
$ErrorActionPreference = 'Continue'

$repoRoot = Split-Path -Parent $PSScriptRoot
$results  = New-Object System.Collections.Generic.List[object]

function Add-CheckResult {
    param([string]$Name, [ValidateSet('PASS', 'FAIL', 'WARN', 'SKIP')][string]$Status, [string]$Detail = '')
    $results.Add([pscustomobject]@{ Check = $Name; Status = $Status; Detail = $Detail })
    $color = switch ($Status) { 'PASS' { 'Green' } 'FAIL' { 'Red' } 'WARN' { 'Yellow' } default { 'DarkGray' } }
    $line = '[{0}] {1}' -f $Status, $Name
    if ($Detail) { $line = '{0} - {1}' -f $line, $Detail }
    Write-Host $line -ForegroundColor $color
}

function Write-Section {
    param([string]$Title)
    Write-Host ''
    Write-Host ('== {0} ==' -f $Title) -ForegroundColor Cyan
}

function Test-GitAvailable {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { return $false }
    & git rev-parse --is-inside-work-tree *> $null
    return ($LASTEXITCODE -eq 0)
}

# --- 1. Build -----------------------------------------------------------------

function Invoke-BuildCheck {
    Write-Section 'Build (Release)'
    & dotnet build NexusShell.sln -c Release -nologo -tl:off | Tee-Object -Variable buildLog | Out-Host
    $code = $LASTEXITCODE
    $warnings = 0
    $errors = 0
    foreach ($line in $buildLog) {
        if ("$line" -match '^\s*(\d+)\s+Warning\(s\)') { $warnings = [int]$Matches[1] }
        if ("$line" -match '^\s*(\d+)\s+Error\(s\)')   { $errors   = [int]$Matches[1] }
    }
    if ($code -eq 0 -and $warnings -eq 0 -and $errors -eq 0) {
        Add-CheckResult 'Build' 'PASS' '0 warnings, 0 errors'
        return $true
    }
    Add-CheckResult 'Build' 'FAIL' ('exit code {0}, {1} warning(s), {2} error(s)' -f $code, $warnings, $errors)
    return $false
}

# --- 2. Tests -----------------------------------------------------------------

function Invoke-TestCheck {
    param([bool]$Built)
    Write-Section 'Unit tests'
    $testArgs = @('test', 'NexusShell.sln', '-c', 'Release', '-nologo', '-tl:off')
    if ($Built) { $testArgs += '--no-build' }
    & dotnet @testArgs | Tee-Object -Variable testLog | Out-Host
    $code = $LASTEXITCODE
    $summary = ''
    foreach ($line in $testLog) {
        if ("$line" -match '(Passed|Failed)!\s*-\s*Failed:\s*(\d+),\s*Passed:\s*(\d+)') {
            $summary = '{0} passed, {1} failed' -f $Matches[3], $Matches[2]
        }
    }
    if ($code -eq 0) { Add-CheckResult 'Unit tests' 'PASS' $summary }
    else { Add-CheckResult 'Unit tests' 'FAIL' ('exit code {0} {1}' -f $code, $summary) }
}

# --- 3. Repository rules ------------------------------------------------------

# In CI the checkout is clean, so comparing with HEAD would always pass. Say so
# instead of reporting a PASS that checked nothing (CI's locked restore already
# guards the lock file; Dependabot changes it on purpose).
function Test-NothingToCompare {
    return ($env:GITHUB_ACTIONS -eq 'true' -and $BaseRef -eq 'HEAD')
}

function Test-LockFileUnchanged {
    param([bool]$HasGit)
    if (-not $HasGit) { Add-CheckResult 'App lock file unchanged' 'SKIP' 'not a git work tree'; return }
    if (Test-NothingToCompare) { Add-CheckResult 'App lock file unchanged' 'SKIP' 'clean CI checkout: nothing to compare (local check)'; return }
    $changed = & git -c core.safecrlf=false diff --name-only $BaseRef -- 'NexusShell.App/packages.lock.json'
    if ($LASTEXITCODE -ne 0) { Add-CheckResult 'App lock file unchanged' 'FAIL' ("git diff against '{0}' failed" -f $BaseRef); return }
    if ($changed) { Add-CheckResult 'App lock file unchanged' 'FAIL' ('NexusShell.App/packages.lock.json differs from {0} (no new runtime packages)' -f $BaseRef) }
    else { Add-CheckResult 'App lock file unchanged' 'PASS' ('same as {0}' -f $BaseRef) }
}

function Test-ManifestElevation {
    $manifest = Join-Path $repoRoot 'NexusShell.App\app.manifest'
    $ok = (Test-Path -LiteralPath $manifest) -and
          (Select-String -LiteralPath $manifest -Pattern 'level="requireAdministrator"' -SimpleMatch -Quiet)
    if ($ok) { Add-CheckResult 'requireAdministrator in app.manifest' 'PASS' }
    else { Add-CheckResult 'requireAdministrator in app.manifest' 'FAIL' 'the app must keep asking for elevation' }
}

function Test-VersionConsistency {
    $props = Get-Content -LiteralPath (Join-Path $repoRoot 'Directory.Build.props') -Raw
    $iss   = Get-Content -LiteralPath (Join-Path $repoRoot 'packaging\installer\version.iss') -Raw
    $propsMatch = [regex]::Match($props, '<NexusShellVersion>\s*([^<\s]+)\s*</NexusShellVersion>')
    $issMatch   = [regex]::Match($iss, '#define\s+MyAppVersion\s+"([^"]+)"')
    if (-not $propsMatch.Success -or -not $issMatch.Success) {
        Add-CheckResult 'Version files agree' 'FAIL' 'version not found in Directory.Build.props or version.iss'
        return
    }
    $a = $propsMatch.Groups[1].Value
    $b = $issMatch.Groups[1].Value
    if ($a -ne $b) {
        Add-CheckResult 'Version files agree' 'FAIL' ('Directory.Build.props {0} vs version.iss {1}' -f $a, $b)
        return
    }
    # The Release workflow publishes packaging/release-notes.md as the GitHub release
    # notes, so its title must name the version being released.
    $notesPath = Join-Path $repoRoot 'packaging\release-notes.md'
    $notesTitle = if (Test-Path -LiteralPath $notesPath) { Get-Content -LiteralPath $notesPath -Encoding UTF8 -TotalCount 1 } else { '' }
    if ($notesTitle -notmatch ('\bv' + [regex]::Escape($a) + '\b')) {
        Add-CheckResult 'Version files agree' 'FAIL' ('packaging\release-notes.md title does not name v{0}' -f $a)
        return
    }
    Add-CheckResult 'Version files agree' 'PASS' ('{0} (props, version.iss, release notes)' -f $a)
}

function Get-CoreSourceFiles {
    $coreDir = Join-Path $repoRoot 'NexusShell.Core'
    Get-ChildItem -LiteralPath $coreDir -Filter '*.cs' -Recurse -File |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
}

function Test-CoreFilesLinked {
    $coreDir = Join-Path $repoRoot 'NexusShell.Core'
    $csproj = Get-Content -LiteralPath (Join-Path $repoRoot 'NexusShell.App\NexusShell.App.csproj') -Raw
    $missing = @()
    foreach ($file in Get-CoreSourceFiles) {
        $relative = $file.FullName.Substring($coreDir.Length + 1)
        $include = '..\NexusShell.Core\' + $relative
        if ($csproj.IndexOf($include, [StringComparison]::OrdinalIgnoreCase) -lt 0) { $missing += $relative }
    }
    if ($missing.Count -eq 0) { Add-CheckResult 'Core files linked into the app' 'PASS' }
    else { Add-CheckResult 'Core files linked into the app' 'FAIL' ('add <Compile Include=... Link=...> for: {0}' -f ($missing -join ', ')) }
}

function Test-CoreIsPlatformNeutral {
    $offenders = @()
    foreach ($file in Get-CoreSourceFiles) {
        $hits = Select-String -LiteralPath $file.FullName -Pattern '^\s*using\s+(System\.Windows|Microsoft\.Win32|PresentationFramework)\b'
        foreach ($hit in $hits) { $offenders += ('{0}:{1}' -f $file.Name, $hit.LineNumber) }
    }
    $coreProj = Get-Content -LiteralPath (Join-Path $repoRoot 'NexusShell.Core\NexusShell.Core.csproj') -Raw
    if ($coreProj -match '<UseWPF>\s*true|<UseWindowsForms>\s*true|<TargetFramework>[^<]*-windows') {
        $offenders += 'NexusShell.Core.csproj targets Windows/WPF'
    }
    if ($offenders.Count -eq 0) { Add-CheckResult 'Core has no WPF/Windows APIs' 'PASS' }
    else { Add-CheckResult 'Core has no WPF/Windows APIs' 'FAIL' ($offenders -join ', ') }
}

function Remove-CodeFences {
    param([string]$Text)
    $Text = $Text -replace "`r", ''
    return [regex]::Replace($Text, '(?ms)^[ \t]*```.*?^[ \t]*```[ \t]*$', '')
}

# Links inside code are not links, so code spans are dropped before links are read.
function Remove-MarkdownCode {
    param([string]$Text)
    return [regex]::Replace((Remove-CodeFences $Text), '`[^`\r\n]*`', '')
}

function Get-HeadingAnchors {
    param([string]$Path)
    # Only fenced blocks are removed here: inline code in a heading is part of its
    # anchor ("Unit tests (`NexusShell.Tests`)" -> "unit-tests-nexusshelltests").
    $text = Remove-CodeFences (Get-Content -LiteralPath $Path -Raw -Encoding UTF8)
    $anchors = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($m in [regex]::Matches($text, '(?m)^#{1,6}[ \t]+(.+?)[ \t#]*$')) {
        # GitHub's rule: lower-case, drop punctuation, spaces become hyphens.
        $slug = $m.Groups[1].Value.ToLowerInvariant()
        $slug = [regex]::Replace($slug, '[^\p{L}\p{Nd}\s_-]', '')
        $slug = [regex]::Replace($slug, '\s', '-')
        [void]$anchors.Add($slug)
    }
    return ,$anchors
}

function Test-DocLinks {
    $excluded = '\\(bin|obj|node_modules|\.git|\.vs|TestResults)\\'
    $docs = Get-ChildItem -LiteralPath $repoRoot -Filter '*.md' -Recurse -File -Force |
        Where-Object { $_.FullName -notmatch $excluded }
    $broken = @()
    $count = 0
    foreach ($doc in $docs) {
        $text = Remove-MarkdownCode (Get-Content -LiteralPath $doc.FullName -Raw -Encoding UTF8)
        foreach ($m in [regex]::Matches($text, '\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)')) {
            $target = $m.Groups[1].Value
            if ($target -match '^(https?|mailto|ftp):' -or $target.StartsWith('<')) { continue }
            $count++
            $parts  = $target.Split('#')
            $file   = [uri]::UnescapeDataString($parts[0])
            $anchor = ''
            if ($parts.Count -gt 1) { $anchor = $parts[1] }
            if ($file) { $resolved = Join-Path $doc.DirectoryName $file } else { $resolved = $doc.FullName }
            $relativeDoc = $doc.FullName.Substring($repoRoot.Length + 1)
            if (-not (Test-Path -LiteralPath $resolved)) {
                $broken += ('{0} -> {1}' -f $relativeDoc, $target)
                continue
            }
            if ($anchor -and $resolved -like '*.md') {
                $anchors = Get-HeadingAnchors $resolved
                if (-not $anchors.Contains($anchor.ToLowerInvariant())) { $broken += ('{0} -> {1} (no such heading)' -f $relativeDoc, $target) }
            }
        }
    }
    if ($broken.Count -eq 0) { Add-CheckResult 'Docs links resolve' 'PASS' ('{0} relative links in {1} files' -f $count, @($docs).Count) }
    else {
        Add-CheckResult 'Docs links resolve' 'FAIL' ('{0} broken' -f $broken.Count)
        foreach ($b in $broken) { Write-Host ('       {0}' -f $b) -ForegroundColor Red }
    }
}

# --- 4. Smell scan of changed lines --------------------------------------------

# Pattern: what to flag. Unless: skip the line when it also matches this (known safe
# shapes). Comment lines are skipped except by rules with InComments. Tests may use
# test data that looks like a smell (http:// URLs), so SkipTests excludes them.
$smellRules = @(
    @{ Name = 'async void outside an event handler [S3168]'; Pattern = '\basync\s+void\b'; Unless = 'EventArgs|\basync\s+void\s+On[A-Z]\w*\s*\(' },
    @{ Name = 'Blocking wait on a task [S4462]';             Pattern = '\.Wait\(\)|\.GetAwaiter\(\)\.GetResult\(\)|\.Result\s*[;,)]'; Unless = '(Window|Dialog)\.Result\b|DialogResult' },
    @{ Name = 'Thread.Sleep';                                 Pattern = '\bThread\.Sleep\s*\(' },
    @{ Name = 'Empty catch block [S108/S2486]';               Pattern = 'catch\s*(\([^)]*\))?\s*\{\s*\}'; Unless = '"[^"]*catch[^"]*"' },
    @{ Name = 'Suppressed warning';                           Pattern = '#pragma\s+warning\s+disable' },
    @{ Name = 'TODO left in code [S1135]';                    Pattern = '//.*\b(TODO|FIXME|HACK)\b'; InComments = $true },
    @{ Name = 'Clear-text URL [S5332]';                       Pattern = '"http://(?!localhost|127\.0\.0\.1)'; SkipTests = $true },
    @{ Name = 'TLS certificate check bypassed [S4830]';       Pattern = 'ServerCertificateCustomValidationCallback|DangerousAcceptAnyServerCertificateValidator' },
    @{ Name = 'Unsafe JSON type handling';                    Pattern = 'TypeNameHandling\.(All|Auto|Objects|Arrays)' }
)

function Test-SmellRule {
    param([hashtable]$Rule, [object]$Entry)
    # Index access: optional keys may be missing, and strict mode rejects $Rule.Missing.
    if ($Entry.Text -notmatch $Rule['Pattern']) { return $false }
    if ($Rule['Unless'] -and $Entry.Text -match $Rule['Unless']) { return $false }
    if (-not $Rule['InComments'] -and $Entry.Text -match '^\s*(//|/\*|\*)') { return $false }
    if ($Rule['SkipTests'] -and $Entry.File -like 'NexusShell.Tests/*') { return $false }
    return $true
}

function Get-ChangedCSharpLines {
    $lines = New-Object System.Collections.Generic.List[object]
    $diff = & git -c core.safecrlf=false diff --unified=0 --no-color $BaseRef -- '*.cs'
    if ($LASTEXITCODE -ne 0) { throw ("git diff against '{0}' failed" -f $BaseRef) }
    $file = $null
    $lineNo = 0
    foreach ($raw in $diff) {
        $text = "$raw"
        if ($text.StartsWith('+++ ')) {
            $file = $null
            if ($text -match '^\+\+\+ b/(.+)$') { $file = $Matches[1] }
            continue
        }
        if ($text -match '^@@ -\d+(?:,\d+)? \+(\d+)') { $lineNo = [int]$Matches[1]; continue }
        if ($file -and $text.StartsWith('+')) {
            $lines.Add([pscustomobject]@{ File = $file; Line = $lineNo; Text = $text.Substring(1) })
            $lineNo++
        }
    }
    foreach ($untracked in (& git ls-files --others --exclude-standard -- '*.cs')) {
        $n = 0
        foreach ($text in (Get-Content -LiteralPath (Join-Path $repoRoot $untracked) -Encoding UTF8)) {
            $n++
            $lines.Add([pscustomobject]@{ File = $untracked; Line = $n; Text = $text })
        }
    }
    return ,$lines
}

function Invoke-SmellScan {
    param([bool]$HasGit)
    Write-Section ('Smell scan of C# lines changed since {0}' -f $BaseRef)
    if (-not $HasGit) { Add-CheckResult 'Smell scan' 'SKIP' 'not a git work tree'; return }
    if (Test-NothingToCompare) { Add-CheckResult 'Smell scan' 'SKIP' 'clean CI checkout: nothing to compare (local check)'; return }
    $changed = Get-ChangedCSharpLines
    $findings = @()
    foreach ($entry in $changed) {
        if ($entry.File -match '(^|/)(bin|obj)/') { continue }
        foreach ($rule in $smellRules) {
            if (Test-SmellRule -Rule $rule -Entry $entry) {
                $findings += ('{0}:{1}  {2}' -f $entry.File, $entry.Line, $rule['Name'])
            }
        }
    }
    if ($findings.Count -eq 0) {
        Add-CheckResult 'Smell scan' 'PASS' ('{0} changed lines, no findings' -f $changed.Count)
        return
    }
    $status = 'WARN'
    if ($Strict) { $status = 'FAIL' }
    Add-CheckResult 'Smell scan' $status ('{0} finding(s) in {1} changed lines - review each one' -f $findings.Count, $changed.Count)
    foreach ($f in $findings) { Write-Host ('       {0}' -f $f) -ForegroundColor Yellow }
}

# --- Run ------------------------------------------------------------------------

# A check that crashes must fail the gate, never pass it silently.
function Invoke-GuardedCheck {
    param([string]$Name, [scriptblock]$Body)
    try { & $Body }
    catch { Add-CheckResult $Name 'FAIL' ('the check itself failed: {0}' -f $_.Exception.Message) }
}

Push-Location -LiteralPath $repoRoot
try {
    $hasGit = Test-GitAvailable

    $built = $false
    if ($SkipBuild) { Add-CheckResult 'Build' 'SKIP' '-SkipBuild' }
    else { $built = [bool](Invoke-GuardedCheck 'Build' { Invoke-BuildCheck }) }

    if ($SkipTests) { Add-CheckResult 'Unit tests' 'SKIP' '-SkipTests' }
    elseif (-not $SkipBuild -and -not $built) { Add-CheckResult 'Unit tests' 'SKIP' 'build failed' }
    else { Invoke-GuardedCheck 'Unit tests' { Invoke-TestCheck -Built $built } }

    Write-Section 'Repository rules'
    Invoke-GuardedCheck 'App lock file unchanged' { Test-LockFileUnchanged -HasGit $hasGit }
    Invoke-GuardedCheck 'requireAdministrator in app.manifest' { Test-ManifestElevation }
    Invoke-GuardedCheck 'Version files agree' { Test-VersionConsistency }
    Invoke-GuardedCheck 'Core files linked into the app' { Test-CoreFilesLinked }
    Invoke-GuardedCheck 'Core has no WPF/Windows APIs' { Test-CoreIsPlatformNeutral }
    Invoke-GuardedCheck 'Docs links resolve' { Test-DocLinks }

    Invoke-GuardedCheck 'Smell scan' { Invoke-SmellScan -HasGit $hasGit }
}
finally {
    Pop-Location
}

Write-Section 'Summary'
$results | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
$failed = @($results | Where-Object { $_.Status -eq 'FAIL' })
if ($failed.Count -gt 0) {
    Write-Host ('Quality gate: FAILED ({0} check(s))' -f $failed.Count) -ForegroundColor Red
    exit 1
}
Write-Host 'Quality gate: PASSED' -ForegroundColor Green
exit 0
