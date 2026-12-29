<#
.SYNOPSIS
    Deploys/syncs the external Independent Trusted Evaluator outside the coding agent's git repository (Controls 1, 3, 7).
.DESCRIPTION
    Exports verify.ps1 and run-trusted-evaluator.ps1 strictly from the Git trusted base commit (never from dirty working tree),
    applies read-only attributes, writes evaluator.lock.json with pinned SHA-256 hashes, and optionally applies Windows NTFS ACLs
    denying Write/Modify/Delete to a least-privilege coding-agent OS account.
#>
[CmdletBinding()]
param(
    [string]$TrustedBase = 'autoverify-trusted-base',
    [string]$EvaluatorDir = '',
    [string]$AgentUserAccount = '',
    [switch]$ApplyWindowsAcl
)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ([string]::IsNullOrWhiteSpace($EvaluatorDir)) {
    # Place outside the git repo under the workspace parent directory
    $parentDir = Split-Path (Split-Path $RepoRoot -Parent) -Parent
    $EvaluatorDir = Join-Path $parentDir 'OptiStruct-TrustedEvaluator'
}

if ($EvaluatorDir.StartsWith($RepoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "EvaluatorDir '$EvaluatorDir' MUST reside outside the agent repository '$RepoRoot'."
}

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

Push-Location $RepoRoot
try {
    $baseSha = (git rev-parse --verify $TrustedBase 2>$null).Trim()
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($baseSha)) {
        throw "Could not resolve TrustedBase '$TrustedBase' in git."
    }

    New-Item -ItemType Directory -Path $EvaluatorDir -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $EvaluatorDir 'evidence') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $EvaluatorDir 'private_benchmarks') -Force | Out-Null

    foreach ($rel in @('AutoVerify/verify.ps1', 'AutoVerify/run-trusted-evaluator.ps1')) {
        $leaf = [System.IO.Path]::GetFileName($rel)
        $dest = Join-Path $EvaluatorDir $leaf
        if (Test-Path -LiteralPath $dest) {
            attrib -R "$dest" 2>$null
        }
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = 'git'
        $psi.Arguments = "show ${baseSha}:${rel}"
        $psi.WorkingDirectory = $RepoRoot
        $psi.UseShellExecute = $false
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $p = [System.Diagnostics.Process]::Start($psi)
        $ms = New-Object System.IO.MemoryStream
        try {
            $p.StandardOutput.BaseStream.CopyTo($ms)
            $p.WaitForExit()
            if ($p.ExitCode -ne 0) { throw "git show ${baseSha}:${rel} failed (exit $($p.ExitCode))." }
            [System.IO.File]::WriteAllBytes($dest, $ms.ToArray())
        } finally { $ms.Dispose() }
        attrib +R "$dest"
    }

    $verifyDest = Join-Path $EvaluatorDir 'verify.ps1'
    $launcherDest = Join-Path $EvaluatorDir 'run-trusted-evaluator.ps1'
    $privBmDest = Join-Path $EvaluatorDir 'private_benchmarks\private_foundation_benchmarks.json'

    $lockObj = [ordered]@{
        schema_version = '1.0'
        synced_utc = (Get-Date).ToUniversalTime().ToString('o')
        trusted_base_ref = $TrustedBase
        trusted_base_sha = $baseSha
        verify_ps1_sha256 = (Get-NormalizedSha256 $verifyDest)
        launcher_ps1_sha256 = (Get-NormalizedSha256 $launcherDest)
        private_benchmarks_sha256 = if (Test-Path -LiteralPath $privBmDest) { Get-NormalizedSha256 $privBmDest } else { '' }
    }
    $lockPath = Join-Path $EvaluatorDir 'evaluator.lock.json'
    if (Test-Path -LiteralPath $lockPath) { attrib -R "$lockPath" 2>$null }
    $lockObj | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $lockPath -Encoding UTF8
    attrib +R "$lockPath"

    if ($ApplyWindowsAcl) {
        if ([string]::IsNullOrWhiteSpace($AgentUserAccount)) {
            throw "Specify -AgentUserAccount <DOMAIN\\User or LocalAgentUser> when using -ApplyWindowsAcl."
        }
        # Deny Write/Modify/Delete to the restricted coding-agent user on the external evaluator & evidence store
        & icacls "$EvaluatorDir" /deny "${AgentUserAccount}:(OI)(CI)(W,D,DC,WDAC,WO)"
        if ($LASTEXITCODE -ne 0) { throw "icacls failed (requires elevated administrator shell)." }
        Write-Output "Applied Windows NTFS Write/Delete DENY ACL for '$AgentUserAccount' on '$EvaluatorDir'."
    }

    Write-Output "Provisioned external Trusted Evaluator at '$EvaluatorDir' from $TrustedBase ($($baseSha.Substring(0,7)))."
    Write-Output "  verify.ps1 SHA-256 : $($lockObj.verify_ps1_sha256)"
    Write-Output "  private BM SHA-256 : $(if ($lockObj.private_benchmarks_sha256) { $lockObj.private_benchmarks_sha256 } else { '<not yet populated>' })"
} finally {
    Pop-Location
}
