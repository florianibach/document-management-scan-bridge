#!/usr/bin/env python3
"""Checks Docker Hub registry tags before a release build to protect immutable tags."""

from __future__ import annotations

import argparse
import base64
import hashlib
import json
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request

REGISTRY = "https://registry-1.docker.io"
AUTH_URL = "https://auth.docker.io/token"
ACCEPT = ", ".join(
    [
        "application/vnd.oci.image.index.v1+json",
        "application/vnd.docker.distribution.manifest.list.v2+json",
        "application/vnd.oci.image.manifest.v1+json",
        "application/vnd.docker.distribution.manifest.v2+json",
    ]
)
REPOSITORY_PATTERN = re.compile(r"^[a-z0-9]+(?:[._-][a-z0-9]+)*/[a-z0-9]+(?:[._-][a-z0-9]+)*$")


def parse_repository(value: str) -> str:
    if not REPOSITORY_PATTERN.fullmatch(value):
        raise ValueError(f"invalid Docker Hub repository: {value!r}")
    return value


def obtain_pull_token(repository: str, username: str, password: str) -> str:
    query = urllib.parse.urlencode(
        {"service": "registry.docker.io", "scope": f"repository:{repository}:pull"}
    )
    request = urllib.request.Request(f"{AUTH_URL}?{query}")
    if username and password:
        credentials = base64.b64encode(f"{username}:{password}".encode("utf-8")).decode("ascii")
        request.add_header("Authorization", f"Basic {credentials}")
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            payload = json.load(response)
    except urllib.error.HTTPError as error:
        raise RuntimeError(f"Docker Hub token request failed with HTTP {error.code}") from error
    except urllib.error.URLError as error:
        raise RuntimeError(f"Docker Hub token request failed: {error.reason}") from error
    token = payload.get("token")
    if not isinstance(token, str) or not token:
        raise RuntimeError("Docker Hub token response did not contain a token")
    return token


def fetch_manifest(repository: str, tag: str, token: str) -> bytes | None:
    request = urllib.request.Request(
        f"{REGISTRY}/v2/{repository}/manifests/{tag}",
        headers={"Authorization": f"Bearer {token}", "Accept": ACCEPT},
    )
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            return response.read()
    except urllib.error.HTTPError as error:
        body = error.read()
        if error.code == 404:
            try:
                payload = json.loads(body.decode("utf-8"))
            except (UnicodeDecodeError, json.JSONDecodeError):
                payload = {}
            errors = payload.get("errors", []) if isinstance(payload, dict) else []
            codes = [
                entry.get("code")
                for entry in errors
                if isinstance(entry, dict) and isinstance(entry.get("code"), str)
            ]
            if not codes or "MANIFEST_UNKNOWN" in codes:
                return None
            raise RuntimeError(
                f"registry lookup for {repository}:{tag} failed with HTTP 404 ({', '.join(codes)})"
            ) from error
        raise RuntimeError(
            f"registry lookup for {repository}:{tag} failed with HTTP {error.code}"
        ) from error
    except urllib.error.URLError as error:
        raise RuntimeError(f"registry lookup for {repository}:{tag} failed: {error.reason}") from error


def decide_release_state(first_manifest: bytes | None, second_manifest: bytes | None) -> bool:
    """Return True when both immutable tags are absent and a build is needed."""
    if first_manifest is None and second_manifest is None:
        return True
    if first_manifest is None or second_manifest is None:
        raise ValueError(
            "partial Docker Hub release state: exactly one immutable tag is present"
        )
    first_digest = hashlib.sha256(first_manifest).hexdigest()
    second_digest = hashlib.sha256(second_manifest).hexdigest()
    if first_digest != second_digest:
        raise ValueError(
            "existing Docker Hub immutable tags reference different manifests"
        )
    return False


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", required=True, help="Docker Hub namespace/repository")
    parser.add_argument("--tag", action="append", required=True, help="Immutable tag to check")
    parser.add_argument("--github-output", help="Append needs_build to this GitHub output file")
    arguments = parser.parse_args()

    if len(arguments.tag) != 2:
        print("ERROR: exactly two --tag values are required", file=sys.stderr)
        return 2

    try:
        repository = parse_repository(arguments.repository)
        username = os.environ.get("DOCKERHUB_USERNAME", "")
        password = os.environ.get("DOCKERHUB_TOKEN", "")
        if bool(username) != bool(password):
            raise RuntimeError("both DOCKERHUB_USERNAME and DOCKERHUB_TOKEN must be set together")
        token = obtain_pull_token(repository, username, password)
        manifests = [fetch_manifest(repository, tag, token) for tag in arguments.tag]
        needs_build = decide_release_state(manifests[0], manifests[1])
    except (RuntimeError, ValueError) as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 1

    if arguments.github_output:
        with open(arguments.github_output, "a", encoding="utf-8") as output:
            output.write(f"needs_build={'true' if needs_build else 'false'}\n")

    if needs_build:
        print(
            f"No existing immutable tags for {arguments.tag[0]} and {arguments.tag[1]}; "
            "building a new publication."
        )
    else:
        print(
            f"Found already pushed matching tags for {arguments.tag[0]} and {arguments.tag[1]}; "
            "skipping the rebuild for recovery."
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
