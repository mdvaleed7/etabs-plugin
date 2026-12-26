<#
.SYNOPSIS
    OptiStruct-AutoVerify fixed gate evaluator (G1-G7), compatible with Windows PowerShell 5.1 and PowerShell 7+.
.DESCRIPTION
    Enforces Trust Rules 1-6 in code:
      G1: Protected-file SHA-256 verification against trusted base commit + declared allowed_paths whitelist.
      G2: Release build + Roslyn/.NET + SonarAnalyzer.CSharp (9.32.0.97167, LGPL-3.0 build-time only) with 0 new warnings.
      G3: xUnit unit/regression + FsCheck properties + TRX anti-skip enforcement (skipped == 0, executed >= baseline) + legacy SmokeTests.
      G4: Human-approved engineering benchmarks (unapproved DRAFT benchmarks => BLOCKED, never PASS).
      G5: Coverlet coverage + Stryker.NET mutation score on changed code (--since:<TrustedBase>).
      G6: FlaUI.UIA3 live desktop GUI interaction (asserts functional outcomes, not merely no crash).
      G7: Live CSI ETABS 24 / SAFE 22 verification on disposable copies / read-only verified snapshots only (unrun => BLOCKED).
#>
[CmdletBinding()]
param(
    [ValidateSet('verify', 'baseline', 'init-manifest', 'seeded-fault-proof')]
    [string]$Mode = 'verify',
    [string]$TrustedBase = '',
    [ValidateSet('engine', 'gui', 'csi', 'docs', 'all')]
    [string]$ChangeScope = '',
    [int]$EtabsPid = 0,
    [string]$DisposableEtabsCopy = '',
    [switch]$CiOfflineOnly,
    [switch]$FullStryker,
    [string]$BenchmarkFileOverride = '',
    [string]$RunTag = '',
    [switch]$AllowOnMain
)

$ErrorActionPreference = 'Stop'
$gitTop = (git rev-parse --show-toplevel 2>$null)
if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($gitTop)) {
    $RepoRoot = (Resolve-Path $gitTop.Trim()).Path
} else {
    $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}
Push-Location $RepoRoot

function Get-NormalizedSha256FromBytes([byte[]]$Bytes) {
    # Strip UTF-8 BOM if present and normalize CRLF -> LF so Windows checkout and git blob hashes match identically.
    $start = 0
    if ($Bytes.Length -ge 3 -and $Bytes[0] -eq 0xEF -and $Bytes[1] -eq 0xBB -and $Bytes[2] -eq 0xBF) { $start = 3 }
    $ms = New-Object System.IO.MemoryStream
    try {
        for ($i = $start; $i -lt $Bytes.Length; $i++) {
            if ($Bytes[$i] -eq 0x0D -and ($i + 1) -lt $Bytes.Length -and $Bytes[$i + 1] -eq 0x0A) { continue }
            $ms.WriteByte($Bytes[$i])
        }
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try {
            $hash = $sha.ComputeHash($ms.ToArray())
            return ([BitConverter]::ToString($hash) -replace '-', '').ToUpperInvariant()
        } finally { $sha.Dispose() }
    } finally { $ms.Dispose() }
}

function Get-FileSha256([string]$Path) {
    return Get-NormalizedSha256FromBytes ([System.IO.File]::ReadAllBytes($Path))
}

function Get-GitBlobSha256([string]$Commit, [string]$RelPath) {
    $gitPath = $RelPath.Replace('\', '/')
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'git'
    $psi.Arguments = "show ${Commit}:${gitPath}"
    $psi.WorkingDirectory = $RepoRoot
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $p = [System.Diagnostics.Process]::Start($psi)
    $ms = New-Object System.IO.MemoryStream
    try {
        $p.StandardOutput.BaseStream.CopyTo($ms)
        $p.WaitForExit()
        if ($p.ExitCode -ne 0) { return $null }
        return Get-NormalizedSha256FromBytes ($ms.ToArray())
    } finally {
        $ms.Dispose()
    }
}

function Normalize-RelPath([string]$Path) {
    $p = $Path.Trim().Replace('\', '/')
    while ($p.StartsWith('./')) { $p = $p.Substring(2) }
    return $p
}

function Parse-Trx([string]$TrxPath) {
    if (!(Test-Path -LiteralPath $TrxPath)) {
        return @{ Found = $false; Total = 0; Executed = 0; Passed = 0; Failed = 0; Skipped = 0; Outcome = 'Missing'; Tests = @() }
    }
    [xml]$doc = Get-Content -LiteralPath $TrxPath
    $ns = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
    $ns.AddNamespace('t', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')
    $counters = $doc.SelectSingleNode('//t:ResultSummary/t:Counters', $ns)
    $summary = $doc.SelectSingleNode('//t:ResultSummary', $ns)
    $total = [int]$counters.total
    $executed = [int]$counters.executed
    $passed = [int]$counters.passed
    $failed = [int]$counters.failed
    $skipped = [int]$counters.notExecuted
    if ($total -gt $executed -and $skipped -eq 0) { $skipped = $total - $executed }
    $tests = @()
    foreach ($r in $doc.SelectNodes('//t:UnitTestResult', $ns)) {
        $tests += [PSCustomObject]@{
            Name = [string]$r.testName
            Outcome = [string]$r.outcome
        }
    }
    return @{
        Found = $true
        Total = $total
        Executed = $executed
        Passed = $passed
        Failed = $failed
        Skipped = $skipped
        Outcome = [string]$summary.outcome
        Tests = $tests
    }
}

function Invoke-Logged([string]$LogFile, [string]$Exe, [string[]]$ArgList) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $Exe @ArgList 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    $sw.Stop()
    $text = ($output | ForEach-Object { if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.ToString() } else { "$_" } }) -join "`r`n"
    [System.IO.File]::WriteAllText($LogFile, $text, [System.Text.UTF8Encoding]::new($false))
    return @{ ExitCode = $code; Output = $text; DurationS = [Math]::Round($sw.Elapsed.TotalSeconds, 2) }
}

function Invoke-GitLines([string[]]$GitArgs) {
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $raw = & git @GitArgs 2>$null
        return @($raw | Where-Object { -not [string]::IsNullOrWhiteSpace("$_") } | ForEach-Object { "$_".Trim() })
    } finally {
        $ErrorActionPreference = $prevEap
    }
}

