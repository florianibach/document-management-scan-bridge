# US-035: Publish multi-architecture Docker Hub images

## User story

**As a** self-hosting operator, **I want** versioned Scan Bridge images published automatically to Docker Hub, **so that** I can deploy a tested image on Raspberry Pi or AMD64 hosts without building it myself.

## Acceptance criteria

- A GitHub Actions workflow based on the PullPulse publishing approach logs in with repository secrets, builds through Docker Buildx/QEMU, and publishes to `${DOCKERHUB_USERNAME}/${DOCKERHUB_IMAGENAME}` without hard-coding an account or repository name.
- The published manifest contains `linux/amd64`, `linux/arm64`, and `linux/arm/v7` images, or a documented architecture is removed only when the application base image or a locked dependency demonstrably cannot support it.
- Publishing runs on pushes to the repository's default branch and through manual dispatch. Pull requests build and validate the image but never authenticate to Docker Hub or publish it.
- Each successful default-branch publication receives a version tag, a commit-derived tag, and the mutable `latest` tag. The version is calculated from existing Git release tags, starting at `v0.1.0`. Registry-side tag immutability, concurrency/retry protection, and interrupted-publication recovery without republishing are tracked separately in [US-042](../042-harden-docker-hub-release-immutability-and-recovery.md).
- A Git release tag is created and pushed only after the multi-architecture image publication and remote manifest/platform verification succeed, so a failed build or push does not present a complete release. Rerunning a failed publication has a documented recovery path.
- Docker Hub credentials use `DOCKERHUB_USERNAME` and `DOCKERHUB_TOKEN` GitHub secrets, the image name uses the `DOCKERHUB_IMAGENAME` repository variable, and logs and metadata do not expose secrets.
- The workflow passes the source revision into the existing image metadata and applies OCI labels, including source repository, revision, version, and license where available.
- A separate manually triggerable or README-change workflow can synchronize the repository README to the Docker Hub description, following the reference repository without causing an image release for documentation-only changes.
- GitHub Actions use pinned major versions of the official Docker and checkout actions. The implementation evaluates BuildKit provenance/SBOM support and enables it when compatible with Docker Hub multi-architecture publishing, or records a concrete reason for deferral; image signing and registry vulnerability enforcement are not silently implied.
- README release documentation covers required secrets/variables, triggers, tag semantics, supported platforms, local manifest inspection, failed-release recovery, and pulling a pinned version rather than relying on `latest` for reproducible deployment.
- Workflow validation and a release dry run verify metadata/tag generation and all target-platform builds without publishing from untrusted changes; the first authorized publication verifies the remote manifest and platform list.

## Out of scope

- Publishing to GitHub Container Registry or another registry.
- Embedding Docker Hub credentials in repository files or making them available to pull-request workflows.
- Guaranteeing vendor-specific image signing or vulnerability policy until the required mechanism is explicitly selected and configured.

## Dependencies

- US-001
- US-009
- US-023

## Completion evidence

- `.github/workflows/docker-image.yml` publishes on pushes to `master` and manual dispatch with `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN`, and `DOCKERHUB_IMAGENAME`; pull-request validation builds every target platform with `push: false`, read-only permissions, and no secrets. `.github/workflows/dockerhub-description.yml` synchronizes `README.md` without triggering an image release for documentation-only changes.
- Release run `52141486238` for `master` commit `d48a07ff9ee19ab3c9c586d8bbf2eb55f33f9493` completed successfully. Docker Hub tags `v0.1.0`, `sha-d48a07ff9ee19ab3c9c586d8bbf2eb55f33f9493`, and `latest` share digest `sha256:9005b5347ac0cae806fe1766b29c2f0cd355821980cf66046725b39beeec79d2` with `linux/amd64`, `linux/arm64`, and `linux/arm/v7` manifests plus BuildKit attestation manifests. Git tag `v0.1.0` points at the same commit.
- Remote image configuration contains OCI source, revision, version, title, and URL labels and `Build__Commit=d48a07ff9ee19ab3c9c586d8bbf2eb55f33f9493`. The repository has no license file, so `org.opencontainers.image.licenses` is empty as documented. Provenance (`mode=max`) and SBOM attestations are enabled.
- Local verification: `scripts/test-release-version.sh`, `scripts/test-published-image-verification.py`, `scripts/test-release-workflows.py`, `scripts/validate-repository.py`, `actionlint`, and the full .NET test suite passed. GitHub Actions also passed `.NET build and test`, `Container build and Compose validation`, and `Documentation and planning`. No local Docker daemon was available; multi-architecture builds and Compose validation ran in GitHub Actions.
- README release documentation covers secrets/variables, triggers, tag semantics, platforms, manifest inspection, recovery, pinned deployment, and the documented 25,000-byte Docker Hub README truncation. Docker Hub description synchronization succeeded; the stored description is 24,979 bytes.
- Accepted follow-up: strict registry-side immutable tag checks, concurrency/retry protection, and rebuild-free recovery are deferred to US-042. Scanner hardware behavior is not applicable to this deployment-story change.
