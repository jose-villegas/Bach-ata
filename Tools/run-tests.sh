#!/usr/bin/env bash
# Run the project's tests in the open editor (Pipeline package) and print a summary.
#   Tools/run-tests.sh editmode     # synchronous run_tests
#   Tools/run-tests.sh playmode     # async run_tests + test_status polling
# Exit 0 = all passed, 1 = tests failed (listed), 2 = no verdict (editor busy/unreachable, timeout).
#
# PlayMode must run async: entering play mode reloads the domain, which drops a synchronous request
# (it returns 0 tests). The assembly filter does not match PlayMode assemblies, so PlayMode filters
# by test name instead.
set -uo pipefail

MODE="${1:-editmode}"
ARGS=(--caller plugin --skill unity-cli --no-banner --format json)

summarize()
{
    python -c '
import json, sys
data = json.load(sys.stdin)
if not data.get("success"):
    print("no verdict:", data.get("errors"))
    sys.exit(2)
result = data["data"]["result"]
result = json.loads(result) if isinstance(result, str) else result
summary = result.get("Summary") or result.get("summary")
tests = result.get("Results") or result.get("results") or []
total, failed = summary.get("Total", summary.get("total")), summary.get("Failed", summary.get("failed"))
if not total:
    print("no verdict: 0 tests ran")
    sys.exit(2)
print(f"{total - failed}/{total} passed, {failed} failed")
for test in tests:
    if test["Status"] != "Passed":
        print("  FAIL", test["FullName"], (test.get("Message") or "")[:200])
sys.exit(1 if failed else 0)
'
}

case "$MODE" in
    editmode)
        unity command run_tests --mode editor --filter BachAta --filter_type assembly --timeout 600 "${ARGS[@]}" | summarize
        exit $?
        ;;
    playmode)
        unity command run_tests --mode playmode --filter BachAta.Tests.PlayMode --async_tests true --timeout 600 "${ARGS[@]}" >/dev/null || exit 2
        for _ in $(seq 1 120); do
            sleep 3
            status=$(unity command test_status "${ARGS[@]}" 2>/dev/null) || continue   # drops during the domain reload
            if python -c '
import json, sys
data = json.load(sys.stdin)
result = data["data"]["result"]
result = json.loads(result) if isinstance(result, str) else result
sys.exit(0 if result.get("status") == "completed" else 1)
' <<< "$status" 2>/dev/null; then
                summarize <<< "$status"
                exit $?
            fi
        done
        echo "no verdict: PlayMode run did not complete in 360 s"
        exit 2
        ;;
    *)
        echo "usage: Tools/run-tests.sh editmode|playmode" >&2
        exit 2
        ;;
esac
