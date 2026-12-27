#!/usr/bin/env python3
"""Static checks for the Docker Hub publishing workflow safety invariants."""

from __future__ import annotations

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WORKFLOWS = ROOT / ".github" / "workflows"
PLATFORMS = "linux/amd64,linux/arm64,linux/arm/v7"


def job_block(workflow: str, job_name: str) -> str:
    match = re.search(rf"^  {re.escape(job_name)}:\n(?P<body>.*?)(?=^  \S|\Z)", workflow, re.MULTILINE | re.DOTALL)
    assert match is not None, f"job {job_name} not found"
    return match.group("body")


def main() -> None:
    image_workflow = (WORKFLOWS / "docker-image.yml").read_text(encoding="utf-8")
    description_workflow = (WORKFLOWS / "dockerhub-description.yml").read_text(encoding="utf-8")

    for trigger in ("  push:", "  pull_request:", "  workflow_dispatch:"):
        assert trigger in image_workflow, f"missing trigger: {trigger}"
    assert '"README.md"' in image_workflow and '"docs/**"' in image_workflow
    assert PLATFORMS in image_workflow
    version_output_step = 'bash scripts/calculate-release-version.sh >> "$GITHUB_OUTPUT"'
    assert image_workflow.count(version_output_step) == 2, (
        "version calculation must write to GITHUB_OUTPUT in both validate and publish jobs"
    )

    validate_job = job_block(image_workflow, "validate")
    publish_job = job_block(image_workflow, "publish")
    assert "secrets." not in validate_job, "validation job must never access secrets"
    assert "push: false" in validate_job, "validation job must not push"
    assert "push: true" not in validate_job
    assert PLATFORMS in validate_job

    assert "contents: write" in publish_job
    assert "cancel-in-progress: false" in publish_job
    assert "secrets.DOCKERHUB_USERNAME" in publish_job
    assert "secrets.DOCKERHUB_TOKEN" in publish_job
    assert "vars.DOCKERHUB_IMAGENAME" in publish_job
    assert "secrets.DOCKERHUB_USERNAME }}/${{ vars.DOCKERHUB_IMAGENAME" in publish_job
    assert "floibach" not in image_workflow.lower(), "workflow must not hard-code a Docker Hub account"
    assert "floibach" not in description_workflow.lower(), "description workflow must not hard-code an account"
    assert "provenance: mode=max" in publish_job and "sbom: true" in publish_job
    assert PLATFORMS in publish_job
    assert "git tag" in publish_job and "git push origin" in publish_job

    assert "peter-evans/dockerhub-description@v5" in description_workflow
    assert "readme-filepath: README.md" in description_workflow
    assert "docker/build-push-action" not in description_workflow
    assert "secrets.DOCKERHUB_USERNAME" in description_workflow
    assert "secrets.DOCKERHUB_TOKEN" in description_workflow
    assert "vars.DOCKERHUB_IMAGENAME" in description_workflow

    print("Release workflow safety checks passed.")


if __name__ == "__main__":
    main()
