#!/usr/bin/env pwsh
# Packs each packable project in Release into artifacts/packages, and checks each package.
# Fails when a package has a wrong version, wrong metadata or copyright, or no icon, when a package is missing,
# when a package has no project under src/, when a dependency on a MsgHatch package has a wrong range,
# when a dependency on a package of $requiredUpperBounds has no such upper bound or another one,
# when a package project has no valid PublicAPI file, or when a package depends on a generator of compile time only.
# With the environment variable MsgHatchDependencies=Lowest, the build uses the lowest versions of Directory.Packages.props,
# and the script also fails when a dependency on a package that is not a MsgHatch package has no Update line there,
# or another lower bound (D590).
# As its last check, the script restores and publishes the host tests/PackageSmoke against the packages, and fails when
# the restore or the publish fails, or when the publish output has no static web asset of MsgHatch.AdminUI.Blazor (D591).
param([string]$VersionSuffix = '')

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$output = Join-Path $PSScriptRoot 'artifacts/packages'
$smokeFolder = Join-Path $PSScriptRoot 'artifacts/package-smoke'
$smokeProject = Join-Path $PSScriptRoot 'tests/PackageSmoke/PackageSmoke.csproj'
$expectedCopyright = 'Copyright 2025-2026 Tamás Bilik'
$requiredUpperBounds = @{
    'MassTransit' = [pscustomobject]@{ UpperBound = '9.0.0'; Reason = 'MassTransit 9 and later need a commercial license (D589)' }
}
$dependencyMode = if ($env:MsgHatchDependencies) { $env:MsgHatchDependencies } else { 'Latest' }
if ($dependencyMode -notin 'Latest', 'Lowest') {
    Write-Error "MsgHatchDependencies must be Latest or Lowest. It is '$dependencyMode'."
    exit 1
}
Remove-Item $output -Recurse -Force -ErrorAction Ignore

function Get-VersionPrefix {
    $props = [xml](Get-Content (Join-Path $PSScriptRoot 'Directory.Build.props') -Raw)
    @($props.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ })[0]
}

function Get-LowerBound([string]$range) {
    (($range -replace '^[\[(]\s*|\s*[\])]$', '') -split ',')[0].Trim()
}

function Get-LowestVersions {
    $props = [xml](Get-Content (Join-Path $PSScriptRoot 'Directory.Packages.props') -Raw)
    $lowest = @{}
    foreach ($item in $props.SelectNodes("//ItemGroup[contains(@Condition, 'Lowest')]/PackageVersion[@Update]")) { $lowest[$item.Update] = Get-LowerBound $item.Version }
    $lowest
}

function Get-ExpectedPackageIds {
    Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.csproj' -Recurse |
        Where-Object { (Get-Content $_.FullName -Raw) -notmatch '<IsPackable>false</IsPackable>' } |
        ForEach-Object { $_.BaseName } | Sort-Object
}

function Get-PublicApiFileFailures {
    $projects = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.csproj' -Recurse |
        Where-Object { (Get-Content $_.FullName -Raw) -notmatch '<IsPackable>false</IsPackable>' }
    foreach ($project in $projects) {
        foreach ($name in 'PublicAPI.Shipped.txt', 'PublicAPI.Unshipped.txt') {
            $file = Join-Path $project.DirectoryName $name
            if (-not (Test-Path $file)) { "$($project.BaseName) must have the file $name. Add it to its project folder (D544)." }
            elseif ((Get-Content $file -TotalCount 1) -cne '#nullable enable') { "$($project.BaseName) must have the first line #nullable enable in $name (D544)." }
        }
    }
}

function Add-CoupledBase([hashtable]$coupled, [string]$friendId, [string]$baseId, [string]$reason) {
    $coupled[$friendId] = @($coupled[$friendId] | Where-Object { $_ }) + [pscustomobject]@{ Id = $baseId; Reason = $reason }
}

function Test-HasInitialMigration([System.IO.FileInfo]$project) {
    $migrations = Join-Path $project.DirectoryName 'Migrations'
    @(Get-ChildItem $migrations -Filter '*_Initial.cs' -File -ErrorAction Ignore).Count -gt 0
}

function Get-ModelPackageId([string]$providerId) {
    $providerId -replace '\.[^.]+$', ''
}

function Get-CoupledBaseIds {
    $coupled = @{}
    foreach ($project in Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.csproj' -Recurse) {
        foreach ($friend in ([xml](Get-Content $project.FullName -Raw)).SelectNodes('//InternalsVisibleTo')) {
            Add-CoupledBase $coupled $friend.Include $project.BaseName "$($project.BaseName) gives $($friend.Include) its internals"
        }
        if (Test-HasInitialMigration $project) {
            $modelId = Get-ModelPackageId $project.BaseName
            Add-CoupledBase $coupled $project.BaseName $modelId "$($project.BaseName) holds the migrations of the model of $modelId"
        }
    }
    $coupled
}

