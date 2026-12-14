#!/usr/bin/env pwsh
# Checks a release tag, and writes its prerelease suffix, or an empty text for a tag with no suffix (D596).
# A release tag is v and the VersionPrefix of Directory.Build.props, with an optional suffix - and a prerelease of
# SemVer 2.0, for example v1.0.0 or v1.0.0-rc.1. The script reads no tag of git.
# Fails when the tag has another form, when -Commit is not a commit, or when origin/main does not hold the commit.
# With the environment variable GITHUB_OUTPUT, it also writes suffix=<suffix> to that file, only when each check passes.
param(
    [Parameter(Mandatory)][string]$Tag,
    [Parameter(Mandatory)][string]$Commit
)

$ErrorActionPreference = 'Stop'

function Get-VersionPrefix {
    $props = [xml](Get-Content (Join-Path $PSScriptRoot 'Directory.Build.props') -Raw)
    @($props.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ })[0]
}

$prefix = Get-VersionPrefix
$tagMatch = [regex]::Match($Tag, "\Av$([regex]::Escape($prefix))(?:-(?<suffix>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z")
if (-not $tagMatch.Success) {
    throw "The tag must be v$prefix, or v$prefix- and a prerelease of SemVer 2.0 with parts of [0-9A-Za-z-] separated by dots, for example v$prefix-rc.1. It is '$Tag'."
}

$sha = git -C $PSScriptRoot rev-parse --verify --quiet "$Commit^{commit}"
if ($LASTEXITCODE -ne 0) { throw "-Commit must be a commit. It is '$Commit'." }
git -C $PSScriptRoot merge-base --is-ancestor $sha origin/main
if ($LASTEXITCODE -ne 0) { throw "The commit $sha of the tag must be on origin/main. git merge-base --is-ancestor ended with the exit code $LASTEXITCODE." }

$suffix = $tagMatch.Groups['suffix'].Value
if ($env:GITHUB_OUTPUT) { Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value "suffix=$suffix" }
$suffix
