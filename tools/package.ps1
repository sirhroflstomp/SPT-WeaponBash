<#
.SYNOPSIS
  Builds WeaponBash and packs it for GitHub releases and the SP-Tarkov Forge.

.DESCRIPTION
  1. Checks the version is the same in src\Plugin.cs, WeaponBash.csproj and CHANGELOG.md.
  2. Builds the Release DLL.
  3. Checks the built DLL really declares that plugin id, name and version.
  4. Writes release\sirhroflstomp-WeaponBash-<version>.zip with the DLL at BepInEx/plugins/ (forward slashes,
     no folder named after a version), then checks the archive's layout.

.EXAMPLE
  .\tools\package.ps1 -GameDir "E:\Games\Tarkov SPT 5.0"
#>
param(
    [string]$GameDir = $env:SPT_DIR
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dllName = 'sirhroflstomp-WeaponBash'

if (-not $GameDir) { throw 'Pass -GameDir "C:\Path\To\SPT" or set the SPT_DIR environment variable.' }

# ---- 1. one version everywhere
$pluginSource = Get-Content (Join-Path $root 'src\Plugin.cs') -Raw
function Get-PluginConst([string]$key) {
    $m = [regex]::Match($pluginSource, 'public const string ' + $key + ' = "([^"]+)"')
    if (-not $m.Success) { throw "Could not find $key in src\Plugin.cs" }
    return $m.Groups[1].Value
}
$id = Get-PluginConst 'Id'
$name = Get-PluginConst 'Name'
$version = Get-PluginConst 'Version'

$projectXml = [xml](Get-Content (Join-Path $root 'WeaponBash.csproj'))
$projectVersion = @($projectXml.Project.PropertyGroup.Version) | Where-Object { $_ } | Select-Object -First 1
if ($projectVersion -ne $version) {
    throw "Version mismatch: src\Plugin.cs says $version but WeaponBash.csproj says $projectVersion."
}

$logged = Select-String -Path (Join-Path $root 'CHANGELOG.md') -Pattern ('^## ' + [regex]::Escape($version) + '\b') -Quiet
if (-not $logged) { throw "CHANGELOG.md has no '## $version' entry." }

Write-Host "Packaging $name $version ($id)"

# ---- 2. build
& dotnet build (Join-Path $root 'WeaponBash.csproj') -c Release "/p:GameDir=$GameDir" | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

$dll = Join-Path $root "bin\Release\net10.0\$dllName.dll"
if (-not (Test-Path $dll)) { throw "Expected $dll after the build." }

# ---- 3. the DLL itself must declare the same id, name and version
# [BepInPlugin(id, name, version)] is stored as three length-prefixed UTF-8 strings in a row.
function Get-Blob([string]$text) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($text)
    return ,([byte[]]@($bytes.Length) + $bytes)
}
$latin1 = [Text.Encoding]::GetEncoding(28591)
$expected = [byte[]]((Get-Blob $id) + (Get-Blob $name) + (Get-Blob $version))
$haystack = $latin1.GetString([IO.File]::ReadAllBytes($dll))
if ($haystack.IndexOf($latin1.GetString($expected), [StringComparison]::Ordinal) -lt 0) {
    throw "The built DLL does not declare $id / $name / $version. Was it built from this source?"
}
Write-Host 'DLL declares the expected id, name and version.'

# ---- 4. the archive, in the Forge layout
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$outDir = Join-Path $root 'release'
New-Item -ItemType Directory -Force $outDir | Out-Null
$zip = Join-Path $outDir "$dllName-$version.zip"
if (Test-Path $zip) { Remove-Item $zip }

# Entries are added by hand so their paths use forward slashes (Compress-Archive in Windows PowerShell 5.1 does not).
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $dll, "BepInEx/plugins/$dllName.dll", 'Optimal')
}
finally {
    $archive.Dispose()
}

$check = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($entry in $check.Entries) {
        if ($entry.FullName.Contains('\')) { throw "Archive path uses a backslash: $($entry.FullName)" }
        if (-not $entry.FullName.StartsWith('BepInEx/plugins/')) { throw "Archive entry outside BepInEx/plugins: $($entry.FullName)" }
        $folders = $entry.FullName.Split('/')
        for ($i = 0; $i -lt $folders.Length - 1; $i++) {
            if ($folders[$i] -match '\d+\.\d+') { throw "A folder name contains a version number: $($folders[$i])" }
        }
        Write-Host ('  ' + $entry.FullName)
    }
}
finally {
    $check.Dispose()
}

Write-Host ''
Write-Host "Built $zip"
Write-Host ('SHA256 ' + (Get-FileHash $zip -Algorithm SHA256).Hash)
Write-Host "On the Forge, publish this as version $version (it must match the DLL exactly)."
