#!/usr/bin/env bash
# Runs every test suite in dependency order, stops at the first failing layer, and then
# writes docs/VERIFICATION.md from what actually ran.
#
# Kept byte-identical in output with run-tests.ps1 on purpose. A runner that verifies but
# does not regenerate would leave a green run behind a stale document, which is the exact
# failure the generated document exists to prevent; and two runners that regenerate it
# differently would make the file churn in git depending on who ran the suite.
set -euo pipefail

cd "$(dirname "$0")"

log=$(mktemp)
trap 'rm -f "$log"' EXIT

rows=""
total=0

for suite in tests/Folio.Domain.Tests tests/Folio.Application.Tests \
             tests/Folio.Infrastructure.Tests tests/Folio.Guardrails.Tests; do
  # tee to a file rather than /dev/tty: the run stays visible, and it still works in CI,
  # where there is no controlling terminal to write to.
  dotnet run --project "$suite" | tee "$log"

  passed=$(grep -oE '[0-9]+ passed, [0-9]+ failed' "$log" | tail -1 | cut -d' ' -f1)
  if [ -z "$passed" ]; then
    echo ""
    echo "$suite passed but printed no count line" >&2
    exit 1
  fi

  rows="${rows}| \`$(basename "$suite")\` | ${passed} |"$'\n'
  total=$((total + passed))
done

cat > ../docs/VERIFICATION.md <<EOF
# Verification

Written by the test runner on a green run. Do not edit by hand: the next run overwrites it,
which is the point. A number nobody types is a number that cannot drift.

| Suite | Checks |
|---|---|
${rows}| **Total** | **${total}** |
EOF

echo ""
echo "All suites passed. ${total} checks; wrote docs/VERIFICATION.md"
