#requires -Version 7.2
[CmdletBinding(DefaultParameterSetName = 'Solution')]
param(
    [Parameter(ParameterSetName = 'Solution')]
    [string] $Solution = 'Starlights.slnx',
    [Parameter(Mandatory, ParameterSetName = 'Project')]
    [string] $Project,
    [string] $Filter = '',
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',
    [ValidateRange(1, 64)]
    [Nullable[int]] $MaxParallelTestModules,
    [ValidateNotNullOrEmpty()]
    [string] $Profile = 'default',
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-BenchmarkHash {
    param([string] $Text)
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Text)))
}

function Invoke-BenchmarkGit {
    param([string] $Root, [string[]] $Arguments)
    $PSNativeCommandUseErrorActionPreference = $false
    $output = @(& git --no-pager -C $Root @Arguments)
    if ($LASTEXITCODE -ne 0) { throw "Git command failed: git $($Arguments -join ' ')" }
    return $output
}

function Get-BenchmarkSnapshot {
    param([string] $Root)
    $commit = (Invoke-BenchmarkGit $Root @('rev-parse', 'HEAD')) -join ''
    $diff = (Invoke-BenchmarkGit $Root @('diff', 'HEAD', '--binary', '--no-ext-diff')) -join "`n"
    $untracked = @(Invoke-BenchmarkGit $Root @('-c', 'core.quotepath=false', 'ls-files', '--others', '--exclude-standard'))
    $hashes = foreach ($path in $untracked) {
        "$path`n$((Get-FileHash -LiteralPath (Join-Path $Root $path.Replace('/', '\')) -Algorithm SHA256).Hash)"
    }
    return [pscustomobject]@{
        Commit = $commit
        Dirty = ($diff.Length -gt 0 -or $untracked.Count -gt 0)
        Fingerprint = Get-BenchmarkHash ($commit + "`n" + $diff + "`n" + ($hashes -join "`n"))
    }
}

function Invoke-BenchmarkProcess {
    param([string[]] $Arguments, [string] $LogPath)
    $PSNativeCommandUseErrorActionPreference = $false
    $timer = [Diagnostics.Stopwatch]::StartNew()
    & dotnet @Arguments 2>&1 | Tee-Object -FilePath $LogPath | ForEach-Object { Write-Host $_ }
    $code = $LASTEXITCODE
    $timer.Stop()
    return [pscustomobject]@{ ExitCode = $code; Seconds = $timer.Elapsed.TotalSeconds }
}

