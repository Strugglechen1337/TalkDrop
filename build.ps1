#requires -Version 5.1
<#
.SYNOPSIS
    Builds TalkDrop as a self-contained single-file EXE.
.EXAMPLE
    ./build.ps1
    ./build.ps1 -Runtime win-x64 -Configuration Debug
#>
[CmdletBinding()]
param(
    [ValidateSet('win-arm64', 'win-x64')]
    [string]$Runtime = 'win-arm64',

    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw '.NET SDK not found. Install the .NET 10 SDK or build on another machine.'
}

$root = $PSScriptRoot
$out  = Join-Path $root "artifacts/$Runtime"

dotnet publish (Join-Path $root 'src/TalkDrop.App/TalkDrop.App.csproj') `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:IncludeAllContentForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $out

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$exe = Join-Path $out 'TalkDrop.exe'
$named = Join-Path $root "artifacts/TalkDrop-$Runtime.exe"
Copy-Item $exe $named -Force
Write-Host "Build OK: $named" -ForegroundColor Green