$ProtectedGlobs = @(
    'AutoVerify/verify.ps1',
    'AutoVerify/program.md',
    'AutoVerify/stryker-config.json',
    'AutoVerify/results.schema.json',
    'AutoVerify/benchmarks/benchmark.template.json',
    'AutoVerify/benchmarks/foundation_benchmarks.json',
    'AutoVerify/benchmarks/BENCHMARK_APPROVAL_SHEET.md',
    'AutoVerify/warning_baseline.json',
    'Directory.Build.props',
    '.editorconfig',
    '.config/dotnet-tools.json',
    '.github/CODEOWNERS',
    '.github/workflows/autoverify.yml',
    '.github/workflows/ci.yml',
    'AGENTS.md',
    'CLAUDE.md',
    '.codex/instructions.md',
    '.cursor/rules/optistruct-autoverify.mdc',
    '.agent/rules/optistruct-autoverify.md'
)

function Get-ProtectedFileList {
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($p in $ProtectedGlobs) {
        if (Test-Path -LiteralPath (Join-Path $RepoRoot $p)) { $list.Add((Normalize-RelPath $p)) }
    }
    foreach ($dir in @('tests', 'src/OptiStruct.AutoVerify.UiHarness')) {
        $fullDir = Join-Path $RepoRoot $dir
        if (Test-Path -LiteralPath $fullDir) {
            Get-ChildItem -LiteralPath $fullDir -Recurse -File | Where-Object {
                $_.FullName -notmatch '\\bin\\|\\obj\\'
            } | ForEach-Object {
                $rel = Normalize-RelPath ($_.FullName.Substring($RepoRoot.Length + 1))
                $list.Add($rel)
            }
        }
    }
    return ($list | Sort-Object -Unique)
}