function Read-BenchmarkTrx {
    param([string] $ResultsDirectory)
    $files = @(Get-ChildItem -LiteralPath $ResultsDirectory -Filter '*.trx' -Recurse -File)
    if ($files.Count -eq 0) { throw "No TRX reports produced in $ResultsDirectory." }
    $tests = [Collections.Generic.List[object]]::new()
    $modules = [Collections.Generic.List[object]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($file in $files) {
        $document = [xml](Get-Content -LiteralPath $file.FullName -Raw)
        $namespaces = [Xml.XmlNamespaceManager]::new($document.NameTable)
        $namespaces.AddNamespace('t', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')
        $definitions = @{}
        foreach ($definition in $document.SelectNodes('/t:TestRun/t:TestDefinitions/t:UnitTest', $namespaces)) {
            $definitions[$definition.GetAttribute('id')] = $definition
        }
        $module = [IO.Path]::GetRelativePath($ResultsDirectory, $file.DirectoryName)
        if ($module -eq '.') { $module = $file.BaseName }
        $moduleTests = [Collections.Generic.List[object]]::new()
        $results = $document.SelectNodes('//t:UnitTestResult[not(t:InnerResults/t:UnitTestResult)]', $namespaces)
        foreach ($result in $results) {
            $id = $result.GetAttribute('testId')
            if (-not $definitions.ContainsKey($id)) { throw "Missing TRX definition for $id in $($file.Name)." }
            $method = $definitions[$id].SelectSingleNode('t:TestMethod', $namespaces)
            if ($null -eq $method) { throw "Missing TRX TestMethod for $id in $($file.Name)." }
            $name = $result.GetAttribute('testName')
            $class = $method.GetAttribute('className')
            $key = Get-BenchmarkHash (ConvertTo-Json -InputObject @($module, $class, $method.GetAttribute('name'), $name) -Compress)
            if (-not $seen.Add($key)) { throw "Duplicate TRX test result: $module / $class / $name." }
            $seconds = [TimeSpan]::Parse($result.GetAttribute('duration'), [Globalization.CultureInfo]::InvariantCulture).TotalSeconds
            if ($seconds -lt 0) { throw "Negative TRX duration for $name." }
            $outcome = switch -CaseSensitive ($result.GetAttribute('outcome')) {
                'Passed' { 'Passed' }
                { $_ -in @('Failed', 'Error', 'Timeout', 'Aborted', 'NotRunnable', 'Disconnected', 'PassedButRunAborted') } { 'Failed' }
                { $_ -in @('NotExecuted', 'Inconclusive', 'Pending', 'Skipped') } { 'Skipped' }
                default { throw "Unsupported TRX outcome '$($_)' for $name." }
            }
            $test = [pscustomobject]@{
                Key = $key; Module = $module; Class = $class
                Name = $name; Seconds = $seconds; Outcome = $outcome
            }
            $tests.Add($test)
            $moduleTests.Add($test)
        }
        $times = $document.SelectSingleNode('/t:TestRun/t:Times', $namespaces)
        $summary = $document.SelectSingleNode('/t:TestRun/t:ResultSummary', $namespaces)
        if ($null -eq $times -or $null -eq $summary) { throw "Incomplete TRX report: $($file.Name)." }
        $start = [DateTimeOffset]::Parse($times.GetAttribute('start'), [Globalization.CultureInfo]::InvariantCulture)
        $finish = [DateTimeOffset]::Parse($times.GetAttribute('finish'), [Globalization.CultureInfo]::InvariantCulture)
        if ($finish -lt $start) { throw "Negative module elapsed time in $($file.Name)." }
        $modules.Add([pscustomobject]@{
            Name = $module; Seconds = ($finish - $start).TotalSeconds
            Passed = @($moduleTests | Where-Object Outcome -eq 'Passed').Count
            Failed = @($moduleTests | Where-Object Outcome -eq 'Failed').Count
            Skipped = @($moduleTests | Where-Object Outcome -eq 'Skipped').Count
            Outcome = $summary.GetAttribute('outcome')
        })
    }
    if ($tests.Count -eq 0) { throw 'TRX reports contain no test cases.' }
    return [pscustomobject]@{ Tests = @($tests.ToArray()); Modules = @($modules.ToArray()) }
}

function Get-BenchmarkMedian {
    param([double[]] $Values)
    if ($Values.Count -eq 0) { throw 'Cannot calculate a median without samples.' }
    $ordered = @($Values | Sort-Object)
    $middle = [int][Math]::Floor($ordered.Count / 2)
    if ($ordered.Count % 2) { return $ordered[$middle] }
    return ($ordered[$middle - 1] + $ordered[$middle]) / 2
}

function Compare-BenchmarkRuns {
    param($Current, [object[]] $History)
    $baseline = @($History | Where-Object {
        $_.SchemaVersion -eq 1 -and $_.Status -eq 'Passed' -and $_.SnapshotStable -and
        $_.ComparisonKey -ceq $Current.ComparisonKey
    } | Sort-Object StartedUtc -Descending | Select-Object -First 5)
    $changes = [Collections.Generic.List[object]]::new()
    $new = @()
    $removed = @()
    $median = $null
    if ($baseline.Count -gt 0 -and $Current.Status -eq 'Passed' -and $Current.SnapshotStable) {
        $median = Get-BenchmarkMedian @($baseline | ForEach-Object { $_.Test.Seconds })
        $previousKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($test in $baseline[0].Tests) { [void]$previousKeys.Add($test.Key) }
        $currentKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($test in $Current.Tests) { [void]$currentKeys.Add($test.Key) }
        $new = @($Current.Tests | Where-Object { -not $previousKeys.Contains($_.Key) })
        $removed = @($baseline[0].Tests | Where-Object { -not $currentKeys.Contains($_.Key) })
        $samplesByKey = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
        foreach ($run in $baseline) {
            foreach ($test in $run.Tests | Where-Object Outcome -eq 'Passed') {
                if (-not $samplesByKey.ContainsKey($test.Key)) {
                    $samplesByKey[$test.Key] = [Collections.Generic.List[double]]::new()
                }
                $samplesByKey[$test.Key].Add([double]$test.Seconds)
            }
        }
        foreach ($test in $Current.Tests | Where-Object Outcome -eq 'Passed') {
            if (-not $samplesByKey.ContainsKey($test.Key)) { continue }
            $samples = $samplesByKey[$test.Key]
            $previous = Get-BenchmarkMedian $samples.ToArray()
            $delta = $test.Seconds - $previous
            $percent = if ($previous -gt 0) { 100 * $delta / $previous } else { $null }
            $changes.Add([pscustomobject]@{
                Module = $test.Module; Name = "$($test.Class).$($test.Name)"
                Seconds = $test.Seconds; BaselineSeconds = $previous; DeltaSeconds = $delta; Percent = $percent
                Samples = $samples.Count
                Regression = ($samples.Count -ge 3 -and $delta -gt 0.5 -and $delta -gt 0.2 * $previous)
            })
        }
    }
    return [pscustomobject]@{
        BaselineRuns = @($baseline); SuiteMedianSeconds = $median
        NewTests = @($new); RemovedTests = @($removed); Changes = @($changes.ToArray())
    }
}

function ConvertTo-BenchmarkCell {
    param($Value)
    return ([string]$Value).Replace('|', '\|').Replace("`r", ' ').Replace("`n", ' ').Replace('`', "'")
}

function Format-BenchmarkSeconds {
    param([double] $Value)
    return $Value.ToString('0.000', [Globalization.CultureInfo]::InvariantCulture)
}

function Write-BenchmarkSummary {
    param($Run, $Comparison, [string] $Path)
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add("# Test benchmark: $($Run.Id)")
    $lines.Add('')
    $lines.Add("- Status: $($Run.Status)")
    $lines.Add("- Profile: $(ConvertTo-BenchmarkCell $Run.Settings.Profile)")
    $lines.Add("- Target: $(ConvertTo-BenchmarkCell $Run.Settings.Target)")
    $lines.Add("- Filter: $(ConvertTo-BenchmarkCell $Run.Settings.Filter)")
    $lines.Add("- Commit: $($Run.Snapshot.Commit); dirty: $($Run.Snapshot.Dirty); stable during run: $($Run.SnapshotStable)")
    $lines.Add("- Source fingerprint: $($Run.Snapshot.Fingerprint)")
    $lines.Add("- Build/restore wall time: $(Format-BenchmarkSeconds $Run.Build.Seconds)s; exit: $($Run.Build.ExitCode)")
    $lines.Add("- Test wall time: $(Format-BenchmarkSeconds $Run.Test.Seconds)s; exit: $($Run.Test.ExitCode)")
    $lines.Add("- Passed: $($Run.Counts.Passed), Failed: $($Run.Counts.Failed), Skipped: $($Run.Counts.Skipped)")
    $lines.Add("- Machine: $(ConvertTo-BenchmarkCell $Run.Settings.Machine); SDK: $($Run.Settings.Sdk); configuration: $($Run.Settings.Configuration); max parallel modules: $($Run.Settings.MaxParallelTestModules)")
    if ($Run.Error) { $lines.Add("- Error: $(ConvertTo-BenchmarkCell $Run.Error)") }
    if (-not $Run.SnapshotStable) { $lines.Add('- WARNING: sources changed during execution; this run is excluded from timing baselines.') }
    $lines.Add('')
    $lines.Add('Test wall time excludes the separately measured build/restore. Module elapsed times come from TRX; summed test durations are not wall time. TRX does not separate setup/body/teardown.')
    $lines.Add('Opt-in SQL/browser journeys remain opt-in. A successful default run with skips is not acceptance of those journeys.')
    $lines.Add('')
    $lines.Add('## Modules')
    $lines.Add('| Module | TRX elapsed (s) | Passed | Failed | Skipped |')
    $lines.Add('|---|---:|---:|---:|---:|')
    foreach ($module in $Run.Modules | Sort-Object Seconds -Descending) {
        $lines.Add("| $(ConvertTo-BenchmarkCell $module.Name) | $(Format-BenchmarkSeconds $module.Seconds) | $($module.Passed) | $($module.Failed) | $($module.Skipped) |")
    }
    $lines.Add('')
    $lines.Add('## Slowest tests')
    $lines.Add('| Module | Test | Duration (s) | Outcome |')
    $lines.Add('|---|---|---:|---|')
    foreach ($test in $Run.Tests | Sort-Object Seconds -Descending | Select-Object -First 15) {
        $lines.Add("| $(ConvertTo-BenchmarkCell $test.Module) | $(ConvertTo-BenchmarkCell "$($test.Class).$($test.Name)") | $(Format-BenchmarkSeconds $test.Seconds) | $($test.Outcome) |")
    }
    $lines.Add('')
    $lines.Add('## Comparison')
    if ($null -eq $Comparison.SuiteMedianSeconds) {
        $lines.Add('No comparison available: a successful, source-stable run and matching successful history are required.')
    } else {
        $lines.Add("Baseline: latest $($Comparison.BaselineRuns.Count) comparable successful run(s); median suite wall time $(Format-BenchmarkSeconds $Comparison.SuiteMedianSeconds)s.")
        $lines.Add("Suite wall-time delta: $(Format-BenchmarkSeconds ($Run.Test.Seconds - $Comparison.SuiteMedianSeconds))s.")
        $latest = $Comparison.BaselineRuns[0]
        $lines.Add("Latest baseline counts: Passed $($latest.Counts.Passed), Failed $($latest.Counts.Failed), Skipped $($latest.Counts.Skipped).")
        $lines.Add("New tests: $($Comparison.NewTests.Count); removed tests: $($Comparison.RemovedTests.Count). Count, skip or test-set changes can explain apparent speedups.")
        foreach ($test in $Comparison.NewTests) { $lines.Add("- Added: $(ConvertTo-BenchmarkCell "$($test.Module) / $($test.Class).$($test.Name)")") }
        foreach ($test in $Comparison.RemovedTests) { $lines.Add("- Removed: $(ConvertTo-BenchmarkCell "$($test.Module) / $($test.Class).$($test.Name)")") }
        foreach ($direction in @('Regressions', 'Improvements')) {
            $lines.Add('')
            $lines.Add("### Largest $($direction.ToLowerInvariant())")
            $lines.Add('| Module | Test | Now (s) | Median (s) | Delta (s) | Samples | Regression flag |')
            $lines.Add('|---|---|---:|---:|---:|---:|---|')
            $rows = if ($direction -eq 'Regressions') {
                @($Comparison.Changes | Where-Object DeltaSeconds -gt 0 | Sort-Object DeltaSeconds -Descending)
            } else {
                @($Comparison.Changes | Where-Object DeltaSeconds -lt 0 | Sort-Object DeltaSeconds)
            }
            foreach ($change in $rows | Select-Object -First 10) {
                $lines.Add("| $(ConvertTo-BenchmarkCell $change.Module) | $(ConvertTo-BenchmarkCell $change.Name) | $(Format-BenchmarkSeconds $change.Seconds) | $(Format-BenchmarkSeconds $change.BaselineSeconds) | $(Format-BenchmarkSeconds $change.DeltaSeconds) | $($change.Samples) | $($change.Regression) |")
            }
        }
        $lines.Add('')
        $lines.Add('Regression flags require at least three prior per-test samples and increases exceeding both 20% and 500ms. Fewer samples are provisional; flags do not fail the run.')
    }
    $lines.Add('')
    $lines.Add('## Recent comparable history')
    $lines.Add('| Started (UTC) | Commit | Build/restore (s) | Test wall (s) | Passed | Skipped |')
    $lines.Add('|---|---|---:|---:|---:|---:|')
    foreach ($previous in $Comparison.BaselineRuns) {
        $lines.Add("| $($previous.StartedUtc) | $($previous.Snapshot.Commit) | $(Format-BenchmarkSeconds $previous.Build.Seconds) | $(Format-BenchmarkSeconds $previous.Test.Seconds) | $($previous.Counts.Passed) | $($previous.Counts.Skipped) |")
    }
    Set-Content -LiteralPath $Path -Value $lines.ToArray() -Encoding utf8
}

function Invoke-TestBenchmark {
    param(
        [string] $Solution = 'Starlights.slnx', [string] $Project, [string] $Filter = '',
        [string] $Configuration = 'Debug',
        [ValidateRange(1, 64)]
        [Nullable[int]] $MaxParallelTestModules,
        [string] $Profile = 'default', [string] $OutputDirectory
    )
    $root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
    $target = if ($Project) { $Project } else { $Solution }
    $targetPath = (Resolve-Path -LiteralPath ([IO.Path]::GetFullPath($target, $root))).Path
    if (-not $targetPath.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The benchmark target must belong to this repository.'
    }
    if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root 'artifacts\test-benchmarks' }
    $OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory, $root)
    $id = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $directory = Join-Path $OutputDirectory $id
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    Push-Location $root
    try {
        if ($directory.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            & git --no-pager check-ignore -q -- $directory
            if ($LASTEXITCODE -ne 0) { throw 'Benchmark output inside the repository must be git-ignored; use artifacts\test-benchmarks.' }
        }
        $sdk = (& dotnet --version) -join ''
        if ($LASTEXITCODE -ne 0) { throw 'Unable to determine the active .NET SDK.' }
        $settings = [ordered]@{
            Target = [IO.Path]::GetRelativePath($root, $targetPath)
            TargetKind = $(if ($Project) { 'project' } else { 'solution' })
            Filter = $Filter; Configuration = $Configuration; Profile = $Profile
            MaxParallelTestModules = $(if ($null -eq $MaxParallelTestModules) { 'default' } else { $MaxParallelTestModules })
            Machine = [Environment]::MachineName; OS = [Environment]::OSVersion.VersionString
            Architecture = [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString()
            LogicalProcessors = [Environment]::ProcessorCount; Sdk = $sdk
            PowerShell = $PSVersionTable.PSVersion.ToString()
            TestEnvironmentVariableNames = @(Get-ChildItem Env: | Where-Object Name -Match '^(STARLIGHTS_|INTEGRATION_)' |
                Select-Object -ExpandProperty Name | Sort-Object)
            HarnessSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
        }
        $run = [pscustomobject]@{
            SchemaVersion = 1; Id = $id; StartedUtc = [DateTime]::UtcNow.ToString('o')
            Status = 'Running'; Error = $null; Snapshot = Get-BenchmarkSnapshot $root; SnapshotStable = $false
            Settings = [pscustomobject]$settings
            ComparisonKey = Get-BenchmarkHash (ConvertTo-Json $settings -Depth 8 -Compress)
            Build = [pscustomobject]@{ ExitCode = $null; Seconds = 0.0 }
            Test = [pscustomobject]@{ ExitCode = $null; Seconds = 0.0 }
            Counts = [pscustomobject]@{ Total = 0; Passed = 0; Failed = 0; Skipped = 0 }
            Modules = @(); Tests = @()
        }
        $exitCode = 1
        try {
            $run.Build = Invoke-BenchmarkProcess @('build', $targetPath, '--configuration', $Configuration, '--nologo') (Join-Path $directory 'build.log')
            if ($run.Build.ExitCode -ne 0) {
                $exitCode = $run.Build.ExitCode
                throw "Build/restore failed with exit code $exitCode. See build.log."
            }
            $results = Join-Path $directory 'results'
            New-Item -ItemType Directory -Path $results | Out-Null
            $arguments = @('test', "--$($settings.TargetKind)", $targetPath, '--no-build', '--configuration', $Configuration,
                '--report-trx', '--results-directory', $results,
                '--results-directory-layout', 'per-module', '--no-artifact-post-processing', '--output', 'Minimal')
            if ($null -ne $MaxParallelTestModules) { $arguments += @('--max-parallel-test-modules', "$MaxParallelTestModules") }
            if ($Filter) { $arguments += @('--filter', $Filter) }
            $run.Test = Invoke-BenchmarkProcess $arguments (Join-Path $directory 'test.log')
            $data = Read-BenchmarkTrx $results
            $run.Tests = $data.Tests
            $run.Modules = $data.Modules
            $run.Counts = [pscustomobject]@{
                Total = $run.Tests.Count
                Passed = @($run.Tests | Where-Object Outcome -eq 'Passed').Count
                Failed = @($run.Tests | Where-Object Outcome -eq 'Failed').Count
                Skipped = @($run.Tests | Where-Object Outcome -eq 'Skipped').Count
            }
            if ($run.Test.ExitCode -ne 0 -or $run.Counts.Failed -gt 0 -or
                @($run.Modules | Where-Object { $_.Outcome -notin @('Completed', 'Passed') }).Count -gt 0) {
                if ($run.Test.ExitCode -ne 0) { $exitCode = $run.Test.ExitCode }
                throw 'Test execution failed. See test.log and the retained TRX reports.'
            }
            if ($run.Counts.Passed -eq 0) { throw 'No tests passed; an all-skipped run is not a successful benchmark.' }
            $run.Status = 'Passed'
            $exitCode = 0
        } catch {
            $run.Status = 'Failed'
            $run.Error = $_.Exception.Message
            Write-Warning $run.Error
        }
        $after = Get-BenchmarkSnapshot $root
        $run.SnapshotStable = $run.Snapshot.Fingerprint -ceq $after.Fingerprint
        $run | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $directory 'run.json') -Encoding utf8
        $history = [Collections.Generic.List[object]]::new()
        foreach ($file in Get-ChildItem -Path (Join-Path $OutputDirectory '*\run.json') -File) {
            if ($file.Directory.Name -ceq $id) { continue }
            try {
                $previous = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
                if ($previous.SchemaVersion -ne 1) { throw 'Unsupported benchmark schema.' }
                foreach ($property in @('Status', 'SnapshotStable', 'ComparisonKey', 'StartedUtc', 'Tests', 'Counts', 'Build', 'Test', 'Snapshot')) {
                    if ($null -eq $previous.PSObject.Properties[$property]) { throw "Missing benchmark field '$property'." }
                }
                $history.Add($previous)
            } catch {
                Write-Warning "Ignoring invalid benchmark history '$($file.FullName)': $($_.Exception.Message)"
            }
        }
        $comparison = Compare-BenchmarkRuns $run $history.ToArray()
        Write-BenchmarkSummary $run $comparison (Join-Path $directory 'summary.md')
        Write-Host "Passed: $($run.Counts.Passed), Failed: $($run.Counts.Failed), Skipped: $($run.Counts.Skipped)"
        Write-Host "Build/restore: $(Format-BenchmarkSeconds $run.Build.Seconds)s; tests: $(Format-BenchmarkSeconds $run.Test.Seconds)s"
        Write-Host "Benchmark: $(Join-Path $directory 'summary.md')"
        if (-not $run.SnapshotStable) { Write-Warning 'Sources changed during execution; this run will not be used as a baseline.' }
        return $exitCode
    } finally {
        Pop-Location
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    $code = Invoke-TestBenchmark @PSBoundParameters
    exit $code
}
