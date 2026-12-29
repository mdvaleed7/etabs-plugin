#Requires -Version 7.4
# Run after a Release build of installer/Desktop. Does not install, touch shortcuts or use the registry.
$ErrorActionPreference = 'Stop'
$assembly = Get-ChildItem (Join-Path $PSScriptRoot '..\installer\Desktop\bin') -Recurse -Filter EtabsHelperSetup.dll |
    Where-Object FullName -Match '\\Release\\' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$assembly) { throw 'Build EtabsHelperSetup in Release first.' }
$installer = [Reflection.Assembly]::LoadFrom($assembly.FullName).GetType('EtabsHelperSetup.InstallerEngine', $true)
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$install = $installer.GetMethod('InstallFiles', $flags)
$remove = $installer.GetMethod('RemoveFiles', $flags)
$dir = [IO.Directory]::CreateTempSubdirectory('EtabsHelper-Test-').FullName
$bytes = [IO.MemoryStream]::new()
$archive = [IO.Compression.ZipArchive]::new($bytes, 'Create', $true)
try {
    foreach ($name in 'EtabsHelper.exe', 'EtabsHelper.Plugin.dll', 'wind-settings.json') {
        $stream = $archive.CreateEntry($name).Open()
        $stream.WriteByte(65)
        $stream.Dispose()
    }
    $archive.Dispose()
    $bytes.Position = 0
    $archive = [IO.Compression.ZipArchive]::new($bytes, 'Read', $true)
    $model = Join-Path $dir 'sample.edb'
    $settings = Join-Path $dir 'wind-settings.json'
    $install.Invoke($null, @($archive, $dir))
    [IO.File]::WriteAllText($model, 'retain')
    [IO.File]::WriteAllText($settings, 'B')
    $remove.Invoke($null, @($archive, $dir))
    if ((Get-ChildItem -LiteralPath $dir).Count -ne 2 -or
        [IO.File]::ReadAllText($model) -ne 'retain' -or [IO.File]::ReadAllText($settings) -cne 'B') {
        throw 'Unexpected file removal or retention.'
    }
    try { $install.Invoke($null, @($archive, $dir)); throw 'Accepted occupied folder.' }
    catch [System.Management.Automation.MethodInvocationException] {
        if ($_.Exception.GetBaseException() -isnot [IO.IOException]) { throw }
    }
    $archive.Dispose()
    $bytes.Position = 0
    $archive = [IO.Compression.ZipArchive]::new($bytes, 'Update')
    $null = $archive.CreateEntry('../EtabsHelper.exe')
    try { $remove.Invoke($null, @($archive, $dir)); throw 'Accepted non-flat payload.' }
    catch [System.Management.Automation.MethodInvocationException] {
        if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]) { throw }
    }
    Write-Output 'Installer file checks passed.'
}
finally {
    $archive.Dispose()
    $bytes.Dispose()
    foreach ($name in 'EtabsHelper.exe','EtabsHelper.Plugin.dll','sample.edb','wind-settings.json') {
        [IO.File]::Delete((Join-Path $dir $name))
    }
    [IO.Directory]::Delete($dir, $false)
}
