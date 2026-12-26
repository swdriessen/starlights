<#
.SYNOPSIS
Builds the Starlights CLI from this worktree and installs it as a local .NET tool.

.DESCRIPTION
After installation, run `dotnet starlights ...` from anywhere inside this worktree.
Each install uses a unique prerelease version because local tool binaries live in the
shared NuGet cache; a fixed version would let one worktree run another worktree's build.
Rerun this script after changing the CLI.
#>
[CmdletBinding()]
param(
    [switch] $SkipBrowserInstall
)

$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $PSScriptRoot 'Starlights.Cli\Starlights.Cli.csproj'
$packageDirectory = Join-Path $root '.artifacts\starlights-cli'
$version = '0.0.0-local.' + (Get-Date -Format 'yyyyMMddHHmmss')
$nugetConfig = Join-Path $packageDirectory 'nuget.config'

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed with exit code $LASTEXITCODE."
    }
}

if (Test-Path $packageDirectory) {
    Remove-Item $packageDirectory -Recurse -Force
}
New-Item $packageDirectory -ItemType Directory | Out-Null

Invoke-DotNet pack $project --configuration Release --output $packageDirectory "-p:Version=$version"

# The repository nuget.config maps every package to nuget.org, so install from an isolated feed.
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="starlights-cli" value="$packageDirectory" />
  </packageSources>
</configuration>
"@ | Set-Content $nugetConfig -Encoding UTF8

Push-Location $root
try {
    if (-not (Test-Path 'dotnet-tools.json')) {
        Invoke-DotNet new tool-manifest --output $root
    }
    Invoke-DotNet tool update Starlights.Cli --local --version $version --configfile $nugetConfig --allow-downgrade

    if (-not $SkipBrowserInstall) {
        $playwright = Join-Path $PSScriptRoot 'Starlights.Cli\bin\Release\net11.0\playwright.ps1'
        & $playwright install chromium
        if ($LASTEXITCODE -ne 0) {
            throw "Playwright Chromium installation failed with exit code $LASTEXITCODE."
        }
    }
}
finally {
    Pop-Location
}

Write-Host "Installed Starlights.Cli $version. Run: dotnet starlights verify smoke"
