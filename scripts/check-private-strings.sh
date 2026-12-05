#!/usr/bin/env bash
# Fails when a file in the repo, or a built DLL, contains a private string: the owner is
# "fiive" everywhere. The pattern lives in the OWNER_NAME_PATTERN secret (a case-insensitive
# grep -E pattern), so the strings themselves never enter the repo. Prints only where, never what.
#
#   scripts/check-private-strings.sh             every tracked file, and the whole git history:
#                                                 every commit's author, committer and message, and
#                                                 every file as it was in every commit
#   scripts/check-private-strings.sh file...     these files too, including binaries (DLL text is
#                                                 read as UTF-8 and UTF-16, where .NET keeps it)
#
# The history part needs the full history (actions/checkout with fetch-depth: 0); in a shallow
# clone it fails rather than pass on the little it can see.
set -uo pipefail

if [ -z "${OWNER_NAME_PATTERN:-}" ]; then
	# Pull requests from forks don't get secrets; the check runs again after merge.
	if [ "${GITHUB_EVENT_NAME:-}" = "pull_request" ]; then
		echo "::notice::OWNER_NAME_PATTERN isn't available to this pull request, so the check was skipped."
		exit 0
	fi
	echo "::error::OWNER_NAME_PATTERN is not set. Add it under Settings -> Secrets and variables -> Actions."
	exit 2
fi

hits=""
status=0
raw=$(git grep -l -I -i -E -e "$OWNER_NAME_PATTERN" -- . 2>/dev/null) || status=$?
[ "$status" -gt 1 ] && { echo "::error::git grep failed (exit $status): is the pattern a valid grep -E pattern?"; exit 2; }
hits="$raw"

# History: a private string in an old commit or its metadata is as public as one in today's files.
if [ "$(git rev-parse --is-shallow-repository)" = "true" ]; then
	echo "::error::This clone is shallow, so the history can't be checked. Use fetch-depth: 0."
	exit 2
fi
for c in $(git rev-list --all); do
	if git show -s --format='%an%n%ae%n%cn%n%ce%n%B' "$c" | grep -q -i -E -e "$OWNER_NAME_PATTERN"; then
		hits="$hits"$'\n'"commit $c (author, committer or message)"
	fi
	old=$(git grep -l -I -i -E -e "$OWNER_NAME_PATTERN" "$c" -- . 2>/dev/null | sed "s/^$c:/commit $c: /")
	[ -n "$old" ] && hits="$hits"$'\n'"$old"
done
for t in $(git tag); do
	if git cat-file -p "$t" | grep -q -i -E -e "$OWNER_NAME_PATTERN"; then hits="$hits"$'\n'"tag $t"; fi
done

for f in "$@"; do
	[ -f "$f" ] || { echo "::error::$f does not exist, so it was not checked."; exit 2; }
	if { strings -a -n 3 "$f"; strings -a -n 3 -e l "$f"; } | grep -q -i -E -e "$OWNER_NAME_PATTERN"; then
		hits="$hits"$'\n'"$f"
	fi
done

hits=$(printf '%s\n' "$hits" | sed '/^$/d')
if [ -n "$hits" ]; then
	echo "A private string appears in these files. Call the owner \"fiive\":"
	printf '%s\n' "$hits" | while read -r f; do
		case "$f" in
			"commit "* | "tag "*) echo "::error::Private string found in $f" ;;
			*) echo "::error file=$f::Private string found" ;;
		esac
	done
	exit 1
fi
echo "No private strings found."
