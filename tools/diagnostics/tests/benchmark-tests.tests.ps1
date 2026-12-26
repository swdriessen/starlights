#requires -Version 7.2
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '..\benchmark-tests.ps1')

$folder = Join-Path ([IO.Path]::GetTempPath()) ("starlights-benchmark-tests-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null

function Assert-Equal {
    param([string] $Name, $Actual, $Expected)
    if ($Actual -cne $Expected) { throw "$Name expected '$Expected', got '$Actual'." }
    Write-Output "PASS $Name"
}

function Assert-Throws {
    param([string] $Name, [scriptblock] $Action, [string] $Message)
    $failure = $null
    try { & $Action | Out-Null } catch { $failure = $_.Exception.Message }
    if (-not $failure -or $failure -notlike "*$Message*") { throw "$Name expected '$Message', got '$failure'." }
    Write-Output "PASS $Name"
}

function Write-TrxFixture {
    param([string] $Path, [string] $Outcome = 'Passed', [string] $Duration = '00:00:01.2500000')
    @"
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Times start="2026-01-01T10:00:00Z" finish="2026-01-01T10:00:03Z" />
  <Results>
    <UnitTestResult testId="one" testName="Case (1)" duration="$Duration" outcome="$Outcome" />
    <UnitTestResult testId="two" testName="Case (2)" duration="00:00:00" outcome="NotExecuted" />
  </Results>
  <TestDefinitions>
    <UnitTest id="one"><TestMethod className="Fixture.Tests" name="Case" /></UnitTest>
    <UnitTest id="two"><TestMethod className="Fixture.Tests" name="Case" /></UnitTest>
  </TestDefinitions>
  <ResultSummary outcome="Completed" />
</TestRun>
"@ | Set-Content -LiteralPath $Path -Encoding utf8
}

function New-RunFixture {
    param([double] $Seconds = 1.0, [string] $Key = 'same-profile', [string] $Status = 'Passed')
    return [pscustomobject]@{
        SchemaVersion = 1; Status = $Status; SnapshotStable = $true; ComparisonKey = $Key
        Id = [guid]::NewGuid().ToString('N'); StartedUtc = '2026-01-01T10:00:00Z'; Error = $null
        Snapshot = [pscustomobject]@{ Commit = 'fixture'; Dirty = $true; Fingerprint = 'source-fingerprint' }
        Settings = [pscustomobject]@{
            Profile = 'test'; Target = 'fixture.csproj'; Filter = ''; Machine = 'test-machine'; Sdk = '11.0.100'
            Configuration = 'Debug'; MaxParallelTestModules = 1
        }
        Build = [pscustomobject]@{ Seconds = 2.0; ExitCode = 0 }
        Test = [pscustomobject]@{ Seconds = $Seconds; ExitCode = 0 }
        Counts = [pscustomobject]@{ Total = 1; Passed = 1; Failed = 0; Skipped = 0 }
        Modules = @()
        Tests = @([pscustomobject]@{
            Key = 'case-one'; Module = 'fixture'; Class = 'Fixture.Tests'; Name = 'Case | first'
            Seconds = $Seconds; Outcome = 'Passed'
        })
    }
}

try {
    $results = Join-Path $folder 'results'
    New-Item -ItemType Directory -Path $results | Out-Null
    $trx = Join-Path $results 'fixture.trx'
    Write-TrxFixture $trx
    $parsed = Read-BenchmarkTrx $results
    Assert-Equal 'TRX data rows remain separate cases' $parsed.Tests.Count 2
    Assert-Equal 'TRX durations are parsed precisely' $parsed.Tests[0].Seconds 1.25
    Assert-Equal 'TRX skipped cases remain visible' $parsed.Tests[1].Outcome 'Skipped'
    Assert-Equal 'module wall time is not summed test time' $parsed.Modules[0].Seconds 3.0
    $originalKey = $parsed.Tests[0].Key
    Write-TrxFixture $trx -Duration '00:00:02'
    Assert-Equal 'test identity is independent of timing' (Read-BenchmarkTrx $results).Tests[0].Key $originalKey

    Copy-Item -LiteralPath $trx -Destination (Join-Path $results 'duplicate.trx')
    # Keep the module path the same while varying the report filename.
    New-Item -ItemType Directory -Path (Join-Path $results 'module') | Out-Null
    Move-Item -LiteralPath $trx -Destination (Join-Path $results 'module\first.trx')
    Move-Item -LiteralPath (Join-Path $results 'duplicate.trx') -Destination (Join-Path $results 'module\second.trx')
    Assert-Throws 'duplicate report cases are not double-counted' { Read-BenchmarkTrx $results } 'Duplicate TRX'
    Remove-Item -LiteralPath (Join-Path $results 'module\second.trx')
    $trx = Join-Path $results 'module\first.trx'
    Write-TrxFixture $trx -Outcome 'Unexpected'
    Assert-Throws 'unknown outcomes fail explicitly' { Read-BenchmarkTrx $results } 'Unsupported TRX outcome'
    Write-TrxFixture $trx -Duration '-00:00:01'
    Assert-Throws 'negative durations fail explicitly' { Read-BenchmarkTrx $results } 'Negative TRX duration'
    $empty = Join-Path $folder 'empty'
    New-Item -ItemType Directory -Path $empty | Out-Null
    Assert-Throws 'missing reports cannot be a successful benchmark' { Read-BenchmarkTrx $empty } 'No TRX'

    Assert-Equal 'odd median' (Get-BenchmarkMedian @(9, 1, 3)) 3.0
    Assert-Equal 'even median' (Get-BenchmarkMedian @(8, 2, 4, 6)) 5.0
    $current = New-RunFixture 1.7
    $history = @((New-RunFixture 1), (New-RunFixture 1.2), (New-RunFixture 1.1),
        (New-RunFixture 100 -Status 'Failed'), (New-RunFixture 100 -Key 'other-profile'))
    $unstable = New-RunFixture 100
    $unstable.SnapshotStable = $false
    $comparison = Compare-BenchmarkRuns $current @($history + $unstable)
    Assert-Equal 'failed, mismatched and unstable history excluded' $comparison.BaselineRuns.Count 3
    Assert-Equal 'historical median rather than last run' $comparison.Changes[0].BaselineSeconds 1.1
    Assert-Equal 'three samples and both thresholds flag a regression' $comparison.Changes[0].Regression $true
    Assert-Equal 'one sample remains provisional' (Compare-BenchmarkRuns $current @($history[0])).Changes[0].Regression $false
    Assert-Equal 'relative threshold alone is insufficient' (Compare-BenchmarkRuns (New-RunFixture 1.4) @($history[0], $history[0], $history[0])).Changes[0].Regression $false
    Assert-Equal 'absolute threshold alone is insufficient' (Compare-BenchmarkRuns (New-RunFixture 101) @((New-RunFixture 100), (New-RunFixture 100), (New-RunFixture 100))).Changes[0].Regression $false
    $current.Tests[0].Key = 'new-case'
    $comparison = Compare-BenchmarkRuns $current @($history[0])
    Assert-Equal 'new tests are reported' $comparison.NewTests.Count 1
    Assert-Equal 'removed tests are reported' $comparison.RemovedTests.Count 1
    $summary = Join-Path $folder 'summary.md'
    Write-BenchmarkSummary $current $comparison $summary
    if ((Get-Content -LiteralPath $summary -Raw) -notmatch 'Case \\\| first') { throw 'Markdown table values were not escaped.' }
    Write-Output 'PASS Markdown table escaping'

    $script:fakeMode = 'build-failure'
    function global:dotnet {
        if ($args[0] -eq '--version') { $global:LASTEXITCODE = 0; return '11.0.100' }
        if ($args[0] -eq 'build') {
            $global:LASTEXITCODE = if ($script:fakeMode -eq 'build-failure') { 37 } else { 0 }
            return 'Fixture build output'
        }
        $script:testArguments = @($args)
        if ($script:fakeMode -in @('success', 'test-failure')) {
            $index = [Array]::IndexOf($args, '--results-directory')
            $outcome = if ($script:fakeMode -eq 'test-failure') { 'Failed' } else { 'Passed' }
            Write-TrxFixture (Join-Path $args[$index + 1] 'fixture.trx') -Outcome $outcome
            $global:LASTEXITCODE = if ($script:fakeMode -eq 'test-failure') { 5 } else { 0 }
        } else {
            $global:LASTEXITCODE = 0
        }
    }
    $script:fakeMode = 'success'
    $output = Join-Path $folder 'default-parallelism'
    $code = Invoke-TestBenchmark -Configuration Release -Profile final-qa -OutputDirectory $output
    Assert-Equal 'final QA command succeeds with default parallelism' $code 0
    Assert-Equal 'default command omits the module parallelism override' ($script:testArguments -contains '--max-parallel-test-modules') $false
    $record = Get-ChildItem -Path (Join-Path $output '*\run.json') | Get-Content -Raw | ConvertFrom-Json
    Assert-Equal 'default parallelism is recorded explicitly' $record.Settings.MaxParallelTestModules 'default'
    Assert-Equal 'final QA uses Release configuration' $record.Settings.Configuration 'Release'
    Assert-Equal 'final QA selects the full solution' $record.Settings.TargetKind 'solution'

    $output = Join-Path $folder 'explicit-parallelism'
    $code = Invoke-TestBenchmark -MaxParallelTestModules 3 -OutputDirectory $output
    Assert-Equal 'explicit diagnostic override succeeds' $code 0
    $index = [Array]::IndexOf($script:testArguments, '--max-parallel-test-modules')
    Assert-Equal 'explicit override includes the module parallelism flag' ($index -ge 0) $true
    Assert-Equal 'explicit override forwards the requested value' $script:testArguments[$index + 1] '3'
    $record = Get-ChildItem -Path (Join-Path $output '*\run.json') | Get-Content -Raw | ConvertFrom-Json
    Assert-Equal 'explicit parallelism remains distinguishable in history' $record.Settings.MaxParallelTestModules 3

    foreach ($case in @(
        @{ Mode = 'build-failure'; Code = 37; Text = 'Build/restore failed' },
        @{ Mode = 'test-failure'; Code = 5; Text = 'Test execution failed' },
        @{ Mode = 'no-reports'; Code = 1; Text = 'No TRX reports' }
    )) {
        $script:fakeMode = $case.Mode
        $output = Join-Path $folder $case.Mode
        $code = Invoke-TestBenchmark -Project 'src\modules\characters\Modules.Characters.Tests\Modules.Characters.Tests.csproj' -OutputDirectory $output
        Assert-Equal "$($case.Mode) returns a failure exit code" $code $case.Code
        $record = Get-ChildItem -Path (Join-Path $output '*\run.json') | Get-Content -Raw | ConvertFrom-Json
        Assert-Equal "$($case.Mode) persists failure status" $record.Status 'Failed'
        if ($record.Error -notlike "*$($case.Text)*") { throw "$($case.Mode) did not preserve the actionable failure." }
        Assert-Equal "$($case.Mode) retains a Markdown report" @(Get-ChildItem -Path (Join-Path $output '*\summary.md')).Count 1
    }
} finally {
    if (Test-Path function:\global:dotnet) { Remove-Item function:\global:dotnet }
    Remove-Item -LiteralPath $folder -Recurse
}
