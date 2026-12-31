# Builds WeaponBash against an SPT 5.0 folder and saves everything the compiler says to build.log.
#   .\build.ps1 -GameDir "C:\Path\To\SPT5"
param([Parameter(Mandatory = $true)][string]$GameDir)

dotnet build "$PSScriptRoot\WeaponBash.csproj" -c Release "/p:GameDir=$GameDir" | Tee-Object "$PSScriptRoot\build.log"
