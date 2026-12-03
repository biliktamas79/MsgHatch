#!/usr/bin/env pwsh
# Packs each packable project in Release into artifacts/packages, and checks each package.
# Fails when a package has a wrong version, wrong metadata, or no icon, when a package is missing,
# when a package has no project under src/, when a dependency on a MsgHatch package has a wrong range,
# or when a package depends on a generator of compile time only.
param([string]$VersionSuffix = '')

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$output = Join-Path $PSScriptRoot 'artifacts/packages'
Remove-Item $output -Recurse -Force -ErrorAction Ignore

function Get-VersionPrefix {
    $props = [xml](Get-Content (Join-Path $PSScriptRoot 'Directory.Build.props') -Raw)
    @($props.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ })[0]
}

function Get-ExpectedPackageIds {
    Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.csproj' -Recurse |
        Where-Object { (Get-Content $_.FullName -Raw) -notmatch '<IsPackable>false</IsPackable>' } |
        ForEach-Object { $_.BaseName } | Sort-Object
}

function Get-CoupledBaseIds {
    $coupled = @{}
    foreach ($project in Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.csproj' -Recurse) {
        foreach ($friend in ([xml](Get-Content $project.FullName -Raw)).SelectNodes('//InternalsVisibleTo')) {
            $coupled[$friend.Include] = @($coupled[$friend.Include] | Where-Object { $_ }) + $project.BaseName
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
    if ($icon -ne 'icon.png' -or $bytes.Length -eq 0) { return "$id has no icon icon.png." }
    $pngSignature = [byte[]](0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
    $isPng = $bytes.Length -ge 24 -and [System.Linq.Enumerable]::SequenceEqual([byte[]]$bytes[0..7], $pngSignature)
    if (-not $isPng -or (Read-BigEndianInt32 $bytes 16) -ne 128 -or (Read-BigEndianInt32 $bytes 20) -ne 128) { "$id has an icon that is not a 128 x 128 PNG." }
    if ($bytes.Length -gt 1MB) { "$id has an icon of more than 1 MB." }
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
        if ($entries -notcontains $path) { "$id has no $path." }
    }
    if (@(Get-SourceFiles $project '*.razor.css').Count -gt 0 -and -not ($entries -like 'staticwebassets/*.bundle.scp.css')) {
        "$id has no bundle of its scoped CSS."
    }
}

function Get-AnalyzerFailures([string]$id, [string[]]$entries, [byte[]]$generator) {
    $analyzers = @($entries -like 'analyzers/*')
    if ($analyzers.Count -ne 1 -or $generator.Length -eq 0) { return "$id has not only the generator analyzers/dotnet/cs/MsgHatch.SourceGeneration.dll in analyzers." }
    if ([System.Text.Encoding]::ASCII.GetString($generator).Contains('HttpApiClientGenerator')) { "$id carries the HTTP API client generator." }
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
    if ($metadata.version -ne $expectedVersion) { "$id has the version $($metadata.version), not $expectedVersion." }
    if ($metadata.license.type -ne 'expression' -or $metadata.license.InnerText -ne 'Apache-2.0') { "$id has no license expression Apache-2.0." }
    if ([string]::IsNullOrWhiteSpace($metadata.description) -or $metadata.description -eq 'Package Description') { "$id has no description." }
    if ([string]::IsNullOrWhiteSpace($metadata.tags)) { "$id has no tags." }
    if ($metadata.readme -ne 'README.md' -or $entries -notcontains 'README.md') { "$id has no README." }
    Get-IconFailures $id $metadata.icon $iconBytes
    if (-not $metadata.repository -or [string]::IsNullOrWhiteSpace($metadata.repository.commit)) { "$id has no repository commit." }
    if (-not (Test-Path (Join-Path $output "$id.$expectedVersion.snupkg"))) { "$id has no symbol package." }

    $exactIds = @($coupledBaseIds[$id] | Where-Object { $_ })
    $dependencies = @($nuspec.SelectNodes("//*[local-name()='dependency']"))
    foreach ($dependency in $dependencies) {
        $expectedRange = if ($exactIds -contains $dependency.id) { "[$expectedVersion]" } else { $expectedVersion }
        if ($dependency.id -like 'MsgHatch.SourceGeneration*') { "$id depends on $($dependency.id)." }
        elseif ($dependency.id -eq 'Equatable.Generator') { "$id must not depend on Equatable.Generator, because the generator works only at compile time (D388). Set PrivateAssets=`"all`" on its PackageReference." }
        elseif ($dependency.id -like 'MsgHatch.*' -and $dependency.version -ne $expectedRange) { "$id depends on $($dependency.id) $($dependency.version), not $expectedRange." }
    }
    $exactIds | Where-Object { @($dependencies | ForEach-Object { $_.id }) -notcontains $_ } | ForEach-Object { "$id has no dependency on $_, which gives it internals." }

    if ($id -eq 'MsgHatch.Templates') { Get-AnalyzerFailures $id $entries $generatorBytes }
    Get-StaticWebAssetFailures $id $entries
}

$versionPrefix = Get-VersionPrefix
$expectedVersion = if ($VersionSuffix) { "$versionPrefix-$VersionSuffix" } else { $versionPrefix }
$packArguments = @('pack', (Join-Path $PSScriptRoot 'MsgHatch.slnx'), '-c', 'Release', '-o', $output)
if ($VersionSuffix) { $packArguments += @('--version-suffix', $VersionSuffix) }
dotnet @packArguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$packages = @(Get-ChildItem $output -Filter '*.nupkg')
$expectedIds = @(Get-ExpectedPackageIds)
$coupledBaseIds = Get-CoupledBaseIds
$actualIds = @($packages | ForEach-Object { $_.Name -replace "\.$([regex]::Escape($expectedVersion))\.nupkg$", '' } | Sort-Object)
$failures = @(
    $expectedIds | Where-Object { $actualIds -notcontains $_ } | ForEach-Object { "$_ has no package." }
    $actualIds | Where-Object { $expectedIds -notcontains $_ } | ForEach-Object { "$_ has no packable project under src/." }
    $packages | ForEach-Object { Get-PackageFailures $_.FullName $expectedVersion $coupledBaseIds }
)

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "FAIL: $_" }
    Write-Error "$($failures.Count) package checks failed."
    exit 1
}
Write-Host "$($packages.Count) packages of version $expectedVersion pass the checks. Folder: $output"
