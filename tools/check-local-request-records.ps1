param(
    [Parameter(Mandatory = $true)]
    [string] $RequestFolder,
    [switch] $RequireRulesEvidence
)

$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $RequestFolder).Path
$specificationPath = Join-Path $folder 'specification.md'
$statusPath = Join-Path $folder 'status.md'
$reviewPath = Join-Path $folder 'specification-review.md'

function Get-RecordField {
    param([string] $Content, [string] $Name, [string] $Path)

    $pattern = '(?im)^[ \t]*-[ \t]*' + [regex]::Escape($Name) + ':[ \t]*(\S(?:[^\r\n]*\S)?)[ \t]*\r?$'
    $matches = [regex]::Matches($Content, $pattern)
    if ($matches.Count -ne 1) {
        throw "Expected exactly one non-empty '$Name' field in $Path."
    }
    return $matches[0].Groups[1].Value.Trim()
}

function Get-OptionalRecordField {
    param([string] $Content, [string] $Name, [string] $Path)

    $pattern = '(?im)^[ \t]*-[ \t]*' + [regex]::Escape($Name) + ':[ \t]*(.*?)[ \t]*\r?$'
    $matches = [regex]::Matches($Content, $pattern)
    if ($matches.Count -gt 1) {
        throw "Expected at most one '$Name' field in $Path."
    }
    if ($matches.Count -eq 0) {
        return $null
    }

    $value = $matches[0].Groups[1].Value.Trim()
    if (-not $value) {
        throw "The optional '$Name' field is empty in $Path."
    }
    return $value
}

foreach ($path in @($specificationPath, $statusPath, $reviewPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing required record: $path"
    }
}

$specification = Get-Content -LiteralPath $specificationPath -Raw
$status = Get-Content -LiteralPath $statusPath -Raw
$review = Get-Content -LiteralPath $reviewPath -Raw
$revision = Get-RecordField $specification 'Specification-Revision' $specificationPath
if ($revision -cnotmatch '^[1-9][0-9]*$') {
    throw 'Specification-Revision must be a positive integer.'
}

foreach ($record in @(@($status, $statusPath), @($review, $reviewPath))) {
    $recordRevision = if ($record[1] -eq $statusPath) {
        Get-OptionalRecordField $record[0] 'Specification-Revision' $record[1]
    } else {
        Get-RecordField $record[0] 'Specification-Revision' $record[1]
    }
    if ($recordRevision -and $recordRevision -cne $revision) {
        throw "Specification revision does not match in $($record[1])."
    }
}

$statusApproval = Get-OptionalRecordField $status 'Specification-Approval' $statusPath
if ($statusApproval -and $statusApproval -cne 'agent') {
    throw 'Specification-Approval must be agent.'
}
if ((Get-RecordField $review 'Verdict' $reviewPath) -cne 'approved') {
    throw 'Independent specification review is not approved.'
}

$hash = (Get-FileHash -LiteralPath $specificationPath -Algorithm SHA256).Hash
foreach ($name in @('Specification-SHA256', 'Author-Execution', 'Reviewer-Execution')) {
    $reviewValue = Get-RecordField $review $name $reviewPath
    $statusValue = Get-OptionalRecordField $status $name $statusPath
    if ($statusValue -and $statusValue -cne $reviewValue) {
        throw "$name differs between status and review."
    }
    if ($name -eq 'Specification-SHA256' -and
        ($reviewValue -notmatch '^[0-9a-fA-F]{64}$' -or $reviewValue -ine $hash)) {
        throw 'Specification hash does not match the reviewed file.'
    }
}

$author = Get-RecordField $review 'Author-Execution' $reviewPath
$reviewer = Get-RecordField $review 'Reviewer-Execution' $reviewPath
if ($author -ieq $reviewer) {
    throw 'Specification author and reviewer must be different executions.'
}

if ($RequireRulesEvidence) {
    $rulesPath = Join-Path $folder 'ruleset-review.md'
    if (-not (Test-Path -LiteralPath $rulesPath -PathType Leaf)) {
        throw "Missing required rules evidence record: $rulesPath"
    }
    $rules = Get-Content -LiteralPath $rulesPath -Raw
    $entries = [regex]::Matches($rules, '(?im)^[ \t]*-[ \t]*Rules-Evidence:[ \t]*([^\r\n]*)')
    if ($entries.Count -eq 0) {
        throw "Missing Rules-Evidence provenance in $rulesPath."
    }
    foreach ($entry in $entries) {
        $parts = @($entry.Groups[1].Value.Split('|') | ForEach-Object { $_.Trim() })
        if ($parts.Count -ne 4 -or @($parts | Where-Object { -not $_ -or $_ -imatch '^(unknown|unavailable|n/a)$' }).Count -gt 0) {
            throw "Rules-Evidence must contain source, pages, extraction method and verifier in $rulesPath."
        }
        if ($parts[1] -notmatch '^[1-9][0-9]*(?:-[1-9][0-9]*)?(?:\s*,\s*[1-9][0-9]*(?:-[1-9][0-9]*)?)*$') {
            throw "Rules-Evidence must use physical PDF page numbers in $rulesPath."
        }
    }
    Write-Output 'Rules evidence provenance fields are present; claim coverage and correctness require review.'
} else {
    Write-Output 'Rules evidence was not checked; use -RequireRulesEvidence when applicable.'
}

Write-Output "Approved specification and independent review records are consistent for revision $revision; duplicate status fields, when present, matched."
