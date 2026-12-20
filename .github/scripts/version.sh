#!/usr/bin/env bash
# Decides whether a run of release.yml publishes something, and with which version.
# Called by the "plan" job; tested locally with .github/scripts/test-version.sh.
#
# Input (environment variables):
#   EVENT          push | workflow_dispatch
#   REF_TYPE       branch | tag
#   REF_NAME       e.g. main or v1.2.3
#   INPUT_VERSION  version typed in a manual run
#   MESSAGE        message of the pushed commit (for a merge, the merge commit)
#   PR_BRANCH      head branch of the pull request that made the commit, if known
# Standard input: the repo's tags, one per line.
# Output (stdout, key=value lines for $GITHUB_OUTPUT):
#   release  true/false  (false: nothing to do, see "reason")
#   publish  true/false  (manual runs build and package but publish nothing)
#   version  1.2.3 or 1.2.3-beta.4
#   numeric  1.2.3       (Inno Setup needs a purely numeric version)
#   tag      v1.2.3 or v1.2.3-beta.4
#   prerelease true/false
#   channel  itch.io channel: windows or windows-beta
#   reason   one line explaining the decision
set -euo pipefail

valid='^[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?$'
out() { printf '%s=%s\n' "$1" "$2"; }

# Prints the outputs for a given version, e.g. finish 1.2.3-beta.4 true "reason".
finish() {
  local version=$1 publish=$2 reason=$3 prerelease=false channel=windows
  if [[ $version == *-beta.* ]]; then prerelease=true; channel=windows-beta; fi
  out release true; out publish "$publish"; out version "$version"; out numeric "${version%%-*}"
  out tag "v$version"; out prerelease "$prerelease"; out channel "$channel"; out reason "$reason"
}
skip() { out release false; out publish false; out reason "$1"; exit 0; }

tags=$(cat)

# 1. A tag pushed by hand (v1.2.3 or v1.2.3-beta.4): publish exactly that version.
if [[ ${EVENT:-} == push && ${REF_TYPE:-} == tag ]]; then
  version=${REF_NAME#v}
  [[ $version =~ $valid ]] || { echo "Tag $REF_NAME is not vX.Y.Z or vX.Y.Z-beta.N" >&2; exit 1; }
  finish "$version" true "tag $REF_NAME pushed"; exit 0
fi

# 2. Manual run: build and package the version typed in, publish nothing.
if [[ ${EVENT:-} == workflow_dispatch ]]; then
  version=${INPUT_VERSION:-}
  [[ $version =~ $valid ]] || { echo "Version '$version' is not X.Y.Z or X.Y.Z-beta.N" >&2; exit 1; }
  finish "$version" false "manual test build"; exit 0
fi

# 3. Push to main: beta by default, stable with [release] or a release/... branch.
message=${MESSAGE:-}
lower=$(printf '%s' "$message" | tr '[:upper:]' '[:lower:]')
for keyword in '[skip release]' '[skip ci]' '[no release]'; do
  [[ $lower == *"$keyword"* ]] && skip "commit message has $keyword"
done

# The merged branch: from the pull request if known, otherwise from the merge commit's title.
branch=${PR_BRANCH:-}
title=$(printf '%s\n' "$message" | head -n 1)
if [[ -z $branch ]]; then
  if [[ $title =~ ^Merge\ pull\ request\ \#[0-9]+\ from\ [^/]+/(.+)$ ]]; then branch=${BASH_REMATCH[1]}
  elif [[ $title =~ ^Merge\ branch\ \'([^\']+)\' ]]; then branch=${BASH_REMATCH[1]}
  fi
fi
branch_lower=$(printf '%s' "$branch" | tr '[:upper:]' '[:lower:]')

stable=false
[[ $lower == *'[release]'* || $branch_lower == release/* ]] && stable=true

# Bump: patch by default; [minor]/[major] in the message, or a branch like feature/minor-... or release/major-...
bump=patch
if [[ $lower == *'[major]'* || $branch_lower =~ (^|/)major([-_/]|$) ]]; then bump=major
elif [[ $lower == *'[minor]'* || $branch_lower =~ (^|/)minor([-_/]|$) ]]; then bump=minor
fi

# Latest stable tag (vX.Y.Z, highest by version order). With none yet, the first release is 1.0.0.
latest=$(printf '%s\n' "$tags" | grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$' | sed 's/^v//' | sort -t. -k1,1n -k2,2n -k3,3n | tail -n 1 || true)
if [[ -z $latest ]]; then
  next=1.0.0
else
  IFS=. read -r major minor patch <<< "$latest"
  case $bump in
    major) next="$((major + 1)).0.0" ;;
    minor) next="$major.$((minor + 1)).0" ;;
    *)     next="$major.$minor.$((patch + 1))" ;;
  esac
fi

about="${branch:+branch $branch, }bump $bump from ${latest:-no stable tag}"
if [[ $stable == true ]]; then
  finish "$next" true "stable release ($about)"
else
  # N = 1 + the highest existing vNEXT-beta.N.
  last=$(printf '%s\n' "$tags" | sed -nE "s/^v${next//./\\.}-beta\.([0-9]+)$/\1/p" | sort -n | tail -n 1 || true)
  finish "$next-beta.$(( ${last:-0} + 1 ))" true "beta ($about)"
fi
