#!/usr/bin/env pwsh
# Builds MsgHatch.slnx one time, then runs each unit test project with coverage and --no-build, so each project
# builds only one time. Writes the HTML report to artifacts/coverage.
# With -IncludeIntegration, it also runs each integration test project with a server set: its folder, or the folder of an
# integration test project that it references, has appsettings.Local.json. Such a project also runs with --no-build.
# With -IncludeContainerIntegration, it also runs each integration test project that does not set IntegrationNeedsAccount
# to true in its project file (D592). A project with a server set uses its server, and a project with no server set
# starts its container with Testcontainers.
# Fails when the line coverage of the production code is less than -MinimumLineCoverage percent, or when the line
# coverage of an assembly is less than -MinimumAssemblyLineCoverage percent (D593).
param(
    [double]$MinimumLineCoverage = 90,
    [double]$MinimumAssemblyLineCoverage = 0,
    [switch]$IncludeIntegration,
    [switch]$IncludeContainerIntegration)

$ErrorActionPreference = 'Stop'
$tests = Join-Path $PSScriptRoot 'tests'
$output = Join-Path $PSScriptRoot 'artifacts/coverage'
$raw = Join-Path $output 'raw'
Remove-Item $output -Recurse -Force -ErrorAction Ignore

function Test-ServerSetting([IO.FileInfo]$project) {
    $referenced = (Select-Xml -Path $project.FullName -XPath '//ProjectReference/@Include').Node.Value |
        Where-Object { $_ -like '*.Tests.Integration.csproj' } |
        ForEach-Object { Split-Path (Join-Path $project.DirectoryName $_) }
    return [bool](@($project.DirectoryName) + @($referenced) | Where-Object { Test-Path (Join-Path $_ 'appsettings.Local.json') })
}

function Test-NeedsAccount([IO.FileInfo]$project) {
    return 'true' -eq (Select-Xml -Path $project.FullName -XPath '//IntegrationNeedsAccount').Node.InnerText
}

function Get-IntegrationProjects([bool]$withServer, [bool]$withContainer) {
    Get-ChildItem $tests -Recurse -Filter '*.Tests.Integration.csproj' | Where-Object {
        ($withServer -and (Test-ServerSetting $_)) -or ($withContainer -and -not (Test-NeedsAccount $_))
    }
}

dotnet tool restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build (Join-Path $PSScriptRoot 'MsgHatch.slnx')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$projects = @(Get-ChildItem $tests -Recurse -Filter '*.Tests.Unit.csproj')
if ($IncludeIntegration -or $IncludeContainerIntegration) {
    $integration = @(Get-IntegrationProjects $IncludeIntegration $IncludeContainerIntegration)
    Write-Host "Integration test projects: $(($integration.BaseName | Sort-Object) -join ', ')"
    $projects += $integration
}

foreach ($project in $projects) {
    dotnet test $project.FullName --no-build --collect 'XPlat Code Coverage' --results-directory $raw
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

dotnet reportgenerator "-reports:$raw/*/coverage.cobertura.xml" "-targetdir:$output" '-reporttypes:Html;TextSummary;JsonSummary'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$report = Join-Path $output 'index.html'
$summary = Get-Content (Join-Path $output 'Summary.json') -Raw | ConvertFrom-Json
$lineCoverage = $summary.summary.linecoverage
Write-Host "Line coverage: $lineCoverage %. Report: $report"
$failures = @()
if ($lineCoverage -lt $MinimumLineCoverage) {
    $failures += "The line coverage must be $MinimumLineCoverage % or more. It is $lineCoverage %. The report $report shows the lines with no test."
}

$below = @($summary.coverage.assemblies | Where-Object { $_.coverage -lt $MinimumAssemblyLineCoverage } | Sort-Object coverage)
if ($below.Count -gt 0) {
    $figures = ($below | ForEach-Object { "$($_.name) $($_.coverage) %" }) -join ', '
    $failures += "The line coverage of each assembly must be $MinimumAssemblyLineCoverage % or more. $($below.Count) assemblies have less: $figures. The report $report shows the lines with no test."
}

foreach ($failure in $failures) { Write-Error $failure -ErrorAction Continue }
if ($failures.Count -gt 0) { exit 1 }
