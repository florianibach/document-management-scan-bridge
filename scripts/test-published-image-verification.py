#!/usr/bin/env python3
"""Unit tests for published Docker manifest verification."""

from __future__ import annotations

import importlib.util
import sys
from pathlib import Path


SCRIPT = Path(__file__).resolve().parent / "verify-published-image.py"
sys.dont_write_bytecode = True
SPEC = importlib.util.spec_from_file_location("verify_published_image", SCRIPT)
assert SPEC is not None and SPEC.loader is not None
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)

REQUIRED = ["linux/amd64", "linux/arm64", "linux/arm/v7"]


def manifest_bytes(*platforms: tuple[str, str, str | None]) -> bytes:
    entries = []
    for os_name, architecture, variant in platforms:
        platform: dict[str, str] = {"os": os_name, "architecture": architecture}
        if variant:
            platform["variant"] = variant
        entries.append({"platform": platform})
    entries.append({"platform": {"os": "unknown", "architecture": "unknown"}})
    import json

    return json.dumps(
        {"schemaVersion": 2, "mediaType": "application/vnd.oci.image.index.v1+json", "manifests": entries},
        separators=(",", ":"),
    ).encode("utf-8")


def expect_error(action, message: str) -> None:
    try:
        action()
    except ValueError as error:
        assert message in str(error), f"unexpected error: {error}"
    else:
        raise AssertionError(f"expected ValueError containing {message!r}")


def main() -> None:
    complete = manifest_bytes(
        ("linux", "amd64", None),
        ("linux", "arm64", None),
        ("linux", "arm", "v7"),
    )
    digest, platforms = MODULE.verify_manifests(
        {"v0.1.0": complete, "sha-abc": complete, "latest": complete}, REQUIRED
    )
    assert digest.startswith("sha256:")
    assert set(platforms) == set(REQUIRED)

    missing_arm = manifest_bytes(("linux", "amd64", None), ("linux", "arm64", None))
    expect_error(
        lambda: MODULE.verify_manifests({"v0.1.0": missing_arm}, REQUIRED),
        "linux/arm/v7",
    )

    changed = manifest_bytes(
        ("linux", "amd64", None),
        ("linux", "arm64", None),
        ("linux", "arm", "v7"),
        ("linux", "s390x", None),
    )
    expect_error(
        lambda: MODULE.verify_manifests({"v0.1.0": complete, "latest": changed}, REQUIRED),
        "do not reference the same manifest",
    )

    expect_error(
        lambda: MODULE.verify_manifests(
            {"v0.1.0": b'{"schemaVersion":2,"mediaType":"application/vnd.oci.image.manifest.v1+json"}'},
            REQUIRED,
        ),
        "not a multi-platform index",
    )

    print("Published image verification tests passed.")


if __name__ == "__main__":
    main()
