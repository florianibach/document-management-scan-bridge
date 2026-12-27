# Document Scan Bridge

<p align="center">
  <img src="docs/brand/images/document-scan-bridge-app-icon.jpg" alt="Document Scan Bridge app icon" width="120">
</p>

[![GitHub Repo](https://img.shields.io/badge/GitHub-Repository-blue?logo=github)](https://github.com/florianibach/document-management-scan-bridge)

[![DockerHub Repo](https://img.shields.io/badge/Docker_Hub-Repository-blue?logo=docker)](https://hub.docker.com/r/floibach/document-management-scan-bridge)

[![Build](https://github.com/florianibach/document-management-scan-bridge/actions/workflows/build.yml/badge.svg)](https://github.com/florianibach/document-management-scan-bridge/actions/workflows/build.yml)

Document Scan Bridge (Docker Hub image `floibach/document-management-scan-bridge`) is a small, self-hosted, mobile-first ASP.NET Core Blazor Server application for scanning documents with a network multifunction printer and sending them to [Paperless-ngx](https://docs.paperless-ngx.com/). It is built for homelab environments and runs as a single Linux container on AMD64, ARM64, and ARMv7 hosts, including a Raspberry Pi.

The application discovers eSCL/AirScan scanners via DNS-SD/mDNS, validates the selected device through its `ScannerCapabilities` endpoint, and captures simplex or manual-duplex documents from the platen or automatic document feeder. It guides users through review, page editing, PDF creation, batch splitting, and Paperless upload. It starts with one shared anonymous profile and no login screen; optional OpenID Connect sign-in provides separate household profiles.

---

This project is built and maintained in my free time. If it helps you or saves you some time, you can support my work on [![BuyMeACoffee](https://raw.githubusercontent.com/pachadotdev/buymeacoffee-badges/main/bmc-black.svg)](https://buymeacoffee.com/floibach). Thank you for your support!

## TL;DR

- **What:** a guided scan-to-Paperless workflow for network scanners that support eSCL/AirScan.
- **Manual duplex:** scan the fronts, flip the stack when prompted, scan the backs, and let Scan Bridge restore the reading order without a duplex-capable feeder. See [Manual duplex scanning](#manual-duplex-scanning).
- **Start:** pull the published Docker Hub image `floibach/document-management-scan-bridge` and run it with Compose; no repository checkout or local build is required.
- **Profiles:** one shared anonymous profile by default; optional OpenID Connect login for separate profiles.
- **Hardware:** the HP Color Laser MFP 178/179 is the only device tested so far; see [Supported devices](#supported-devices).

## Quick start (Docker Hub image, anonymous mode)

The quick start pulls the published multi-architecture image `floibach/document-management-scan-bridge` and does not require cloning or building the repository. Save the following file as `compose.yaml` in an empty directory on a Linux Docker host that is on the same network as the scanner and Paperless-ngx.

```yaml
services:
  scan-bridge:
    image: floibach/document-management-scan-bridge:latest
    container_name: scan-bridge
    # Required for mDNS discovery of eSCL/AirScan scanners on the LAN.
    network_mode: host
    environment:
      APPLICATION_HTTP_PORT: ${APPLICATION_HTTP_PORT:-8080}
      Paperless__BaseUrl: ${PAPERLESS_URL:-http://paperless:8000}
      Paperless__ApiToken: ${PAPERLESS_TOKEN:-}
      Profiles__Mode: ${PROFILE_MODE:-Anonymous}
    volumes:
      - ./app/data:/app/data
      - ./app/temp:/app/temp
    restart: unless-stopped
```

Create an untracked `.env` file next to `compose.yaml` and replace the example Paperless URL and token:

```dotenv
APPLICATION_HTTP_PORT=8080
PAPERLESS_URL=https://paperless.example.test
PAPERLESS_TOKEN=replace-with-a-paperless-api-token
PROFILE_MODE=Anonymous
```

Start the service and verify readiness:

```bash
docker compose pull
docker compose up --detach
curl --fail "http://127.0.0.1:${APPLICATION_HTTP_PORT:-8080}/health"
```

Open `http://<docker-host>:8080` (or `http://localhost:8080` on the Docker host). On first use, open **Settings** to discover and select the scanner, then return to **Scan**. The Paperless token must belong to a user with read access to documents, correspondents, document types, and tags, and permission to add documents; see [Paperless-ngx einrichten und hochladen](#paperless-ngx-einrichten-und-hochladen).

`latest` follows the newest release. For reproducible deployments, pin a version tag such as `floibach/document-management-scan-bridge:v0.1.0` (or a `sha-` tag); see [Tags, metadata, and release flow](#tags-metadata-and-release-flow). The published image supports `linux/amd64`, `linux/arm64`, and `linux/arm/v7`.

With the default anonymous mode there is no login screen: every visitor shares the same profile, scanner settings, Paperless defaults, and open scans. Anyone who can reach port `8080` can use Scan Bridge. Restrict access to the trusted LAN or put it behind an authenticating HTTPS reverse proxy, and use [OpenID Connect](#profile-mode-and-openid-connect-sign-in) when separate profiles are required.

Do not add a `ports:` mapping while `network_mode: host` is active: the application listens directly on the host at `APPLICATION_HTTP_PORT` (default `8080`). The entrypoint creates the bind-mount directories if needed, gives the unprivileged image user access, and drops root privileges before starting the application. No Docker named volumes or manual UID/GID configuration are required. The image includes `sane-utils` and `sane-airscan` for AMD64, ARM64, and ARMv7. The checked-in [`compose.yaml`](compose.yaml) builds a local image from source and also accepts a pulled image through `SCAN_BRIDGE_IMAGE`; see [Local development](#local-development) and [Container operation](#container-operation).

## Features

### Manual duplex on a simplex ADF

Manual duplex is a first-class part of the scan workflow. For a two-sided document in a supported simplex automatic document feeder, Scan Bridge captures every front, pauses with a numbered stack-flip instruction, and starts the back-side pass only after explicit confirmation. It then interleaves fronts and backs into reading order. For the tested HP Color Laser MFP 179fnw, the scanner returns the flipped back-side pass in reverse order and Scan Bridge corrects that automatically; for an odd page count, mark the final back side as blank and the scanner-returned blank is omitted. Other unequal pass counts stop at a resolution step instead of guessing. See [Manual duplex scanning](#manual-duplex-scanning) for the complete sequence.

### Scanning and workflow

- Guided, mobile-first workflow with the steps Prepare, Scan, Review, PDF, and Send.
- Direct DNS-SD/mDNS discovery of `_uscan._tcp` and `_uscans._tcp` scanners, validated against the device's eSCL `ScannerCapabilities` endpoint before selection.
- Platen and automatic document feeder capture, including manual two-pass duplex with stack-flip guidance and page-order correction.
- Source validation before each capture, activity/loading states, cancellation, long-scan timeout decisions, and browser notifications.
- Preview pages, rotate them in 90-degree steps, and remove pages with confirmation; split a scan batch into multiple documents with independent Review → PDF → Send flows.
- Lossless PDF creation from the original page images, with per-document Paperless metadata, tags, upload state, and retry handling.
- Open saved scans can be resumed or discarded from the **Open scans** list; active files remain server-side under temporary storage.
- Installable online-first Progressive Web App (PWA) with an offline notice and no automatic replay of scanner actions or uploads.

### Profiles and Paperless

- **Anonymous mode** (default): one deployment-local shared profile without login; deployment-provided Paperless URL and token.
- **OpenID Connect mode**: sign-in required, profiles isolated by provider issuer and subject, optional per-profile Paperless URL and encrypted API token, plus profile defaults for scanner and metadata.
- Paperless-ngx connection checks, metadata loading, HTTP/HTTPS policy, visible operation errors with diagnostic IDs, and processing notices after upload.

### Deployment and operations

- Single Linux container with ARM64, AMD64, and ARMv7 support and a health endpoint at `/health`.
- SQLite persistence, generated `sane-airscan` configuration, persisted ASP.NET Core data-protection keys, and bind mounts for host-visible data.
- Host networking for scanner multicast discovery; no external database or message broker required.
- Structured logs, a Status page, backup/restore and rollback documentation, and CI covering tests, the .NET build, container build, and Compose validation.

## Architecture

```text
Mobile browser
    │
    ▼
Blazor Server UI
    │
    ▼
Workflow/application services
    ├──► Scanner adapter ──► sane-airscan / scanimage ──► HP network MFP
    ├──► Preview, page editing, and PDF assembly
    ├──► SQLite
    └──► Paperless-ngx REST API
```

The application is a single ASP.NET Core Blazor Server container. Workflows run server-side per browser circuit, while saved scan sessions and batch state are stored under `/app/temp`; SQLite stores configuration, profiles, defaults, and scan metadata under `/app/data`. Scanner discovery targets eSCL/AirScan devices on the local network, and the generated persistent `sane-airscan` configuration is linked into the package-standard `/etc/sane.d/airscan.conf` path.

## Non-goals

This project deliberately does **not** aim to:

- Replace Paperless-ngx or act as a document archive; Paperless performs OCR and document processing.
- Provide custom OCR tuning, PDF/A, searchable text, signatures, or document-management targets other than Paperless-ngx.
- Support offline scanning, queued or background uploads, native app-store apps, or automatic replay of scanner actions and uploads.
- Discover WSD-only or USB-only scanners; the setup workflow requires an eSCL/AirScan endpoint advertised via DNS-SD/mDNS.
- Provide a built-in local account system or general multi-tenant identity management; use the shared anonymous mode or configured OpenID Connect profiles.
- Reliably wake a sleeping scanner through experimental network probes; see the [supported-device notes](docs/supported-devices/hp-color-laser-mfp-178-179.md).

## Important notes

- **Linux host networking is required** for mDNS discovery. The scanner and Scan Bridge must be on the same network, with multicast DNS (UDP 5353) and eSCL traffic allowed by the firewall. On Docker Desktop, enable host networking or run the application directly with `dotnet run`.
- **Anonymous mode has no authentication.** It is suitable for a trusted LAN or a protected reverse proxy, not direct exposure to the internet.
- Keep `.env`, Paperless API tokens, OIDC client secrets, scanner identifiers, and private hostnames out of Git, screenshots, support requests, and shared diagnostics.
- Only the HP Color Laser MFP 178/179 has been tested so far. Other devices need a working eSCL/AirScan endpoint and must be verified; feeder, duplex, and sleep behavior vary by model and firmware.
- The container entrypoint prepares mounted directories and immediately drops root privileges. `APP_UID` is an internal base-image variable, not a Compose setting.

## Data persistence

The supplied Compose configuration uses bind mounts only, with no Docker named volumes:

- `./app/data` contains the SQLite database (`bridge.db`), selected scanner state, generated SANE configuration, profile defaults, and ASP.NET Core data-protection keys (`dataprotection-keys/`).
- `./app/temp` contains active scan sessions, source PNG pages, working copies, saved batch state, and generated PDFs.

Back up `./app/data` while the container is stopped. Back up `./app/temp` only if you intentionally want to recover unfinished scan artifacts; an in-progress scanner process cannot be recovered after shutdown. Back up the data-protection key ring together with the database if profile tokens must remain decryptable. See [Deployment hardening](#deployment-hardening) for concrete backup and restore commands.

## Supported devices

The following device has been tested by a user; compatibility depends on firmware, configuration and network environment. See the device page for tested functionality, limitations and known issues.

| Device | Tested connection | Details |
| --- | --- | --- |
| HP Color Laser MFP 178/179 (exact variant not confirmed) | Network eSCL/AirScan via sane-airscan | [Test results and sleep-mode workaround](docs/supported-devices/hp-color-laser-mfp-178-179.md) |

Devices not listed here are **not necessarily unsupported**; they have not been verified by this project. They need a working network eSCL/AirScan scanner endpoint advertised through DNS-SD/mDNS, reachable from the Scan Bridge host, and a source supported by the installed sane-airscan backend. The advertised capabilities must pass Scan Bridge's validation. Actual scanning, feeder and duplex support depend on the device and must be tested; WSD-only and USB-only discovery are not currently supported by the application's setup workflow.

## Install as a web app

Serve Scan Bridge over **HTTPS**, including on your local network, with a certificate trusted by the device. `localhost` is also considered a secure context for local development. The browser, reverse proxy, and any identity provider must be able to reach the application normally; installation does not bypass authentication or change profile access.

- **Android Chrome or Edge:** open Scan Bridge, then use the browser menu's **Install app** or **Add to Home screen**. Labels vary by browser and version.
- **Desktop Chrome or Edge:** use the install icon in the address bar or the browser menu's install option. Manage or remove the app through the browser's installed-app list or the operating system.
- **iPhone/iPad Safari:** use **Share → Add to Home Screen** and enable **Open as Web App** when offered. Remove the icon from the home screen. Platform behavior depends on iOS/iPadOS version.

The regular website works without installation. Scanning, viewing documents, authentication and uploads require a live connection. On a network failure the app shows an offline or reconnect message; restore connectivity and retry intentionally. It never queues or automatically replays scanner actions or uploads. The service worker does not use offline caches for credentials, pages, profiles, scanner responses, scans or PDFs, and shares the existing browser-notification worker. Updates are fetched from the server; restart the installed app if the browser retains an older session.

Installation, standalone display, sign-in and recovery still require verification on the target mobile and desktop browsers; browser and OS behavior varies. Uninstalling the web app removes its launcher, not server-side documents or accounts.

## Mobile-first application shell

The application uses the same three destinations on every viewport: **Scan**, **Settings**, and **Status**. On phones they form a touch-sized bottom navigation; from tablet/desktop widths they use the persistent sidebar. The upper-right account menu always identifies the resolved shared-household or authenticated profile. In anonymous mode it explains that settings are shared; after OpenID Connect sign-in it presents the display name, safe provider image or initials, and the sign-out action without exposing provider boilerplate, identity keys, or tokens. The menu supports keyboard focus, Escape, outside-click, and touch input.

**Scan** shows only the current known step in the ordered sequence Prepare, Scan, Review, PDF, and Send; when saved sessions exist, it lists them under **Open scans** for resume or confirmed dismissal. Scanner discovery and selection live in **Settings**. Build, health, mDNS, capability-validation, and deployment guidance are separated under **Status**. State cards use concise messages and keep technical detail behind an explicit disclosure.

## Local development

Install the .NET SDK version selected by `global.json`, then run:

```bash
dotnet restore --locked-mode
dotnet build --configuration Release --no-restore
dotnet test --configuration Release --no-build
dotnet run --project src/PaperlessScanBridge.Web
```

Open the URL printed by the application. The health endpoint is `/health`. SQLite data and temporary files are written to ignored `data/` and `temp/` directories.

## Container operation

The checked-in [`compose.yaml`](compose.yaml) builds a local image from the repository. For a deployment without a source checkout, use the Docker Hub quick start above.

```bash
docker compose up --detach --build
curl --fail "http://localhost:${APPLICATION_HTTP_PORT:-8080}/health"
docker compose logs scan-bridge
docker compose down
```

For a local image, pass the current commit so the running version is visible in the page header and OCI image metadata:

```bash
export GIT_COMMIT="$(git rev-parse --short HEAD)"
docker compose up --detach --build
```

The image installs `sane-utils` and `sane-airscan` for AMD64, ARM64, and ARMv7 (`linux/arm/v7`). Compose uses the Linux host network so multicast scanner discovery reaches the container; the configured `APPLICATION_HTTP_PORT` (default `8080`) is therefore opened directly by the application rather than published through Docker. The bind mounts `./app/data:/app/data` and `./app/temp:/app/temp` keep the selected scanner, generated SANE configuration, and temporary storage directly accessible on the host. Override `PAPERLESS_URL` and `PAPERLESS_TOKEN` through the environment; never commit the token.

No UID or GID configuration and no manual directory creation are required. Like many third-party images, the container starts through a small entrypoint: it creates the mounted directories when necessary, gives the image's built-in unprivileged .NET user access, and then immediately drops root privileges before starting the application. `APP_UID` is an internal variable supplied by Microsoft's ASP.NET base image, not a setting that users need to provide in Compose.

`/app/data/dataprotection-keys` is a directory created by the application at startup; it is expected not to exist on the first run. The entrypoint only prepares its parent bind mount so that the unprivileged application can create it.

The image keeps SANE's package-standard `/etc/sane.d` configuration directory. `/etc/sane.d/airscan.conf` is a symbolic link to the generated, persistent `/app/data/sane.d/airscan.conf`; the adjacent package-managed `dll.conf` and `dll.d/airscan` registration therefore remain available without relying on a custom configuration search path. Because the application performs DNS-SD itself and writes a validated static device, the generated `[options]` section sets `discovery = disable`. This prevents sane-airscan from starting its separate Avahi/WSD discovery and makes it use only the configured endpoint. `airscan-discover` still requires Avahi, but it is not part of the application workflow.

Scanner discovery is implemented in .NET with DNS-SD queries for `_uscan._tcp.local.` and `_uscans._tcp.local.`. It does not execute `airscan-discover` and does not require an Avahi daemon. The Linux Docker host and scanner must be on the same network, with multicast DNS (UDP 5353) and the scanner's eSCL traffic permitted by the host firewall. Select a result in the web UI; the server validates `<advertised eSCL URL>/ScannerCapabilities`, stores only a validated selection in SQLite, and atomically writes `airscan.conf`. URLs submitted by the browser are never accepted.

Discovery and selection are also exposed for operational diagnostics through `GET /api/scanners`, `POST /api/scanners/{discoveryId}/select`, and `GET /api/scanners/selected`. A discovery ID expires after five minutes. Duplicate HTTP and HTTPS advertisements are combined with HTTPS preferred, and the UI reports multicast timeouts, empty results, validation errors, and duplicate advertisements. Scanner setup actions that change the shared discovery or selection state do not run concurrently; the discovery and selection endpoints return HTTP 409 while another such action is running. Retry explicitly rather than automatically replaying a request after reconnecting.

When one physical scanner advertises both protocols, HTTPS is validated first. If—and only if—HTTPS fails because the device certificate is untrusted or does not match its IP address, the server validates the matching DNS-SD-advertised HTTP endpoint. It never disables certificate validation and never accepts a fallback URL from the browser. Timeouts, invalid XML, invalid capabilities, and other failures do not trigger a downgrade.

`docker compose logs --follow scan-bridge` reports when the .NET Zeroconf backend starts, which DNS-SD service types it queries, advertisement and unique-scanner counts, eSCL validation, persistence, generated sane-airscan configuration, and later `scanimage` discovery/capability inspection. Scanner document data and API tokens are never logged.

ASP.NET Core data-protection keys are persisted under `/app/data/dataprotection-keys` in the existing data volume. This prevents antiforgery cookies from becoming unreadable after ordinary container recreation. The cookie name was also versioned so a token created by an older image is ignored once during this upgrade instead of producing repeated decryption errors.

Host networking is supported by the intended Linux/Raspberry Pi deployment. On Docker Desktop, enable host networking in Docker Desktop settings or run the application directly with `dotnet run` for scanner discovery.

Configuration uses standard ASP.NET Core keys. In Compose, most operator-facing settings are exposed as shell-style variables with safe defaults. Put overrides in an untracked `.env` file next to `compose.yaml`, export them in the shell before running Compose, or provide them through your deployment system. Compose substitutes `${NAME:-default}` before the container starts; inside the container the resulting environment variables use ASP.NET Core's double-underscore section syntax, for example `Paperless__BaseUrl` maps to `Paperless:BaseUrl`.

Example `.env`:

```dotenv
GIT_COMMIT=local-dev
SCAN_BRIDGE_IMAGE=paperless-scan-bridge:local
APPLICATION_HTTP_PORT=8080
PAPERLESS_URL=https://paperless.example.test
PAPERLESS_TOKEN=replace-with-a-paperless-api-token
PAPERLESS_TIMEOUT_SECONDS=60
PAPERLESS_SHOW_HTTP_WARNING=true
SCANNER_SCAN_TIMEOUT_SECONDS=1800
SCANNER_MAXIMUM_SCAN_DURATION_SECONDS=14400
```

Do not commit `.env`, API tokens, client secrets, private scanner IDs, or private hostnames. After changing variables, recreate the service with `docker compose up --detach --build` and confirm the effective configuration with `docker compose config` before sharing diagnostics.

| Compose variable | Container key | Default | Meaning |
| --- | --- | --- | --- |
| `SCAN_BRIDGE_IMAGE` | Compose image reference | `paperless-scan-bridge:local` | Image tag used for a local build or a pulled release. Set to a pinned Docker Hub version tag such as `floibach/document-management-scan-bridge:v0.1.0` for deployments; not secret. |
| `GIT_COMMIT` | `Build__Commit` image build argument and label | `unknown` | Shows the running source revision in the UI and OCI metadata. |
| `APPLICATION_HTTP_PORT` | `ASPNETCORE_HTTP_PORTS` (set by the entrypoint) | `8080` | HTTP port listened on directly through Linux host networking. Integer from `1` to `65535`; not secret. |
| `PAPERLESS_URL` | `Paperless__BaseUrl` | `http://paperless:8000` | Absolute `http://` or `https://` Paperless-ngx base URL used by connection checks, metadata loading, and uploads. HTTPS is recommended; HTTP is unencrypted. Credentials in the URL are rejected. |
| `PAPERLESS_TOKEN` | `Paperless__ApiToken` | empty | Deployment-wide Paperless API token used by the anonymous shared profile and optionally as a fallback for authenticated profiles. Treat it as a secret; authenticated profiles can store an encrypted token of their own. |
| `PAPERLESS_TIMEOUT_SECONDS` | `Paperless__TimeoutSeconds` | `60` | HTTP timeout for Paperless connectivity, metadata loading, and upload calls. |
| `PAPERLESS_SHOW_HTTP_WARNING` | `Paperless__ShowHttpWarning` | `true` | Shows the unencrypted-connection warning when the effective Paperless URL uses HTTP. Set `false` to hide only this UI notice; HTTP remains unencrypted and HTTPS remains recommended. Not secret. |
| `SCANNER_DEVICE_ID` | `Scanner__DeviceId` | empty | Optional fixed SANE device identifier for diagnostics or deployments that bypass UI selection. Prefer UI discovery for normal use. |
| `SCANNER_TIMEOUT_SECONDS` | `Scanner__TimeoutSeconds` | `30` | Timeout for short scanner discovery and capability commands. |
| `SCANNER_SCAN_TIMEOUT_SECONDS` | `Scanner__ScanTimeoutSeconds` | `120` | User-confirmation interval while a scan process is still running. Increase for slow ADF batches. |
| `SCANNER_MAXIMUM_SCAN_DURATION_SECONDS` | `Scanner__MaximumScanDurationSeconds` | `14400` | Hard safety limit for abandoned scan processes. |
| *(Compose fixed)* | `Persistence__ConnectionString` | `Data Source=/app/data/bridge.db` | SQLite database path in the persistent data volume. Change only together with backup/restore plans. |
| *(Compose fixed)* | `TemporaryStorage__Path` | `/app/temp` | Temporary scan/PDF working directory. Keep it on writable storage with enough free space for large jobs. |
| *(Compose fixed)* | `DataProtectionStorage__Path` | `/app/data/dataprotection-keys` | Persisted ASP.NET Core data-protection key ring used for cookies and future encrypted profile secrets. |
| *(Compose fixed)* | `ScannerDiscovery__SaneConfigurationDirectory` | `/app/data/sane.d` | Persistent directory where the application writes generated sane-airscan configuration. |
| `PROFILE_MODE` | `Profiles__Mode` | `Anonymous` | `Anonymous` uses one shared no-login profile; `OpenIdConnect` requires OIDC sign-in and isolates profiles by issuer plus subject. |
| `PROFILE_ANONYMOUS_SUBJECT` | `Profiles__AnonymousSubject` | `scan-bridge-local-anonymous-profile` | Stable deployment-local subject for the shared anonymous profile. Not secret; keep stable across restarts. |
| `PROFILE_LEGACY_DEFAULTS_MIGRATION` | `Profiles__LegacyDefaultsMigration` | `MoveToAnonymous` | One-time handling for pre-US-011 local defaults. `MoveToAnonymous` keeps them on the anonymous profile; `Reset` can be used before first authenticated production use to discard them. |
| `PROFILE_ALLOW_PAPERLESS_URL_OVERRIDE` | `ProfileServices__AllowProfileUrlOverride` | `true` | Lets authenticated profiles store a validated Paperless URL; set `false` to enforce the deployment URL. |
| `PROFILE_ALLOW_DEPLOYMENT_TOKEN_FALLBACK` | `ProfileServices__AllowDeploymentTokenFallback` | `false` | Allows authenticated profiles without their own token to use the shared administrator-managed `PAPERLESS_TOKEN`. Securely disabled by default; not secret and cannot be changed by profile owners. |
| `PROFILE_REMOTE_SIGNOUT_URL` | `Profiles__RemoteSignOutUrl` | empty | Optional absolute HTTPS provider logout URL used after local cookie removal. Leave empty when the provider advertises an OIDC `end_session_endpoint`; configure it only for providers whose supported logout flow is not discoverable from their metadata. |
| `OIDC_AUTHORITY` | `Authentication__Oidc__Authority` | empty | OpenID Connect issuer/authority, for example `https://accounts.google.com`. Required when `PROFILE_MODE=OpenIdConnect`. |
| `OIDC_CLIENT_ID` | `Authentication__Oidc__ClientId` | empty | OIDC web application client ID. Treat deployment-specific values as sensitive operational metadata. |
| `OIDC_CLIENT_SECRET` | `Authentication__Oidc__ClientSecret` | empty | OIDC web application client secret. Secret; store only in `.env` or a secret manager. |


Advanced ASP.NET Core configuration keys can also be set directly with double underscores, but prefer the documented Compose variables above for supported deployments.

To change the listener, set `APPLICATION_HTTP_PORT` in `.env` (for example, `APPLICATION_HTTP_PORT=8090`) and recreate the container; a restart without recreation does not apply changed Compose environment values. The application listens on that port in the host network namespace, and Compose deliberately adds no `ports` mapping. Validate the resolved listener and health-check URL before starting:

```bash
docker compose config
APPLICATION_HTTP_PORT=8090 docker compose config
docker compose up --detach --build --force-recreate
curl --fail "http://127.0.0.1:${APPLICATION_HTTP_PORT:-8080}/health"
```

Startup rejects blank, malformed, zero, negative, and above-`65535` values with an `APPLICATION_HTTP_PORT` diagnostic. It also checks the Linux TCP listener tables before launching ASP.NET Core and reports when another process already owns the port. If startup fails, inspect `docker compose logs scan-bridge`, find the conflicting host service with `sudo ss -ltnp | grep ":${APPLICATION_HTTP_PORT:-8080} "`, choose a free port, then recreate the service. There is a small unavoidable race between the preflight check and Kestrel binding; if another process claims the port in that interval, Kestrel fails startup rather than switching ports.

## Simplex scanning

Scanning is the primary action and therefore appears first on the start page. The application caches the last successfully inspected SANE device identifier, input sources, and resolutions in SQLite. Selecting a known scanner uses this cache immediately and does not run `scanimage -L`. Use **Refresh scanner capabilities** when the device, network, container, or SANE configuration changed. Discovery, validation, activation, refresh, and removal show action-specific activity indicators and temporarily disable related scanner controls without blocking unrelated work.

A platen job captures one page; an ADF job continues until the feeder is empty. The page reports queued, running, completed, cancelled, and failed states and disables duplicate submission while a scan is active. Scanner discovery and capability inspection display an activity indicator while `scanimage` is running. Cancellation terminates the underlying process when supported.

The source displayed on the initial page is the exact source submitted to `scanimage`. Each capture first reads the live options for that device and refuses to scan if the selected source cannot be verified; it never substitutes the flatbed. If a capability refresh removes the previous source, explicitly select an available source before scanning again. Manual duplex uses the selected feeder if one is selected, or the available feeder when the simplex selection is the flatbed. The same source check applies to both duplex passes.

`Scanner:TimeoutSeconds` limits short discovery/capability commands. `Scanner:ScanTimeoutSeconds` is instead a 1,800-second (30-minute) user-confirmation interval: when it expires, the still-running process is left intact and the UI asks whether the scanner is still working. “Weiter warten” resets that interval; “Scan jetzt abbrechen” cancels the process and cleans the session. `Scanner:MaximumScanDurationSeconds` remains a final 14,400-second (four-hour) safety boundary for abandoned jobs. Compose exposes these as `SCANNER_SCAN_TIMEOUT_SECONDS` and `SCANNER_MAXIMUM_SCAN_DURATION_SECONDS`.

The application stores complete PNG pages under `<TemporaryStorage:Path>/<session-id>/`. A cancelled, timed-out, failed, or empty scan removes its entire session, including partial files. Session identifiers and page counts may appear in logs, but scanner output, document content, command stderr, and file names are not logged. These files are deliberately not exposed over HTTP and are consumed by preview, page editing, PDF creation, and upload.

## Manual duplex scanning

For a two-sided document in a simplex ADF, choose **Manuellen Duplex-Scan starten**. Duplex always uses the scanner's available ADF source, even when the simplex source selector currently shows the platen; the selected color mode and resolution are applied unchanged to both passes and are summarized above the start button. The application first captures every front, then stops and displays a touch-friendly, numbered stack-flip instruction. It cannot start the second pass until **Stapel liegt richtig – Rückseiten scannen** is pressed. Keep the stack together and do not change its order while flipping it.

The HP Color Laser MFP 179fnw's verified feeder behavior returns the flipped back-side pass in reverse reading order. The workflow reverses that pass and alternates it with the fronts. If the physical document has an odd number of printed pages, select **Die allerletzte Rückseite des Dokuments ist leer** before confirming. A scanner-returned blank first image is then omitted; scanners that suppress that blank are supported as well. Other unequal pass counts stop at a resolution screen instead of guessing: check the stack and restart both passes.

The active two-pass coordinator belongs to the current Blazor browser circuit rather than to an application-wide singleton. Independently connected browsers therefore have separate status, flip confirmation, and cancellation controls. A temporary SignalR reconnect retains the circuit; a full reload intentionally starts a new browser circuit and cancels its abandoned in-process scan. Temporary pages and the scanner process remain server-side because a browser cannot safely execute or own `scanimage`. In a multi-node deployment, keep standard Blazor circuit affinity for the duration of an active scan; a running physical scanner process cannot migrate between hosts.

## Preview and page editing

After a successful simplex or manual-duplex scan, the active browser circuit shows every page in its current reading order. Responsive thumbnails use native lazy loading so large batches do not block the mobile screen. A page can be rotated clockwise in 90-degree steps or removed only through a separate confirmation action; page numbers are recalculated immediately.

These edits are non-destructive session metadata: original PNG files retain their scan quality and are not changed or deleted. An unreadable or corrupt PNG is marked individually, while the remaining pages stay editable. Reloading the page intentionally discards the active edit state; saved scan pages and completed PDFs remain in temporary storage.

When a batch is split into documents, each boundary follows the first remaining page of the later document rather than a numeric page position. Removing pages before or directly at that boundary therefore renumbers and advances the marker immediately; removing every page belonging to a document collapses its boundary instead of creating an empty document. The corrected boundaries are saved with the temporary batch and restored consistently after a refresh.

## PDF creation

After reviewing the pages, select **PDF erstellen**. The application uses the visible page order and applies every 90-degree rotation and deletion to one final PDF. Unavailable or corrupt pages block creation with a recoverable message. The default keeps the original PNG image data lossless and sizes each PDF page at the scan-oriented default of 300 dpi; OCR, PDF/A, signatures, and searchable text are deliberately not added.

The completed file is written as `<session>/document.pdf.partial`, closed, and then atomically renamed to `document.pdf`, so the download endpoint can never publish a partial result. Repeating creation replaces the previous complete PDF. Success removes the partial file; cancellation and failure also remove it while retaining the original scan pages and non-destructive edit state for retry. The complete PDF and source pages remain together in temporary session storage until a later workflow deletes the session or the deployer clears the configured `TemporaryStorage` volume. This retention is intentional recovery behavior for US-006; automated age-based retention belongs to deployment hardening.

## Paperless-ngx einrichten und hochladen

1. In Paperless-ngx anmelden, rechts oben das Benutzermenü öffnen und **Mein Profil** wählen.
2. Im Bereich **API-Authentifizierung** mit dem runden Pfeil einen Token erzeugen beziehungsweise erneuern und den angezeigten Wert kopieren. Ein erneuerter Token macht den bisherigen Token ungültig. Details stehen in der [Paperless-ngx-Dokumentation zur API-Authentifizierung](https://docs.paperless-ngx.com/api/#authorization).
3. Auf dem Scan-Bridge-Host eine nicht versionierte `.env`-Datei neben `compose.yaml` anlegen:

   ```dotenv
   PAPERLESS_URL=https://paperless.example.test
   PAPERLESS_TOKEN=den-kopierten-token-hier-einsetzen
   ```

   `PAPERLESS_URL` akzeptiert eine absolute URL mit `https://` (empfohlen) oder `http://`, auch für Paperless-Instanzen außerhalb von `localhost`. HTTP verschlüsselt weder API-Token noch Metadaten oder Dokumente; andere Teilnehmer im lokalen Netz können den Verkehr beobachten oder verändern. Relative URLs, andere Protokolle und URLs mit eingebettetem Benutzername oder Passwort werden abgelehnt. Die HTTPS-Zertifikatsprüfung bleibt immer aktiv. Betreiber, die dieses Risiko bereits anderweitig kommunizieren, können ausschließlich den Hinweis in der Oberfläche mit `PAPERLESS_SHOW_HTTP_WARNING=false` ausblenden; die Einstellung ändert weder den Transport noch dessen Sicherheit.

4. `docker compose up --detach --build` ausführen. Die `.env`-Datei und der Token dürfen nicht committed, in Screenshots geteilt oder in Support-Ausgaben eingefügt werden. Der Benutzer des Tokens benötigt mindestens Leserechte für Dokumente, Korrespondenten, Dokumenttypen und Tags sowie die Berechtigung zum Hinzufügen von Dokumenten.
5. Nach der PDF-Erstellung **Verbindung prüfen und Metadaten laden** wählen. Titel, Korrespondent, Dokumenttyp und Tags auswählen und anschließend **An Paperless senden** drücken. Nach Annahme zeigt die Anwendung die Paperless-Auftrags-ID und weist darauf hin, dass die weitere Verarbeitung dauern kann und in Paperless-ngx unter **File Tasks** geprüft werden kann. Bei Netzwerk- oder Serverfehlern bleibt `document.pdf` in der Scan-Sitzung erhalten und der kontrollierte erneute Versuch ist möglich.

The active Send step keeps metadata and upload failures visible until they are retried, succeed, are deliberately dismissed, or the workflow is left. It distinguishes missing configuration, invalid authentication (HTTP 401), missing permission (HTTP 403), network and timeout problems, invalid responses, and Paperless server failures. Configuration and permission failures link directly to Paperless settings; all failures offer the relevant retry. A short diagnostic ID can be copied into an operator report and correlated with `docker compose logs` without exposing tokens, response bodies, document contents, metadata, or filenames. For split batches, the alert names the affected workflow document, and a failed document remains unsent and retryable while already accepted documents are never uploaded again. `PAPERLESS_TIMEOUT_SECONDS` changes the default 60-second limit when needed. Paperless performs OCR and its normal processing; the bridge does not wait for completion.

## Lokale Profilvorgaben

Unter **Einstellungen** können Scan Bridge-Nutzer einen Standardscanner samt Quelle, Farbmodus und Auflösung sowie Titel, Korrespondent, Dokumenttyp und Tags für Paperless speichern. Die Werte liegen im persistenten SQLite-Datenvolumen. Eine neue Scan-Sitzung übernimmt eine Momentaufnahme; spätere Änderungen wirken nur auf danach gestartete Sitzungen.

Sobald sich ein editierbarer Profilwert ändert, bleibt oben im Profilbereich ein Hinweis auf ungespeicherte Änderungen sichtbar. **Alle Profileinstellungen speichern** übernimmt Paperless-Verbindung, Dokumentvorgaben und Scannerwerte gemeinsam und zeigt genau ein Ergebnis neben dieser Aktion. Dabei wird die URL syntaktisch und sicherheitsbezogen geprüft, die Speicherung aber nicht von der momentanen Erreichbarkeit der Paperless-Instanz abhängig gemacht. **Verbindung testen und Dokumentauswahl laden** bleibt als bewusster Online-Test verfügbar. Paperless-Dokumentvorgaben stehen zusammen vor den Scannerwerten; Tags lassen sich platzsparend als Mehrfachauswahl wählen. Bei Navigation innerhalb der Anwendung sowie beim Neuladen oder Schließen des Tabs bittet der Browser vor dem Verwerfen ungespeicherter Profiländerungen um Bestätigung.

Vor dem Speichern werden Scannerquelle und Auflösung gegen die gespeicherten Fähigkeiten geprüft. Über **Gespeicherte Verbindung testen und Dokumentauswahl laden** werden gespeicherte Metadaten-IDs gegen die aktuelle Paperless-Instanz geprüft. Entfernte oder nicht mehr unterstützte Werte werden angezeigt und müssen korrigiert werden. **Dokument- und Scanner-Vorgaben zurücksetzen** entfernt den lokalen Vorgabedatensatz vollständig.

US-008 führte lokale Vorgaben ein. Die abgeschlossenen [US-011](docs/user-stories/done/011-authenticated-user-profiles.md) und [US-012](docs/user-stories/done/012-profile-service-configuration.md) ergänzen OpenID-Connect-Anmeldung, Benutzerisolation und verschlüsselt gespeicherte Paperless-URL und API-Token; Bereitstellungswerte bleiben als kontrollierbarer Fallback verfügbar.

### Forgetting a saved scanner

Under **Settings → Saved scanners**, choose **Forget scanner** and review the device-specific confirmation. Scan Bridge removes only its own saved scanner record and cached capabilities, clears the scanner and source from every profile default that referenced that record, and updates or removes its generated `airscan.conf`. Other profile fields, saved scanners, and package-managed SANE configuration remain unchanged. If that scanner is actively capturing pages, finish or cancel the scan and safely retry. A failed or interrupted cleanup can also be retried; forgetting does not create a denylist, so normal discovery can offer the same physical device again.

## Per-profile Paperless configuration

The settings page can validate and activate a profile-specific Paperless URL and API token. The encrypted profile token is loaded only for its authenticated owner into a password input with an explicit Show/Hide control. Anyone who can use the owner’s active signed-in browser session can therefore reveal it. Keep sessions and devices locked; the token is never placed in URLs, logs, diagnostics, browser storage, or a normal text input.

If an authenticated profile has no saved URL, `PAPERLESS_URL` prepopulates the form. It can be saved as that profile’s URL when overrides are enabled; otherwise it stays read-only and administrator-managed. An authenticated profile token always has priority for checks, metadata, and uploads. Only when `PROFILE_ALLOW_DEPLOYMENT_TOKEN_FALLBACK=true` may a profile without one use the shared administrator-managed `PAPERLESS_TOKEN`; profile owners cannot enable that policy. All such uploads use the same Paperless account, whose permissions determine assignment and visibility. With fallback disabled (the default), a configured deployment token is reserved for anonymous mode and startup emits a secret-free warning without failing health checks. Anonymous mode continues to use the deployment URL and token without delivering the token to the browser.

The settings page can validate and activate a profile-specific Paperless URL and API token. Absolute HTTP and HTTPS URLs follow the same policy as `PAPERLESS_URL`; profile overrides may use non-loopback HTTP when the operator permits overrides. Activation checks the URL, connectivity, authentication, document-list permission, and the correspondent, document-type, and tag endpoints. A profile value takes precedence over the optional deployment fallback; the page identifies the effective source. Operators can disable URL overrides with `PROFILE_ALLOW_PAPERLESS_URL_OVERRIDE=false`. Anonymous mode has exactly one shared profile and always uses the read-only `PAPERLESS_URL` and `PAPERLESS_TOKEN` deployment values without prompting; this provides no per-person separation. By default, the settings page warns whenever the configured or effective URL uses unencrypted HTTP. Operators can set `PAPERLESS_SHOW_HTTP_WARNING=false` to suppress only that notice after accepting the risk. HTTPS remains recommended, and HTTP support neither disables HTTPS certificate validation nor changes scanner endpoint rules.

Profile API tokens are encrypted with ASP.NET Core Data Protection before SQLite writes. The plaintext is returned only to the authenticated owner’s protected settings session and remains in a password input unless Show is explicitly selected; use the explicit save/check and remove controls for rotation. Deployment tokens are read at process startup and never copied into SQLite. Back up profile-token rows together with the Data Protection key ring; mode changes do not copy or merge tokens, and authenticated fallback policy never changes anonymous behavior. Scan-session download routes have a persisted profile owner and return not-found across profile boundaries; metadata/default records and service configuration are keyed by the same internal profile ID. Do not place sensitive values in logs.

Recovery procedures:

- **Rotate or invalidate a token:** enter a replacement and activate it; the old encrypted value is overwritten only after the full connection test passes. If credentials fail, the last active configuration remains available.
- **Paperless unavailable:** correct DNS/TLS/firewall or URL settings and retry validation. No candidate settings become active after a failed check.
- **Account deletion:** deny the identity at the OIDC provider, then remove its `UserProfiles`, profile defaults, profile service configuration, scan ownership rows, and corresponding temporary session directories during a stopped maintenance window.
- **Migration/backup/restore:** stop Compose and back up `bridge.db` together with `dataprotection-keys`; both are required to decrypt profile tokens. Restore them as one consistent set. Losing the key ring intentionally makes old tokens unreadable; delete the affected rows and enter new tokens. Deployment fallback secrets must be restored separately from the secret manager or `.env`.
- **Mode changes:** authenticated and anonymous identities use distinct internal profile IDs. Switching modes does not merge records. Before permanently changing mode, finish or remove temporary documents; the one anonymous profile remains shared by every anonymous visitor.

## Profile mode and OpenID Connect sign-in

Scan Bridge supports two profile modes controlled by deployment settings:

- `Anonymous` (default) starts without a login screen. Every browser visitor uses one deployment-local profile named by `PROFILE_ANONYMOUS_SUBJECT`, so scanner and Paperless defaults are shared intentionally.
- `OpenIdConnect` requires sign-in before scans, documents, settings, Paperless defaults, and scanner APIs are available. `/health`, `/signin`, and `/signin-oidc` remain reachable so reverse proxies and the identity provider can complete startup and login flows.

Google provider setup example:

1. In Google Cloud, create or choose a project and configure the OAuth consent screen for your household or trusted test users.
2. Create an OAuth 2.0 **Web application** client. Add the public Scan Bridge origin, for example `https://scan.example.test`, and register the exact callback path `https://scan.example.test/signin-oidc`.
3. Store the client ID and client secret outside the image, for example in an untracked `.env` file or your secret manager, and map them to `OIDC_CLIENT_ID` and `OIDC_CLIENT_SECRET`.
4. Set `PROFILE_MODE=OpenIdConnect`, `OIDC_AUTHORITY=https://accounts.google.com`, and serve Scan Bridge through HTTPS. Google does not advertise a standard OIDC `end_session_endpoint`, so Scan Bridge can always end its own session but cannot discover a Google browser-session logout. Only set `PROFILE_REMOTE_SIGNOUT_URL` if Google documents and supports an appropriate logout URL for your deployment; token revocation is account disconnection and is not the same operation. Keep forwarded headers enabled at the reverse proxy so generated redirect URIs use the external HTTPS origin.
5. Test sign-in from a mobile browser, sign out, try a denied Google account if consent-screen restrictions are used, rotate the client secret, and keep a recovery path: either restore the provider configuration or temporarily set `PROFILE_MODE=Anonymous` while the provider is unavailable.

Authenticated profile identity uses the provider issuer and stable subject claim. Email addresses are display metadata only and are not used as immutable profile keys. If an account should be removed, delete or deny it at the provider and remove the corresponding SQLite `UserProfiles` row during maintenance; its defaults are isolated by internal profile ID.

Logout always clears the local Scan Bridge cookie first. It then redirects to `PROFILE_REMOTE_SIGNOUT_URL` when explicitly configured; otherwise it asks the OIDC handler to use the provider's discovered `end_session_endpoint`. If discovery or provider logout fails, Scan Bridge records a warning and still completes the local logout. The optional URL is therefore an escape hatch, not a generally required setting.

Provider behavior differs:

| Provider | Recommended Scan Bridge configuration |
| --- | --- |
| authentik | Leave `PROFILE_REMOTE_SIGNOUT_URL` empty. authentik exposes an application-specific end-session endpoint in its OpenID configuration. |
| Microsoft Entra ID | Leave it empty. Microsoft publishes `end_session_endpoint` in its OIDC metadata, so the standard handler can discover the logout endpoint. |
| Google | Google publishes a token-revocation endpoint but no OIDC `end_session_endpoint`. Local Scan Bridge logout still works, but provider-session logout therefore requires an explicitly configured URL. Do not confuse revoking consent/tokens with ending the Google browser session; configure only a Google-supported endpoint appropriate to the deployment. |
| Apple | Apple publishes token revocation but no OIDC `end_session_endpoint`. Local logout works; revoking Sign in with Apple tokens is account disconnection rather than browser-session logout. |
| GitHub | GitHub's regular user OAuth Apps are OAuth 2.0 rather than an OIDC login provider and do not expose an OIDC end-session endpoint. They cannot be used directly as `OIDC_AUTHORITY` by this integration; use an OIDC broker such as authentik if GitHub login is required. |

These recommendations are based on the providers' current official interfaces: [authentik OAuth2/OIDC endpoints](https://docs.goauthentik.io/add-secure-apps/providers/oauth2/), [Microsoft OIDC logout](https://learn.microsoft.com/entra/identity-platform/v2-protocols-oidc#send-a-sign-out-request), [Google OpenID configuration](https://accounts.google.com/.well-known/openid-configuration), [Apple OpenID configuration](https://appleid.apple.com/.well-known/openid-configuration), and [GitHub OAuth App authorization](https://docs.github.com/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps). Re-check the relevant provider documentation before configuring a custom URL because provider behavior can change.

Cookies use ASP.NET Core data-protection keys persisted in `/app/data/dataprotection-keys`; back up this directory with the database so authentication and antiforgery cookies survive ordinary container recreation. The auth cookie is `Secure`, uses `SameSite=Lax`, and should be used behind an HTTPS reverse proxy. After changing profile or OIDC variables, run `docker compose config`, recreate the service, and verify `/health` plus a full sign-in/sign-out loop.

## Browser notifications

Use **Enable notifications** under **Settings** to opt in. The browser then reports when a simplex scan needs a timeout decision, duplex fronts are ready to flip, pass counts differ, or a scan completes or fails. A timeout notification explains that the scan is still running and returns its click to the existing Scan Bridge tab; choosing to keep waiting permits one new notification if the next interval also expires. Permission is never requested during page load. A denied or unsupported permission is explained in the page, while the in-app decision controls remain available.

The opt-in and delivered-event keys are kept in the browser tab's `sessionStorage`. Reconnects and repeated state events therefore do not repeat an already delivered notification, and no application singleton stores notification state. Delivery uses a service worker, so an open application tab also raises the operating-system notification while another tab or application has focus. Clicking it focuses the existing scan page. The Blazor page must remain open and connected so it can receive the scan transition; this release does not implement server-originated Web Push for a fully closed browser. Browsers require a secure HTTPS origin (or `localhost`) for notifications and service workers.

## Deployment hardening

The supported self-hosted deployment is a single Linux host, preferably Raspberry Pi OS or another ARM64 Linux system, with Docker Engine and the Compose plugin. A non-ARM Linux development host is also supported for build and smoke validation. Host networking is intentional because scanner discovery depends on multicast DNS; do not add Compose port publishing while `network_mode: host` is active.

### Configuration and secrets

Use an ignored `.env` file or an external secret manager for deployer-controlled values. Never bake Paperless tokens, scanner identifiers, or private URLs into an image. The deployment-wide Paperless configuration uses `PAPERLESS_URL` and `PAPERLESS_TOKEN`; authenticated profiles can store their own validated URL and encrypted token when overrides are enabled.

`./app/data` contains SQLite configuration, selected scanner state, generated SANE configuration, profile defaults, and ASP.NET Core data-protection keys. `./app/temp` contains active scan sessions, source PNG pages, ordered working copies, and generated PDFs. Back up `./app/data` while the container is stopped. Back up `./app/temp` only if you intentionally want to recover unfinished local scan artifacts; an in-progress scanner process itself is not recoverable after shutdown.

```bash
docker compose down
rsync -a ./app/data/ /backup/paperless-scan-bridge/data/
# Optional recovery copy for not-yet-uploaded documents:
rsync -a ./app/temp/ /backup/paperless-scan-bridge/temp/
docker compose up --detach
```

Restore by stopping the container, replacing `./app/data` from the backup, optionally restoring `./app/temp`, and starting Compose again. Keep ownership writable by the container; the entrypoint repairs `./app/data` and `./app/temp` permissions for the image user at startup.

### Readiness, logs, and resource expectations

The container image and Compose file define a health check against `http://127.0.0.1:${APPLICATION_HTTP_PORT}/health`, using port `8080` by default. The endpoint verifies application readiness for SQLite plus writable temporary and data-protection storage. It deliberately does not require the scanner or Paperless-ngx to be online, because those are workflow dependencies that may be unavailable while the bridge should still start and show diagnostics.

Use structured container logs for operations:

```bash
docker compose ps
docker compose logs --timestamps --tail=200 scan-bridge
docker compose logs --follow scan-bridge
```

Logs include event categories, session identifiers, page counts, command outcomes, and failure types for scanning, PDF creation, persistence, and Paperless uploads. They must not contain API tokens, scanner document pixels, uploaded PDF contents, or private metadata values. If you share diagnostics, redact hostnames, IP addresses, and user-specific document metadata first.

Plan persistent storage for the SQLite database, data-protection key ring, generated SANE configuration, temporary PNG pages, and generated PDFs. Memory and CPU requirements depend mostly on scan resolution and page count; keep enough free disk for at least two copies of the largest expected document while PDF creation is running.

### Upgrade, rollback, and shutdown

For an upgrade, back up `./app/data`, choose the new revision or image tag, and recreate the container. For a published image, pin the new tag with `SCAN_BRIDGE_IMAGE` and run without a local build:

```bash
docker compose down
rsync -a ./app/data/ /backup/paperless-scan-bridge/data-before-upgrade/
export SCAN_BRIDGE_IMAGE="floibach/document-management-scan-bridge:v0.1.0"
docker compose pull scan-bridge
docker compose up --detach --no-build
curl --fail "http://127.0.0.1:${APPLICATION_HTTP_PORT:-8080}/health"
```

For a source checkout, set `GIT_COMMIT` and run `docker compose up --detach --build` instead. For rollback, restore the previous image tag or check out the previous revision, restore the matching data backup if the migration is not backward-compatible, and recreate the container. Graceful `docker compose down` lets the Blazor Server process stop cleanly; active scanner processes and in-flight uploads are cancelled, partial PDF files remain hidden by the atomic `.partial` to final-file rename, and completed PDFs in `./app/temp` can be retried after restart.

Manual verification for a release should include `docker compose config`, container build, a health check, scanner discovery on the target network, one representative scan through PDF creation, and one Paperless upload using non-production test data. Record the host architecture, scanner model/firmware, Compose commands, and any accepted hardware limitations in the release notes or pull request.

## Product documentation

- [Corporate identity](docs/brand/README.md)
- [User stories](docs/user-stories/README.md)
- [Definition of Done](docs/definition-of-done.md)

The stories are ordered as an initial implementation roadmap. Their acceptance criteria define scope; the shared Definition of Done describes the quality bar that applies to every story.

## Corporate identity

<p><img src="docs/brand/images/document-scan-bridge-corporate-identity-guide.jpg" alt="Document Scan Bridge corporate identity guide" width="360"></p>

The app icon, logo system, colour palette, typography, and visual language are documented in [Corporate identity](docs/brand/README.md).

## Scanner hardware verification

The target HP Color Laser MFP 179fnw was verified to return HTTP 200 and a valid eSCL `ScannerCapabilities` document from `/eSCL/ScannerCapabilities`. It reports platen and simplex ADF inputs, black-and-white/grayscale/RGB modes, 100/200/300 dpi profiles, and a maximum optical resolution of 600 dpi. Its HTTPS advertisement uses a certificate that is not trusted for its IP address, while its matching HTTP advertisement is usable; this is handled by the controlled fallback described above. Serial numbers and device UUIDs are intentionally not retained. Record the firmware from its status page before milestone acceptance and retain the output of:

```bash
scanimage -L
scanimage --help --device-name "$SCANNER_DEVICE_ID"
SANE_DEBUG_DLL=255 scanimage -L 2>&1 | grep -i airscan
readlink -f /etc/sane.d/airscan.conf
```

This is the only outstanding hardware-dependent verification; discovery, parsing, error handling, UI behavior, and the real OS process boundary are covered locally with controlled doubles.

## Continuous integration

The [GitHub Actions build workflow](.github/workflows/build.yml) validates documentation, restores locked dependencies, builds and tests the solution, builds the container, and validates Compose. Pull requests also run the multi-architecture validation job in the [Docker image workflow](.github/workflows/docker-image.yml), which builds every release platform without logging in to Docker Hub or publishing anything.

## Container image publishing

The [Docker image workflow](.github/workflows/docker-image.yml) publishes versioned multi-architecture images to Docker Hub using repository secrets and a repository variable. Nothing in the workflow hard-codes a Docker Hub account or repository name.

### Required GitHub configuration

Configure these in the GitHub repository under **Settings → Secrets and variables → Actions**:

| Kind | Name | Required value |
| --- | --- | --- |
| Repository secret | `DOCKERHUB_USERNAME` | Docker Hub account or namespace used for the image. |
| Repository secret | `DOCKERHUB_TOKEN` | Docker Hub personal access token, not the account password. Grant read and write access for pushing images and updating the repository description; the workflow never deletes tags. If Docker Hub only offers combined scopes, use the smallest scope that includes read and write. |
| Repository variable | `DOCKERHUB_IMAGENAME` | Docker Hub repository name without the namespace, for example `document-management-scan-bridge`. The image is pushed to `${DOCKERHUB_USERNAME}/${DOCKERHUB_IMAGENAME}`. |

Create the Docker Hub repository `${DOCKERHUB_USERNAME}/${DOCKERHUB_IMAGENAME}` before the first publication if it does not already exist, and ensure the token owner has write access to it. Pushing the release Git tag uses the workflow's automatic `GITHUB_TOKEN` with the job's `contents: write` permission; no extra GitHub token is required unless repository or organization policy blocks workflow token pushes. The two Docker Hub secrets and the image-name variable are also used by the [Docker Hub description workflow](.github/workflows/dockerhub-description.yml). They are never needed in a deployed `.env` file or in the container image.

### Triggers and platform support

- Pushes to the default branch (`master`) publish a release unless the change only touches `README.md`, `docs/**`, the Docker Hub description workflow, or issue templates.
- `workflow_dispatch` publishes manually when started from the default branch; manual runs from other branches only run the validation job.
- Pull requests validate release tooling, generate dry-run metadata and tags, and build `linux/amd64`, `linux/arm64`, and `linux/arm/v7` without authenticating to Docker Hub or pushing. The validation job has read-only permissions and never references the Docker Hub secrets.
- The publish platforms are `linux/amd64`, `linux/arm64`, and `linux/arm/v7`. The base images `mcr.microsoft.com/dotnet/sdk:10.0.405-noble` and `mcr.microsoft.com/dotnet/aspnet:10.0.16-noble` publish all three architectures, Ubuntu Noble provides `sane-utils` and `sane-airscan` for amd64, arm64, and armhf, and the locked SQLite native runtime includes `linux-arm`. No platform is silently dropped; change the workflow, this documentation, and its verification if a future base image or dependency loses support.

### Tags, metadata, and release flow

| Tag | Meaning |
| --- | --- |
| `vX.Y.Z` | Release version derived from the highest existing `vX.Y.Z` Git tag, starting at `v0.1.0`. Treat it as an immutable release tag. |
| `sha-<full-commit-sha>` | Commit-derived tag for the exact source revision. |
| `latest` | Mutable convenience pointer to the newest successfully published release. Do not use it for reproducible deployments. |

Release publication is serialized with a non-cancelling concurrency group. The version calculation refuses to reuse a Git tag on the current commit or an existing version tag. If the current commit is already tagged as a release, the run reports that revision and publishes nothing.

The image receives `GIT_COMMIT=${{ github.sha }}` as a build argument, so the existing `Build__Commit` application value and Dockerfile `org.opencontainers.image.revision` label identify the source revision. Docker metadata also applies OCI labels for the source repository, revision, and version; `org.opencontainers.image.licenses` is omitted because this repository currently has no license file. BuildKit provenance (`mode=max`) and SBOM attestations are enabled for the multi-architecture build; the publish job verifies that the runnable platform manifests are present despite the additional attestation entries. If a future Docker Hub or client compatibility problem appears, disable those options explicitly and record the reason rather than silently dropping verification.

The Git release tag is created and pushed only after the multi-architecture image push and remote manifest/platform verification succeed. A failed build, push, or verification therefore leaves no Git release tag. To recover a failed publication, rerun the failed workflow run or start the workflow manually from the default branch. Because no Git release tag exists for that commit, the rerun calculates the same version, republishes the same image tags, verifies the remote manifest, and then creates the Git tag.

This initial publishing flow follows the simpler reference implementation and does not query Docker Hub for pre-existing tags before building. Docker Hub permits overwriting tags, so a rerun after a partially successful publication or an external tag change can replace Docker Hub tags. Strict registry-side immutability checks, concurrency/retry guarantees, and recovery without republishing are tracked in [US-042](docs/user-stories/042-harden-docker-hub-release-immutability-and-recovery.md). Never overwrite a published release tag manually; publish changed images under a new version.

### Description synchronization

The [Docker Hub description workflow](.github/workflows/dockerhub-description.yml) runs manually or when `README.md` or that workflow changes on the default branch. It synchronizes `README.md` to the Docker Hub repository description using the same `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN`, and `DOCKERHUB_IMAGENAME` values. Changing only documentation does not trigger an image release. Docker Hub limits the repository README to 25,000 bytes; the action truncates longer content with a warning, so this repository's longer README is synchronized up to that limit.

### Pulling and inspecting a release

Deploy a pinned version tag instead of `latest`, then validate the effective Compose configuration and startup:

```bash
export SCAN_BRIDGE_IMAGE="floibach/document-management-scan-bridge:v0.1.0"
docker compose pull scan-bridge
docker compose up --detach --no-build
curl --fail "http://127.0.0.1:${APPLICATION_HTTP_PORT:-8080}/health"
```

Inspect the remote manifest and platforms locally with Docker Buildx:

```bash
docker buildx imagetools inspect "$SCAN_BRIDGE_IMAGE"
docker manifest inspect "$SCAN_BRIDGE_IMAGE"
docker pull --platform linux/amd64 "$SCAN_BRIDGE_IMAGE"
docker image inspect "$SCAN_BRIDGE_IMAGE" --format '{{json .Config.Labels}}'
```

Release `v0.1.0` has been published and verified with `linux/amd64`, `linux/arm64`, and `linux/arm/v7` manifests; the publish workflow performs this check automatically before creating each Git release tag.

## Splitting scan batches into documents

After either a simplex or manual-duplex acquisition, the Review step treats all captured pages as one batch. On desktop, three page cards remain side by side and a narrow vertical grey **Split here** separator sits between adjacent cards; on mobile, the same control becomes a full-width horizontal separator between stacked cards. Selecting it turns the separator blue and makes it an active document boundary. The same control removes it again. The resulting document cards always cover the pages once, in visible order. Rotations and confirmed removals remain page edits, so moving a boundary changes only which document receives those edited pages.

After the boundaries are confirmed, each document follows the regular guided **Review → PDF → Send** path in order. The workflow stepper labels those three stages with the current document number and total, such as `2/3`, while the batch overview and completion action show how many documents remain. Every document has independent Paperless metadata, PDF preparation, download, upload result, and retry controls. A successful document is immutable and is not regenerated or uploaded when another document is retried. A split batch therefore cannot accidentally be submitted as one Paperless document.

Boundary, metadata, PDF, and upload state is atomically stored next to the temporary scan pages using a non-reversible profile key. An ordinary Blazor reconnect keeps the scoped workflow, while a refresh reloads the matching profile's batch state from temporary storage. Clearing `TemporaryStorage:Path` removes this recovery data under the same lifetime policy as source pages and PDFs. The document download route authorizes the parent scan session before serving a generated child PDF; another profile receives not-found.

## Project status

**MVP implemented and usable; Docker Hub images are published.**

- The core scan workflow, manual duplex, anonymous and OpenID Connect profiles, PDF creation, Paperless upload, split batches, resumable scan sessions, and the installable PWA are implemented on `master` with automated tests and CI.
- Multi-architecture images are available on [Docker Hub](https://hub.docker.com/r/floibach/document-management-scan-bridge) for `linux/amd64`, `linux/arm64`, and `linux/arm/v7`, with release `v0.1.0` and `latest` tags.
- Scanner hardware verification is currently limited to the HP Color Laser MFP 178/179; see [Supported devices](#supported-devices).
- Planned and open work is tracked in the [user stories](docs/user-stories/README.md), including parallel login providers, Paperless default tags for split documents, workflow reset after final upload, runtime defaults, Docker Hub release hardening, and the optional flatbed wake experiment.
