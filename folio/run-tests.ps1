# Runs every test suite in dependency order, stops at the first failing layer, and then
# writes docs/VERIFICATION.md from what actually ran.
#
# The totals used to live in prose, where they rotted: BACKEND-MAP claimed 493 checks for
# months while the real number was 494, and nobody noticed, because nobody recounts a number
# they did not have to. Per ADR-14 a generated document outranks an authored one, so the
# runner states the counts and the authored documents link to them.
#
# ASCII only, deliberately: Windows PowerShell 5.1 reads an unsigned .ps1 as ANSI, so a
# single em-dash in a comment is enough to break the parser three lines later.
$ErrorActionPreference = "Stop"
$suites = @(
    "tests/Folio.Domain.Tests",
    "tests/Folio.Application.Tests",
    "tests/Folio.Infrastructure.Tests",
    "tests/Folio.Guardrails.Tests"
)

$results = @()
foreach ($suite in $suites) {
    # Tee-Object passes the stream through, so the run stays visible while it is captured.
    dotnet run --project $suite | Tee-Object -Variable output | Out-Host

    if ($LASTEXITCODE -ne 0) {
        # A build that could not write its output is not a test failure, and the two read
        # almost the same: three green suites, then a wall of MSBuild text.
        if ($output -match "MSB302[17]") {
            Write-Host "`nThe build could not overwrite its own output: a running process is holding it." -ForegroundColor Yellow
            Write-Host "This is not a test failure. Nothing ran. Stop the application and run again:" -ForegroundColor Yellow
            Write-Host "`n    Get-Process -Name 'Folio.Api' | Stop-Process -Force`n"
        }

        Write-Host "`n$suite FAILED" -ForegroundColor Red
        exit $LASTEXITCODE
    }

    $line = $output | Select-String -Pattern '(\d+) passed, (\d+) failed' | Select-Object -Last 1
    if ($null -eq $line) {
        Write-Host "`n$suite passed but printed no count line" -ForegroundColor Red
        exit 1
    }

    $results += [pscustomobject]@{
        Suite  = Split-Path $suite -Leaf
        Passed = [int]$line.Matches[0].Groups[1].Value
    }
}

$total = ($results | Measure-Object -Property Passed -Sum).Sum

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("# Verification")
$lines.Add("")
$lines.Add("Written by the test runner on a green run. Do not edit by hand: the next run overwrites it,")
$lines.Add("which is the point. A number nobody types is a number that cannot drift.")
$lines.Add("")
$lines.Add("| Suite | Checks |")
$lines.Add("|---|---|")
foreach ($r in $results) { $lines.Add("| ``$($r.Suite)`` | $($r.Passed) |") }
$lines.Add("| **Total** | **$total** |")

$docs = Join-Path (Split-Path $PSScriptRoot -Parent) "docs\VERIFICATION.md"

# WriteAllLines, not Set-Content -Encoding utf8: the latter emits a BOM on 5.1, and nothing
# else under docs/ has one.
[System.IO.File]::WriteAllLines($docs, $lines)

Write-Host "`nAll suites passed. $total checks; wrote docs/VERIFICATION.md" -ForegroundColor Green