function Read-PackageEntry([System.IO.Compression.ZipArchive]$zip, [string]$path) {
    $reader = [System.IO.StreamReader]::new($zip.GetEntry($path).Open())
    try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Read-PackageBytes([System.IO.Compression.ZipArchive]$zip, [string]$path) {
    $entry = $zip.GetEntry($path)
    if (-not $entry) { return , [byte[]]@() }
    $stream = $entry.Open()
    $memory = [System.IO.MemoryStream]::new()
    try { $stream.CopyTo($memory); , $memory.ToArray() } finally { $stream.Dispose() }
}

function Read-BigEndianInt32([byte[]]$bytes, [int]$offset) {
    ($bytes[$offset] -shl 24) -bor ($bytes[$offset + 1] -shl 16) -bor ($bytes[$offset + 2] -shl 8) -bor $bytes[$offset + 3]
}

function Get-IconFailures([string]$id, [string]$icon, [byte[]]$bytes) {
    if ($icon -ne 'icon.png' -or $bytes.Length -eq 0) { return "$id must have the file icon.png as its package icon." }
    $pngSignature = [byte[]](0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
    $isPng = $bytes.Length -ge 24 -and [System.Linq.Enumerable]::SequenceEqual([byte[]]$bytes[0..7], $pngSignature)
    if (-not $isPng -or (Read-BigEndianInt32 $bytes 16) -ne 128 -or (Read-BigEndianInt32 $bytes 20) -ne 128) { "$id must have an icon that is a PNG of 128 x 128 pixels." }
    if ($bytes.Length -gt 1MB) { "$id must have an icon of at most 1 MB. It has $($bytes.Length) bytes." }
}

function Get-SourceFiles([string]$folder, [string]$filter) {
    Get-ChildItem $folder -Filter $filter -Recurse -File -ErrorAction Ignore |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
}

function Get-StaticWebAssetFailures([string]$id, [string[]]$entries) {
    $project = Join-Path $PSScriptRoot "src/$id"
    $webRoot = Join-Path $project 'wwwroot'
    foreach ($file in Get-SourceFiles $webRoot '*') {
        $path = 'staticwebassets/' + [System.IO.Path]::GetRelativePath($webRoot, $file.FullName).Replace('\', '/')
        if ($entries -notcontains $path) { "$id must have the static web asset $path." }
    }
    if (@(Get-SourceFiles $project '*.razor.css').Count -gt 0 -and -not ($entries -like 'staticwebassets/*.bundle.scp.css')) {
        "$id must have the bundle of its scoped CSS, staticwebassets/*.bundle.scp.css."
    }
}

function Get-AnalyzerFailures([string]$id, [string[]]$entries, [byte[]]$generator) {
    $analyzers = @($entries -like 'analyzers/*')
    if ($analyzers.Count -ne 1 -or $generator.Length -eq 0) { return "$id must have only the generator analyzers/dotnet/cs/MsgHatch.SourceGeneration.dll in analyzers. It has $($analyzers.Count) files in analyzers." }
    if ([System.Text.Encoding]::ASCII.GetString($generator).Contains('HttpApiClientGenerator')) { "$id must not have the HTTP API client generator in analyzers/dotnet/cs/MsgHatch.SourceGeneration.dll." }
}

function Get-UpperBoundFailures([string]$id, [object[]]$dependencies) {
    foreach ($dependency in $dependencies | Where-Object { $requiredUpperBounds.ContainsKey($_.id) }) {
        $bound = $requiredUpperBounds[$dependency.id]
        if ($dependency.version -notmatch ",\s*$([regex]::Escape($bound.UpperBound))\)$") {
            "$id must depend on $($dependency.id) with a range below $($bound.UpperBound), because $($bound.Reason). It has $($dependency.version). Set a range such as [x.*, $($bound.UpperBound)) in Directory.Packages.props."
        }
    }
}

function Get-LowestVersionFailures([string]$id, [object[]]$dependencies) {
    foreach ($dependency in $dependencies | Where-Object { $_.id -ne 'MsgHatch' -and $_.id -notlike 'MsgHatch.*' }) {
        if (-not $lowestVersions.ContainsKey($dependency.id)) { "$id depends on $($dependency.id), which has no Update line in the item group of the lowest versions of Directory.Packages.props (D590). Add the line with its lower bound." }
        elseif ((Get-LowerBound $dependency.version) -ne $lowestVersions[$dependency.id]) { "$id must depend on $($dependency.id) from its lowest version $($lowestVersions[$dependency.id]) (D590). It has $($dependency.version)." }
    }
}

function Get-PackageFailures([string]$file, [string]$expectedVersion, [hashtable]$coupledBaseIds) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($file)
    try {
        $entries = @($zip.Entries | ForEach-Object { $_.FullName })
        $nuspec = [xml](Read-PackageEntry $zip ($entries | Where-Object { $_ -like '*.nuspec' }))
        $iconBytes = Read-PackageBytes $zip 'icon.png'
        $generatorBytes = Read-PackageBytes $zip 'analyzers/dotnet/cs/MsgHatch.SourceGeneration.dll'
    }
    finally { $zip.Dispose() }

    $metadata = $nuspec.package.metadata
    $id = $metadata.id
    if ($metadata.version -ne $expectedVersion) { "$id must have the version $expectedVersion. It has $($metadata.version)." }
    if ($metadata.license.type -ne 'expression' -or $metadata.license.InnerText -ne 'Apache-2.0') { "$id must have the license expression Apache-2.0." }
    if ($metadata.copyright -cne $expectedCopyright) { "$id must have the copyright '$expectedCopyright'. It has '$($metadata.copyright)'. Set Copyright in Directory.Build.props." }
    if ([string]::IsNullOrWhiteSpace($metadata.description) -or $metadata.description -eq 'Package Description') { "$id must have a description. Set Description in its project file." }
    if ([string]::IsNullOrWhiteSpace($metadata.tags)) { "$id must have tags. Set PackageTags in its project file." }
    if ($metadata.readme -ne 'README.md' -or $entries -notcontains 'README.md') { "$id must have README.md in the package. Add README.md to its project folder." }
    Get-IconFailures $id $metadata.icon $iconBytes
    if (-not $metadata.repository -or [string]::IsNullOrWhiteSpace($metadata.repository.commit)) { "$id must have the repository commit in its metadata." }
    if (-not (Test-Path (Join-Path $output "$id.$expectedVersion.snupkg"))) { "$id must have the symbol package $id.$expectedVersion.snupkg." }

    $exactPairs = @($coupledBaseIds[$id] | Where-Object { $_ })
    $exactIds = @($exactPairs | ForEach-Object { $_.Id })
    $dependencies = @($nuspec.SelectNodes("//*[local-name()='dependency']"))
    foreach ($dependency in $dependencies) {
        $expectedRange = if ($exactIds -contains $dependency.id) { "[$expectedVersion]" } else { $expectedVersion }
        $cause = @($exactPairs | Where-Object { $_.Id -eq $dependency.id } | ForEach-Object { ", because $($_.Reason)" })[0]
        if ($dependency.id -like 'MsgHatch.SourceGeneration*') { "$id must not depend on $($dependency.id), because the generator works only at compile time. Set PrivateAssets=`"all`" on its reference." }
        elseif ($dependency.id -eq 'Equatable.Generator') { "$id must not depend on Equatable.Generator, because the generator works only at compile time (D388). Set PrivateAssets=`"all`" on its PackageReference." }
        elseif (($dependency.id -eq 'MsgHatch' -or $dependency.id -like 'MsgHatch.*') -and $dependency.version -ne $expectedRange) { "$id must depend on $($dependency.id) with the range $expectedRange$cause. It has $($dependency.version)." }
    }
    $exactPairs | Where-Object { @($dependencies | ForEach-Object { $_.id }) -notcontains $_.Id } | ForEach-Object { "$id must depend on $($_.Id) with the range [$expectedVersion], because $($_.Reason)." }
    Get-UpperBoundFailures $id $dependencies
    if ($dependencyMode -eq 'Lowest') { Get-LowestVersionFailures $id $dependencies }

    if ($id -eq 'MsgHatch.Templates') { Get-AnalyzerFailures $id $entries $generatorBytes }
    Get-StaticWebAssetFailures $id $entries
}

function Format-SourceLine([string]$key, [string]$value) {
    "    <add key=`"$key`" value=`"$([System.Security.SecurityElement]::Escape($value))`" />"
}

function Write-PackageSmokeConfig([string]$path) {
    $dependencySources = @($env:RestoreSources -split ';' | Where-Object { $_ })
    if ($dependencySources.Count -eq 0) { $dependencySources = @('https://api.nuget.org/v3/index.json') }
    $keys = @(1..$dependencySources.Count | ForEach-Object { "dependencies$_" })
    @(
        '<?xml version="1.0" encoding="utf-8"?>'
        '<configuration>'
        '  <packageSources>'
        '    <clear />'
        Format-SourceLine 'msghatch' $output
        for ($i = 0; $i -lt $keys.Count; $i++) { Format-SourceLine $keys[$i] $dependencySources[$i] }
        '  </packageSources>'
        '  <packageSourceMapping>'
        '    <packageSource key="msghatch">'
        '      <package pattern="MsgHatch" />'
        '      <package pattern="MsgHatch.*" />'
        '    </packageSource>'
        $keys | ForEach-Object { "    <packageSource key=`"$_`"><package pattern=`"*`" /></packageSource>" }
        '  </packageSourceMapping>'
        '</configuration>'
    ) | Set-Content $path -Encoding utf8
}

function Get-SmokeStepFailure([string]$step, [string[]]$arguments) {
    $lines = @(dotnet $step $smokeProject @arguments '-clp:NoSummary' 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -eq 0) { return }
    $lines | Where-Object { $_ -match ': error ' } | Select-Object -Unique | ForEach-Object { Write-Host $_ }
    "tests/PackageSmoke must $step against the packed packages. dotnet $step failed with the exit code $LASTEXITCODE."
}

function Get-PackageSmokeFailures([string]$version) {
    $config = Join-Path $smokeFolder 'nuget.config'
    $publish = Join-Path $smokeFolder 'publish'
    Remove-Item $smokeFolder -Recurse -Force -ErrorAction Ignore
    New-Item $smokeFolder -ItemType Directory | Out-Null
    Write-PackageSmokeConfig $config
    $restoreSources = $env:RestoreSources
    Remove-Item Env:RestoreSources -ErrorAction Ignore
    try {
        $failure = Get-SmokeStepFailure 'restore' @('--configfile', $config, '--packages', (Join-Path $smokeFolder 'packages'), "-p:MsgHatchVersion=$version")
        if (-not $failure) { $failure = Get-SmokeStepFailure 'publish' @('--no-restore', '-o', $publish, "-p:MsgHatchVersion=$version") }
    }
    finally { if ($restoreSources) { $env:RestoreSources = $restoreSources } }
    if ($failure) { return $failure }
    if (-not (Get-ChildItem (Join-Path $publish 'wwwroot/_content/MsgHatch.AdminUI.Blazor') -Recurse -File -ErrorAction Ignore)) {
        'tests/PackageSmoke must publish the static web assets of MsgHatch.AdminUI.Blazor. The publish output has no file under wwwroot/_content/MsgHatch.AdminUI.Blazor.'
    }
}

$versionPrefix = Get-VersionPrefix
$expectedVersion = if ($VersionSuffix) { "$versionPrefix-$VersionSuffix" } else { $versionPrefix }
$publicApiFailures = @(Get-PublicApiFileFailures)
if ($publicApiFailures.Count -gt 0) {
    $publicApiFailures | ForEach-Object { Write-Host "FAIL: $_" }
    Write-Error "$($publicApiFailures.Count) public API file checks failed."
    exit 1
}
$packArguments = @('pack', (Join-Path $PSScriptRoot 'MsgHatch.slnx'), '-c', 'Release', '-o', $output)
if ($VersionSuffix) { $packArguments += @('--version-suffix', $VersionSuffix) }
dotnet @packArguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$packages = @(Get-ChildItem $output -Filter '*.nupkg')
$expectedIds = @(Get-ExpectedPackageIds)
$coupledBaseIds = Get-CoupledBaseIds
$lowestVersions = Get-LowestVersions
$exactPairCount = @($coupledBaseIds.Values | ForEach-Object { $_ }).Count
$actualIds = @($packages | ForEach-Object { $_.Name -replace "\.$([regex]::Escape($expectedVersion))\.nupkg$", '' } | Sort-Object)
$failures = @(
    $expectedIds | Where-Object { $actualIds -notcontains $_ } | ForEach-Object { "$_ must have a package. The pack made no $_.$expectedVersion.nupkg." }
    $actualIds | Where-Object { $expectedIds -notcontains $_ } | ForEach-Object { "$_ must have a packable project under src/." }
    $packages | ForEach-Object { Get-PackageFailures $_.FullName $expectedVersion $coupledBaseIds }
    Get-PackageSmokeFailures $expectedVersion
)

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "FAIL: $_" }
    Write-Error "$($failures.Count) package checks failed."
    exit 1
}
Write-Host "$($packages.Count) packages of version $expectedVersion pass the checks, with $exactPairCount exact pairs and the dependencies $dependencyMode, and tests/PackageSmoke publishes against them. Folder: $output"
