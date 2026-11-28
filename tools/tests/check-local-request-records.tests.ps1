$ErrorActionPreference = 'Stop'
$checker = Join-Path $PSScriptRoot '..\check-local-request-records.ps1'
$folder = Join-Path ([System.IO.Path]::GetTempPath()) ("starlights-record-test-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $folder | Out-Null
$specificationPath = Join-Path $folder 'specification.md'
$statusPath = Join-Path $folder 'status.md'
$reviewPath = Join-Path $folder 'specification-review.md'

function Write-Fixture {
    Set-Content -LiteralPath $specificationPath -Value "- Specification-Revision: 1`n`nApproved scope." -Encoding utf8
    $hash = (Get-FileHash -LiteralPath $specificationPath -Algorithm SHA256).Hash
    $common = "- Specification-Revision: 1`n- Specification-SHA256: $hash`n- Author-Execution: author-1`n- Reviewer-Execution: reviewer-2"
    Set-Content -LiteralPath $statusPath -Value "- Specification-Approval: agent`n$common" -Encoding utf8
    Set-Content -LiteralPath $reviewPath -Value "- Verdict: approved`n$common" -Encoding utf8
}

function Assert-Result {
    param([string] $Name, [bool] $Expected)
    $passed = $false
    $failure = ''
    try {
        & $checker -RequestFolder $folder | Out-Null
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
} finally {
    foreach ($path in @($specificationPath, $statusPath, $reviewPath)) {
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path
        }
    }
    Remove-Item -LiteralPath $folder
}
