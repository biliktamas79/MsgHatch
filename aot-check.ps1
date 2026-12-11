#!/usr/bin/env pwsh
# Checks the AOT packages (D402). Fails when a package of the list does not set IsAotCompatible to true, when a project
# under src/ outside the list sets it, when the references or the trimmer roots of tests/AotProbe differ from the list,
# or when the trimmed, self-contained publish of tests/AotProbe gives an IL warning that the allowed list does not have,
# or does not give an allowed warning.
$ErrorActionPreference = 'Stop'
$probeProject = Join-Path $PSScriptRoot 'tests/AotProbe/AotProbe.csproj'
$output = Join-Path $PSScriptRoot 'artifacts/aot-probe'

$aotPackages = @(
    'MsgHatch'
    'MsgHatch.AdminUI.Blazor'
    'MsgHatch.Api.Client'
    'MsgHatch.Api.Contracts'
    'MsgHatch.AspNetCore'
    'MsgHatch.Caching.FusionCache'
    'MsgHatch.Caching.Hybrid'
    'MsgHatch.Channels.Broker'
    'MsgHatch.Channels.Broker.AmazonSns'
    'MsgHatch.Channels.Broker.Wolverine'
    'MsgHatch.Channels.Email'
    'MsgHatch.Channels.Email.AmazonSes'
    'MsgHatch.Channels.Email.Resend'
    'MsgHatch.Channels.Email.Smtp'
    'MsgHatch.Channels.SignalR'
    'MsgHatch.Data.FileSystem'
    'MsgHatch.Data.Sqlite'
    'MsgHatch.Dispatch.NamedPipes'
    'MsgHatch.Dispatch.RabbitMq'
    'MsgHatch.Subscriptions'
    'MsgHatch.Subscriptions.AdminUI.Blazor'
    'MsgHatch.Subscriptions.Api.Client'
    'MsgHatch.Subscriptions.Api.Contracts'
    'MsgHatch.Subscriptions.AspNetCore'
    'MsgHatch.Subscriptions.Caching.FusionCache'
    'MsgHatch.Subscriptions.Caching.Hybrid'
    'MsgHatch.Subscriptions.Data.FileSystem'
    'MsgHatch.Subscriptions.Data.Sqlite'
    'MsgHatch.Templates'
    'MsgHatch.Templates.AdminUI.Blazor'
    'MsgHatch.Templates.Api.Client'
    'MsgHatch.Templates.Api.Contracts'
    'MsgHatch.Templates.AspNetCore'
    'MsgHatch.Templates.Liquid.AdminUI.Blazor'
)

# Each allowed warning is the start of the key of a warning: the code and the member (D402). Each one has its reason.
$allowedWarnings = [ordered]@{
    # The default JSON serializer of HybridCache uses reflection. The setup methods of the two HybridCache packages add
    # their own serializer for their entries, so the entries do not use it.
    'IL2104 Microsoft.Extensions.Caching.Hybrid'                                                 = 'The default JSON serializer of HybridCache.'
    'IL2026 Microsoft.Extensions.Caching.Hybrid.Internal.DefaultJsonSerializerFactory.'           = 'The default JSON serializer of HybridCache.'
    # The hub method discovery of SignalR, which each SignalR hub of a host reaches.
    'IL2026 Microsoft.AspNetCore.SignalR.Internal.DefaultHubDispatcher<THub>.DiscoverHubMethods(' = 'The hub method discovery of SignalR.'
    # Blazor, which the four admin UI packages use.
    'IL2104 Microsoft.AspNetCore.Components'                                                     = 'The Blazor components of the admin UIs.'
    # DynamicComponent sets its Type parameter with reflection. AddTemplateEditor keeps each editor type (D240).
    'IL2110 MsgHatch.Templates.AdminUI.Blazor.TemplateEditPage.'                                        = 'The DynamicComponent of the template editor.'
}

function Test-Allowed([string]$warning) { @($allowedWarnings.Keys | Where-Object { $warning.StartsWith($_, [StringComparison]::Ordinal) }).Count -gt 0 }

