$ErrorActionPreference = 'Stop'
$checker = Join-Path $PSScriptRoot '..\check-local-request-records.ps1'
$folder = Join-Path ([System.IO.Path]::GetTempPath()) ("starlights-record-test-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $folder | Out-Null
$specificationPath = Join-Path $folder 'specification.md'
$statusPath = Join-Path $folder 'status.md'
$reviewPath = Join-Path $folder 'specification-review.md'
$rulesPath = Join-Path $folder 'ruleset-review.md'

function Write-Fixture {
    Set-Content -LiteralPath $specificationPath -Value "- Specification-Revision: 1`n`nApproved scope." -Encoding utf8
    $hash = (Get-FileHash -LiteralPath $specificationPath -Algorithm SHA256).Hash
    $common = "- Specification-Revision: 1`n- Specification-SHA256: $hash`n- Author-Execution: author-1`n- Reviewer-Execution: reviewer-2"
    Set-Content -LiteralPath $statusPath -Value "- Specification-Approval: agent`n$common" -Encoding utf8
    Set-Content -LiteralPath $reviewPath -Value "- Verdict: approved`n$common" -Encoding utf8
}

function Assert-Result {
    param([string] $Name, [bool] $Expected, [switch] $RequireRulesEvidence)
    $passed = $false
    $failure = ''
    try {
        & $checker -RequestFolder $folder -RequireRulesEvidence:$RequireRulesEvidence | Out-Null
        $passed = $true
    } catch {
        $passed = $false
        $failure = $_.Exception.Message
    }
    if ($passed -ne $Expected) {
        throw "Unexpected checker result for '$Name': $passed. $failure"
    }
    Write-Output "PASS $Name"
}

try {
    Write-Fixture
    Assert-Result 'matching independent approval' $true
    $output = & $checker -RequestFolder $folder
    if (-not ($output -match 'Rules evidence was not checked')) {
        throw 'Checker did not report that optional rules evidence was skipped.'
    }
    Write-Output 'PASS unchecked rules evidence is reported'

    Write-Fixture
    Set-Content -LiteralPath $statusPath -Value @(
        '**F05 completion: unknown** — awaiting required gates.',
        '',
        '## Agent overview',
        '| Agent | Model | Status | Current work |',
        '|---|---|---|---|',
        '| QA | unknown | ⏸️ pending | Not started. |',
        '',
        '## Work overview',
        '| Work code | Name | Size | Status |',
        '|---|---|---|---|',
        '| F05-US01 | Fighter progression | unknown | Pending. |'
    ) -Encoding utf8
    Assert-Result 'table-only status with canonical review metadata' $true

    Write-Fixture
    Remove-Item -LiteralPath $reviewPath
    Assert-Result 'missing review' $false

    Write-Fixture
    (Get-Content -LiteralPath $reviewPath -Raw).Replace('Verdict: approved', 'Verdict: rejected') |
        Set-Content -LiteralPath $reviewPath -Encoding utf8
    Assert-Result 'rejected review' $false

    Write-Fixture
    Add-Content -LiteralPath $specificationPath -Value 'Changed after review.'
    Assert-Result 'changed specification' $false

    Write-Fixture
    (Get-Content -LiteralPath $reviewPath -Raw).Replace('Specification-Revision: 1', 'Specification-Revision: 2') |
        Set-Content -LiteralPath $reviewPath -Encoding utf8
    Assert-Result 'revision mismatch' $false

    Write-Fixture
    Add-Content -LiteralPath $statusPath -Value '- Specification-Approval: requester'
    Assert-Result 'duplicate approval field' $false

    Write-Fixture
    foreach ($path in @($statusPath, $reviewPath)) {
        (Get-Content -LiteralPath $path -Raw).Replace('Reviewer-Execution: reviewer-2', 'Reviewer-Execution: author-1') |
            Set-Content -LiteralPath $path -Encoding utf8
    }
    Assert-Result 'same author and reviewer' $false

    Write-Fixture
    (Get-Content -LiteralPath $statusPath -Raw).Replace('Specification-Approval: agent', 'Specification-Approval: ') |
        Set-Content -LiteralPath $statusPath -Encoding utf8
    Assert-Result 'empty approval field' $false

    Write-Fixture
    (Get-Content -LiteralPath $statusPath -Raw).Replace('Reviewer-Execution: reviewer-2', 'Reviewer-Execution: reviewer-3') |
        Set-Content -LiteralPath $statusPath -Encoding utf8
    Assert-Result 'reviewer mismatch' $false

    Write-Fixture
    Assert-Result 'required rules record missing' $false -RequireRulesEvidence

    Set-Content -LiteralPath $rulesPath -Value '# Rules evidence' -Encoding utf8
    Assert-Result 'required provenance missing' $false -RequireRulesEvidence

    Set-Content -LiteralPath $rulesPath -Value '- Rules-Evidence: source.pdf | 47-49, 61 | pypdf | verifier-1' -Encoding utf8
    Assert-Result 'complete provenance' $true -RequireRulesEvidence

    Set-Content -LiteralPath $rulesPath -Value '- Rules-Evidence: source.pdf | 47-49 | pypdf | unknown' -Encoding utf8
    Assert-Result 'unknown verifier' $false -RequireRulesEvidence

    Set-Content -LiteralPath $rulesPath -Value '- Rules-Evidence: source.pdf | chapter 4 | pypdf | verifier-1' -Encoding utf8
    Assert-Result 'missing physical page numbers' $false -RequireRulesEvidence

    Set-Content -LiteralPath $rulesPath -Value "- Rules-Evidence: source.pdf | 47 | pypdf | verifier-1`n- Rules-Evidence: other.pdf | 3 | | verifier-2" -Encoding utf8
    Assert-Result 'incomplete second source' $false -RequireRulesEvidence
} finally {
    foreach ($path in @($specificationPath, $statusPath, $reviewPath, $rulesPath)) {
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path
        }
    }
    Remove-Item -LiteralPath $folder
}
