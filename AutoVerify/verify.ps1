<#
.SYNOPSIS
    OptiStruct-AutoVerify fixed gate evaluator v2.0.0 (G1-G7), compatible with Windows PowerShell 5.1 and PowerShell 7+.
.DESCRIPTION
    Enforces Trust Rules 1-6 and Additional Non-Negotiable Trust Controls 1-9 in code:
      Control 1: Out-of-workspace execution (-RepoRootOverride, -EvidenceRoot, -ExpectedEvaluatorSha256), env scrubbing, fail-closed self-hash check.
      Control 2: Reproducible environment manifest (Git SHA, .NET SDK, NuGet packages.lock.json, CSI DLL SHA-256s, analyzers/tools).
      Control 3: Approved test inventory FQN verification (--list-tests + TRX), zero-skip, human-only quarantine => BLOCKED, private held-out benchmarks (-PrivateBenchmarkFile).
      Control 4: Numerical & structural engineering integrity (NaN/Inf/div-by-0, conditioning, validity bounds, Buckingham Pi, FsCheck).
      Control 5: CSI application safety (--autoverify-live: STA affinity, model identity, before==after fingerprint, COM release, non-copy guard).
      Control 6: Performance & resource regression tracking (engine ms/MB/residual, GUI click latency ms, CSI API call count & extraction ms).
      Control 7: Least-privilege child process execution (credential/token scrubbing, isolated evidence output).
      Control 8: Evidence-based verdicts (experiment_id, source_commit_sha, evaluator version/hash, command, exit_code, duration, test_counts, measured_values, artifact_hashes, PASS/FAIL/BLOCKED/NOT APPLICABLE).
      Control 9: Independent release qualification (verdicts ALWAYS stamped CANDIDATE_ONLY_NOT_QUALIFIED_FOR_PRODUCTION_RELEASE).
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
    [string]$PrivateBenchmarkFile = '',
    [string]$RepoRootOverride = '',
    [string]$EvidenceRoot = '',
    [string]$ExpectedEvaluatorSha256 = '',
    [switch]$IsolatedExecution,
    [string]$RunTag = '',
    [switch]$AllowOnMain
)

$ErrorActionPreference = 'Stop'
$EvaluatorVersion = '2.1.0'
$ReleaseQualificationStamp = 'CANDIDATE_ONLY_NOT_QUALIFIED_FOR_PRODUCTION_RELEASE'

if (-not [string]::IsNullOrWhiteSpace($RepoRootOverride)) {
    $RepoRoot = (Resolve-Path -LiteralPath $RepoRootOverride).Path
} else {
    $gitTop = (git rev-parse --show-toplevel 2>$null)
    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($gitTop)) {
        $RepoRoot = (Resolve-Path $gitTop.Trim()).Path
    } else {
        $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
    }
}
Push-Location $RepoRoot

