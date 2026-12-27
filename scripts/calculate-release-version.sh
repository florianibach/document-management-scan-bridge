#!/usr/bin/env bash
# Calculates the next immutable Scan Bridge release version from existing vX.Y.Z git tags.
set -euo pipefail

repository=${1:-.}
revision=${2:-$(git -C "$repository" rev-parse HEAD)}

if ! [[ "$revision" =~ ^[0-9a-f]{40}$ ]]; then
    echo "Invalid revision '$revision': expected a full 40-character commit SHA." >&2
    exit 64
fi

release_tag_pattern='^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$'

mapfile -t release_tags < <(
    git -C "$repository" tag --list 'v*' \
        | grep -E "$release_tag_pattern" \
        | sort -V \
        || true
)

if (( ${#release_tags[@]} > 0 )); then
    latest_tag=${release_tags[${#release_tags[@]} - 1]}
    IFS=. read -r major minor patch <<< "${latest_tag#v}"
    version="v${major}.${minor}.$((patch + 1))"
else
    version="v0.1.0"
fi

if git -C "$repository" rev-parse -q --verify "refs/tags/$version" >/dev/null; then
    echo "Calculated release version $version already exists; refusing to overwrite an immutable version tag." >&2
    exit 1
fi

mapfile -t tags_on_revision < <(
    git -C "$repository" tag --points-at "$revision" --list 'v*' \
        | grep -E "$release_tag_pattern" \
        | sort -V \
        || true
)

already_released=false
existing_tag=""
if (( ${#tags_on_revision[@]} > 0 )); then
    already_released=true
    existing_tag=${tags_on_revision[${#tags_on_revision[@]} - 1]}
fi

printf 'version=%s\n' "$version"
printf 'commit_tag=sha-%s\n' "$revision"
printf 'already_released=%s\n' "$already_released"
printf 'existing_tag=%s\n' "$existing_tag"
