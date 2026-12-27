#!/usr/bin/env python3
"""Unit tests for Docker Hub immutable tag state checks."""

from __future__ import annotations

import importlib.util
import sys
from pathlib import Path

SCRIPT = Path(__file__).resolve().parent / "check-dockerhub-release-state.py"
sys.dont_write_bytecode = True
SPEC = importlib.util.spec_from_file_location("check_dockerhub_release_state", SCRIPT)
assert SPEC is not None and SPEC.loader is not None
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


def expect_error(action, message: str) -> None:
    try:
        action()
    except ValueError as error:
        assert message in str(error), f"unexpected error: {error}"
    else:
        raise AssertionError(f"expected ValueError containing {message!r}")


def main() -> None:
    assert MODULE.parse_repository("floibach/paperless-scan-bridge") == "floibach/paperless-scan-bridge"
    for invalid in ["paperless-scan-bridge", "Floibach/paperless", "floibach/a/b", "floibach/"]:
        expect_error(lambda value=invalid: MODULE.parse_repository(value), "invalid Docker Hub repository")

    assert MODULE.decide_release_state(None, None) is True
    assert MODULE.decide_release_state(b"manifest", b"manifest") is False
    expect_error(
        lambda: MODULE.decide_release_state(b"manifest", None),
        "partial Docker Hub release state",
    )
    expect_error(
        lambda: MODULE.decide_release_state(None, b"manifest"),
        "partial Docker Hub release state",
    )
    expect_error(
        lambda: MODULE.decide_release_state(b"first", b"second"),
        "reference different manifests",
    )

    print("Docker Hub release state tests passed.")


if __name__ == "__main__":
    main()
