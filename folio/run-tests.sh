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
  # The exit status is checked rather than left to `set -e`, so a build that could not write
  # its output can be told apart from a suite that ran and failed. Those look nothing alike
  # and read almost the same: three green suites, then a wall of MSBuild text.
  status=0
  dotnet run --project "$suite" | tee "$log" || status=$?

  if [ "$status" -ne 0 ]; then
    if grep -q "MSB302[17]" "$log"; then
      echo ""
      echo "The build could not overwrite its own output: a running process is holding it." >&2
      echo "This is not a test failure. Nothing ran. Stop the application and run again:" >&2
      echo "" >&2
      echo "    Get-Process -Name 'Folio.Api' | Stop-Process -Force" >&2
      echo "" >&2
    fi
    exit "$status"
  fi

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
