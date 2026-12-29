<#
.SYNOPSIS
    Out-of-workspace Independent Trusted Evaluator Launcher (Controls 1, 3, 7, 8, 9).
.DESCRIPTION
    Executes OptiStruct-AutoVerify from an isolated directory OUTSIDE the coding agent's writable repository:
      1. Verifies evaluator.lock.json integrity (SHA-256 of verify.ps1 and private holdout benchmarks) -> fails closed on any mismatch.
      2. Verifies external verify.ps1 matches git show <TrustedBase>:AutoVerify/verify.ps1 -> fails closed on any tamper.
      3. Routes all logs, environment manifests, verdict.json, verdict.json.sha256, and results.jsonl into external EvidenceRoot.
      4. Optionally injects external private held-out benchmarks (-IncludePrivateHoldout) inaccessible inside the agent repo.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$TargetRepo,
    [ValidateSet('verify', 'baseline', 'seeded-fault-proof')]
    [string]$Mode = 'verify',
    [string]$TrustedBase = '',
    [ValidateSet('engine', 'gui', 'csi', 'docs', 'all')]
    [string]$ChangeScope = '',
    [int]$EtabsPid = 0,
    [switch]$CiOfflineOnly,
    [switch]$FullStryker,
    [switch]$IncludePrivateHoldout,
    [string]$RunTag = '',
    [switch]$AllowOnMain
)

$ErrorActionPreference = 'Stop'
$EvalRoot = $PSScriptRoot
$LockPath = Join-Path $EvalRoot 'evaluator.lock.json'
$VerifyPath = Join-Path $EvalRoot 'verify.ps1'
$EvidenceRoot = Join-Path $EvalRoot 'evidence'
$PrivateBmPath = Join-Path $EvalRoot 'private_benchmarks\private_foundation_benchmarks.json'

function Get-NormalizedSha256([string]$Path) {
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $start = 0
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $start = 3 }
    $ms = New-Object System.IO.MemoryStream
    try {
        for ($i = $start; $i -lt $bytes.Length; $i++) {
            if ($bytes[$i] -eq 0x0D -and ($i + 1) -lt $bytes.Length -and $bytes[$i + 1] -eq 0x0A) { continue }
            $ms.WriteByte($bytes[$i])
        }
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try {
            return ([BitConverter]::ToString($sha.ComputeHash($ms.ToArray())) -replace '-', '').ToUpperInvariant()
        } finally { $sha.Dispose() }
    } finally { $ms.Dispose() }
}

# Control 1: Fail closed if evaluator root is inside the untrusted target repo!
$resolvedEval = (Resolve-Path -LiteralPath $EvalRoot).Path.TrimEnd('\')
$resolvedRepo = (Resolve-Path -LiteralPath $TargetRepo).Path.TrimEnd('\')
if ($resolvedEval.StartsWith($resolvedRepo, [System.StringComparison]::OrdinalIgnoreCase)) {
    Write-Error "FAIL-CLOSED (Control 1): Trusted evaluator directory '$resolvedEval' MUST reside outside the coding agent repository '$resolvedRepo'."
    exit 1
}

if (!(Test-Path -LiteralPath $LockPath) -or !(Test-Path -LiteralPath $VerifyPath)) {
    Write-Error "FAIL-CLOSED (Control 1): Missing evaluator.lock.json or verify.ps1 in '$resolvedEval'. Run AutoVerify\Install-EvaluatorIsolation.ps1 first."
    exit 1
}

$lock = Get-Content -LiteralPath $LockPath -Raw | ConvertFrom-Json
$actualVerifySha = Get-NormalizedSha256 $VerifyPath
$expectedVerifySha = ([string]$lock.verify_ps1_sha256).Trim().ToUpperInvariant()
if ([string]::IsNullOrWhiteSpace($expectedVerifySha) -or $actualVerifySha -ne $expectedVerifySha) {
    Write-Error "FAIL-CLOSED (Control 1): External verify.ps1 SHA-256 mismatch (actual=$actualVerifySha expected=$expectedVerifySha)."
    exit 1
}

$privArg = ''
if ($IncludePrivateHoldout) {
    if (!(Test-Path -LiteralPath $PrivateBmPath)) {
        Write-Error "FAIL-CLOSED (Control 3): Requested -IncludePrivateHoldout but missing '$PrivateBmPath'."
        exit 1
    }
    $actualPrivSha = Get-NormalizedSha256 $PrivateBmPath
    $expectedPrivSha = ([string]$lock.private_benchmarks_sha256).Trim().ToUpperInvariant()
    if ([string]::IsNullOrWhiteSpace($expectedPrivSha) -or $actualPrivSha -ne $expectedPrivSha) {
        Write-Error "FAIL-CLOSED (Control 1/3): Private holdout benchmark SHA-256 mismatch (actual=$actualPrivSha expected=$expectedPrivSha)."
        exit 1
    }
    $privArg = $PrivateBmPath
}

$invokeParams = @{
    Mode = $Mode
    RepoRootOverride = $resolvedRepo
    EvidenceRoot = $EvidenceRoot
    ExpectedEvaluatorSha256 = $expectedVerifySha
    IsolatedExecution = $true
}
if (-not [string]::IsNullOrWhiteSpace($TrustedBase)) { $invokeParams['TrustedBase'] = $TrustedBase }
if (-not [string]::IsNullOrWhiteSpace($ChangeScope)) { $invokeParams['ChangeScope'] = $ChangeScope }
if ($EtabsPid -gt 0) { $invokeParams['EtabsPid'] = $EtabsPid }
if ($CiOfflineOnly) { $invokeParams['CiOfflineOnly'] = $true }
if ($FullStryker) { $invokeParams['FullStryker'] = $true }
if (-not [string]::IsNullOrWhiteSpace($privArg)) { $invokeParams['PrivateBenchmarkFile'] = $privArg }
if (-not [string]::IsNullOrWhiteSpace($RunTag)) { $invokeParams['RunTag'] = $RunTag }
if ($AllowOnMain) { $invokeParams['AllowOnMain'] = $true }

& $VerifyPath @invokeParams
exit $LASTEXITCODE
