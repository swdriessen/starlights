param(
    [Parameter(Mandatory = $true)]
    [string] $RequestFolder
)

$resolvedFolder = (Resolve-Path -LiteralPath $RequestFolder -ErrorAction Stop).Path
$specificationPath = Join-Path $resolvedFolder "specification.md"
$statusPath = Join-Path $resolvedFolder "status.md"

$failures = @()

if (-not (Test-Path -LiteralPath $specificationPath -PathType Leaf)) {
    $failures += "Missing specification.md"
}

if (-not (Test-Path -LiteralPath $statusPath -PathType Leaf)) {
    $failures += "Missing status.md"
}

if ($failures.Count -eq 0) {
    $specification = Get-Content -LiteralPath $specificationPath -Raw
    $status = Get-Content -LiteralPath $statusPath -Raw

    $specificationApproved = $specification -match "(?i)^# Approved specification:"
    $statusApproved = $status -match "(?i)requester approved specification"

    if ($specificationApproved -and -not $statusApproved) {
        $failures += "specification.md is approved but status.md does not record requester approval"
    }

    if ($statusApproved -and -not $specificationApproved) {
        $failures += "status.md records requester approval but specification.md is not marked approved"
    }

    if ($specificationApproved -and $statusApproved) {
        $staleMarkers = @(
            "Unapproved draft",
            "approval is pending",
            "awaiting requester specification approval"
        )

        foreach ($marker in $staleMarkers) {
            if (($specification -match [regex]::Escape($marker)) -or
                ($status -match [regex]::Escape($marker))) {
                $failures += "Stale approval marker found: $marker"
            }
        }
    }
}

if ($failures.Count -gt 0) {
    foreach ($failure in $failures) {
        Write-Error $failure
    }
    exit 1
}

Write-Output "Local request records are approval-consistent."
