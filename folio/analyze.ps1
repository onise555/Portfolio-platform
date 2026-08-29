# Static analysis pass. Run it after a green build, then work the list down.
$ErrorActionPreference = "Stop"

Write-Host "`n=== Building with analyzers ===" -ForegroundColor Cyan
$output = dotnet build --no-incremental /p:ReportAnalyzer=false 2>&1

$warnings = $output | Select-String -Pattern "warning (\w+\d+):" -AllMatches |
    ForEach-Object { $_.Matches } |
    ForEach-Object { $_.Groups[1].Value }

if (-not $warnings) {
    Write-Host "No analyzer warnings." -ForegroundColor Green
} else {
    Write-Host "`n=== Findings by rule ===" -ForegroundColor Cyan
    $warnings | Group-Object | Sort-Object Count -Descending |
        Format-Table @{L="Rule";E={$_.Name}}, Count -AutoSize
    Write-Host "Look each rule up: https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/`n"
}

Write-Host "=== Vulnerable and deprecated packages ===" -ForegroundColor Cyan
dotnet list package --vulnerable --include-transitive
dotnet list package --deprecated
