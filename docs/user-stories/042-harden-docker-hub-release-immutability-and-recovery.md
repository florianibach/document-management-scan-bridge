# US-042: Harden Docker Hub release immutability and recovery

## User story

**As a** self-hosting operator, **I want** published Docker Hub version and commit tags protected against overwrites and partial release failures recovered deterministically, **so that** a released image tag always identifies the intended tested source revision and a failed publication cannot silently replace or duplicate a release.

## Acceptance criteria

- Before building, the publish workflow checks Docker Hub for existing immutable version and commit tags using a deterministic registry or manifest lookup. A missing tag (`404`/`MANIFEST_UNKNOWN`) is distinguished explicitly from authentication, authorization, network, and registry errors instead of being inferred from CLI error text.
- Existing immutable tags are never overwritten. Concurrent publish runs, retries, and manual reruns cannot create two releases with the same version or publish the same source revision under a second version.
- Git tag creation and image publication behave atomically from an operator perspective. If image tags were pushed but the Git tag push failed, a rerun verifies that the remote version and commit tags match the same manifest and required platforms, skips rebuilding and retagging immutable tags, repairs only the mutable `latest` tag if needed, and finishes by creating the Git release tag.
- Partial or mismatched remote state fails closed with an actionable, secret-free message and documented manual recovery steps. The workflow never force-overwrites an existing immutable Git or Docker Hub tag.
- Automated tests cover missing, present, partial, and mismatched remote tag states, digest comparison, authentication/network failures, version/tag calculation, and recovery decision logic. Workflow validation and PR dry runs continue to run without Docker Hub secrets or publishing.
- README documentation describes the enforced tag immutability, the exact failure and rerun behavior, the manual recovery path for inconsistent tags, and how to inspect remote manifests and digests.

## Out of scope

- Image signing, registry vulnerability enforcement, or changing the supported image platforms.
- Automatic deletion or garbage collection of incorrectly published Docker Hub tags.
- Rewriting Git history or force-pushing tags.

## Dependencies

- US-035
