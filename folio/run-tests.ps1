# Runs every test suite in dependency order and stops at the first failing layer.
$ErrorActionPreference = "Stop"
$suites = @(
    "tests/Folio.Domain.Tests",
    "tests/Folio.Application.Tests",
    "tests/Folio.Infrastructure.Tests",
    "tests/Folio.Guardrails.Tests"
)
foreach ($suite in $suites) {
    dotnet run --project $suite
    if ($LASTEXITCODE -ne 0) {
        Write-Host "`n$suite FAILED" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}
Write-Host "`nAll suites passed." -ForegroundColor Green