function Get-FlagFailures {
    $flags = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.csproj' -Recurse | ForEach-Object -ThrottleLimit 8 -Parallel {
        $value = dotnet msbuild $_.FullName -getProperty:IsAotCompatible
        [pscustomobject]@{ Id = $_.BaseName; Flag = if ($LASTEXITCODE -eq 0) { "$value".Trim() } else { "no value, because dotnet msbuild failed: $value" } }
    }
    foreach ($project in $flags | Sort-Object Id) {
        $isListed = $aotPackages -contains $project.Id
        if ($isListed -and $project.Flag -ne 'true') { "$($project.Id) is in the list of the AOT packages, so it must set IsAotCompatible to true. It has '$($project.Flag)'." }
        if (-not $isListed -and $project.Flag -eq 'true') { "$($project.Id) sets IsAotCompatible, so it must be in the list of the AOT packages of aot-check.ps1." }
    }
    $aotPackages | Where-Object { @($flags.Id) -notcontains $_ } | ForEach-Object { "$_ is in the list of the AOT packages, so it must have a project under src/." }
}

function Get-ListFailures([string]$kind, [string[]]$actual) {
    $aotPackages | Where-Object { $actual -notcontains $_ } | ForEach-Object { "tests/AotProbe must have the $kind $_, because it is in the list of the AOT packages." }
    $actual | Where-Object { $aotPackages -notcontains $_ } | ForEach-Object { "tests/AotProbe must not have the $kind $_, because it is not in the list of the AOT packages." }
}

function Get-ProbeFailures {
    $probe = [xml](Get-Content $probeProject -Raw)
    Get-ListFailures 'project reference' @($probe.SelectNodes('//ProjectReference') | ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_.Include.Replace('\', '/')) })
    Get-ListFailures 'trimmer root' @($probe.SelectNodes('//TrimmerRootAssembly') | ForEach-Object { $_.Include })
}

function Get-WarningKey([string]$line) {
    if ($line -match "warning (?<code>IL2104): Assembly '(?<assembly>[^']+)'") { return "$($Matches.code) $($Matches.assembly)" }
    if ($line -match 'warning (?<code>IL\d{4}): (?<message>.+?)( \[[^\]]+\])?$') { return "$($Matches.code) $($Matches.message)" }
}

function Remove-ProbeOutputs {
    foreach ($folder in 'bin/Release', 'obj/Release') { Remove-Item (Join-Path $PSScriptRoot "tests/AotProbe/$folder") -Recurse -Force -ErrorAction Ignore }
    Remove-Item $output -Recurse -Force -ErrorAction Ignore
}

function Get-PublishFailures {
    $runtime = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
    Remove-ProbeOutputs
    $lines = @(dotnet publish $probeProject -c Release -r $runtime --self-contained -p:DisableTransitiveFrameworkReferenceDownloads=true -o $output '-clp:NoSummary' 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $lines | Where-Object { $_ -match ': error ' } | ForEach-Object { Write-Host $_ }
        return "The trimmed publish of tests/AotProbe for $runtime must succeed. It failed with the exit code $LASTEXITCODE."
    }
    $warnings = @($lines | ForEach-Object { Get-WarningKey $_ } | Where-Object { $_ } | Sort-Object -Unique)
    $warnings | Where-Object { -not (Test-Allowed $_) } | ForEach-Object { "The trimmed publish of tests/AotProbe must give no warning outside the allowed list. It gave: $_" }
    $allowedWarnings.Keys | Where-Object { $allowed = $_; -not ($warnings | Where-Object { $_.StartsWith($allowed, [StringComparison]::Ordinal) }) } | ForEach-Object { "The trimmed publish of tests/AotProbe must give each allowed warning, so that the trim step ran and the allowed list stays exact. It did not give: $_" }
}

$failures = @(
    Get-FlagFailures
    Get-ProbeFailures
)
if ($failures.Count -eq 0) { $failures = @(Get-PublishFailures) }

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "FAIL: $_" }
    Write-Error "$($failures.Count) AOT checks failed."
    exit 1
}
Write-Host "$($aotPackages.Count) AOT packages pass the checks, and the trimmed publish of tests/AotProbe gives only the allowed warnings."
