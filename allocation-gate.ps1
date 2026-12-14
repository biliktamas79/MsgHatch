#!/usr/bin/env pwsh
# The allocation gate (D583). Runs each benchmark project tests/*.Tests.Performance that git tracks, one at a time, in
# Release with the short job of BenchmarkDotNet and its JSON export, and compares the allocated bytes of each operation
# with the limits of tests/allocation-budget.json. The key of a row is the class, the method, and the [Params] values of
# a benchmark. A class with [SimpleJob] runs with its own job and with the short job, so its row has 2 results, and each
# result must hold. Fails when a run ends with an exit code that is not 0, when a row has no result (for example a result
# NA), when a figure is above its limit, or when a result has no row and no exclusion.
$ErrorActionPreference = 'Stop'
$budgetPath = Join-Path $PSScriptRoot 'tests/allocation-budget.json'
$budget = Get-Content $budgetPath -Raw | ConvertFrom-Json
$output = Join-Path $PSScriptRoot 'artifacts/allocation-gate'
Remove-Item $output -Recurse -Force -ErrorAction Ignore

$projects = @(git -C $PSScriptRoot ls-files 'tests/*.Tests.Performance/*.csproj')
if ($LASTEXITCODE -ne 0 -or $projects.Count -eq 0) {
    Write-Error 'git ls-files must list the benchmark projects tests/*.Tests.Performance/*.csproj. It lists none.'
}

foreach ($project in $projects) {
    $name = [IO.Path]::GetFileNameWithoutExtension($project)
    $watch = [Diagnostics.Stopwatch]::StartNew()
    dotnet run -c Release --project (Join-Path $PSScriptRoot $project) -- --filter '*' --job short --exporters json --artifacts (Join-Path $output $name)
    $exitCode = $LASTEXITCODE
    Write-Host "$name ran for $([int]$watch.Elapsed.TotalSeconds) s with the exit code $exitCode."
    if ($exitCode -ne 0) {
        Write-Error "The run of $name must end with the exit code 0. It ended with $exitCode."
    }
}

$results = @{}
foreach ($report in Get-ChildItem $output -Recurse -Filter '*-report-full-compressed.json') {
    foreach ($benchmark in (Get-Content $report.FullName -Raw | ConvertFrom-Json).Benchmarks) {
        $key = "$($benchmark.Type).$($benchmark.Method)($($benchmark.Parameters))"
        if (-not $results.ContainsKey($key)) { $results[$key] = [Collections.Generic.List[object]]::new() }
        $results[$key].Add($benchmark.Memory.BytesAllocatedPerOperation)
    }
}

function Format-Figures($figures) { $figures.Count -eq 0 ? 'none' : (($figures | ForEach-Object { $null -eq $_ ? 'NA' : "$_ B" }) -join ', ') }

$none = [Collections.Generic.List[object]]::new()
$failures = [Collections.Generic.List[string]]::new()
$known = @{}
foreach ($row in $budget.rows) {
    $key = "$($row.benchmark)($($row.params))"
    $known[$key] = $true
    $figures = $results.ContainsKey($key) ? $results[$key] : $none
    if ($figures.Count -eq 0 -or $figures.Contains($null)) {
        $failures.Add("The row $key must have a result. The run gave $(Format-Figures $figures).")
        continue
    }

    $highest = ($figures | Measure-Object -Maximum).Maximum
    Write-Host "$key`: $(Format-Figures $figures), limit $($row.limit) B"
    if ($highest -gt $row.limit) {
        $failures.Add("The bytes of $key must be at most $($row.limit) B. The run gave $(Format-Figures $figures).")
    }
}

foreach ($exclusion in $budget.excluded) {
    $key = "$($exclusion.benchmark)($($exclusion.params))"
    $known[$key] = $true
    Write-Host "$key`: $(Format-Figures ($results.ContainsKey($key) ? $results[$key] : $none)), excluded: $($exclusion.reason)"
}

foreach ($key in $results.Keys | Where-Object { -not $known[$_] } | Sort-Object) {
    $failures.Add("The result $key must have a row or an exclusion in tests/allocation-budget.json. It has neither, with $(Format-Figures $results[$key]).")
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host $_ }
    Write-Error "The allocation gate fails with $($failures.Count) failures. Rows: $(@($budget.rows).Count), exclusions: $(@($budget.excluded).Count), results: $($results.Count)."
}

Write-Host "The allocation gate passes. Rows: $(@($budget.rows).Count), exclusions: $(@($budget.excluded).Count), results: $($results.Count)."