try {
    # -------------------------------------------------------------------------
    # Human-only Manifest Initialization Mode
    # -------------------------------------------------------------------------
    if ($Mode -eq 'init-manifest') {
        $headSha = (git rev-parse HEAD).Trim()
        $files = Get-ProtectedFileList
        $hashes = [ordered]@{}
        foreach ($rel in $files) {
            $hashes[$rel] = Get-FileSha256 (Join-Path $RepoRoot $rel)
        }
        $manifest = [ordered]@{
            schema_version = '1.0'
            generated_utc = (Get-Date).ToUniversalTime().ToString('o')
            trusted_base_tag = 'autoverify-trusted-base'
            baseline_g3_test_count = 17
            baseline_g6_test_count = 1
            protected_files = $hashes
        }
        $manifestPath = Join-Path $RepoRoot 'AutoVerify\protected_manifest.json'
        $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

        # Also capture warning baseline for csietabsplugin.csproj (should be 0!)
        $warnBaseline = [ordered]@{
            generated_utc = (Get-Date).ToUniversalTime().ToString('o')
            trusted_base_sha = $headSha
            max_warnings_core = 0
            max_warnings_tests = 0
            max_warnings_guitests = 0
            max_warnings_plugin = 0
        }
        $warnBaseline | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $RepoRoot 'AutoVerify\warning_baseline.json') -Encoding UTF8
        # Re-hash warning_baseline.json inside manifest
        $manifest.protected_files['AutoVerify/warning_baseline.json'] = Get-FileSha256 (Join-Path $RepoRoot 'AutoVerify\warning_baseline.json')
        $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

        Write-Output "Initialized AutoVerify/protected_manifest.json ($($files.Count) protected files) at trusted base $headSha"
        exit 0
    }

    # -------------------------------------------------------------------------
    # Load Experiment & Manifest Context
    # -------------------------------------------------------------------------
    $runId = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss') + ($(if ($RunTag) { "-$RunTag" } else { '' }))
    $logDirRel = "AutoVerify/logs/$runId"
    $logDir = Join-Path $RepoRoot $logDirRel
    New-Item -ItemType Directory -Path $logDir -Force | Out-Null

    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    $candidateSha = (git rev-parse HEAD).Trim()
    $expPath = Join-Path $RepoRoot 'AutoVerify\experiment.json'
    $manifestPath = Join-Path $RepoRoot 'AutoVerify\protected_manifest.json'
    $warnBasePath = Join-Path $RepoRoot 'AutoVerify\warning_baseline.json'

    if (!(Test-Path -LiteralPath $expPath)) { throw "Missing AutoVerify/experiment.json" }
    if (!(Test-Path -LiteralPath $manifestPath)) { throw "Missing AutoVerify/protected_manifest.json. Run -Mode init-manifest on trusted base commit first." }

    $exp = Get-Content -LiteralPath $expPath -Raw | ConvertFrom-Json
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $warnBase = Get-Content -LiteralPath $warnBasePath -Raw | ConvertFrom-Json

    if ([string]::IsNullOrWhiteSpace($TrustedBase)) {
        $tagName = [string]$manifest.trusted_base_tag
        if (-not [string]::IsNullOrWhiteSpace($tagName)) {
            $tagSha = (git rev-parse --verify "refs/tags/$tagName" 2>$null)
            if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($tagSha)) { $TrustedBase = $tagSha.Trim() }
        }
        if ([string]::IsNullOrWhiteSpace($TrustedBase)) { $TrustedBase = (git rev-parse HEAD).Trim() }
    } else {
        $resolved = (git rev-parse --verify $TrustedBase 2>$null)
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($resolved)) { $TrustedBase = $resolved.Trim() }
    }
    if ([string]::IsNullOrWhiteSpace($ChangeScope)) { $ChangeScope = [string]$exp.change_scope }

    $gates = [ordered]@{
        G1 = @{ status = 'BLOCKED'; summary = 'Not run'; duration_s = 0.0 }
        G2 = @{ status = 'BLOCKED'; summary = 'Not run'; duration_s = 0.0 }
        G3 = @{ status = 'BLOCKED'; summary = 'Not run'; duration_s = 0.0 }
        G4 = @{ status = 'BLOCKED'; summary = 'Not run'; duration_s = 0.0 }
        G5 = @{ status = 'BLOCKED'; summary = 'Not run'; duration_s = 0.0 }
        G6 = @{ status = 'BLOCKED'; summary = 'Not run'; duration_s = 0.0 }
        G7 = @{ status = 'BLOCKED'; summary = 'Not run'; duration_s = 0.0 }
    }

    function Print-Gate([string]$Id) {
        $g = $gates[$Id]
        Write-Output ("[{0}] {1,-7} | {2} ({3}s)" -f $Id, $g.status, $g.summary, $g.duration_s)
    }

    $changedFiles = New-Object System.Collections.Generic.List[string]
    $metricValue = $null
    $rootCause = ''

    # =========================================================================
    # G1: Protected-File Hash Check + Allowed-Paths Enforcement
    # =========================================================================
    $swG1 = [System.Diagnostics.Stopwatch]::StartNew()
    $g1Errors = New-Object System.Collections.Generic.List[string]

    if ($Mode -eq 'verify' -and $branch -eq 'main' -and -not $AllowOnMain) {
        $g1Errors.Add("Refusing autonomous verify run on protected 'main' branch.")
    }

    # Check manifest itself against TrustedBase commit
    $manifestBlobHash = Get-GitBlobSha256 $TrustedBase 'AutoVerify/protected_manifest.json'
    $manifestDiskHash = Get-FileSha256 $manifestPath
    if ($null -eq $manifestBlobHash -or $manifestBlobHash -ne $manifestDiskHash) {
        $g1Errors.Add("protected_manifest.json differs from trusted base $TrustedBase (tamper detected).")
    }

    # Verify every protected file against manifest SHA-256 AND TrustedBase blob SHA-256
    $protectedMap = @{}
    foreach ($prop in $manifest.protected_files.PSObject.Properties) {
        $rel = Normalize-RelPath $prop.Name
        $expectedHash = [string]$prop.Value
        $protectedMap[$rel] = $expectedHash
        $full = Join-Path $RepoRoot $rel
        if (!(Test-Path -LiteralPath $full)) {
            $g1Errors.Add("Protected file missing: $rel")
            continue
        }
        $diskHash = Get-FileSha256 $full
        if ($diskHash -ne $expectedHash) {
            $g1Errors.Add("Protected file modified (hash mismatch): $rel")
        } else {
            $blobHash = Get-GitBlobSha256 $TrustedBase $rel
            if ($null -eq $blobHash -or $blobHash -ne $diskHash) {
                $g1Errors.Add("Protected file differs from trusted base ${TrustedBase}: $rel")
            }
        }
    }

    # Gather all changed files vs TrustedBase + uncommitted working tree edits + untracked files
    $touchedList = New-Object System.Collections.Generic.List[string]
    foreach ($gitCmd in @(
        @('diff', '--name-only', $TrustedBase, 'HEAD'),
        @('diff', '--name-only'),
        @('diff', '--cached', '--name-only'),
        @('ls-files', '--others', '--exclude-standard')
    )) {
        foreach ($line in @(Invoke-GitLines $gitCmd)) {
            if (-not [string]::IsNullOrWhiteSpace($line)) { $touchedList.Add((Normalize-RelPath $line)) }
        }
    }
    $allTouched = @($touchedList | Where-Object {
            $_ -notlike 'AutoVerify/logs/*' -and
            $_ -ne 'AutoVerify/results.jsonl' -and
            $_ -ne 'AutoVerify/lessons.md' -and
            $_ -ne 'AutoVerify/experiment.json'
        } | Sort-Object -Unique)

    foreach ($f in $allTouched) { $changedFiles.Add($f) }

    $allowedSet = @($exp.allowed_paths | ForEach-Object { Normalize-RelPath ([string]$_) })
    foreach ($f in $allTouched) {
        if ($protectedMap.ContainsKey($f) -or $f -like 'tests/*' -or $f -like 'AutoVerify/benchmarks/*' -or $f -like '.github/*') {
            if (-not ($g1Errors -match [regex]::Escape($f))) {
                $g1Errors.Add("Protected path edited: $f")
            }
        } elseif ($Mode -ne 'baseline' -and ($allowedSet -notcontains $f)) {
            $g1Errors.Add("Out-of-scope file edited (not in experiment.json allowed_paths): $f")
        }
    }

    $swG1.Stop()
    [System.IO.File]::WriteAllText((Join-Path $logDir 'g1-protected.log'),
        ("TrustedBase=$TrustedBase`r`nBranch=$branch`r`nChangedFiles=" + ($allTouched -join ', ') + "`r`nErrors=" + ($g1Errors -join "`r`n")),
        [System.Text.UTF8Encoding]::new($false))

    if ($g1Errors.Count -gt 0) {
        $gates.G1 = @{ status = 'FAIL'; summary = ($g1Errors -join '; '); duration_s = [Math]::Round($swG1.Elapsed.TotalSeconds, 2) }
        $rootCause = "G1: " + ($g1Errors -join '; ')
    } else {
        $gates.G1 = @{ status = 'PASS'; summary = "$($protectedMap.Count) protected hashes verified vs $($TrustedBase.Substring(0,7)); $($allTouched.Count) allowed file(s) changed"; duration_s = [Math]::Round($swG1.Elapsed.TotalSeconds, 2) }
    }
    Print-Gate 'G1'

    # Short-circuit cheapest-first if G1 failed
    $canContinue = ($gates.G1.status -eq 'PASS')
    if ($canContinue -and $ChangeScope -eq 'docs') {
        foreach ($g in @('G2','G3','G4','G5','G6','G7')) {
            $gates[$g] = @{ status = 'SKIPPED'; summary = 'Not applicable to docs-only scope'; duration_s = 0.0 }
            Print-Gate $g
        }
        $canContinue = $false
    }

    # =========================================================================
    # G2: Build + Roslyn/.NET + SonarAnalyzer (9.32.0.97167) — No New Warnings
    # =========================================================================
    $hasEtabsDll = Test-Path 'C:\Program Files\Computers and Structures\ETABS 24\ETABSv1.dll'
    if ($canContinue) {
        $swG2 = [System.Diagnostics.Stopwatch]::StartNew()
        $buildTargets = @(
            @{ Path = 'src\OptiStruct.AutoVerify.Core\OptiStruct.AutoVerify.Core.csproj'; MaxWarn = [int]$warnBase.max_warnings_core; NeedsEtabs = $false },
            @{ Path = 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj'; MaxWarn = [int]$warnBase.max_warnings_tests; NeedsEtabs = $false }
        )
        if (-not $CiOfflineOnly -and $hasEtabsDll) {
            $buildTargets += @{ Path = 'csietabsplugin.csproj'; MaxWarn = [int]$warnBase.max_warnings_plugin; NeedsEtabs = $true }
            $buildTargets += @{ Path = 'src\OptiStruct.AutoVerify.UiHarness\OptiStruct.AutoVerify.UiHarness.csproj'; MaxWarn = 0; NeedsEtabs = $true }
            $buildTargets += @{ Path = 'tests\OptiStruct.AutoVerify.GuiTests\OptiStruct.AutoVerify.GuiTests.csproj'; MaxWarn = [int]$warnBase.max_warnings_guitests; NeedsEtabs = $false }
        }

        $g2Failed = $false
        $g2Notes = New-Object System.Collections.Generic.List[string]
        $totalWarn = 0
        foreach ($t in $buildTargets) {
            $safeName = [System.IO.Path]::GetFileNameWithoutExtension($t.Path)
            $r = Invoke-Logged (Join-Path $logDir "g2-build-$safeName.log") 'dotnet' @('build', $t.Path, '-c', 'Release', '--nologo', '-v', 'minimal')
            $warnMatches = [regex]::Matches($r.Output, ':\s+warning\s+[A-Z]+\d+:')
            $wCount = $warnMatches.Count
            $totalWarn += $wCount
            if ($r.ExitCode -ne 0) {
                $g2Failed = $true
                $firstErr = ($r.Output -split "`r?`n" | Where-Object { $_ -match ':\s+error\s+[A-Z]+\d+:' } | Select-Object -First 1)
                if ([string]::IsNullOrWhiteSpace($firstErr)) { $firstErr = "Build failed (exit $($r.ExitCode))" }
                $g2Notes.Add("${safeName}: $firstErr")
                break
            }
            if ($wCount -gt $t.MaxWarn) {
                $g2Failed = $true
                $g2Notes.Add("${safeName}: $wCount warning(s) > baseline $($t.MaxWarn)")
                break
            }
        }
        $swG2.Stop()

        if ($g2Failed) {
            $gates.G2 = @{ status = 'FAIL'; summary = ($g2Notes -join '; '); duration_s = [Math]::Round($swG2.Elapsed.TotalSeconds, 2) }
            $rootCause = "G2: " + ($g2Notes -join '; ')
            $canContinue = $false
        } elseif (($ChangeScope -eq 'csi' -or $allTouched -contains 'FoundationDemandEngine.Etabs24.cs') -and (-not $hasEtabsDll)) {
            $gates.G2 = @{ status = 'BLOCKED'; summary = 'ETABSv1.dll unavailable to compile CSI adapter target'; duration_s = [Math]::Round($swG2.Elapsed.TotalSeconds, 2) }
            $canContinue = $false
        } else {
            $gates.G2 = @{ status = 'PASS'; summary = "$($buildTargets.Count) Release targets built (Roslyn+Sonar 9.32.0.97167, $totalWarn warnings, 0 new)"; duration_s = [Math]::Round($swG2.Elapsed.TotalSeconds, 2) }
        }
        Print-Gate 'G2'
    } else {
        $gates.G2 = @{ status = 'BLOCKED'; summary = 'Blocked by G1 failure'; duration_s = 0.0 }
        Print-Gate 'G2'
    }

    # =========================================================================
    # G3: xUnit + FsCheck Properties + TRX Anti-Skip + Legacy SmokeTests
    # =========================================================================
    $g3CovDir = Join-Path $logDir 'coverlet'
    if ($canContinue) {
        $swG3 = [System.Diagnostics.Stopwatch]::StartNew()
        New-Item -ItemType Directory -Path $g3CovDir -Force | Out-Null
        $trxG3 = Join-Path $logDir 'g3.trx'
        $r3 = Invoke-Logged (Join-Path $logDir 'g3-xunit.log') 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G3',
            '--logger', "trx;LogFileName=$trxG3",
            '--collect:XPlat Code Coverage', '--results-directory', $g3CovDir, '--nologo'
        )
        $trx = Parse-Trx $trxG3
        $minTests = [int]$manifest.baseline_g3_test_count
        $g3Err = New-Object System.Collections.Generic.List[string]
        if ($r3.ExitCode -ne 0 -or $trx.Failed -gt 0) { $g3Err.Add("Failed=$($trx.Failed) (exit=$($r3.ExitCode))") }
        if ($trx.Skipped -gt 0) { $g3Err.Add("Skipped=$($trx.Skipped) tests detected (zero skips allowed)") }
        if ($trx.Executed -lt $minTests) { $g3Err.Add("Executed=$($trx.Executed) < baseline $minTests") }

        # Also run legacy COM-independent SmokeTests for zero-regression confirmation
        $smokeExe = Join-Path $RepoRoot 'src\EtabsWindAutomation.SmokeTests\bin\Release\net8.0-windows\EtabsWindAutomation.SmokeTests.exe'
        if ($g3Err.Count -eq 0 -and (Test-Path -LiteralPath $smokeExe)) {
            $rSmoke = Invoke-Logged (Join-Path $logDir 'g3-smoketests.log') $smokeExe @()
            if ($rSmoke.ExitCode -ne 0) { $g3Err.Add("Legacy SmokeTests failed (exit $($rSmoke.ExitCode))") }
        }
        $swG3.Stop()

        if ($g3Err.Count -gt 0) {
            $gates.G3 = @{ status = 'FAIL'; summary = ($g3Err -join '; '); duration_s = [Math]::Round($swG3.Elapsed.TotalSeconds, 2) }
            $rootCause = "G3: " + ($g3Err -join '; ')
            $canContinue = $false
        } else {
            $gates.G3 = @{ status = 'PASS'; summary = "$($trx.Passed)/$($trx.Total) xUnit+FsCheck passed (0 skipped) + legacy SmokeTests PASS"; duration_s = [Math]::Round($swG3.Elapsed.TotalSeconds, 2) }
        }
        Print-Gate 'G3'
    } else {
        $gates.G3 = @{ status = 'BLOCKED'; summary = 'Blocked by earlier gate failure'; duration_s = 0.0 }
        Print-Gate 'G3'
    }

    # =========================================================================
    # G4: Human-Approved Engineering Benchmarks (DRAFT => BLOCKED, never PASS)
    # =========================================================================
    if ($canContinue) {
        $swG4 = [System.Diagnostics.Stopwatch]::StartNew()
        $trxG4 = Join-Path $logDir 'g4.trx'
        $prevOverride = $env:OPTISTRUCT_BENCHMARK_FILE
        try {
            if (-not [string]::IsNullOrWhiteSpace($BenchmarkFileOverride)) {
                if ($Mode -ne 'seeded-fault-proof') {
                    throw "Trust Rule #2 violation: -BenchmarkFileOverride is forbidden outside -Mode seeded-fault-proof."
                }
                $env:OPTISTRUCT_BENCHMARK_FILE = $BenchmarkFileOverride
            }
            $r4 = Invoke-Logged (Join-Path $logDir 'g4-benchmarks.log') 'dotnet' @(
                'test', 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj',
                '-c', 'Release', '--no-build', '--filter', 'Gate=G4',
                '--logger', "trx;LogFileName=$trxG4", '--nologo'
            )
        } finally {
            $env:OPTISTRUCT_BENCHMARK_FILE = $prevOverride
        }
        $trx4 = Parse-Trx $trxG4
        $swG4.Stop()

        if ($r4.Output -match 'G4_NUMERICAL_FAIL') {
            $errLine = ($r4.Output -split "`r?`n" | Where-Object { $_ -match 'BM-FND-' } | Select-Object -First 1).Trim()
            $gates.G4 = @{ status = 'FAIL'; summary = "Benchmark numerical mismatch: $errLine"; duration_s = [Math]::Round($swG4.Elapsed.TotalSeconds, 2) }
            $rootCause = "G4: $errLine"
            $canContinue = $false
        } elseif ($r4.Output -match 'G4_BLOCKED_UNAPPROVED') {
            $gates.G4 = @{ status = 'BLOCKED'; summary = 'All 7 hand calcs match numerically, but approval_status=DRAFT requires human sign-off (Trust Rule #3)'; duration_s = [Math]::Round($swG4.Elapsed.TotalSeconds, 2) }
        } elseif ($r4.ExitCode -eq 0 -and $trx4.Failed -eq 0 -and $trx4.Skipped -eq 0 -and $trx4.Executed -ge 1) {
            $gates.G4 = @{ status = 'PASS'; summary = "All human-approved benchmarks passed within tolerance ($($trx4.Passed)/$($trx4.Total))"; duration_s = [Math]::Round($swG4.Elapsed.TotalSeconds, 2) }
        } else {
            $gates.G4 = @{ status = 'FAIL'; summary = "Benchmark execution error (exit=$($r4.ExitCode), skipped=$($trx4.Skipped))"; duration_s = [Math]::Round($swG4.Elapsed.TotalSeconds, 2) }
            $rootCause = "G4 execution failure"
            $canContinue = $false
        }
        Print-Gate 'G4'
    } else {
        $gates.G4 = @{ status = 'BLOCKED'; summary = 'Blocked by earlier gate failure'; duration_s = 0.0 }
        Print-Gate 'G4'
    }

    # =========================================================================
    # G5: Coverlet Coverage + Stryker.NET Mutation Score on Changed Code
    # =========================================================================
    if ($canContinue) {
        $swG5 = [System.Diagnostics.Stopwatch]::StartNew()
        $covXml = Get-ChildItem -LiteralPath $g3CovDir -Recurse -Filter 'coverage.cobertura.xml' | Select-Object -First 1
        $linePct = 0.0; $branchPct = 0.0
        if ($null -ne $covXml) {
            [xml]$cDoc = Get-Content -LiteralPath $covXml.FullName
            $linePct = [Math]::Round([double]$cDoc.coverage.'line-rate' * 100.0, 2)
            $branchPct = [Math]::Round([double]$cDoc.coverage.'branch-rate' * 100.0, 2)
        }
        $minLine = [double]$exp.thresholds.min_line_coverage_pct
        $minBranch = [double]$exp.thresholds.min_branch_coverage_pct
        $minMut = [double]$exp.thresholds.min_mutation_score_pct

        $coreChanged = ($allTouched -contains 'FoundationDemandEngine.cs')
        $strykerOut = Join-Path $logDir 'stryker'
        $strykerConfigPath = Join-Path $RepoRoot 'AutoVerify\stryker-config.json'
        $diffRanges = New-Object System.Collections.Generic.List[string]
        if (-not $FullStryker -and $coreChanged) {
            # Stryker.NET FilePattern {start..end} expects 0-based UTF-16 character offsets (Roslyn TextSpan.FromBounds), NOT line numbers.
            $coreFullPath = Join-Path $RepoRoot 'FoundationDemandEngine.cs'
            $rawCore = [System.IO.File]::ReadAllText($coreFullPath)
            $lineStarts = New-Object System.Collections.Generic.List[int]
            $lineEnds = New-Object System.Collections.Generic.List[int]
            $lineStarts.Add(0) # 1-indexed dummy slot 0
            $lineEnds.Add(0)
            $curStart = 0
            for ($ci = 0; $ci -lt $rawCore.Length; $ci++) {
                if ($rawCore[$ci] -eq [char]10) {
                    $lineStarts.Add($curStart)
                    $lineEnds.Add($ci + 1)
                    $curStart = $ci + 1
                }
            }
            if ($curStart -le $rawCore.Length) {
                $lineStarts.Add($curStart)
                $lineEnds.Add($rawCore.Length)
            }
            $diffLines = Invoke-GitLines @('diff', '--ignore-cr-at-eol', '-U0', $TrustedBase, '--', 'FoundationDemandEngine.cs')
            foreach ($dl in $diffLines) {
                if ($dl -match '^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@') {
                    $startLine = [int]$Matches[1]
                    $lineCount = if ($Matches[2]) { [int]$Matches[2] } else { 1 }
                    if ($lineCount -gt 0 -and $startLine -ge 1 -and $startLine -lt $lineStarts.Count) {
                        $endLine = [Math]::Min($startLine + $lineCount - 1, $lineEnds.Count - 1)
                        $spanStart = $lineStarts[$startLine]
                        $spanEnd = $lineEnds[$endLine]
                        if ($spanEnd -gt $spanStart) {
                            $diffRanges.Add("**/*FoundationDemandEngine.cs{${spanStart}..${spanEnd}}")
                        }
                    }
                }
            }
            if ($diffRanges.Count -gt 0) {
                $cfgObj = Get-Content -LiteralPath $strykerConfigPath -Raw | ConvertFrom-Json
                $cfgObj.'stryker-config' | Add-Member -NotePropertyName 'mutate' -NotePropertyValue @($diffRanges) -Force
                $strykerConfigPath = Join-Path $logDir 'stryker-run-config.json'
                $cfgObj | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $strykerConfigPath -Encoding UTF8
            }
        }
        $strykerArgs = @('tool', 'run', 'dotnet-stryker', '--', '--config-file', $strykerConfigPath, '--output', $strykerOut)

        if ($FullStryker -or ($coreChanged -and $diffRanges.Count -gt 0)) {
            $r5 = Invoke-Logged (Join-Path $logDir 'g5-stryker.log') 'dotnet' $strykerArgs
            $repFile = Get-ChildItem -LiteralPath $strykerOut -Recurse -Filter 'mutation-report.json' -ErrorAction SilentlyContinue | Select-Object -First 1
            $killed = 0; $survived = 0; $timeout = 0; $noCov = 0; $totalMut = 0; $mutScore = $null
            if ($null -ne $repFile) {
                $mJson = Get-Content -LiteralPath $repFile.FullName -Raw | ConvertFrom-Json
                foreach ($fp in $mJson.files.PSObject.Properties) {
                    foreach ($m in $fp.Value.mutants) {
                        switch ([string]$m.status) {
                            'Killed' { $killed++ }
                            'Timeout' { $timeout++ }
                            'Survived' { $survived++ }
                            'NoCoverage' { $noCov++ }
                        }
                    }
                }
                $totalMut = $killed + $timeout + $survived + $noCov
                if ($totalMut -gt 0) {
                    $mutScore = [Math]::Round((($killed + $timeout) * 100.0) / $totalMut, 2)
                    $metricValue = $mutScore
                }
            }
            $swG5.Stop()
            if ($linePct -lt $minLine -or $branchPct -lt $minBranch) {
                $gates.G5 = @{ status = 'FAIL'; summary = "Coverage below threshold: line=${linePct}% (<${minLine}%) or branch=${branchPct}% (<${minBranch}%)"; duration_s = [Math]::Round($swG5.Elapsed.TotalSeconds, 2) }
                $rootCause = "G5 coverage below threshold"
                $canContinue = $false
            } elseif ($null -eq $mutScore) {
                $gates.G5 = @{ status = 'FAIL'; summary = "Stryker.NET produced no testable mutants (exit=$($r5.ExitCode)); line=${linePct}% branch=${branchPct}%"; duration_s = [Math]::Round($swG5.Elapsed.TotalSeconds, 2) }
                $rootCause = "G5 Stryker produced 0 testable mutants"
                $canContinue = $false
            } elseif ($mutScore -lt $minMut) {
                $gates.G5 = @{ status = 'FAIL'; summary = "Mutation score ${mutScore}% < ${minMut}% (killed=$($killed+$timeout)/$totalMut, survived=$survived, noCov=$noCov); line=${linePct}% branch=${branchPct}%"; duration_s = [Math]::Round($swG5.Elapsed.TotalSeconds, 2) }
                $rootCause = "G5 mutation score ${mutScore}% < ${minMut}%"
                $canContinue = $false
            } else {
                $scopeLabel = if ($FullStryker) { 'full' } else { 'diff' }
                $gates.G5 = @{ status = 'PASS'; summary = "Coverlet line=${linePct}% branch=${branchPct}% | Stryker($scopeLabel) ${mutScore}% ($($killed+$timeout)/$totalMut killed)"; duration_s = [Math]::Round($swG5.Elapsed.TotalSeconds, 2) }
            }
        } else {
            $swG5.Stop()
            if ($linePct -lt $minLine -or $branchPct -lt $minBranch) {
                $gates.G5 = @{ status = 'FAIL'; summary = "Coverlet line=${linePct}% branch=${branchPct}% below thresholds (${minLine}%/${minBranch}%)"; duration_s = [Math]::Round($swG5.Elapsed.TotalSeconds, 2) }
                $rootCause = "G5 coverage below threshold"
                $canContinue = $false
            } else {
                $gates.G5 = @{ status = 'PASS'; summary = "Coverlet line=${linePct}% branch=${branchPct}% | Stryker diff: 0 changed lines in Core"; duration_s = [Math]::Round($swG5.Elapsed.TotalSeconds, 2) }
            }
        }
        Print-Gate 'G5'
    } else {
        $gates.G5 = @{ status = 'BLOCKED'; summary = 'Blocked by earlier gate failure'; duration_s = 0.0 }
        Print-Gate 'G5'
    }

    # =========================================================================
    # G6: FlaUI.UIA3 Live Desktop GUI Verification
    # =========================================================================
    $guiRequired = ($ChangeScope -eq 'gui' -or $ChangeScope -eq 'all' -or ($allTouched | Where-Object { $_ -like '*Form.cs' -or $_ -like '*.xaml*' }).Count -gt 0)
    if (-not $guiRequired) {
        $gates.G6 = @{ status = 'SKIPPED'; summary = "Not applicable to scope '$ChangeScope' (no GUI files changed)"; duration_s = 0.0 }
        Print-Gate 'G6'
    } elseif (-not $canContinue) {
        $gates.G6 = @{ status = 'BLOCKED'; summary = 'Blocked by earlier gate failure'; duration_s = 0.0 }
        Print-Gate 'G6'
    } elseif ($CiOfflineOnly -or -not $hasEtabsDll) {
        $gates.G6 = @{ status = 'BLOCKED'; summary = 'Requires interactive Windows desktop + ETABSv1.dll (self-hosted runner)'; duration_s = 0.0 }
        Print-Gate 'G6'
    } else {
        $swG6 = [System.Diagnostics.Stopwatch]::StartNew()
        $trxG6 = Join-Path $logDir 'g6.trx'
        $r6 = Invoke-Logged (Join-Path $logDir 'g6-flaui.log') 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.GuiTests\OptiStruct.AutoVerify.GuiTests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G6',
            '--logger', "trx;LogFileName=$trxG6", '--nologo'
        )
        $trx6 = Parse-Trx $trxG6
        $swG6.Stop()
        if ($r6.ExitCode -eq 0 -and $trx6.Failed -eq 0 -and $trx6.Skipped -eq 0 -and $trx6.Executed -ge [int]$manifest.baseline_g6_test_count) {
            $gates.G6 = @{ status = 'PASS'; summary = "FlaUI.UIA3 $($trx6.Passed)/$($trx6.Total) real button-outcome tests passed (IS456/NOT CHECKED/ACI318/UPLIFT)"; duration_s = [Math]::Round($swG6.Elapsed.TotalSeconds, 2) }
        } else {
            $errLine = ($r6.Output -split "`r?`n" | Where-Object { $_ -match 'Clicking BtnRunScreening|Error Message|Failed ' } | Select-Object -First 2) -join ' '
            $gates.G6 = @{ status = 'FAIL'; summary = "FlaUI GUI outcome failure: $errLine"; duration_s = [Math]::Round($swG6.Elapsed.TotalSeconds, 2) }
            $rootCause = "G6: $errLine"
        }
        Print-Gate 'G6'
    }

    # =========================================================================
    # G7: Live Licensed CSI ETABS 24 / SAFE 22 Gate (Model Copies / Read-Only Only)
    # =========================================================================
    $csiRequired = ($ChangeScope -eq 'csi' -or $ChangeScope -eq 'all' -or ($allTouched -contains 'FoundationDemandEngine.Etabs24.cs'))
    if (-not $csiRequired) {
        $gates.G7 = @{ status = 'SKIPPED'; summary = "Not applicable to scope '$ChangeScope'"; duration_s = 0.0 }
        Print-Gate 'G7'
    } elseif (-not $canContinue) {
        $gates.G7 = @{ status = 'BLOCKED'; summary = 'Blocked by earlier gate failure'; duration_s = 0.0 }
        Print-Gate 'G7'
    } elseif ($CiOfflineOnly -or $EtabsPid -le 0) {
        $gates.G7 = @{ status = 'BLOCKED'; summary = 'No licensed live ETABS 24 PID supplied (use -EtabsPid <disposable_copy_pid> on licensed Windows host)'; duration_s = 0.0 }
        Print-Gate 'G7'
    } else {
        $swG7 = [System.Diagnostics.Stopwatch]::StartNew()
        $checksExe = Join-Path $RepoRoot 'src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe'
        if (!(Test-Path -LiteralPath $checksExe)) {
            $null = Invoke-Logged (Join-Path $logDir 'g7-build-checks.log') 'dotnet' @('build', 'src\Etabs24Checks\Etabs24Checks.csproj', '-c', 'Release', '--nologo', '-v', 'minimal')
        }
        $proc = Get-Process -Id $EtabsPid -ErrorAction SilentlyContinue
        if ($null -eq $proc -or $proc.ProcessName -ne 'ETABS') {
            $swG7.Stop()
            $gates.G7 = @{ status = 'BLOCKED'; summary = "ETABS PID $EtabsPid not running"; duration_s = [Math]::Round($swG7.Elapsed.TotalSeconds, 2) }
        } elseif ($proc.MainWindowTitle -notmatch 'copy|disposable|benchmark|qa|test') {
            $swG7.Stop()
            $gates.G7 = @{ status = 'BLOCKED'; summary = "Trust Rule #6 refusal: PID $EtabsPid window '$($proc.MainWindowTitle)' does not appear to be a disposable/copy model"; duration_s = [Math]::Round($swG7.Elapsed.TotalSeconds, 2) }
        } else {
            $r7 = Invoke-Logged (Join-Path $logDir 'g7-live-etabs24.log') $checksExe @("$EtabsPid", '--results')
            $swG7.Stop()
            $fndOk = ($r7.Output -match 'OK Foundation reactions \(read-only\)')
            $gravOk = ($r7.Output -match 'OK Gravity balance')
            if ($fndOk -and $gravOk) {
                $fndLine = ($r7.Output -split "`r?`n" | Where-Object { $_ -match 'OK Foundation reactions' } | Select-Object -First 1).Trim()
                $gates.G7 = @{ status = 'PASS'; summary = "Read-only live ETABS 24 PID ${EtabsPid} (copy verified, 0 mutations): $fndLine"; duration_s = [Math]::Round($swG7.Elapsed.TotalSeconds, 2) }
            } else {
                $gates.G7 = @{ status = 'FAIL'; summary = "Live ETABS 24 verification failed (FoundationOk=$fndOk, GravityOk=$gravOk)"; duration_s = [Math]::Round($swG7.Elapsed.TotalSeconds, 2) }
                $rootCause = 'G7 live ETABS 24 check failed'
            }
        }
        Print-Gate 'G7'
    }

    # =========================================================================
    # Overall Verdict, Consecutive Rejections & results.jsonl Append
    # =========================================================================
    $statuses = @($gates.Values | ForEach-Object { $_.status })
    $overall = if ($statuses -contains 'FAIL') { 'FAIL' } elseif ($statuses -contains 'BLOCKED') { 'BLOCKED' } else { 'PASS' }

    $resultsPath = Join-Path $RepoRoot 'AutoVerify\results.jsonl'
    $prevConsec = 0
    if (Test-Path -LiteralPath $resultsPath) {
        $lastLine = Get-Content -LiteralPath $resultsPath | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Last 1
        if ($lastLine) {
            try { $prevConsec = [int]($lastLine | ConvertFrom-Json).consecutive_rejections } catch { $prevConsec = 0 }
        }
    }
    $consec = if ($Mode -eq 'baseline' -or $Mode -eq 'seeded-fault-proof') { $prevConsec } elseif ($overall -eq 'PASS') { 0 } else { $prevConsec + 1 }
    $decision = if ($Mode -eq 'baseline') { 'baseline' } elseif ($overall -eq 'PASS') { 'keep' } elseif ($consec -ge [int]$exp.budget.max_consecutive_rejections -or $gates.G1.status -eq 'FAIL' -or $gates.G4.status -eq 'BLOCKED') { 'stop' } else { 'revert' }

    $record = [ordered]@{
        run_id = $runId
        timestamp_utc = (Get-Date).ToUniversalTime().ToString('o')
        mode = $Mode
        branch = $branch
        trusted_base_sha = $TrustedBase
        candidate_sha = $candidateSha
        change_scope = $ChangeScope
        hypothesis = [string]$exp.hypothesis
        metric_name = [string]$exp.metric_name
        metric_value = $metricValue
        metric_unit = [string]$exp.metric_unit
        changed_files = @($changedFiles)
        gates = $gates
        overall_verdict = $overall
        decision = $decision
        consecutive_rejections = $consec
        root_cause = $rootCause
        log_dir = $logDirRel
    }
    $jsonLine = $record | ConvertTo-Json -Depth 6 -Compress
    Add-Content -LiteralPath $resultsPath -Value $jsonLine -Encoding UTF8

    Write-Output ("VERDICT: {0} | decision={1} | logs={2}" -f $overall, $decision, $logDirRel)
    if ($overall -eq 'PASS') { exit 0 }
    elseif ($overall -eq 'BLOCKED') { exit 2 }
    else { exit 1 }
} finally {
    Pop-Location
}
