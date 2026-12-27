#!/usr/bin/env bash
set -euo pipefail

root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
calculator="$root/scripts/calculate-release-version.sh"
temporary_root=$(mktemp -d)
trap 'rm -rf "$temporary_root"' EXIT

create_repository() {
    local repository=$1
    git init --quiet --initial-branch=master "$repository"
    git -C "$repository" config user.name "Release Test"
    git -C "$repository" config user.email "release-test@example.invalid"
}

commit_file() {
    local repository=$1 message=$2
    printf '%s\n' "$message" >> "$repository/history.txt"
    git -C "$repository" add history.txt
    git -C "$repository" commit --quiet --message "$message"
}

assert_line() {
    local output=$1 expected=$2
    if ! printf '%s\n' "$output" | grep -Fqx "$expected"; then
        echo "Expected line '$expected' was not present in output:" >&2
        printf '%s\n' "$output" >&2
        exit 1
    fi
}

# First release without tags.
first="$temporary_root/first"
create_repository "$first"
commit_file "$first" "first"
first_sha=$(git -C "$first" rev-parse HEAD)
first_output=$("$calculator" "$first" "$first_sha")
assert_line "$first_output" "version=v0.1.0"
assert_line "$first_output" "commit_tag=sha-$first_sha"
assert_line "$first_output" "already_released=false"
assert_line "$first_output" "existing_tag="

# Numeric ordering (v0.10.0 must win over v0.9.0) and ignored non-release tags.
ordered="$temporary_root/ordered"
create_repository "$ordered"
commit_file "$ordered" "tagged history"
for tag in v0.1.0 v0.1.9 v0.2.0 v0.9.0 v0.10.0; do
    git -C "$ordered" tag "$tag"
done
git -C "$ordered" tag v0.11.0-rc1
git -C "$ordered" tag release-99
git -C "$ordered" tag v01.2.3
commit_file "$ordered" "next release"
ordered_sha=$(git -C "$ordered" rev-parse HEAD)
ordered_output=$("$calculator" "$ordered" "$ordered_sha")
assert_line "$ordered_output" "version=v0.10.1"
assert_line "$ordered_output" "already_released=false"

# A commit that already has a release tag must be reported instead of republished.
tagged="$temporary_root/tagged"
create_repository "$tagged"
commit_file "$tagged" "released"
git -C "$tagged" tag v0.1.2
tagged_sha=$(git -C "$tagged" rev-parse HEAD)
tagged_output=$("$calculator" "$tagged" "$tagged_sha")
assert_line "$tagged_output" "already_released=true"
assert_line "$tagged_output" "existing_tag=v0.1.2"

# A short or malformed revision is rejected.
if "$calculator" "$first" "abc123" >/dev/null 2>&1; then
    echo "Expected an invalid revision to be rejected." >&2
    exit 1
fi

echo "Release version calculation tests passed."