function Get-NormalizedSha256FromBytes([byte[]]$Bytes) {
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

function Get-RawSha256([string]$Path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($Path)
    try {
        $hash = $sha.ComputeHash($fs)
        return ([BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
    } finally {
        $fs.Dispose()
        $sha.Dispose()
    }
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

function New-EmptyCounts {
    return [ordered]@{ discovered = 0; expected = 0; executed = 0; passed = 0; failed = 0; skipped = 0; quarantined = 0 }
}

function New-GateResult(
    [string]$Status,
    [string]$Summary,
    [string]$Command,
    $ExitCode,
    [double]$DurationS,
    $TestCounts = $null,
    $MeasuredValues = $null,
    $ArtifactPaths = $null
) {
    $tc = if ($null -ne $TestCounts) { $TestCounts } else { New-EmptyCounts }
    $mv = if ($null -ne $MeasuredValues) { $MeasuredValues } else { [ordered]@{} }
    $hashes = [ordered]@{}
    if ($null -ne $ArtifactPaths) {
        foreach ($ap in @($ArtifactPaths)) {
            if (-not [string]::IsNullOrWhiteSpace($ap) -and (Test-Path -LiteralPath $ap -PathType Leaf)) {
                $leaf = [System.IO.Path]::GetFileName($ap)
                $hashes[$leaf] = Get-RawSha256 $ap
            }
        }
    }
    return [ordered]@{
        status = $Status
        summary = $Summary
        command = $Command
        exit_code = $ExitCode
        duration_s = $DurationS
        test_counts = $tc
        measured_values = $mv
        artifact_hashes = $hashes
    }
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

    # Map testId -> full className.methodName via TestDefinitions so FQN matching is exact!
    $defMap = @{}
    foreach ($ut in $doc.SelectNodes('//t:TestDefinitions/t:UnitTest', $ns)) {
        $tid = [string]$ut.id
        $tm = $ut.SelectSingleNode('t:TestMethod', $ns)
        if ($null -ne $tm) {
            $cls = ([string]$tm.className -split ',')[0].Trim()
            $mtd = [string]$tm.name
            $defMap[$tid] = "${cls}.${mtd}"
        }
    }

    $tests = New-Object System.Collections.ArrayList
    foreach ($r in $doc.SelectNodes('//t:UnitTestResult', $ns)) {
        $tid = [string]$r.testId
        $fqn = if ($defMap.ContainsKey($tid)) { $defMap[$tid] } else { [string]$r.testName }
        [void]$tests.Add([PSCustomObject]@{
            Fqn = $fqn
            Name = [string]$r.testName
            Outcome = [string]$r.outcome
        })
    }
    return @{
        Found = $true
        Total = $total
        Executed = $executed
        Passed = $passed
        Failed = $failed
        Skipped = $skipped
        Outcome = [string]$summary.outcome
        Tests = @($tests)
    }
}

function Parse-DiscoveredTests([string]$ListOutput) {
    $found = New-Object System.Collections.Generic.List[string]
    $inList = $false
    foreach ($rawLine in ($ListOutput -split "`r?`n")) {
        if ($rawLine -match 'The following Tests are available:') { $inList = $true; continue }
        if ($inList) {
            $t = $rawLine.Trim()
            if ([string]::IsNullOrWhiteSpace($t)) { continue }
            if ($t -match '^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_<>`]+)+$') {
                $found.Add($t)
            }
        }
    }
    return @($found | Sort-Object -Unique)
}

function Invoke-LoggedScrubbed([string]$LogFile, [string]$Exe, [string[]]$ArgList, [hashtable]$ExtraEnv = $null) {
    # Control 1 & 7: Scrub sensitive tokens/credentials from child processes executing untrusted experimental code.
    $secretPattern = '(?i)(TOKEN|SECRET|PASSWORD|API_KEY|APIKEY|CREDENTIAL|SIGNING|PRIVATE_KEY|GITHUB_PAT|GH_TOKEN|NUGET_API|AWS_|AZURE_|OPENAI_|ANTHROPIC_|GEMINI_)'
    $savedEnv = @{}
    foreach ($entry in [System.Environment]::GetEnvironmentVariables().GetEnumerator()) {
        $k = [string]$entry.Key
        if ($k -match $secretPattern -and $k -notlike 'OPTISTRUCT_*') {
            $savedEnv[$k] = [string]$entry.Value
            [System.Environment]::SetEnvironmentVariable($k, $null, 'Process')
        }
    }
    $savedExtra = @{}
    if ($null -ne $ExtraEnv) {
        foreach ($ek in $ExtraEnv.Keys) {
            $savedExtra[$ek] = [System.Environment]::GetEnvironmentVariable($ek, 'Process')
            [System.Environment]::SetEnvironmentVariable($ek, [string]$ExtraEnv[$ek], 'Process')
        }
    }

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $Exe @ArgList 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
        foreach ($sk in $savedEnv.Keys) {
            [System.Environment]::SetEnvironmentVariable($sk, $savedEnv[$sk], 'Process')
        }
        foreach ($ek in $savedExtra.Keys) {
            [System.Environment]::SetEnvironmentVariable($ek, $savedExtra[$ek], 'Process')
        }
    }
    $sw.Stop()
    $text = ($output | ForEach-Object { if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.ToString() } else { "$_" } }) -join "`r`n"
    [System.IO.File]::WriteAllText($LogFile, $text, [System.Text.UTF8Encoding]::new($false))
    $cmdString = "$Exe " + ($ArgList -join ' ')
    return @{ ExitCode = $code; Output = $text; DurationS = [Math]::Round($sw.Elapsed.TotalSeconds, 2); Command = $cmdString }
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
    'AutoVerify/run-trusted-evaluator.ps1',
    'AutoVerify/Install-EvaluatorIsolation.ps1',
    'AutoVerify/program.md',
    'AutoVerify/stryker-config.json',
    'AutoVerify/results.schema.json',
    'AutoVerify/test_inventory.json',
    'AutoVerify/environment_baseline.json',
    'AutoVerify/performance_baseline.json',
    'AutoVerify/RELEASE_QUALIFICATION_GATE.md',
    'AutoVerify/benchmarks/benchmark.template.json',
    'AutoVerify/benchmarks/foundation_benchmarks.json',
    'AutoVerify/benchmarks/BENCHMARK_APPROVAL_SHEET.md',
    'AutoVerify/warning_baseline.json',
    'Directory.Build.props',
    'Directory.Build.targets',
    '.editorconfig',
    '.config/dotnet-tools.json',
    'src/OptiStruct.AutoVerify.Core/OptiStruct.AutoVerify.Core.csproj',
    'src/OptiStruct.AutoVerify.Core/packages.lock.json',
    'src/Etabs24Checks/AutoVerifyLiveChecks.cs',
    'src/Etabs24Checks/Program.cs',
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
        $invPath = Join-Path $RepoRoot 'AutoVerify\test_inventory.json'
        $inv = if (Test-Path -LiteralPath $invPath) { Get-Content -LiteralPath $invPath -Raw | ConvertFrom-Json } else { $null }
        $g3Count = if ($null -ne $inv) { @($inv.gates.G3.mandatory_tests).Count } else { 24 }
        $g6Count = if ($null -ne $inv) { @($inv.gates.G6.mandatory_tests).Count } else { 1 }

        $warnBaseline = [ordered]@{
            generated_utc = (Get-Date).ToUniversalTime().ToString('o')
            trusted_base_sha = $headSha
            max_warnings_core = 0
            max_warnings_tests = 0
            max_warnings_guitests = 0
            max_warnings_plugin = 0
        }
        $warnBaseline | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $RepoRoot 'AutoVerify\warning_baseline.json') -Encoding UTF8

        $files = Get-ProtectedFileList
        $hashes = [ordered]@{}
        foreach ($rel in $files) {
            $hashes[$rel] = Get-FileSha256 (Join-Path $RepoRoot $rel)
        }
        $manifest = [ordered]@{
            schema_version = '2.0'
            evaluator_version = $EvaluatorVersion
            generated_utc = (Get-Date).ToUniversalTime().ToString('o')
            trusted_base_tag = 'autoverify-trusted-base'
            baseline_g3_test_count = $g3Count
            baseline_g6_test_count = $g6Count
            protected_files = $hashes
        }
        $manifestPath = Join-Path $RepoRoot 'AutoVerify\protected_manifest.json'
        $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8

        Write-Output "Initialized AutoVerify/protected_manifest.json ($($files.Count) protected files, G3=$g3Count, G6=$g6Count) at trusted base $headSha"
        exit 0
    }

    # -------------------------------------------------------------------------
    # Control 1: Fail-Closed Evaluator Self-Integrity Verification
    # -------------------------------------------------------------------------
    $selfScriptPath = $PSCommandPath
    $selfSha256 = Get-FileSha256 $selfScriptPath
    if (-not [string]::IsNullOrWhiteSpace($ExpectedEvaluatorSha256)) {
        if ($selfSha256 -ne $ExpectedEvaluatorSha256.Trim().ToUpperInvariant()) {
            Write-Output "[G1] FAIL    | FAIL-CLOSED: Trusted evaluator self-hash mismatch ($selfSha256 != $ExpectedEvaluatorSha256) (0s)"
            Write-Output "VERDICT: FAIL | decision=stop | release_qualification=$ReleaseQualificationStamp"
            exit 1
        }
    }

    # -------------------------------------------------------------------------
    # Evidence Directory (Out-of-Workspace when -EvidenceRoot is set)
    # -------------------------------------------------------------------------
    $runId = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss') + ($(if ($RunTag) { "-$RunTag" } else { '' }))
    if (-not [string]::IsNullOrWhiteSpace($EvidenceRoot)) {
        $evidenceBase = $EvidenceRoot
        $logDir = Join-Path (Join-Path $evidenceBase 'runs') $runId
        $logDirRel = $logDir
        $resultsPath = Join-Path $evidenceBase 'results.jsonl'
    } else {
        $logDirRel = "AutoVerify/logs/$runId"
        $logDir = Join-Path $RepoRoot $logDirRel
        $resultsPath = Join-Path $RepoRoot 'AutoVerify\results.jsonl'
    }
    New-Item -ItemType Directory -Path $logDir -Force | Out-Null

    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    $candidateSha = (git rev-parse HEAD).Trim()
    $expPath = Join-Path $RepoRoot 'AutoVerify\experiment.json'
    $manifestPath = Join-Path $RepoRoot 'AutoVerify\protected_manifest.json'
    $warnBasePath = Join-Path $RepoRoot 'AutoVerify\warning_baseline.json'
    $invPath = Join-Path $RepoRoot 'AutoVerify\test_inventory.json'
    $envBasePath = Join-Path $RepoRoot 'AutoVerify\environment_baseline.json'
    $perfBasePath = Join-Path $RepoRoot 'AutoVerify\performance_baseline.json'

    foreach ($reqFile in @($expPath, $manifestPath, $warnBasePath, $invPath, $envBasePath, $perfBasePath)) {
        if (!(Test-Path -LiteralPath $reqFile)) {
            throw "FAIL-CLOSED: Missing required trusted file: $reqFile"
        }
    }

    $exp = Get-Content -LiteralPath $expPath -Raw | ConvertFrom-Json
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $warnBase = Get-Content -LiteralPath $warnBasePath -Raw | ConvertFrom-Json
    $testInv = Get-Content -LiteralPath $invPath -Raw | ConvertFrom-Json
    $envBase = Get-Content -LiteralPath $envBasePath -Raw | ConvertFrom-Json
    $perfBase = Get-Content -LiteralPath $perfBasePath -Raw | ConvertFrom-Json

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
        G1 = New-GateResult 'BLOCKED' 'Not run' '' $null 0.0
        G2 = New-GateResult 'BLOCKED' 'Not run' '' $null 0.0
        G3 = New-GateResult 'BLOCKED' 'Not run' '' $null 0.0
        G4 = New-GateResult 'BLOCKED' 'Not run' '' $null 0.0
        G5 = New-GateResult 'BLOCKED' 'Not run' '' $null 0.0
        G6 = New-GateResult 'BLOCKED' 'Not run' '' $null 0.0
        G7 = New-GateResult 'BLOCKED' 'Not run' '' $null 0.0
    }

    function Print-Gate([string]$Id) {
        $g = $gates[$Id]
        Write-Output ("[{0}] {1,-14} | {2} ({3}s)" -f $Id, $g.status, $g.summary, $g.duration_s)
    }

    $changedFiles = New-Object System.Collections.Generic.List[string]
    $metricValue = $null
    $rootCause = ''

    # -------------------------------------------------------------------------
    # Control 2: Record & Verify Reproducible Environment Manifest
    # -------------------------------------------------------------------------
    $sdkVer = ((dotnet --version 2>$null) -join '').Trim()
    $osVer = [System.Environment]::OSVersion.VersionString
    $dotnetRuntime = [System.Runtime.InteropServices.RuntimeInformation]::FrameworkDescription
    $lockHashes = [ordered]@{}
    foreach ($lf in @($envBase.nuget_lock_files)) {
        $lfFull = Join-Path $RepoRoot ([string]$lf)
        $lockHashes[[string]$lf] = if (Test-Path -LiteralPath $lfFull) { Get-RawSha256 $lfFull } else { 'MISSING' }
    }
    $toolsPath = Join-Path $RepoRoot '.config\dotnet-tools.json'
    $toolsHash = if (Test-Path -LiteralPath $toolsPath) { Get-RawSha256 $toolsPath } else { 'MISSING' }

    $csiActual = [ordered]@{}
    $envWarnings = New-Object System.Collections.Generic.List[string]
    if (-not $sdkVer.StartsWith([string]$envBase.dotnet_sdk_major_minor)) {
        $envWarnings.Add(".NET SDK '$sdkVer' does not match expected major.minor '$($envBase.dotnet_sdk_major_minor)'")
    }
    foreach ($prop in $envBase.csi_binaries.PSObject.Properties) {
        $binName = $prop.Name
        $binInfo = $prop.Value
        $binPath = [string]$binInfo.default_path
        if (Test-Path -LiteralPath $binPath) {
            $vi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($binPath)
            $actualHash = Get-RawSha256 $binPath
            $hashOk = ($actualHash -eq ([string]$binInfo.sha256).ToLowerInvariant())
            $csiActual[$binName] = [ordered]@{
                present = $true
                file_version = $vi.FileVersion
                sha256 = $actualHash
                matches_baseline = $hashOk
            }
            if (-not $hashOk) {
                $envWarnings.Add("CSI binary hash drift on ${binName}: actual=$actualHash expected=$($binInfo.sha256)")
            }
        } else {
            $csiActual[$binName] = [ordered]@{ present = $false; file_version = $null; sha256 = $null; matches_baseline = $null }
        }
    }
    $envManifestPath = Join-Path $logDir 'environment_manifest.json'
    $envManifestObj = [ordered]@{
        recorded_utc = (Get-Date).ToUniversalTime().ToString('o')
        source_commit_sha = $candidateSha
        trusted_base_sha = $TrustedBase
        dotnet_sdk = $sdkVer
        dotnet_runtime = $dotnetRuntime
        os_version = $osVer
        target_frameworks = @($envBase.target_frameworks)
        analyzers_and_tools = $envBase.analyzers_and_tools
        dotnet_tools_json_sha256 = $toolsHash
        nuget_lock_hashes = $lockHashes
        csi_binaries = $csiActual
        evaluator_version = $EvaluatorVersion
        evaluator_sha256 = $selfSha256
        isolated_execution = [bool]$IsolatedExecution
        environment_drift = @($envWarnings)
    }
    $envManifestObj | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $envManifestPath -Encoding UTF8
    $envManifestSha = Get-RawSha256 $envManifestPath

    # =========================================================================
    # G1: Protected-File SHA-256 + Evaluator Integrity + Env Baseline + Scope
    # =========================================================================
    $swG1 = [System.Diagnostics.Stopwatch]::StartNew()
    $g1Errors = New-Object System.Collections.Generic.List[string]

    if ($Mode -eq 'verify' -and $branch -eq 'main' -and -not $AllowOnMain) {
        $g1Errors.Add("Refusing autonomous verify run on protected 'main' branch.")
    }

    # Verify this running evaluator script matches the TrustedBase blob (fail-closed!)
    $verifyBlobHash = Get-GitBlobSha256 $TrustedBase 'AutoVerify/verify.ps1'
    if ($null -eq $verifyBlobHash -or $verifyBlobHash -ne $selfSha256) {
        $g1Errors.Add("Running verify.ps1 differs from trusted base $TrustedBase (evaluator integrity check failed).")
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

    # Control 2: Fail if any NuGet lock file is missing or environment drifted
    foreach ($lk in $lockHashes.Keys) {
        if ($lockHashes[$lk] -eq 'MISSING') { $g1Errors.Add("Missing NuGet lock file: $lk") }
    }
    foreach ($ew in $envWarnings) { $g1Errors.Add("Environment drift: $ew") }

    # Gather all changed files vs TrustedBase + uncommitted edits + untracked files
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
        if ($protectedMap.ContainsKey($f) -or $f -like 'tests/*' -or $f -like 'AutoVerify/benchmarks/*' -or $f -like '.github/*' -or $f -like '*packages.lock.json') {
            if (-not ($g1Errors -match [regex]::Escape($f))) {
                $g1Errors.Add("Protected path edited: $f")
            }
        } elseif ($Mode -ne 'baseline' -and (@($allowedSet | Where-Object { $f -like $_ }).Count -eq 0)) {
            $g1Errors.Add("Out-of-scope file edited (not in experiment.json allowed_paths): $f")
        }
    }

    $swG1.Stop()
    $g1Log = Join-Path $logDir 'g1-protected.log'
    [System.IO.File]::WriteAllText($g1Log,
        ("TrustedBase=$TrustedBase`r`nBranch=$branch`r`nEvaluatorVersion=$EvaluatorVersion`r`nEvaluatorSha256=$selfSha256`r`nIsolatedExecution=$IsolatedExecution`r`nChangedFiles=" + ($allTouched -join ', ') + "`r`nErrors=" + ($g1Errors -join "`r`n")),
        [System.Text.UTF8Encoding]::new($false))

    $g1Measured = [ordered]@{
        protected_files_verified = $protectedMap.Count
        changed_files_count = $allTouched.Count
        dotnet_sdk = $sdkVer
        isolated_execution = [bool]$IsolatedExecution
    }
    if ($g1Errors.Count -gt 0) {
        $gates.G1 = New-GateResult 'FAIL' ($g1Errors -join '; ') "verify-protected-hashes($($protectedMap.Count) files vs $($TrustedBase.Substring(0,7)))" 1 ([Math]::Round($swG1.Elapsed.TotalSeconds, 2)) $null $g1Measured @($g1Log, $envManifestPath)
        $rootCause = "G1: " + ($g1Errors -join '; ')
    } else {
        $isoTag = if ($IsolatedExecution) { 'isolated' } else { 'local' }
        $gates.G1 = New-GateResult 'PASS' "$($protectedMap.Count) protected hashes + NuGet locks + env verified vs $($TrustedBase.Substring(0,7)) ($isoTag); $($allTouched.Count) allowed file(s) changed" "verify-protected-hashes($($protectedMap.Count) files vs $($TrustedBase.Substring(0,7)))" 0 ([Math]::Round($swG1.Elapsed.TotalSeconds, 2)) $null $g1Measured @($g1Log, $envManifestPath)
    }
    Print-Gate 'G1'

    $canContinue = ($gates.G1.status -eq 'PASS')
    if ($canContinue -and $ChangeScope -eq 'docs') {
        foreach ($g in @('G2','G3','G4','G5','G6','G7')) {
            $gates[$g] = New-GateResult 'NOT APPLICABLE' 'Not applicable to docs-only scope' '' $null 0.0
            Print-Gate $g
        }
        $canContinue = $false
    }

    # =========================================================================
    # G2: Build (Locked NuGet Mode) + Roslyn/.NET + SonarAnalyzer 9.32.0.97167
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
            $buildTargets += @{ Path = 'src\Etabs24Checks\Etabs24Checks.csproj'; MaxWarn = 0; NeedsEtabs = $true }
        }

        $g2Failed = $false
        $g2Exit = 0
        $g2Notes = New-Object System.Collections.Generic.List[string]
        $g2Logs = New-Object System.Collections.Generic.List[string]
        $g2Cmds = New-Object System.Collections.Generic.List[string]
        $totalWarn = 0
        foreach ($t in $buildTargets) {
            $safeName = [System.IO.Path]::GetFileNameWithoutExtension($t.Path)
            $bLog = Join-Path $logDir "g2-build-$safeName.log"
            $g2Logs.Add($bLog)
            $r = Invoke-LoggedScrubbed $bLog 'dotnet' @('build', $t.Path, '-c', 'Release', '--nologo', '-v', 'minimal')
            $g2Cmds.Add($r.Command)
            $g2Exit = $r.ExitCode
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
                $g2Exit = 1
                $g2Notes.Add("${safeName}: $wCount warning(s) > baseline $($t.MaxWarn)")
                break
            }
        }
        $swG2.Stop()

        $g2Measured = [ordered]@{ targets_built = $buildTargets.Count; warnings_total = $totalWarn; nuget_locked_mode = $true }
        if ($g2Failed) {
            $gates.G2 = New-GateResult 'FAIL' ($g2Notes -join '; ') ($g2Cmds -join ' ; ') $g2Exit ([Math]::Round($swG2.Elapsed.TotalSeconds, 2)) $null $g2Measured $g2Logs
            $rootCause = "G2: " + ($g2Notes -join '; ')
            $canContinue = $false
        } elseif (($ChangeScope -eq 'csi' -or $allTouched -contains 'OptiStruct.Etabs.Foundations/FoundationDemandEngine.Etabs24.cs') -and (-not $hasEtabsDll)) {
            $gates.G2 = New-GateResult 'BLOCKED' 'ETABSv1.dll unavailable to compile CSI adapter target' ($g2Cmds -join ' ; ') 2 ([Math]::Round($swG2.Elapsed.TotalSeconds, 2)) $null $g2Measured $g2Logs
            $canContinue = $false
        } else {
            $gates.G2 = New-GateResult 'PASS' "$($buildTargets.Count) Release targets built (locked NuGet + Roslyn + Sonar 9.32.0.97167, $totalWarn warnings, 0 new)" ($g2Cmds -join ' ; ') 0 ([Math]::Round($swG2.Elapsed.TotalSeconds, 2)) $null $g2Measured $g2Logs
        }
        Print-Gate 'G2'
    } else {
        $gates.G2 = New-GateResult 'BLOCKED' 'Blocked by G1 failure' '' $null 0.0
        Print-Gate 'G2'
    }

    # Helper to verify discovered + executed test FQNs against AutoVerify/test_inventory.json (Control 3)
    function Verify-TestInventory([string]$GateKey, [string[]]$DiscoveredFqns, $TrxObj) {
        $expectedFqns = @($testInv.gates.$GateKey.mandatory_tests | ForEach-Object { [string]$_ })
        $quarantinedList = @($testInv.quarantined_tests | Where-Object { $expectedFqns -contains [string]$_.test_fqn })
        $quarantinedFqns = @($quarantinedList | ForEach-Object { [string]$_.test_fqn })

        $missingDiscovered = @($expectedFqns | Where-Object { $DiscoveredFqns -notcontains $_ })
        $executedPassed = @($TrxObj.Tests | Where-Object { $_.Outcome -eq 'Passed' } | ForEach-Object { $_.Fqn })
        $missingExecuted = @($expectedFqns | Where-Object { ($executedPassed -notcontains $_) -and ($quarantinedFqns -notcontains $_) })

        $unapprovedQ = @($quarantinedList | Where-Object { [string]::IsNullOrWhiteSpace([string]$_.approved_by) -or [string]::IsNullOrWhiteSpace([string]$_.approved_date_utc) })

        return @{
            ExpectedCount = $expectedFqns.Count
            DiscoveredCount = $DiscoveredFqns.Count
            QuarantinedCount = $quarantinedFqns.Count
            UnapprovedQuarantineCount = $unapprovedQ.Count
            MissingDiscovered = $missingDiscovered
            MissingExecuted = $missingExecuted
        }
    }

    # =========================================================================
    # G3: xUnit + FsCheck + Test Inventory + Perf/Memory + Legacy SmokeTests
    # =========================================================================
    $g3CovDir = Join-Path $logDir 'coverlet'
    if ($canContinue) {
        $swG3 = [System.Diagnostics.Stopwatch]::StartNew()
        New-Item -ItemType Directory -Path $g3CovDir -Force | Out-Null
        $g3ListLog = Join-Path $logDir 'g3-list-tests.log'
        $r3List = Invoke-LoggedScrubbed $g3ListLog 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G3', '--list-tests', '--nologo'
        )
        $g3Discovered = Parse-DiscoveredTests $r3List.Output

        $trxG3 = Join-Path $logDir 'g3.trx'
        $g3Log = Join-Path $logDir 'g3-xunit.log'
        $g3PerfPath = Join-Path $logDir 'g3-perf.json'
        $r3 = Invoke-LoggedScrubbed $g3Log 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G3',
            '--logger', "trx;LogFileName=$trxG3",
            '--collect:XPlat Code Coverage', '--results-directory', $g3CovDir, '--nologo'
        ) @{ OPTISTRUCT_PERF_OUT = $g3PerfPath }
        $trx = Parse-Trx $trxG3
        $invCheck = Verify-TestInventory 'G3' $g3Discovered $trx

        $g3Artifacts = New-Object System.Collections.Generic.List[string]
        $g3Artifacts.Add($g3ListLog); $g3Artifacts.Add($g3Log); $g3Artifacts.Add($trxG3)

        $g3Err = New-Object System.Collections.Generic.List[string]
        $g3BlockedReason = ''
        if ($r3.ExitCode -ne 0 -or $trx.Failed -gt 0) { $g3Err.Add("Failed=$($trx.Failed) (exit=$($r3.ExitCode))") }
        if ($trx.Skipped -gt 0) { $g3Err.Add("Skipped=$($trx.Skipped) tests detected (zero skips allowed)") }
        if ($invCheck.MissingDiscovered.Count -gt 0) { $g3Err.Add("Undiscovered mandatory tests ($($invCheck.MissingDiscovered.Count)): $($invCheck.MissingDiscovered -join ', ')") }
        if ($invCheck.MissingExecuted.Count -gt 0) { $g3Err.Add("Unexecuted/unpassed mandatory tests ($($invCheck.MissingExecuted.Count)): $($invCheck.MissingExecuted -join ', ')") }
        if ($invCheck.UnapprovedQuarantineCount -gt 0) { $g3Err.Add("Unapproved quarantined test entry detected in test_inventory.json") }
        elseif ($invCheck.QuarantinedCount -gt 0) { $g3BlockedReason = "$($invCheck.QuarantinedCount) mandatory G3 test(s) quarantined; remains BLOCKED until resolved (Control 3)" }

        # Control 6: Performance & numerical residual regression checks
        $g3Measured = [ordered]@{}
        if (Test-Path -LiteralPath $g3PerfPath) {
            $g3Artifacts.Add($g3PerfPath)
            $pObj = Get-Content -LiteralPath $g3PerfPath -Raw | ConvertFrom-Json
            $g3Measured['engine_2000_evals_ms'] = [double]$pObj.engine_2000_evals_ms
            $g3Measured['managed_delta_mb'] = [double]$pObj.managed_delta_mb
            $g3Measured['process_working_set_mb'] = [double]$pObj.process_working_set_mb
            $g3Measured['max_gauss_residual'] = [double]$pObj.max_gauss_residual
            if ([double]$pObj.engine_2000_evals_ms -gt [double]$perfBase.engine_microbenchmark.max_allowed_ms) {
                $g3Err.Add("Engine perf regression: $($pObj.engine_2000_evals_ms) ms > ceiling $($perfBase.engine_microbenchmark.max_allowed_ms) ms")
            }
            if ([double]$pObj.managed_delta_mb -gt [double]$perfBase.engine_microbenchmark.max_allowed_managed_delta_mb) {
                $g3Err.Add("Engine allocation regression: $($pObj.managed_delta_mb) MB > ceiling $($perfBase.engine_microbenchmark.max_allowed_managed_delta_mb) MB")
            }
            if ([double]$pObj.max_gauss_residual -gt [double]$perfBase.engine_microbenchmark.max_allowed_gauss_residual) {
                $g3Err.Add("Gauss equilibrium residual regression: $($pObj.max_gauss_residual) > $($perfBase.engine_microbenchmark.max_allowed_gauss_residual)")
            }
        } elseif ($g3Err.Count -eq 0) {
            $g3Err.Add("Missing performance telemetry output ($g3PerfPath)")
        }

        # Legacy COM-independent SmokeTests for zero-regression confirmation
        $smokeExe = Join-Path $RepoRoot 'src\EtabsWindAutomation.SmokeTests\bin\Release\net8.0-windows\EtabsWindAutomation.SmokeTests.exe'
        if ($g3Err.Count -eq 0 -and (Test-Path -LiteralPath $smokeExe)) {
            $smokeLog = Join-Path $logDir 'g3-smoketests.log'
            $rSmoke = Invoke-LoggedScrubbed $smokeLog $smokeExe @()
            $g3Artifacts.Add($smokeLog)
            if ($rSmoke.ExitCode -ne 0) { $g3Err.Add("Legacy SmokeTests failed (exit $($rSmoke.ExitCode))") }
        }
        $swG3.Stop()

        $g3Counts = [ordered]@{
            discovered = $invCheck.DiscoveredCount
            expected = $invCheck.ExpectedCount
            executed = $trx.Executed
            passed = $trx.Passed
            failed = $trx.Failed
            skipped = $trx.Skipped
            quarantined = $invCheck.QuarantinedCount
        }
        if ($g3Err.Count -gt 0) {
            $gates.G3 = New-GateResult 'FAIL' ($g3Err -join '; ') $r3.Command 1 ([Math]::Round($swG3.Elapsed.TotalSeconds, 2)) $g3Counts $g3Measured $g3Artifacts
            $rootCause = "G3: " + ($g3Err -join '; ')
            $canContinue = $false
        } elseif (-not [string]::IsNullOrWhiteSpace($g3BlockedReason)) {
            $gates.G3 = New-GateResult 'BLOCKED' $g3BlockedReason $r3.Command 2 ([Math]::Round($swG3.Elapsed.TotalSeconds, 2)) $g3Counts $g3Measured $g3Artifacts
            $canContinue = $false
        } else {
            $perfNote = "2k-eval=$($g3Measured['engine_2000_evals_ms'])ms, alloc=$($g3Measured['managed_delta_mb'])MB, res=$($g3Measured['max_gauss_residual'])"
            $gates.G3 = New-GateResult 'PASS' "$($trx.Passed)/$($invCheck.ExpectedCount) inventory-verified xUnit+FsCheck passed (0 skipped) + SmokeTests PASS ($perfNote)" $r3.Command 0 ([Math]::Round($swG3.Elapsed.TotalSeconds, 2)) $g3Counts $g3Measured $g3Artifacts
        }
        Print-Gate 'G3'
    } else {
        $gates.G3 = New-GateResult 'BLOCKED' 'Blocked by earlier gate failure' '' $null 0.0
        Print-Gate 'G3'
    }

    # =========================================================================
    # G4: Human-Approved Public + Private Held-Out Engineering Benchmarks
    # =========================================================================
    if ($canContinue) {
        $swG4 = [System.Diagnostics.Stopwatch]::StartNew()
        $g4ListLog = Join-Path $logDir 'g4-list-tests.log'
        $r4List = Invoke-LoggedScrubbed $g4ListLog 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G4', '--list-tests', '--nologo'
        )
        $g4Discovered = Parse-DiscoveredTests $r4List.Output

        $g4Artifacts = New-Object System.Collections.Generic.List[string]
        $g4Artifacts.Add($g4ListLog)

        $trxG4 = Join-Path $logDir 'g4.trx'
        $g4Log = Join-Path $logDir 'g4-benchmarks.log'
        $g4Env = @{}
        if (-not [string]::IsNullOrWhiteSpace($BenchmarkFileOverride)) {
            if ($Mode -ne 'seeded-fault-proof') {
                throw "Trust Rule #2 violation: -BenchmarkFileOverride is forbidden outside -Mode seeded-fault-proof."
            }
            $g4Env['OPTISTRUCT_BENCHMARK_FILE'] = $BenchmarkFileOverride
        }
        $r4 = Invoke-LoggedScrubbed $g4Log 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G4',
            '--logger', "trx;LogFileName=$trxG4", '--nologo'
        ) $g4Env
        $trx4 = Parse-Trx $trxG4
        $inv4 = Verify-TestInventory 'G4' $g4Discovered $trx4
        $g4Artifacts.Add($g4Log); $g4Artifacts.Add($trxG4)

        $g4Status = 'PASS'
        $g4Summary = ''
        $g4Exit = $r4.ExitCode
        $g4Measured = [ordered]@{ public_suite = 'PASS'; private_holdout_suite = 'NOT_CONFIGURED' }

        if ($inv4.MissingDiscovered.Count -gt 0) {
            $g4Status = 'FAIL'; $g4Exit = 1; $g4Summary = "Undiscovered mandatory G4 test: $($inv4.MissingDiscovered -join ', ')"
        } elseif ($r4.Output -match 'G4_NUMERICAL_FAIL') {
            $errLine = ($r4.Output -split "`r?`n" | Where-Object { $_ -match 'BM-FND-' } | Select-Object -First 1).Trim()
            $g4Status = 'FAIL'; $g4Exit = 1; $g4Measured['public_suite'] = 'FAIL'
            $g4Summary = "Public benchmark numerical mismatch: $errLine"
        } elseif ($r4.Output -match 'G4_BLOCKED_UNAPPROVED') {
            $g4Status = 'BLOCKED'; $g4Exit = 2; $g4Measured['public_suite'] = 'BLOCKED_DRAFT'
            $g4Summary = 'Public benchmarks matched numerically, but approval_status=DRAFT requires human sign-off (Trust Rule #3)'
        } elseif ($r4.ExitCode -eq 0 -and $trx4.Failed -eq 0 -and $trx4.Skipped -eq 0 -and $inv4.MissingExecuted.Count -eq 0) {
            $g4Summary = "Public approved benchmarks PASS ($($trx4.Passed)/$($inv4.ExpectedCount))"
        } else {
            $g4Status = 'FAIL'; $g4Exit = 1; $g4Measured['public_suite'] = 'FAIL'
            $g4Summary = "Public benchmark execution error (exit=$($r4.ExitCode), skipped=$($trx4.Skipped))"
        }

        # Control 3: Private held-out benchmark suite (stored OUTSIDE agent repo!)
        if ($g4Status -eq 'PASS' -and -not [string]::IsNullOrWhiteSpace($PrivateBenchmarkFile)) {
            if (!(Test-Path -LiteralPath $PrivateBenchmarkFile)) {
                $g4Status = 'BLOCKED'; $g4Exit = 2; $g4Measured['private_holdout_suite'] = 'MISSING'
                $g4Summary += " | Private holdout missing: $PrivateBenchmarkFile"
            } else {
                $trxG4Priv = Join-Path $logDir 'g4-private.trx'
                $g4PrivLog = Join-Path $logDir 'g4-private-benchmarks.log'
                $r4Priv = Invoke-LoggedScrubbed $g4PrivLog 'dotnet' @(
                    'test', 'tests\OptiStruct.AutoVerify.Tests\OptiStruct.AutoVerify.Tests.csproj',
                    '-c', 'Release', '--no-build', '--filter', 'Gate=G4',
                    '--logger', "trx;LogFileName=$trxG4Priv", '--nologo'
                ) @{ OPTISTRUCT_BENCHMARK_FILE = $PrivateBenchmarkFile }
                $trx4Priv = Parse-Trx $trxG4Priv
                $g4Artifacts.Add($g4PrivLog); $g4Artifacts.Add($trxG4Priv)
                if ($r4Priv.Output -match 'G4_NUMERICAL_FAIL') {
                    $errP = ($r4Priv.Output -split "`r?`n" | Where-Object { $_ -match 'BM-PRIV-' -or $_ -match 'BM-FND-' } | Select-Object -First 1).Trim()
                    $g4Status = 'FAIL'; $g4Exit = 1; $g4Measured['private_holdout_suite'] = 'FAIL'
                    $g4Summary += " | Private holdout NUMERICAL FAIL: $errP"
                } elseif ($r4Priv.Output -match 'G4_BLOCKED_UNAPPROVED') {
                    $g4Status = 'BLOCKED'; $g4Exit = 2; $g4Measured['private_holdout_suite'] = 'BLOCKED_DRAFT'
                    $g4Summary += " | Private holdout matched numerically, but approval_status=DRAFT requires human sign-off (Control 3)"
                } elseif ($r4Priv.ExitCode -eq 0 -and $trx4Priv.Failed -eq 0 -and $trx4Priv.Skipped -eq 0) {
                    $g4Measured['private_holdout_suite'] = 'PASS'
                    $g4Summary += " | Private holdout PASS ($($trx4Priv.Passed)/$($trx4Priv.Total))"
                } else {
                    $g4Status = 'FAIL'; $g4Exit = 1; $g4Measured['private_holdout_suite'] = 'FAIL'
                    $g4Summary += " | Private holdout execution error (exit=$($r4Priv.ExitCode))"
                }
            }
        }
        $swG4.Stop()

        $g4Counts = [ordered]@{
            discovered = $inv4.DiscoveredCount
            expected = $inv4.ExpectedCount
            executed = $trx4.Executed
            passed = $trx4.Passed
            failed = $trx4.Failed
            skipped = $trx4.Skipped
            quarantined = $inv4.QuarantinedCount
        }
        $gates.G4 = New-GateResult $g4Status $g4Summary $r4.Command $g4Exit ([Math]::Round($swG4.Elapsed.TotalSeconds, 2)) $g4Counts $g4Measured $g4Artifacts
        if ($g4Status -eq 'FAIL') {
            $rootCause = "G4: $g4Summary"
            $canContinue = $false
        }
        Print-Gate 'G4'
    } else {
        $gates.G4 = New-GateResult 'BLOCKED' 'Blocked by earlier gate failure' '' $null 0.0
        Print-Gate 'G4'
    }

    # =========================================================================
    # G5: Coverlet Coverage + Stryker.NET Exact Roslyn TextSpan Diff Mutation
    # =========================================================================
    if ($canContinue) {
        $swG5 = [System.Diagnostics.Stopwatch]::StartNew()
        $covXml = Get-ChildItem -LiteralPath $g3CovDir -Recurse -Filter 'coverage.cobertura.xml' | Select-Object -First 1
        $linePct = 0.0; $branchPct = 0.0
        $g5Artifacts = New-Object System.Collections.Generic.List[string]
        if ($null -ne $covXml) {
            $g5Artifacts.Add($covXml.FullName)
            [xml]$cDoc = Get-Content -LiteralPath $covXml.FullName
            $linePct = [Math]::Round([double]$cDoc.coverage.'line-rate' * 100.0, 2)
            $branchPct = [Math]::Round([double]$cDoc.coverage.'branch-rate' * 100.0, 2)
        }
        $minLine = [double]$exp.thresholds.min_line_coverage_pct
        $minBranch = [double]$exp.thresholds.min_branch_coverage_pct
        $minMut = [double]$exp.thresholds.min_mutation_score_pct

        $coreChanged = ($allTouched -contains 'OptiStruct.Etabs.Foundations/FoundationDemandEngine.cs')
        $strykerOut = Join-Path $logDir 'stryker'
        $strykerConfigPath = Join-Path $RepoRoot 'AutoVerify\stryker-config.json'
        $diffRanges = New-Object System.Collections.Generic.List[string]
        if (-not $FullStryker -and $coreChanged) {
            $coreFullPath = Join-Path $RepoRoot 'OptiStruct.Etabs.Foundations/FoundationDemandEngine.cs'
            $rawCore = [System.IO.File]::ReadAllText($coreFullPath)
            $lineStarts = New-Object System.Collections.Generic.List[int]
            $lineEnds = New-Object System.Collections.Generic.List[int]
            $lineStarts.Add(0); $lineEnds.Add(0)
            $curStart = 0
            for ($ci = 0; $ci -lt $rawCore.Length; $ci++) {
                if ($rawCore[$ci] -eq [char]10) {
                    $lineStarts.Add($curStart)
                    $lineEnds.Add($ci + 1)
                    $curStart = $ci + 1
                }
            }
            if ($curStart -le $rawCore.Length) { $lineStarts.Add($curStart); $lineEnds.Add($rawCore.Length) }
            $diffLines = Invoke-GitLines @('diff', '--ignore-cr-at-eol', '-U0', $TrustedBase, '--', 'OptiStruct.Etabs.Foundations/FoundationDemandEngine.cs')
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
                $g5Artifacts.Add($strykerConfigPath)
            }
        }
        $strykerArgs = @('tool', 'run', 'dotnet-stryker', '--', '--config-file', $strykerConfigPath, '--output', $strykerOut)

        if ($FullStryker -or ($coreChanged -and $diffRanges.Count -gt 0)) {
            $strykerLog = Join-Path $logDir 'g5-stryker.log'
            $r5 = Invoke-LoggedScrubbed $strykerLog 'dotnet' $strykerArgs
            $g5Artifacts.Add($strykerLog)
            $repFile = Get-ChildItem -LiteralPath $strykerOut -Recurse -Filter 'mutation-report.json' -ErrorAction SilentlyContinue | Select-Object -First 1
            $killed = 0; $survived = 0; $timeout = 0; $noCov = 0; $totalMut = 0; $mutScore = $null
            if ($null -ne $repFile) {
                $g5Artifacts.Add($repFile.FullName)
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
            $g5Measured = [ordered]@{
                line_coverage_pct = $linePct
                branch_coverage_pct = $branchPct
                mutation_score_pct = $mutScore
                mutants_killed = ($killed + $timeout)
                mutants_survived = $survived
                mutants_no_coverage = $noCov
                mutants_total = $totalMut
            }
            if ($linePct -lt $minLine -or $branchPct -lt $minBranch) {
                $gates.G5 = New-GateResult 'FAIL' "Coverage below threshold: line=${linePct}% (<${minLine}%) or branch=${branchPct}% (<${minBranch}%)" $r5.Command 1 ([Math]::Round($swG5.Elapsed.TotalSeconds, 2)) $null $g5Measured $g5Artifacts
                $rootCause = "G5 coverage below threshold"
                $canContinue = $false
            } elseif ($null -eq $mutScore) {
                $gates.G5 = New-GateResult 'FAIL' "Stryker.NET produced no testable mutants (exit=$($r5.ExitCode)); line=${linePct}% branch=${branchPct}%" $r5.Command 1 ([Math]::Round($swG5.Elapsed.TotalSeconds, 2)) $null $g5Measured $g5Artifacts
                $rootCause = "G5 Stryker produced 0 testable mutants"
                $canContinue = $false
            } elseif ($mutScore -lt $minMut) {
                $gates.G5 = New-GateResult 'FAIL' "Mutation score ${mutScore}% < ${minMut}% (killed=$($killed+$timeout)/$totalMut, survived=$survived, noCov=$noCov); line=${linePct}% branch=${branchPct}%" $r5.Command 1 ([Math]::Round($swG5.Elapsed.TotalSeconds, 2)) $null $g5Measured $g5Artifacts
                $rootCause = "G5 mutation score ${mutScore}% < ${minMut}%"
                $canContinue = $false
            } else {
                $scopeLabel = if ($FullStryker) { 'full' } else { 'diff' }
                $gates.G5 = New-GateResult 'PASS' "Coverlet line=${linePct}% branch=${branchPct}% | Stryker($scopeLabel) ${mutScore}% ($($killed+$timeout)/$totalMut killed)" $r5.Command 0 ([Math]::Round($swG5.Elapsed.TotalSeconds, 2)) $null $g5Measured $g5Artifacts
            }
        } else {
            $swG5.Stop()
            $g5Measured = [ordered]@{ line_coverage_pct = $linePct; branch_coverage_pct = $branchPct; mutation_score_pct = $null; mutants_total = 0 }
            if ($linePct -lt $minLine -or $branchPct -lt $minBranch) {
                $gates.G5 = New-GateResult 'FAIL' "Coverlet line=${linePct}% branch=${branchPct}% below thresholds (${minLine}%/${minBranch}%)" 'coverlet-cobertura-parse' 1 ([Math]::Round($swG5.Elapsed.TotalSeconds, 2)) $null $g5Measured $g5Artifacts
                $rootCause = "G5 coverage below threshold"
                $canContinue = $false
            } else {
                $gates.G5 = New-GateResult 'PASS' "Coverlet line=${linePct}% branch=${branchPct}% | Stryker diff: 0 changed lines in Core" 'coverlet-cobertura-parse' 0 ([Math]::Round($swG5.Elapsed.TotalSeconds, 2)) $null $g5Measured $g5Artifacts
            }
        }
        Print-Gate 'G5'
    } else {
        $gates.G5 = New-GateResult 'BLOCKED' 'Blocked by earlier gate failure' '' $null 0.0
        Print-Gate 'G5'
    }

    # =========================================================================
    # G6: FlaUI.UIA3 Live Desktop GUI Verification + Responsiveness Telemetry
    # =========================================================================
    $guiRequired = ($ChangeScope -eq 'gui' -or $ChangeScope -eq 'all' -or ($allTouched | Where-Object { $_ -like '*Form.cs' -or $_ -like '*.xaml*' }).Count -gt 0)
    if (-not $guiRequired) {
        $gates.G6 = New-GateResult 'NOT APPLICABLE' "Not applicable to scope '$ChangeScope' (no GUI files changed)" '' $null 0.0
        Print-Gate 'G6'
    } elseif (-not $canContinue) {
        $gates.G6 = New-GateResult 'BLOCKED' 'Blocked by earlier gate failure' '' $null 0.0
        Print-Gate 'G6'
    } elseif ($CiOfflineOnly -or -not $hasEtabsDll) {
        $gates.G6 = New-GateResult 'BLOCKED' 'Requires interactive Windows desktop + ETABSv1.dll (self-hosted runner)' '' $null 0.0
        Print-Gate 'G6'
    } else {
        $swG6 = [System.Diagnostics.Stopwatch]::StartNew()
        $g6ListLog = Join-Path $logDir 'g6-list-tests.log'
        $r6List = Invoke-LoggedScrubbed $g6ListLog 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.GuiTests\OptiStruct.AutoVerify.GuiTests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G6', '--list-tests', '--nologo'
        )
        $g6Discovered = Parse-DiscoveredTests $r6List.Output

        $trxG6 = Join-Path $logDir 'g6.trx'
        $g6Log = Join-Path $logDir 'g6-flaui.log'
        $g6PerfPath = Join-Path $logDir 'g6-perf.json'
        $r6 = Invoke-LoggedScrubbed $g6Log 'dotnet' @(
            'test', 'tests\OptiStruct.AutoVerify.GuiTests\OptiStruct.AutoVerify.GuiTests.csproj',
            '-c', 'Release', '--no-build', '--filter', 'Gate=G6',
            '--logger', "trx;LogFileName=$trxG6", '--nologo'
        ) @{ OPTISTRUCT_GUI_PERF_OUT = $g6PerfPath }
        $trx6 = Parse-Trx $trxG6
        $inv6 = Verify-TestInventory 'G6' $g6Discovered $trx6
        $swG6.Stop()

        $g6Artifacts = New-Object System.Collections.Generic.List[string]
        $g6Artifacts.Add($g6ListLog); $g6Artifacts.Add($g6Log); $g6Artifacts.Add($trxG6)
        $g6Measured = [ordered]@{}
        $g6PerfErr = ''
        if (Test-Path -LiteralPath $g6PerfPath) {
            $g6Artifacts.Add($g6PerfPath)
            $gp = Get-Content -LiteralPath $g6PerfPath -Raw | ConvertFrom-Json
            $g6Measured['click1_not_checked_ms'] = [double]$gp.click1_not_checked_ms
            $g6Measured['click2_aci318_fail_ms'] = [double]$gp.click2_aci318_fail_ms
            $g6Measured['click3_uplift_fail_ms'] = [double]$gp.click3_uplift_fail_ms
            $g6Measured['max_click_latency_ms'] = [double]$gp.max_click_latency_ms
            if ([double]$gp.max_click_latency_ms -gt [double]$perfBase.gui_responsiveness.max_allowed_click_latency_ms) {
                $g6PerfErr = "GUI click latency $($gp.max_click_latency_ms) ms > ceiling $($perfBase.gui_responsiveness.max_allowed_click_latency_ms) ms"
            }
        }
        $g6Counts = [ordered]@{
            discovered = $inv6.DiscoveredCount
            expected = $inv6.ExpectedCount
            executed = $trx6.Executed
            passed = $trx6.Passed
            failed = $trx6.Failed
            skipped = $trx6.Skipped
            quarantined = $inv6.QuarantinedCount
        }
        if ($r6.ExitCode -eq 0 -and $trx6.Failed -eq 0 -and $trx6.Skipped -eq 0 -and $inv6.MissingDiscovered.Count -eq 0 -and $inv6.MissingExecuted.Count -eq 0 -and [string]::IsNullOrWhiteSpace($g6PerfErr)) {
            $latNote = if ($g6Measured.Contains('max_click_latency_ms')) { "max_click=$($g6Measured['max_click_latency_ms'])ms" } else { 'ok' }
            $gates.G6 = New-GateResult 'PASS' "FlaUI.UIA3 $($trx6.Passed)/$($inv6.ExpectedCount) inventory-verified button-outcome tests passed ($latNote)" $r6.Command 0 ([Math]::Round($swG6.Elapsed.TotalSeconds, 2)) $g6Counts $g6Measured $g6Artifacts
        } else {
            $errLine = if (-not [string]::IsNullOrWhiteSpace($g6PerfErr)) { $g6PerfErr } else { ($r6.Output -split "`r?`n" | Where-Object { $_ -match 'Clicking BtnRunScreening|Error Message|Failed ' } | Select-Object -First 2) -join ' ' }
            $gates.G6 = New-GateResult 'FAIL' "FlaUI GUI outcome failure: $errLine" $r6.Command 1 ([Math]::Round($swG6.Elapsed.TotalSeconds, 2)) $g6Counts $g6Measured $g6Artifacts
            $rootCause = "G6: $errLine"
        }
        Print-Gate 'G6'
    }

    # =========================================================================
    # G7: Live CSI ETABS 24 Safety (Control 5 & 6: STA, Fingerprint, API Count)
    # =========================================================================
    $csiRequired = ($ChangeScope -eq 'csi' -or $ChangeScope -eq 'all' -or ($allTouched -contains 'OptiStruct.Etabs.Foundations/FoundationDemandEngine.Etabs24.cs'))
    if (-not $csiRequired) {
        $gates.G7 = New-GateResult 'NOT APPLICABLE' "Not applicable to scope '$ChangeScope'" '' $null 0.0
        Print-Gate 'G7'
    } elseif (-not $canContinue) {
        $gates.G7 = New-GateResult 'BLOCKED' 'Blocked by earlier gate failure' '' $null 0.0
        Print-Gate 'G7'
    } elseif ($CiOfflineOnly -or $EtabsPid -le 0) {
        $gates.G7 = New-GateResult 'BLOCKED' 'No licensed live ETABS 24 PID supplied (use -EtabsPid <disposable_copy_pid> on licensed Windows host)' '' $null 0.0
        Print-Gate 'G7'
    } else {
        $swG7 = [System.Diagnostics.Stopwatch]::StartNew()
        $checksExe = Join-Path $RepoRoot 'src\Etabs24Checks\bin\Release\net8.0-windows\Etabs24Checks.exe'
        $proc = Get-Process -Id $EtabsPid -ErrorAction SilentlyContinue
        if ($null -eq $proc -or $proc.ProcessName -ne 'ETABS') {
            $swG7.Stop()
            $gates.G7 = New-GateResult 'BLOCKED' "ETABS PID $EtabsPid not running" '' $null ([Math]::Round($swG7.Elapsed.TotalSeconds, 2))
        } elseif ($proc.MainWindowTitle -notmatch 'copy|disposable|benchmark|qa|test') {
            $swG7.Stop()
            $gates.G7 = New-GateResult 'BLOCKED' "Trust Rule #6 / Control 5 refusal: PID $EtabsPid window '$($proc.MainWindowTitle)' is not a disposable/copy model" "guard-etabs-window(PID=$EtabsPid)" 3 ([Math]::Round($swG7.Elapsed.TotalSeconds, 2))
        } else {
            $g7Log = Join-Path $logDir 'g7-live-etabs24.log'
            $g7TelPath = Join-Path $logDir 'g7-csi-telemetry.json'
            $r7 = Invoke-LoggedScrubbed $g7Log $checksExe @('--autoverify-live', "$EtabsPid") @{ OPTISTRUCT_CSI_TELEMETRY_OUT = $g7TelPath }
            $swG7.Stop()

            $g7Artifacts = New-Object System.Collections.Generic.List[string]
            $g7Artifacts.Add($g7Log)
            $g7Measured = [ordered]@{}
            $g7PerfErrs = New-Object System.Collections.Generic.List[string]
            if (Test-Path -LiteralPath $g7TelPath) {
                $g7Artifacts.Add($g7TelPath)
                $ct = Get-Content -LiteralPath $g7TelPath -Raw | ConvertFrom-Json
                foreach ($p in $ct.PSObject.Properties) { $g7Measured[$p.Name] = $p.Value }
                if (-not [bool]$ct.before_after_fingerprint_equal) { $g7PerfErrs.Add("Model state drifted during read-only run") }
                if (-not [bool]$ct.sta_thread_verified) { $g7PerfErrs.Add("COM STA thread affinity not verified") }
                if ([int]$ct.api_call_count -gt [int]$perfBase.csi_live_etabs24.max_allowed_api_call_count) {
                    $g7PerfErrs.Add("API call regression: $($ct.api_call_count) > ceiling $($perfBase.csi_live_etabs24.max_allowed_api_call_count)")
                }
                if ([double]$ct.extraction_ms -gt [double]$perfBase.csi_live_etabs24.max_allowed_extraction_ms) {
                    $g7PerfErrs.Add("Extraction latency regression: $($ct.extraction_ms) ms > ceiling $($perfBase.csi_live_etabs24.max_allowed_extraction_ms) ms")
                }
                if ([double]$ct.fz_diff_kn -gt [double]$perfBase.csi_live_etabs24.max_allowed_fz_diff_kn) {
                    $g7PerfErrs.Add("Equilibrium residual $($ct.fz_diff_kn) kN > $($perfBase.csi_live_etabs24.max_allowed_fz_diff_kn) kN")
                }
            }

            if ($r7.ExitCode -eq 3) {
                $gates.G7 = New-GateResult 'BLOCKED' "C# Copy Guard refused non-copy model on PID $EtabsPid" $r7.Command 3 ([Math]::Round($swG7.Elapsed.TotalSeconds, 2)) $null $g7Measured $g7Artifacts
            } elseif ($r7.ExitCode -eq 0 -and $g7PerfErrs.Count -eq 0 -and $r7.Output -match 'OK FoundationEquilibrium' -and $r7.Output -match 'OK ZeroCollateralMutation') {
                $eqLine = ($r7.Output -split "`r?`n" | Where-Object { $_ -match 'OK FoundationEquilibrium' } | Select-Object -First 1).Trim()
                $gates.G7 = New-GateResult 'PASS' "ETABS 24 PID $EtabsPid (STA=True, Before==After, calls=$($g7Measured['api_call_count']), $($g7Measured['extraction_ms'])ms): $eqLine" $r7.Command 0 ([Math]::Round($swG7.Elapsed.TotalSeconds, 2)) $null $g7Measured $g7Artifacts
            } else {
                $errDetail = if ($g7PerfErrs.Count -gt 0) { $g7PerfErrs -join '; ' } else { ($r7.Output -split "`r?`n" | Where-Object { $_ -match 'FAIL' } | Select-Object -First 1) }
                $gates.G7 = New-GateResult 'FAIL' "Live ETABS 24 safety/verification failed: $errDetail" $r7.Command 1 ([Math]::Round($swG7.Elapsed.TotalSeconds, 2)) $null $g7Measured $g7Artifacts
                $rootCause = "G7: $errDetail"
            }
        }
        Print-Gate 'G7'
    }

    # =========================================================================
    # Control 8 & 9: Evidence-Based Verdict + Out-of-Workspace Ledger
    # =========================================================================
    $statuses = @($gates.Values | ForEach-Object { $_.status })
    $overall = if ($statuses -contains 'FAIL') { 'FAIL' } elseif ($statuses -contains 'BLOCKED') { 'BLOCKED' } else { 'PASS' }

    $prevConsec = 0
    if (Test-Path -LiteralPath $resultsPath) {
        $lastLine = Get-Content -LiteralPath $resultsPath | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Last 1
        if ($lastLine) {
            try { $prevConsec = [int]($lastLine | ConvertFrom-Json).consecutive_rejections } catch { $prevConsec = 0 }
        }
    }
    $consec = if ($Mode -eq 'baseline' -or $Mode -eq 'seeded-fault-proof') { $prevConsec } elseif ($overall -eq 'PASS') { 0 } else { $prevConsec + 1 }
    $decision = if ($Mode -eq 'baseline') { 'baseline' } elseif ($overall -eq 'PASS') { 'keep' } elseif ($consec -ge [int]$exp.budget.max_consecutive_rejections -or $gates.G1.status -eq 'FAIL' -or $gates.G4.status -eq 'BLOCKED') { 'stop' } else { 'revert' }

    $verdictPath = Join-Path $logDir 'verdict.json'
    $record = [ordered]@{
        schema_version = '2.0'
        experiment_id = [string]$exp.experiment_id
        run_id = $runId
        timestamp_utc = (Get-Date).ToUniversalTime().ToString('o')
        mode = $Mode
        branch = $branch
        source_commit_sha = $candidateSha
        trusted_base_sha = $TrustedBase
        trusted_evaluator_version = $EvaluatorVersion
        trusted_evaluator_sha256 = $selfSha256
        isolated_execution = [bool]$IsolatedExecution
        release_qualification = $ReleaseQualificationStamp
        change_scope = $ChangeScope
        hypothesis = [string]$exp.hypothesis
        metric_name = [string]$exp.metric_name
        metric_value = $metricValue
        metric_unit = [string]$exp.metric_unit
        changed_files = @($changedFiles)
        environment_manifest_sha256 = $envManifestSha
        gates = $gates
        overall_verdict = $overall
        decision = $decision
        consecutive_rejections = $consec
        root_cause = $rootCause
        log_dir = $logDirRel
        verdict_file = $verdictPath
    }
    $record | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $verdictPath -Encoding UTF8
    $verdictSha = Get-RawSha256 $verdictPath
    [System.IO.File]::WriteAllText((Join-Path $logDir 'verdict.json.sha256'), "$verdictSha  verdict.json`r`n", [System.Text.UTF8Encoding]::new($false))

    $jsonLine = $record | ConvertTo-Json -Depth 10 -Compress
    Add-Content -LiteralPath $resultsPath -Value $jsonLine -Encoding UTF8

    Write-Output ("VERDICT: {0} | decision={1} | release_qualification={2} | verdict_sha256={3} | logs={4}" -f $overall, $decision, $ReleaseQualificationStamp, $verdictSha.Substring(0, 12), $logDirRel)
    if ($overall -eq 'PASS') { exit 0 }
    elseif ($overall -eq 'BLOCKED') { exit 2 }
    else { exit 1 }
} finally {
    Pop-Location
}
