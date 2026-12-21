<#
.SYNOPSIS
Builds EtabsHelper (open-source, Author: Anonymous) and packages the standalone EtabsHelperSetup.exe Windows installer.
Strictly verifies that proprietary CSI binaries (ETABSv1.dll / CSiAPIv1.dll) are NEVER bundled into the payload or installer.
#>
param(
    [string]$Configuration = "Release",
    [string]$EtabsApiPath = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$DistDir = Join-Path $RepoRoot "dist"
$StageDir = Join-Path $DistDir "EtabsHelper-stage"
$PayloadDir = Join-Path $RepoRoot "src\Installer\Payload"
$PayloadZip = Join-Path $PayloadDir "EtabsHelperPayload.zip"
$InstallerOutDir = Join-Path $DistDir "installer-publish"

$ApiArg = @()
if (-not [string]::IsNullOrWhiteSpace($EtabsApiPath)) {
    $ApiArg = @("-p:EtabsApiPath=$EtabsApiPath")
}

Write-Host "=== 1. Building & Publishing EtabsHelper Desktop App (x64, $Configuration) ==="
function Clear-InstallerOutput([string]$OutputFolder) {
    $target = [IO.Path]::GetFullPath($OutputFolder)
    if ([IO.Path]::GetDirectoryName($target) -ne [IO.Path]::GetFullPath($DistDir) -or
        [IO.Path]::GetFileName($target) -notin 'EtabsHelper-stage','installer-publish') {
        throw "Unexpected build path $target"
    }
    if (Test-Path -LiteralPath $target) {
        foreach ($item in @(Get-Item -LiteralPath $DistDir, $target)) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked build folder $item" }
        }
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}
Clear-InstallerOutput $StageDir
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

dotnet publish (Join-Path $RepoRoot "src\Launcher\Launcher.csproj") `
    -c $Configuration -p:Platform=x64 -r win-x64 --self-contained false `
    -o $StageDir @ApiArg
if ($LASTEXITCODE -ne 0) { throw "EtabsHelper publish failed." }

# Safety guard: ensure proprietary CSI DLLs are NEVER bundled in the open-source distribution
foreach ($forbidden in @("ETABSv1.dll", "CSiAPIv1.dll")) {
    $hit = Get-ChildItem -Path $StageDir -Filter $forbidden -Recurse -ErrorAction SilentlyContinue
    if ($hit) {
        Remove-Item $hit.FullName -Force
        Write-Warning "Removed forbidden proprietary binary from staging: $forbidden"
    }
}

$stagedFiles = Get-ChildItem -Path $StageDir -File
Write-Host ("Staged {0} open-source payload files in {1}" -f $stagedFiles.Count, $StageDir)

Write-Host "=== 2. Verifying Dynamic ETABSv1.dll Runtime Resolver ==="
$exePath = Join-Path $StageDir "EtabsHelper.exe"
$verifyProc = Start-Process -FilePath $exePath -ArgumentList "--verify-resolver" -Wait -PassThru -WindowStyle Hidden
if ($verifyProc.ExitCode -ne 0) { throw "Dynamic ETABSv1.dll resolver verification failed (exit $($verifyProc.ExitCode))." }

Write-Host "=== 3. Creating Embedded Payload ZIP ==="
New-Item -ItemType Directory -Path $PayloadDir -Force | Out-Null
if (Test-Path $PayloadZip) { Remove-Item $PayloadZip -Force }
Compress-Archive -Path (Join-Path $StageDir "*") -DestinationPath $PayloadZip -CompressionLevel Optimal

Write-Host "=== 4. Building Standalone Windows Installer (EtabsHelperSetup.exe) ==="
Clear-InstallerOutput $InstallerOutDir
dotnet publish (Join-Path $RepoRoot "src\Installer\EtabsHelperSetup.csproj") `
    -c $Configuration -p:Platform=x64 -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -o $InstallerOutDir
if ($LASTEXITCODE -ne 0) { throw "EtabsHelperSetup publish failed." }

$FinalInstaller = Join-Path $DistDir "EtabsHelperSetup.exe"
Copy-Item (Join-Path $InstallerOutDir "EtabsHelperSetup.exe") $FinalInstaller -Force
Remove-Item -LiteralPath $PayloadZip -Force

Write-Host ""
Write-Host "SUCCESS! Built installer: $FinalInstaller"
Write-Host ("Size: {0:N2} KB" -f ((Get-Item $FinalInstaller).Length / 1KB))
