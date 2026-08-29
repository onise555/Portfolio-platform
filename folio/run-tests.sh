#!/usr/bin/env bash
# Runs every test suite in dependency order and stops at the first failing layer.
set -e
for suite in tests/Folio.Domain.Tests tests/Folio.Application.Tests tests/Folio.Infrastructure.Tests tests/Folio.Guardrails.Tests; do
  dotnet run --project "$suite"
done
echo ""
echo "All suites passed."
