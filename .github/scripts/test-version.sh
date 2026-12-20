#!/usr/bin/env bash
# Tests version.sh with fake tag lists. Run: bash .github/scripts/test-version.sh
set -uo pipefail
script="$(dirname "$0")/version.sh"
failures=0

# check "name" "tags (space separated)" "expected key=value ..." VAR=value...
check() {
  local name=$1 tags=$2 expected=$3; shift 3
  local result
  result=$(printf '%s\n' $tags | env -i PATH="$PATH" "$@" bash "$script" 2>&1)
  for pair in $expected; do
    if ! grep -qxF -- "$pair" <<< "$result"; then
      echo "FAIL $name: expected $pair, got:"; sed 's/^/    /' <<< "$result"; failures=$((failures + 1)); return
    fi
  done
  echo "ok   $name -> $(grep -E '^(version|reason)=' <<< "$result" | tr '\n' ' ')"
}

push() { echo EVENT=push REF_TYPE=branch REF_NAME=main; }

check "no tags, plain push -> first beta" "" \
  "release=true version=1.0.0-beta.1 numeric=1.0.0 prerelease=true channel=windows-beta" $(push) MESSAGE="Fix menu"
check "no tags, [release] -> 1.0.0" "" \
  "version=1.0.0 tag=v1.0.0 prerelease=false channel=windows" $(push) MESSAGE="Ship it [release]"
check "stable only -> next patch beta" "v1.0.0 v1.0.1 v1.0.10 v1.0.9" \
  "version=1.0.11-beta.1" $(push) MESSAGE="Tweak"
check "betas present -> N increments" "v1.0.0 v1.0.1-beta.1 v1.0.1-beta.2 v1.0.1-beta.10 v0.9.0-beta.7" \
  "version=1.0.1-beta.11 numeric=1.0.1" $(push) MESSAGE="Another"
check "betas present, [release] -> stable" "v1.0.0 v1.0.1-beta.1 v1.0.1-beta.2" \
  "version=1.0.1 prerelease=false channel=windows" $(push) MESSAGE="Done [release]"
check "major bump in message" "v1.4.2 v2.0.0-beta.1" \
  "version=2.0.0-beta.2" $(push) MESSAGE="Big change [major]"
check "major bump from release/major- branch (merge title)" "v1.4.2" \
  "version=2.0.0 prerelease=false" $(push) MESSAGE="Merge pull request #12 from AleixFerre/release/major-new-ui"
check "minor bump from feature/minor- branch (PR head ref)" "v1.4.2" \
  "version=1.5.0-beta.1" $(push) MESSAGE="Squashed title (#13)" PR_BRANCH="feature/minor-scenes"
check "release/ branch from git merge title" "v1.4.2" \
  "version=1.4.3 prerelease=false" $(push) MESSAGE="Merge branch 'release/fixes'"
check "minor word inside a name is not a bump" "v1.4.2" \
  "version=1.4.3-beta.1" $(push) MESSAGE="Merge pull request #14 from AleixFerre/fix/minority-report"
check "[skip release]" "v1.0.0" "release=false" $(push) MESSAGE="Docs [skip release]"
check "[no release] any case" "v1.0.0" "release=false" $(push) MESSAGE="WIP [No Release]"
check "tag push stable" "v1.0.0" \
  "version=1.2.3 tag=v1.2.3 prerelease=false publish=true" EVENT=push REF_TYPE=tag REF_NAME=v1.2.3
check "tag push beta" "" \
  "version=1.2.3-beta.4 numeric=1.2.3 prerelease=true channel=windows-beta" EVENT=push REF_TYPE=tag REF_NAME=v1.2.3-beta.4
check "manual run publishes nothing" "" \
  "release=true publish=false version=1.0.0" EVENT=workflow_dispatch INPUT_VERSION=1.0.0
if printf '' | env -i PATH="$PATH" EVENT=push REF_TYPE=tag REF_NAME=v1.2 bash "$script" >/dev/null 2>&1; then
  echo "FAIL bad tag accepted"; failures=$((failures + 1)); fi

echo; [ $failures -eq 0 ] && echo "All tests passed." || { echo "$failures test(s) failed."; exit 1; }
