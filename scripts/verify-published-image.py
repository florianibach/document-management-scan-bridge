#!/usr/bin/env python3
"""Verify that published Docker Hub tags reference one complete multi-architecture manifest."""

from __future__ import annotations

import argparse
import hashlib
import json
import subprocess
import sys
from collections.abc import Mapping, Sequence


def normalize_platform(platform: Mapping[str, object]) -> str:
    """Return an os/architecture/variant platform string, or an empty string when unknown."""
    os_name = platform.get("os")
    architecture = platform.get("architecture")
    variant = platform.get("variant")
    if not isinstance(os_name, str) or not isinstance(architecture, str):
        return ""
    if not os_name or not architecture or os_name == "unknown" or architecture == "unknown":
        return ""
    parts = [os_name, architecture]
    if isinstance(variant, str) and variant:
        parts.append(variant)
    return "/".join(parts)


def manifest_platforms(raw_manifest: bytes) -> set[str]:
    """Extract runnable platforms from an OCI image index or Docker manifest list."""
    try:
        document = json.loads(raw_manifest.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError) as error:
        raise ValueError(f"manifest is not valid JSON: {error}") from error
    manifests = document.get("manifests")
    if not isinstance(manifests, list):
        raise ValueError("manifest is not a multi-platform index")
    platforms: set[str] = set()
    for entry in manifests:
        if not isinstance(entry, dict):
            continue
        platform = entry.get("platform")
        if isinstance(platform, dict):
            normalized = normalize_platform(platform)
            if normalized:
                platforms.add(normalized)
    return platforms


def verify_manifests(
    raw_by_tag: Mapping[str, bytes], required_platforms: Sequence[str]
) -> tuple[str, list[str]]:
    """Return the shared manifest digest and all platforms after verifying every tag."""
    if not raw_by_tag:
        raise ValueError("at least one published tag is required")
    if not required_platforms:
        raise ValueError("at least one required platform is required")

    digests = {
        tag: f"sha256:{hashlib.sha256(raw_manifest).hexdigest()}"
        for tag, raw_manifest in raw_by_tag.items()
    }
    if len(set(digests.values())) != 1:
        details = ", ".join(f"{tag}={digest}" for tag, digest in sorted(digests.items()))
        raise ValueError(f"published tags do not reference the same manifest: {details}")

    all_platforms: set[str] = set()
    for tag, raw_manifest in raw_by_tag.items():
        platforms = manifest_platforms(raw_manifest)
        missing = sorted(set(required_platforms) - platforms)
        if missing:
            raise ValueError(f"tag {tag} is missing required platforms: {', '.join(missing)}")
        all_platforms.update(platforms)

    return next(iter(digests.values())), sorted(all_platforms)


def inspect_raw_manifest(image: str, tag: str) -> bytes:
    command = ["docker", "buildx", "imagetools", "inspect", "--raw", f"{image}:{tag}"]
    result = subprocess.run(command, check=False, capture_output=True)
    if result.returncode != 0:
        error = result.stderr.decode("utf-8", errors="replace").strip()
        raise RuntimeError(f"unable to inspect {image}:{tag}: {error}")
    return result.stdout


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("image", help="Docker Hub image without tag")
    parser.add_argument("--tag", action="append", required=True, help="Tag to verify")
    parser.add_argument(
        "--require-platform",
        action="append",
        required=True,
        help="Required os/architecture[/variant] platform",
    )
    arguments = parser.parse_args()

    try:
        raw_by_tag = {
            tag: inspect_raw_manifest(arguments.image, tag) for tag in arguments.tag
        }
        digest, platforms = verify_manifests(raw_by_tag, arguments.require_platform)
    except (RuntimeError, ValueError) as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 1

    print(
        f"Verified {arguments.image} tags {', '.join(arguments.tag)}: "
        f"{digest} with platforms {', '.join(platforms)}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
