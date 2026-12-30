# Document Scan Bridge

<p align="center">
  <img src="docs/brand/images/document-scan-bridge-app-icon.jpg" alt="Document Scan Bridge app icon" width="120">
</p>

[![GitHub Repo](https://img.shields.io/badge/GitHub-Repository-blue?logo=github)](https://github.com/florianibach/document-management-scan-bridge)

[![DockerHub Repo](https://img.shields.io/badge/Docker_Hub-Repository-blue?logo=docker)](https://hub.docker.com/r/floibach/document-management-scan-bridge)

[![Build](https://github.com/florianibach/document-management-scan-bridge/actions/workflows/build.yml/badge.svg)](https://github.com/florianibach/document-management-scan-bridge/actions/workflows/build.yml)

Document Scan Bridge is a mobile-friendly web app for scanning paper documents with a network scanner and sending them to [Paperless-ngx](https://docs.paperless-ngx.com/). It runs as a single container on Linux (AMD64, ARM64 or ARMv7), including a Raspberry Pi. The published image is `floibach/document-management-scan-bridge`.

It finds eSCL/AirScan scanners over DNS-SD/mDNS, checks the selected device before using it, and supports both the flatbed and the automatic document feeder. From the browser you can scan pages, review and edit them, create a PDF, split a stack into several documents, and upload them to Paperless. By default there is no login and everyone uses one shared anonymous profile; OpenID Connect can be enabled when several people need separate profiles.

---

This project is built and maintained in my free time. If it helps you or saves you some time, you can support my work on [![BuyMeACoffee](https://raw.githubusercontent.com/pachadotdev/buymeacoffee-badges/main/bmc-black.svg)](https://buymeacoffee.com/floibach). Thank you for your support!

## TL;DR

- Scan paper documents on a network eSCL/AirScan scanner and send them to Paperless-ngx.
- Manual duplex works with a simplex ADF: scan the fronts, flip the stack when prompted, scan the backs, and let Scan Bridge put the pages in reading order. See [Manual duplex scanning](#manual-duplex-scanning).
- To get started, pull `floibach/document-management-scan-bridge` and run it with Compose. No checkout or local build is needed.
- One shared anonymous profile is used by default. OpenID Connect login is optional for separate profiles.
- The HP Color Laser MFP 178/179 is the only device tested so far; see [Supported devices](#supported-devices).

## Quick start (Docker Hub image, anonymous mode)

Create an empty directory on a Linux Docker host on the same network as your scanner and Paperless-ngx, and save this as `compose.yaml`:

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

Next to it, create an untracked `.env` file and replace the example Paperless URL and token:

```dotenv
APPLICATION_HTTP_PORT=8080
PAPERLESS_URL=https://paperless.example.test
PAPERLESS_TOKEN=replace-with-a-paperless-api-token
PROFILE_MODE=Anonymous
```

Then start it and check that it is healthy:

```bash
docker compose pull
docker compose up --detach
curl --fail "http://127.0.0.1:${APPLICATION_HTTP_PORT:-8080}/health"
```

Open `http://<docker-host>:8080` (or `http://localhost:8080` on the Docker host). On the first visit, go to **Settings**, find and select your scanner, then return to **Scan**. The Paperless user behind the token needs read access to documents, correspondents, document types and tags, and permission to add documents. See [Paperless-ngx einrichten und hochladen](#paperless-ngx-einrichten-und-hochladen).

`latest` follows the newest release. If you want a reproducible deployment, pin a version tag such as `floibach/document-management-scan-bridge:v0.1.0` (or a `sha-` tag); see [Tags, metadata, and release flow](#tags-metadata-and-release-flow). The image is published for `linux/amd64`, `linux/arm64` and `linux/arm/v7`.

Anonymous mode has no login screen, so everyone who opens the page shares the same profile, scanner settings, Paperless defaults and open scans. Anyone who can reach port `8080` can use Scan Bridge. Keep it on a trusted LAN or behind an HTTPS reverse proxy that requires authentication, and use [OpenID Connect](#profile-mode-and-openid-connect-sign-in) if you need separate profiles.

With `network_mode: host`, don't add a `ports:` section: Scan Bridge listens directly on the host at `APPLICATION_HTTP_PORT` (8080 by default). The entrypoint creates the bind-mount directories if needed, makes them writable for the unprivileged .NET user, and drops root before starting the app. You don't need named volumes or manual UID/GID settings. The image contains `sane-utils` and `sane-airscan` for AMD64, ARM64 and ARMv7. If you prefer building from source, the checked-in [`compose.yaml`](compose.yaml) does that and can also start a pulled image through `SCAN_BRIDGE_IMAGE`; see [Local development](#local-development) and [Container operation](#container-operation).

## Features

### Manual duplex without a duplex-capable feeder

Manual duplex is one of the main scan workflows in Scan Bridge. Put a two-sided document into a supported simplex ADF and start the scan. Scan Bridge captures all the fronts first, then pauses and shows a numbered instruction for flipping the stack. The back sides are only scanned after you confirm, and afterwards the fronts and backs are combined in reading order. On the tested HP Color Laser MFP 179fnw, the scanner returns the back-side pass in reverse order; Scan Bridge corrects that automatically. For an odd page count, mark the last back side as blank and the blank image returned by the scanner is omitted. If the two passes have different page counts, the app stops and asks you to check the stack rather than guessing. More details are in [Manual duplex scanning](#manual-duplex-scanning).

### Scanning and workflow

- Guided, mobile-first workflow with the steps Prepare, Scan, Review, PDF and Send.
- Direct DNS-SD/mDNS discovery of `_uscan._tcp` and `_uscans._tcp` scanners, validated against the device's eSCL `ScannerCapabilities` endpoint before selection.
- Flatbed and automatic document feeder capture, including manual two-pass duplex with stack-flip guidance and page-order correction.
- Source validation before each capture, loading states, cancellation, long-scan timeout decisions and browser notifications. Optional server-originated Web Push can notify an installed Android PWA while it is closed or in the background.
- Preview pages, rotate them in 90-degree steps, and remove pages after confirmation. A scan batch can also be split into several documents, each with its own Review → PDF → Send flow.
- Lossless PDF creation from the original page images, with per-document Paperless metadata, tags, upload state and retry handling.
- A confirmed **Skip upload** choice in the Send step keeps the PDF and finishes a document without sending it to Paperless-ngx, even when Paperless metadata is unavailable.
- Open saved scans can be resumed or discarded from the **Open scans** list. Active files stay on the server in temporary storage.
- Installable, online-first Progressive Web App (PWA) with an offline notice. It does not replay scanner actions or uploads automatically.
- Browser-local date and time formatting for open scans and scanner validation, with a clearly labelled UTC fallback during prerendering.

### Profiles and Paperless

- **Anonymous mode** (default): one shared profile without login, using the deployment's Paperless URL and token.
- **OpenID Connect mode**: sign-in required, profiles separated by provider issuer and subject. Profiles can have their own Paperless URL and encrypted API token, plus defaults for scanner settings and metadata.
- Paperless-ngx connection checks, metadata loading, HTTP/HTTPS policy, visible operation errors with diagnostic IDs, and a note after upload that Paperless may still be processing the document.

### Deployment and operations

- One Linux container for ARM64, AMD64 and ARMv7, with a `/health` endpoint.
- SQLite persistence, generated `sane-airscan` configuration, persisted ASP.NET Core data-protection keys, and bind mounts you can inspect on the host.
- Host networking for scanner multicast discovery. No external database or message broker.
- Structured logs, a Status page, backup/restore and rollback notes, and CI that runs the tests, .NET build, container build and Compose validation.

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

Scan Bridge runs as one ASP.NET Core Blazor Server container. A workflow belongs to the browser circuit, while saved scan sessions and batch state are stored under `/app/temp`. SQLite under `/app/data` holds configuration, profiles, defaults and scan metadata. Scanner discovery talks directly to eSCL/AirScan devices on the local network, and the generated `sane-airscan` configuration is linked into the package-standard `/etc/sane.d/airscan.conf` path.

## Non-goals

Scan Bridge is meant to stay focused. It is not:

- A replacement for Paperless-ngx or a document archive. Paperless does the OCR and document processing.
- A tool for custom OCR tuning, PDF/A, searchable text, signatures, or document-management targets other than Paperless-ngx.
- An offline scanner or upload queue. It does not scan offline, queue uploads in the background, replay scanner actions or uploads automatically, or provide native app-store apps.
- A WSD-only or USB-only scanner setup tool. The setup workflow needs an eSCL/AirScan endpoint advertised via DNS-SD/mDNS.
- A local account system or general multi-tenant identity manager. Use the shared anonymous mode or the configured OpenID Connect profiles.
- A reliable way to wake a sleeping scanner with network probes. See the [supported-device notes](docs/supported-devices/hp-color-laser-mfp-178-179.md).

## Important notes

- **Linux host networking is required** for mDNS discovery. The scanner and Scan Bridge must be on the same network, with multicast DNS (UDP 5353) and eSCL traffic allowed by the firewall. On Docker Desktop, enable host networking or run the app directly with `dotnet run`.
- **Anonymous mode has no authentication.** It fits a trusted LAN or a protected reverse proxy, but it should not be exposed directly to the internet.
- Keep `.env`, Paperless API tokens, OIDC client secrets, scanner identifiers and private hostnames out of Git, screenshots, support requests and shared diagnostics.
- Only the HP Color Laser MFP 178/179 has been tested so far. Other devices need a working eSCL/AirScan endpoint and still have to be verified; feeder, duplex and sleep behavior vary by model and firmware.
- The container starts through an entrypoint, prepares the mounted directories, and immediately drops root privileges. `APP_UID` is an internal variable from the base image; you don't need to set it in Compose.

## Data persistence

The Compose setup uses bind mounts only, with no Docker named volumes:

- `./app/data` contains the SQLite database (`bridge.db`), selected scanner state, generated SANE configuration, profile defaults, ASP.NET Core data-protection keys (`dataprotection-keys/`), and, when background notifications are enabled, the VAPID key file (`background-notifications-vapid.json`, mode 0600) unless keys are supplied through the environment. The database also holds push subscription rows and delivery deduplication records when that feature is used.
- `./app/temp` contains active scan sessions, source PNG pages, working copies, saved batch state and generated PDFs.

Back up `./app/data` while the container is stopped. Copy `./app/temp` too if you want to keep unfinished scans; a running scanner process cannot be recovered after shutdown. If stored profile tokens need to stay decryptable, back up the data-protection key ring together with the database. Concrete backup and restore commands are under [Deployment hardening](#deployment-hardening).

## Supported devices

So far, one device has been tested by a user. Compatibility depends on firmware, configuration and the network; the device page lists what was tested, known issues and workarounds.

| Device | Tested connection | Details |
| --- | --- | --- |
| HP Color Laser MFP 178/179 (exact variant not confirmed) | Network eSCL/AirScan via sane-airscan | [Test results, FAQ and workarounds](docs/supported-devices/hp-color-laser-mfp-178-179.md) |

A device that isn't listed may still work; it just hasn't been verified by this project. It needs an eSCL/AirScan endpoint advertised through DNS-SD/mDNS, reachable from the Scan Bridge host, and an input source supported by the installed sane-airscan backend. The advertised capabilities also have to pass Scan Bridge's validation. Whether scanning, feeder and duplex actually work depends on the device and has to be tested. The setup workflow does not support WSD-only or USB-only discovery.

## Install as a web app

Scan Bridge can be installed as a progressive web app. Serve it over **HTTPS**, including on your local network, with a certificate the device trusts. `localhost` also counts as a secure context for local development. The browser, reverse proxy and identity provider have to be able to reach the app as usual; installing it does not bypass authentication or change profile access.

- **Android Chrome or Edge:** open Scan Bridge, then use the browser menu's **Install app** or **Add to Home screen**. Labels vary by browser and version.
- **Desktop Chrome or Edge:** use the install icon in the address bar or the install option in the browser menu. Manage or remove the app through the browser's installed-app list or the operating system.
- **iPhone/iPad Safari:** use **Share → Add to Home Screen** and enable **Open as Web App** when offered. Remove the icon from the home screen. The exact behavior depends on the iOS/iPadOS version.

The normal website works without installing anything. Scanning, viewing documents, signing in and uploading need a live connection. If the network drops, the app shows an offline or reconnect message; restore the connection and retry when you're ready. It never queues or automatically replays scanner actions or uploads. The service worker doesn't cache credentials, pages, profiles, scanner responses, scans or PDFs for offline use, and it shares the existing notification worker. Updates come from the server; restart the installed app if the browser keeps an older session around.

Installation, standalone display, sign-in and recovery still need checking on the target mobile and desktop browsers, since browser and OS behavior varies. Uninstalling the web app only removes its launcher, not server-side documents or accounts. Set `APP_NAME` (for example `APP_NAME=Scan Bridge Dev`) and optionally `APP_SHORT_NAME` before recreating the container to give this installation a distinct PWA name; `/manifest.webmanifest` is generated with the configured name and no-cache headers, and an already installed PWA may need reinstalling or waiting for the browser to refresh its manifest. Background notifications are an optional separate opt-in under **Settings**; see [Browser notifications](#browser-notifications).

## Mobile-first application shell

Every viewport has the same three destinations: **Scan**, **Settings** and **Status**. On phones they appear as a touch-sized bottom navigation; on tablets and desktops they use the persistent sidebar. The account menu in the upper right shows whether you're on the shared anonymous profile or a signed-in profile. In anonymous mode it explains that settings are shared. With OpenID Connect it shows the display name, a safe provider image or initials, and a sign-out action, without provider boilerplate, identity keys or tokens. The menu works with keyboard focus, Escape, outside clicks and touch.

**Scan** only shows the current step in the sequence Prepare, Scan, Review, PDF and Send. If saved sessions exist, it lists them under **Open scans** where you can resume or dismiss them. Scanner discovery and selection live in **Settings**. Build, health, mDNS, capability validation and deployment guidance are under **Status**. Status cards use short messages and keep technical details behind an explicit disclosure.

## Local development

You need the .NET SDK version selected by `global.json`. Then run:

```bash
dotnet restore --locked-mode
dotnet build --configuration Release --no-restore
dotnet test --configuration Release --no-build
dotnet run --project src/PaperlessScanBridge.Web
```

Open the URL printed by the app. The health endpoint is `/health`. SQLite data and temporary files go into the ignored `data/` and `temp/` directories.

## Container operation

The checked-in [`compose.yaml`](compose.yaml) builds a local image from the repository. If you don't have a checkout, use the Docker Hub quick start above instead.

```bash
docker compose up --detach --build
curl --fail "http://localhost:${APPLICATION_HTTP_PORT:-8080}/health"
docker compose logs scan-bridge
docker compose down
```

For a local image, pass the current commit so the page header and OCI image metadata show which revision is running:

```bash
export GIT_COMMIT="$(git rev-parse --short HEAD)"
docker compose up --detach --build
```

The image ships `sane-utils` and `sane-airscan` for AMD64, ARM64 and ARMv7 (`linux/arm/v7`). Compose uses Linux host networking so multicast scanner discovery reaches the container. That means `APPLICATION_HTTP_PORT` (default `8080`) is opened directly by the app instead of being published by Docker. The bind mounts `./app/data:/app/data` and `./app/temp:/app/temp` keep the selected scanner, generated SANE configuration and temporary storage visible on the host. Set `PAPERLESS_URL` and `PAPERLESS_TOKEN` through the environment, and never commit the token.

You don't need to configure a UID/GID or create directories by hand. The container starts through a small entrypoint: it creates the mounted directories if needed, gives the image's unprivileged .NET user access, then drops root before starting the app. `APP_UID` comes from Microsoft's ASP.NET base image; it is not a setting you need to put in Compose.

`/app/data/dataprotection-keys` is created by the app at startup, so it won't exist on the first run. The entrypoint only prepares its parent bind mount so the unprivileged app can create it.

The image keeps SANE's package-standard `/etc/sane.d` directory. `/etc/sane.d/airscan.conf` is a symlink to the generated, persistent `/app/data/sane.d/airscan.conf`, so the package-managed `dll.conf` and `dll.d/airscan` registration stay available without a custom config search path. Scan Bridge does DNS-SD itself and writes a validated static device, so the generated `[options]` section sets `discovery = disable`. That stops sane-airscan from starting its own Avahi/WSD discovery and makes it use only the configured endpoint. `airscan-discover` still needs Avahi, but Scan Bridge doesn't use it.

Scanner discovery is implemented in .NET and sends DNS-SD queries for `_uscan._tcp.local.` and `_uscans._tcp.local.`. It doesn't run `airscan-discover` and doesn't need an Avahi daemon. The Linux Docker host and the scanner must be on the same network, and the host firewall has to allow multicast DNS (UDP 5353) and the scanner's eSCL traffic. After you select a result in the web UI, the server validates `<advertised eSCL URL>/ScannerCapabilities`, stores only the validated selection in SQLite, and writes `airscan.conf` atomically. URLs submitted by the browser are never accepted.

Discovery and selection are also available for diagnostics through `GET /api/scanners`, `POST /api/scanners/{discoveryId}/select` and `GET /api/scanners/selected`. A discovery ID expires after five minutes. Duplicate HTTP and HTTPS advertisements are combined with HTTPS preferred, and the UI reports multicast timeouts, empty results, validation errors and duplicate advertisements. Scanner setup actions that change shared discovery or selection state don't run at the same time; the endpoints return HTTP 409 while another such action is running. Retry explicitly instead of replaying a request automatically after reconnecting.

When one physical scanner advertises both protocols, HTTPS is checked first. Only if HTTPS fails because the device certificate is untrusted or doesn't match its IP address does the server try the matching HTTP endpoint from DNS-SD. Certificate validation is never disabled, and a fallback URL from the browser is never accepted. Timeouts, invalid XML, invalid capabilities and other failures do not trigger a downgrade.

`docker compose logs --follow scan-bridge` shows when the .NET Zeroconf backend starts, which DNS-SD service types it queries, advertisement and unique-scanner counts, eSCL validation, persistence, the generated sane-airscan config, and later `scanimage` discovery/capability inspection. Scanner document data and API tokens are never logged.

ASP.NET Core data-protection keys are persisted under `/app/data/dataprotection-keys` in the existing data volume. That keeps antiforgery cookies readable after normal container recreation. The cookie name was also versioned, so a token from an older image is ignored once during this upgrade instead of causing repeated decryption errors.

Host networking is meant for the Linux/Raspberry Pi deployment. On Docker Desktop, enable host networking in Docker Desktop settings, or run the app directly with `dotnet run` for scanner discovery.

Configuration uses standard ASP.NET Core keys. Compose exposes most operator settings as shell-style variables with safe defaults. Put overrides in an untracked `.env` file next to `compose.yaml`, export them in the shell before running Compose, or pass them in through your deployment tooling. Compose substitutes `${NAME:-default}` before the container starts; inside the container the environment uses ASP.NET Core's double-underscore syntax, so `Paperless__BaseUrl` maps to `Paperless:BaseUrl`.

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
BACKGROUND_NOTIFICATIONS_ENABLED=false
BACKGROUND_NOTIFICATIONS_VAPID_SUBJECT=mailto:scan-bridge@localhost
# Optional installation name, for example for a dev instance:
# APP_NAME=Scan Bridge Dev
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
| `APP_NAME` | `Branding__Name` | empty (effective `Document Scan Bridge`) | Overrides the installed PWA name, home-screen label, Apple web-app title and page titles. When set without `APP_SHORT_NAME`, the short/label name follows this value, for example `APP_NAME=Scan Bridge Dev`. Not secret. |
| `APP_SHORT_NAME` | `Branding__ShortName` | empty (effective `Scan Bridge`, or `APP_NAME` when only that is set) | Optional separate launcher/manifest short name for the PWA. Not secret. |
| `BACKGROUND_NOTIFICATIONS_ENABLED` | `BackgroundNotifications__Enabled` | `false` | Enables optional server-originated Web Push for installed Android PWAs. When disabled, existing push subscriptions are removed at startup and the UI shows the feature as unavailable; the in-tab browser notifications keep working. Not secret. |
| `BACKGROUND_NOTIFICATIONS_VAPID_SUBJECT` | `BackgroundNotifications__VapidSubject` | `mailto:scan-bridge@localhost` | VAPID contact subject sent to push services. Must be a `mailto:` or `https://` URI; set a monitored contact for production deployments. Not secret. |
| `BACKGROUND_NOTIFICATIONS_VAPID_PUBLIC_KEY` | `BackgroundNotifications__VapidPublicKey` | empty | Optional explicit VAPID public key (base64url, uncompressed P-256 point). Provide together with the matching private key to avoid the generated key file. Public value, not secret. |
| `BACKGROUND_NOTIFICATIONS_VAPID_PRIVATE_KEY` | `BackgroundNotifications__VapidPrivateKey` | empty | Optional explicit VAPID private key (base64url, 32 bytes). Secret; keep it in `.env` or a secret manager. If both key variables are empty while the feature is enabled, Scan Bridge generates and persists `./app/data/background-notifications-vapid.json` with mode `0600`. |


Advanced ASP.NET Core configuration keys can also be set directly with double underscores, but prefer the documented Compose variables above for supported deployments.

To change the listener, set `APPLICATION_HTTP_PORT` in `.env` (for example `APPLICATION_HTTP_PORT=8090`) and recreate the container. A plain restart won't pick up changed Compose environment values. The app listens on that port in the host network namespace, and Compose doesn't add a `ports` mapping. Check the resolved listener and health-check URL before starting:

```bash
docker compose config
APPLICATION_HTTP_PORT=8090 docker compose config
docker compose up --detach --build --force-recreate
curl --fail "http://127.0.0.1:${APPLICATION_HTTP_PORT:-8080}/health"
```

Startup rejects blank, malformed, zero, negative and above-`65535` values with an `APPLICATION_HTTP_PORT` diagnostic. It also checks the Linux TCP listener tables before launching ASP.NET Core and reports when another process already owns the port. If startup fails, look at `docker compose logs scan-bridge`, find the conflicting host service with `sudo ss -ltnp | grep ":${APPLICATION_HTTP_PORT:-8080} "`, pick a free port, then recreate the service. There is a small unavoidable race between the preflight check and Kestrel binding; if another process takes the port in that interval, Kestrel fails startup rather than switching ports.

## Simplex scanning

Scanning is the main action, so it comes first on the start page. The app caches the last successfully inspected SANE device identifier, input sources and resolutions in SQLite. A known scanner uses this cache right away without running `scanimage -L`. Use **Refresh scanner capabilities** after changing the device, network, container or SANE configuration. Discovery, validation, activation, refresh and removal show their own activity indicators and temporarily disable related scanner controls without blocking unrelated work.

A platen job captures one page; an ADF job keeps going until the feeder is empty. The page shows queued, running, completed, cancelled and failed states and disables duplicate submission while a scan is active. Scanner discovery and capability inspection show an activity indicator while `scanimage` is running. Cancellation stops the underlying process when the backend supports it.

The source shown on the initial page is exactly the source passed to `scanimage`. Before each capture the app reads the live options for that device and refuses to scan if the selected source can't be verified; it never silently switches to the flatbed. If a capability refresh removes the previous source, choose an available source explicitly before scanning again. Manual duplex uses the selected feeder if there is one, or the available feeder when simplex is set to the flatbed. The same source check applies to both duplex passes.

`Scanner:TimeoutSeconds` limits short discovery and capability commands. `Scanner:ScanTimeoutSeconds` is different: it sets a 1,800-second (30-minute) interval after which the UI asks whether the scanner is still working, while the running process is left alone. **Weiter warten** resets the interval; **Scan jetzt abbrechen** cancels the process and cleans up the session. `Scanner:MaximumScanDurationSeconds` is the final 14,400-second (four-hour) safety limit for abandoned jobs. Compose exposes these as `SCANNER_SCAN_TIMEOUT_SECONDS` and `SCANNER_MAXIMUM_SCAN_DURATION_SECONDS`.

Complete PNG pages are stored under `<TemporaryStorage:Path>/<session-id>/`. A cancelled, timed-out, failed or empty scan removes the whole session, including partial files. Session identifiers and page counts may show up in logs, but scanner output, document content, command stderr and file names are not logged. These files are not served over HTTP; they are only used for preview, page editing, PDF creation and upload.

## Manual duplex scanning

For a two-sided document in a simplex ADF, choose **Manuellen Duplex-Scan starten**. Duplex always uses the scanner's available ADF source, even if the simplex source selector currently shows the platen. The selected color mode and resolution are applied unchanged to both passes and shown above the start button. Scan Bridge captures all the fronts first, then stops and shows a touch-friendly, numbered instruction for flipping the stack. It won't start the second pass until you press **Stapel liegt richtig – Rückseiten scannen**. Keep the stack together and in the same order while flipping it.

On the HP Color Laser MFP 179fnw, the feeder returns the flipped back-side pass in reverse reading order. Scan Bridge reverses that pass and alternates it with the fronts. If the physical document has an odd number of printed pages, select **Die allerletzte Rückseite des Dokuments ist leer** before confirming. The blank first image returned by the scanner is then omitted; scanners that suppress that blank work too. Any other unequal pass count stops at a resolution screen instead of guessing. Check the stack and restart both passes.

The two-pass coordinator lives in the current Blazor browser circuit, not in an application-wide singleton. Browsers connected independently therefore have separate status, flip confirmation and cancel controls. A temporary SignalR reconnect keeps the circuit; a full reload starts a new browser circuit and cancels its abandoned in-process scan. Temporary pages and the scanner process stay on the server because a browser can't safely run or own `scanimage`. In a multi-node deployment, keep normal Blazor circuit affinity while a scan is active; a running physical scanner process can't move between hosts.

## Preview and page editing

After a completed simplex or manual-duplex scan, the active browser circuit shows every page in its current reading order. Responsive thumbnails use native lazy loading so large batches don't slow down the mobile screen. You can rotate a page clockwise in 90-degree steps or remove it after a separate confirmation; page numbers update immediately.

These edits are non-destructive session metadata. The original PNG files keep their scan quality and are never changed or deleted. A corrupt or unreadable PNG is marked individually, and the remaining pages stay editable. Reloading the page discards the active edit state, while saved scan pages and completed PDFs stay in temporary storage.

When a batch is split into documents, each boundary follows the first remaining page of the later document instead of a numeric page position. Removing pages before or right at that boundary renumbers and advances the marker immediately. Removing every page of a document collapses its boundary rather than creating an empty document. The corrected boundaries are saved with the temporary batch and restored after a refresh.

## PDF creation

After reviewing the pages, choose **PDF erstellen**. The app uses the visible page order and applies every 90-degree rotation and deletion to one final PDF. Unavailable or corrupt pages block creation with a recoverable message. The original PNG image data is kept lossless, and each PDF page uses the scan-oriented default of 300 dpi. OCR, PDF/A, signatures and searchable text are not added.

The completed file is first written as `<session>/document.pdf.partial`, closed, and then atomically renamed to `document.pdf`, so the download endpoint can never serve a partial file. Creating the PDF again replaces the previous complete one. Success removes the partial file; cancellation and failure remove it too, while keeping the original scan pages and the non-destructive edit state for a retry. The completed PDF and source pages stay together in temporary session storage until a later workflow deletes the session or you clear the configured `TemporaryStorage` volume. That retention is intentional recovery behavior for US-006; automatic age-based cleanup belongs to deployment hardening.

## Paperless-ngx einrichten und hochladen

1. In Paperless-ngx anmelden, rechts oben das Benutzermenü öffnen und **Mein Profil** wählen.
2. Im Bereich **API-Authentifizierung** mit dem runden Pfeil einen Token erzeugen beziehungsweise erneuern und den angezeigten Wert kopieren. Ein erneuerter Token macht den bisherigen Token ungültig. Details stehen in der [Paperless-ngx-Dokumentation zur API-Authentifizierung](https://docs.paperless-ngx.com/api/#authorization).
3. Auf dem Scan-Bridge-Host eine nicht versionierte `.env`-Datei neben `compose.yaml` anlegen:

   ```dotenv
   PAPERLESS_URL=https://paperless.example.test
   PAPERLESS_TOKEN=den-kopierten-token-hier-einsetzen
   ```

   `PAPERLESS_URL` akzeptiert eine absolute URL mit `https://` (empfohlen) oder `http://`, auch für Paperless-Instanzen außerhalb von `localhost`. HTTP verschlüsselt weder API-Token noch Metadaten oder Dokumente; andere Teilnehmer im lokalen Netz können den Verkehr beobachten oder verändern. Relative URLs, andere Protokolle und URLs mit eingebettetem Benutzername oder Passwort werden abgelehnt. Die HTTPS-Zertifikatsprüfung bleibt immer aktiv. Betreiber, die dieses Risiko bereits anderweitig kommunizieren, können ausschließlich den Hinweis in der Oberfläche mit `PAPERLESS_SHOW_HTTP_WARNING=false` ausblenden; die Einstellung ändert weder den Transport noch dessen Sicherheit.

4. `docker compose up --detach` ausführen (beim lokalen Build aus dem Repository mit `--build`). Die `.env`-Datei und der Token dürfen nicht committed, in Screenshots geteilt oder in Support-Ausgaben eingefügt werden. Der Benutzer des Tokens benötigt mindestens Leserechte für Dokumente, Korrespondenten, Dokumenttypen und Tags sowie die Berechtigung zum Hinzufügen von Dokumenten.
5. Nach der PDF-Erstellung **Verbindung prüfen und Metadaten laden** wählen. Titel, Korrespondent, Dokumenttyp und Tags auswählen und anschließend **An Paperless senden** drücken. Nach Annahme zeigt die Anwendung die Paperless-Auftrags-ID und weist darauf hin, dass die weitere Verarbeitung dauern kann und in Paperless-ngx unter **File Tasks** geprüft werden kann. Bei Netzwerk- oder Serverfehlern bleibt `document.pdf` in der Scan-Sitzung erhalten und der kontrollierte erneute Versuch ist möglich. Soll ein Dokument nicht an Paperless-ngx gehen, kann im Send-Schritt **Skip upload** gewählt und bestätigt werden; dabei wird Paperless nicht kontaktiert, das PDF bleibt herunterladbar und der Batch fährt mit dem nächsten Dokument fort oder endet regulär.

The Send step keeps metadata and upload errors visible until you retry, succeed, dismiss them or leave the workflow. It tells apart missing configuration, invalid authentication (HTTP 401), missing permission (HTTP 403), network and timeout problems, invalid responses and Paperless server failures. Configuration and permission errors link directly to Paperless settings, and every failure has the matching retry action. A short diagnostic ID can be copied into an operator report and matched against `docker compose logs` without exposing tokens, response bodies, document contents, metadata or filenames. For split batches, the alert names the affected document; a failed document stays unsent and retryable, while documents Paperless already accepted are never uploaded again. If a document should not go to Paperless-ngx, **Skip upload** asks for confirmation and then marks it as Skipped without contacting Paperless or requiring metadata; its PDF stays downloadable, the document counts as completed, and the batch continues with the next outstanding document or finishes normally. Skipping cannot interrupt a running upload and cannot be undone for that document. `PAPERLESS_TIMEOUT_SECONDS` changes the 60-second default when needed. Paperless handles OCR and its normal processing; the bridge doesn't wait for it to finish.

## Lokale Profilvorgaben

Unter **Einstellungen** können Scan Bridge-Nutzer einen Standardscanner samt Quelle, Farbmodus und Auflösung sowie Titel, Korrespondent, Dokumenttyp und Tags für Paperless speichern. Die Werte liegen im persistenten SQLite-Datenvolumen. Eine neue Scan-Sitzung übernimmt eine Momentaufnahme; spätere Änderungen wirken nur auf danach gestartete Sitzungen.

Sobald sich ein editierbarer Profilwert ändert, bleibt oben im Profilbereich ein Hinweis auf ungespeicherte Änderungen sichtbar. **Alle Profileinstellungen speichern** übernimmt Paperless-Verbindung, Dokumentvorgaben und Scannerwerte gemeinsam und zeigt genau ein Ergebnis neben dieser Aktion. Dabei wird die URL syntaktisch und sicherheitsbezogen geprüft, die Speicherung aber nicht von der momentanen Erreichbarkeit der Paperless-Instanz abhängig gemacht. **Verbindung testen und Dokumentauswahl laden** bleibt als bewusster Online-Test verfügbar. Paperless-Dokumentvorgaben stehen zusammen vor den Scannerwerten; Tags lassen sich platzsparend als Mehrfachauswahl wählen. Bei Navigation innerhalb der Anwendung sowie beim Neuladen oder Schließen des Tabs bittet der Browser vor dem Verwerfen ungespeicherter Profiländerungen um Bestätigung.

Vor dem Speichern werden Scannerquelle und Auflösung gegen die gespeicherten Fähigkeiten geprüft. Über **Gespeicherte Verbindung testen und Dokumentauswahl laden** werden gespeicherte Metadaten-IDs gegen die aktuelle Paperless-Instanz geprüft. Entfernte oder nicht mehr unterstützte Werte werden angezeigt und müssen korrigiert werden. **Dokument- und Scanner-Vorgaben zurücksetzen** entfernt den lokalen Vorgabedatensatz vollständig.

US-008 führte lokale Vorgaben ein. Die abgeschlossenen [US-011](docs/user-stories/done/011-authenticated-user-profiles.md) und [US-012](docs/user-stories/done/012-profile-service-configuration.md) ergänzen OpenID-Connect-Anmeldung, Benutzerisolation und verschlüsselt gespeicherte Paperless-URL und API-Token; Bereitstellungswerte bleiben als kontrollierbarer Fallback verfügbar.

### Forgetting a saved scanner

Under **Settings → Saved scanners**, choose **Forget scanner** and read the device-specific confirmation. Scan Bridge removes only its own saved scanner record and cached capabilities, clears the scanner and source from any profile defaults that pointed to it, and updates or removes its generated `airscan.conf`. Other profile fields, saved scanners and package-managed SANE configuration stay untouched. If that scanner is currently capturing pages, finish or cancel the scan and try again. A failed or interrupted cleanup can also be retried. Forgetting doesn't create a denylist, so normal discovery can offer the same physical device again.

## Per-profile Paperless configuration

In the settings page you can validate and activate a Paperless URL and API token for a profile. The encrypted token is only loaded for its authenticated owner into a password field with an explicit Show/Hide control. Anyone using the owner's active signed-in browser session can reveal it, so keep sessions and devices locked. The token never appears in URLs, logs, diagnostics, browser storage or a normal text input.

The URL must be absolute HTTP or HTTPS and follows the same policy as `PAPERLESS_URL`; profile overrides may use non-loopback HTTP when the operator allows overrides. Activation checks the URL, connectivity, authentication, document-list permission, and the correspondent, document-type and tag endpoints. A profile value takes precedence over the optional deployment fallback, and the page shows which source is active. Operators can disable URL overrides with `PROFILE_ALLOW_PAPERLESS_URL_OVERRIDE=false`.

If an authenticated profile has no saved URL, `PAPERLESS_URL` pre-fills the form. It can be saved as that profile's URL when overrides are enabled; otherwise it stays read-only and administrator-managed. A profile token always wins for checks, metadata and uploads. Only with `PROFILE_ALLOW_DEPLOYMENT_TOKEN_FALLBACK=true` may a profile without its own token use the shared administrator-managed `PAPERLESS_TOKEN`; profile owners can't enable that policy. Uploads always use the same Paperless account, whose permissions determine assignment and visibility. With fallback disabled (the default), a configured deployment token is reserved for anonymous mode, and startup logs a secret-free warning without failing health checks. Anonymous mode uses the read-only `PAPERLESS_URL` and `PAPERLESS_TOKEN` deployment values directly, without prompting, and never sends the token to the browser. It has exactly one shared profile, so there is no per-person separation.

By default the settings page warns when the configured or effective URL uses unencrypted HTTP. Operators can set `PAPERLESS_SHOW_HTTP_WARNING=false` to hide only that notice after accepting the risk. HTTPS is still recommended, and HTTP support neither disables HTTPS certificate validation nor changes scanner endpoint rules.

Profile API tokens are encrypted with ASP.NET Core Data Protection before they are written to SQLite. The plaintext is returned only to the authenticated owner's protected settings session and stays in a password input unless Show is selected. Use the explicit save, check and remove controls to rotate it. Deployment tokens are read at process startup and never copied into SQLite. Back up profile-token rows together with the Data Protection key ring. Mode changes don't copy or merge tokens, and the authenticated fallback policy never changes anonymous behavior. Scan-session download routes store the profile owner and return not-found across profile boundaries; metadata/default records and service configuration use the same internal profile ID. Don't put sensitive values in logs.

Recovery procedures:

- **Rotate or invalidate a token:** enter a replacement and activate it; the old encrypted value is overwritten only after the full connection test passes. If credentials fail, the last active configuration remains available.
- **Paperless unavailable:** correct DNS/TLS/firewall or URL settings and retry validation. No candidate settings become active after a failed check.
- **Account deletion:** deny the identity at the OIDC provider, then remove its `UserProfiles`, profile defaults, profile service configuration, scan ownership rows, and corresponding temporary session directories during a stopped maintenance window.
- **Migration/backup/restore:** stop Compose and back up `bridge.db` together with `dataprotection-keys`; both are required to decrypt profile tokens. Restore them as one consistent set. Losing the key ring intentionally makes old tokens unreadable; delete the affected rows and enter new tokens. Deployment fallback secrets must be restored separately from the secret manager or `.env`.
- **Mode changes:** authenticated and anonymous identities use distinct internal profile IDs. Switching modes does not merge records. Before permanently changing mode, finish or remove temporary documents; the one anonymous profile remains shared by every anonymous visitor.

## Profile mode and OpenID Connect sign-in

There are two profile modes, set through deployment configuration:

- `Anonymous` (default) starts without a login screen. Every browser visitor uses the same deployment-local profile named by `PROFILE_ANONYMOUS_SUBJECT`, so scanner and Paperless defaults are shared on purpose.
- `OpenIdConnect` requires sign-in before scans, documents, settings, Paperless defaults and scanner APIs are available. `/health`, `/signin` and `/signin-oidc` stay reachable so reverse proxies and the identity provider can complete startup and login flows.

Google setup example:

1. In Google Cloud, create or choose a project and configure the OAuth consent screen for your household or trusted test users.
2. Create an OAuth 2.0 **Web application** client. Add the public Scan Bridge origin, for example `https://scan.example.test`, and the exact callback path `https://scan.example.test/signin-oidc`.
3. Keep the client ID and client secret outside the image, for example in an untracked `.env` file or your secret manager, and map them to `OIDC_CLIENT_ID` and `OIDC_CLIENT_SECRET`.
4. Set `PROFILE_MODE=OpenIdConnect` and `OIDC_AUTHORITY=https://accounts.google.com`, and serve Scan Bridge over HTTPS. Google doesn't advertise a standard OIDC `end_session_endpoint`, so Scan Bridge can end its own session but can't discover a Google browser-session logout. Only set `PROFILE_REMOTE_SIGNOUT_URL` if Google documents and supports a suitable logout URL for your deployment; revoking tokens is not the same as ending the browser session. Keep forwarded headers enabled at the reverse proxy so generated redirect URIs use the external HTTPS origin.
5. Test sign-in from a mobile browser, sign out, try a denied Google account if you use consent-screen restrictions, rotate the client secret, and keep a way back: restore the provider configuration or temporarily set `PROFILE_MODE=Anonymous` while the provider is unavailable.

A signed-in profile is identified by the provider issuer and stable subject claim. Email addresses are display metadata only and never used as immutable profile keys. To remove an account, delete or deny it at the provider and remove the matching SQLite `UserProfiles` row during maintenance. Its defaults are isolated by the internal profile ID.

Logout always clears the local Scan Bridge cookie first. It then redirects to `PROFILE_REMOTE_SIGNOUT_URL` if that is explicitly configured; otherwise it asks the OIDC handler to use the provider's discovered `end_session_endpoint`. If discovery or provider logout fails, Scan Bridge logs a warning and still finishes the local logout. The optional URL is an escape hatch, not a required setting.

Provider behavior differs:

| Provider | Recommended Scan Bridge configuration |
| --- | --- |
| authentik | Leave `PROFILE_REMOTE_SIGNOUT_URL` empty. authentik exposes an application-specific end-session endpoint in its OpenID configuration. |
| Microsoft Entra ID | Leave it empty. Microsoft publishes `end_session_endpoint` in its OIDC metadata, so the standard handler can discover the logout endpoint. |
| Google | Google publishes a token-revocation endpoint but no OIDC `end_session_endpoint`. Local Scan Bridge logout still works, but provider-session logout therefore needs an explicitly configured URL. Revoking consent or tokens is not the same as ending the Google browser session; configure only a Google-supported endpoint that fits your deployment. |
| Apple | Apple publishes token revocation but no OIDC `end_session_endpoint`. Local logout works; revoking Sign in with Apple tokens disconnects the account rather than ending the browser session. |
| GitHub | GitHub's regular user OAuth Apps are OAuth 2.0, not an OIDC login provider, and don't expose an OIDC end-session endpoint. They can't be used directly as `OIDC_AUTHORITY` by this integration; use an OIDC broker such as authentik if you need GitHub login. |

These recommendations are based on the providers' current official interfaces: [authentik OAuth2/OIDC endpoints](https://docs.goauthentik.io/add-secure-apps/providers/oauth2/), [Microsoft OIDC logout](https://learn.microsoft.com/entra/identity-platform/v2-protocols-oidc#send-a-sign-out-request), [Google OpenID configuration](https://accounts.google.com/.well-known/openid-configuration), [Apple OpenID configuration](https://appleid.apple.com/.well-known/openid-configuration), and [GitHub OAuth App authorization](https://docs.github.com/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps). Check the relevant provider documentation again before configuring a custom URL, since provider behavior can change.

Cookies use ASP.NET Core data-protection keys stored in `/app/data/dataprotection-keys`. Back up that directory with the database so auth and antiforgery cookies survive normal container recreation. The auth cookie is `Secure`, uses `SameSite=Lax`, and should run behind an HTTPS reverse proxy. After changing profile or OIDC variables, run `docker compose config`, recreate the service, and verify `/health` plus a full sign-in/sign-out loop.

## Browser notifications

### In-tab notifications

Use **Enable notifications** under **Settings** to opt in. The browser then tells you when a simplex scan needs a timeout decision, duplex fronts are ready to flip, pass counts differ, or a scan completes or fails. A timeout notification explains that the scan is still running and brings you back to the existing Scan Bridge scan context when clicked. If you choose to keep waiting, you can get one new notification when the next interval expires. Permission is never requested on page load. If permission is denied or unsupported, the page explains it and the in-app decision controls remain available. This in-tab opt-in lives in the browser tab's `sessionStorage` and uses the shared cache-free service worker. The Blazor page has to stay open and connected to receive these scan transitions.

### Background notifications on Android (optional)

When the server operator sets `BACKGROUND_NOTIFICATIONS_ENABLED=true`, an installed Android Chrome or Edge PWA can receive scan notifications while the app is closed, in the background or with the screen locked, as far as the browser and operating system permit. The shipped deployment default is `false`, so deployments that do not configure it keep the existing in-tab behavior. The feature requires HTTPS (or `localhost`), a secure context and a browser with Web Push/PushManager support; current Chromium-based Chrome and Edge on Android with the PWA installed are the supported target. Desktop and other mobile browsers keep the in-tab notification behavior unless separately verified; iOS is out of scope. Browser/OS battery optimization and manufacturer settings can delay or suppress background delivery, so treat the Android device check below as a manual verification step.

Enabling background notifications is always an explicit user action under **Settings → Background notifications**: the browser asks for notification permission, and only after permission is granted does Scan Bridge create a push subscription and add this device/browser to the current profile. The settings page lists the subscribed devices with their browser label and local creation time, can remove any subscription, and reports unsupported browsers, denied permission, a disabled server feature and failed deliveries without disabling the in-app scan controls. Subscription endpoints, keys and auth secrets stay on the server. They are never returned by status APIs, shown in the UI, written to logs or included in a test/diagnostic response.

Server-side workflows dispatch notifications independently of an open Blazor circuit for scan timeout decisions, duplex flip requests, unequal duplex pass counts, completed scans and failed scans; cancellation events replace the earlier timeout notification for the same scan. Each notification contains only a short generic title and instruction, never document content, filenames, Paperless metadata, API tokens, scanner identifiers or provider tokens. Clicking it opens or focuses the same-origin `/scan/<session-id>` context; normal sign-in is still required when OpenID Connect is enabled. Notifications never start, approve, retry or cancel a scan, PDF or upload; continuing, retrying or cancelling remains an explicit in-app action.

Delivery is deduplicated per profile, scan session and event key. The same event is delivered at most once across reconnects, PWA relaunches and duplicate state events, while a later timeout interval gets a new decision number and may notify again. Notifications for one scan session use one tag, so a newer timeout decision, completion or cancellation replaces the older notification on the device. Expired or revoked subscriptions answered with HTTP 404, 410 or 400 are removed automatically; temporary push-service failures are recorded and shown as a failed-delivery warning in Settings. On logout the profile's subscriptions are removed on the server; on a later profile change the browser removes its old subscription and asks the previous profile's token before clearing the association, so a different user on the same browser does not receive the previous profile's notifications.

`BACKGROUND_NOTIFICATIONS_VAPID_SUBJECT` should be a real contact URI. If `BACKGROUND_NOTIFICATIONS_VAPID_PUBLIC_KEY` and `BACKGROUND_NOTIFICATIONS_VAPID_PRIVATE_KEY` are not supplied, the first enabled start generates a P-256 VAPID key pair in `./app/data/background-notifications-vapid.json` with mode `0600` and reuses it. Back up `./app/data` together with the database; all browsers must re-enable background notifications if the key pair or database subscriptions are lost or rotated. To rotate the keys, stop the service, replace or delete the VAPID key file (or update both environment variables), start the service and have users remove and re-enable their devices; push services reject or invalidate subscriptions tied to the old key. Changing the subject does not require re-subscribing. No external account, message broker or cloud service is added: the server sends encrypted Web Push requests directly to the browser vendor's push endpoint.

### Browser-local timestamps

Open-scan creation times, the discard button's accessible label and scanner `Last validated` values are formatted in the viewing browser's configured time zone and locale using the browser's `Intl.DateTimeFormat` (including its 12/24-hour convention, daylight-saving rules, historical offsets and non-whole-hour time zones). Stored timestamps, ordering, API values, audit records and server-side scheduling remain unchanged. Date-only values are formatted as calendar dates without any time-zone shift. During server prerendering or if browser interop is unavailable, the UI shows a clearly labelled UTC fallback (for example `2026-12-27 00:11 UTC`) rather than mislabelling the server's local time. A browser time-zone or locale change becomes visible after reloading the page or relaunching the installed PWA; reconnect and reload never start scanner operations or uploads. Browsers without `Intl.DateTimeFormat` support keep the UTC fallback. Manual verification is recommended on a representative Android/mobile browser/PWA and a desktop browser.

## Deployment hardening

The supported self-hosted setup is a single Linux host, preferably Raspberry Pi OS or another ARM64 Linux system, with Docker Engine and the Compose plugin. A non-ARM Linux development host also works for build and smoke validation. Host networking is intentional because scanner discovery depends on multicast DNS; don't add Compose port publishing while `network_mode: host` is active.

### Configuration and secrets

Use an ignored `.env` file or an external secret manager for deployer-controlled values. Never bake Paperless tokens, scanner identifiers or private URLs into an image. The deployment-wide Paperless settings use `PAPERLESS_URL` and `PAPERLESS_TOKEN`; authenticated profiles can store their own validated URL and encrypted token when overrides are enabled. Optional background notifications use `BACKGROUND_NOTIFICATIONS_ENABLED`, `BACKGROUND_NOTIFICATIONS_VAPID_SUBJECT` and optionally the VAPID key pair; keep the private key and the generated key file out of Git, diagnostics and screenshots. Push subscription endpoints and keys stored in SQLite are equivalent to login credentials for notification delivery: back them up with the database and remove stale devices in Settings.

`./app/data` contains SQLite configuration, selected scanner state, generated SANE configuration, profile defaults, ASP.NET Core data-protection keys, optional VAPID key material and, when enabled, background notification subscriptions. `./app/temp` contains active scan sessions, source PNG pages, ordered working copies and generated PDFs. Back up `./app/data` while the container is stopped. Copy `./app/temp` only if you want to keep unfinished local scan artifacts; an in-progress scanner process itself can't be recovered after shutdown.

```bash
docker compose down
rsync -a ./app/data/ /backup/paperless-scan-bridge/data/
# Optional recovery copy for not-yet-uploaded documents:
rsync -a ./app/temp/ /backup/paperless-scan-bridge/temp/
docker compose up --detach
```

To restore, stop the container, replace `./app/data` from the backup, optionally restore `./app/temp`, and start Compose again. Keep ownership writable by the container; the entrypoint repairs `./app/data` and `./app/temp` permissions for the image user at startup.

### Readiness, logs, and resource expectations

The container image and Compose file define a health check against `http://127.0.0.1:${APPLICATION_HTTP_PORT}/health`, using port `8080` by default. It checks that SQLite, temporary storage and data-protection storage are ready and writable. It does not require the scanner or Paperless-ngx to be online, because those are workflow dependencies that can be down while the bridge is still up and showing diagnostics.

For operations, use the container logs:

```bash
docker compose ps
docker compose logs --timestamps --tail=200 scan-bridge
docker compose logs --follow scan-bridge
```

Logs include event categories, session identifiers, page counts, command outcomes, and failure types for scanning, PDF creation, persistence and Paperless uploads. They must not contain API tokens, scanner document pixels, uploaded PDF contents or private metadata values. Before sharing diagnostics, redact hostnames, IP addresses and user-specific document metadata.

Size persistent storage for the SQLite database, data-protection key ring, generated SANE configuration, temporary PNG pages and generated PDFs. Memory and CPU use depend mostly on scan resolution and page count; leave enough free disk for at least two copies of the largest document you expect while PDF creation is running.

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

For a source checkout, set `GIT_COMMIT` and run `docker compose up --detach --build` instead. To roll back, restore the previous image tag or check out the previous revision, restore the matching data backup if the migration isn't backward-compatible, and recreate the container. A graceful `docker compose down` lets the Blazor Server process stop cleanly; active scanner processes and in-flight uploads are cancelled, partial PDFs stay hidden by the atomic `.partial` to final-file rename, and completed PDFs in `./app/temp` can be retried after restart.

A manual check before a release should include `docker compose config`, a container build, a health check, scanner discovery on the target network, one representative scan through PDF creation, and one Paperless upload with non-production test data. Note the host architecture, scanner model/firmware, Compose commands and any accepted hardware limitations in the release notes or pull request.

## Product documentation

- [Corporate identity](docs/brand/README.md)
- [User stories](docs/user-stories/README.md)
- [Definition of Done](docs/definition-of-done.md)

The stories started as an implementation roadmap. Their acceptance criteria define scope, and the shared Definition of Done applies to every story.

## Corporate identity

<p><img src="docs/brand/images/document-scan-bridge-corporate-identity-guide.jpg" alt="Document Scan Bridge corporate identity guide" width="360"></p>

The app icon, logo system, colour palette, typography and visual language are documented in [Corporate identity](docs/brand/README.md).

## Scanner hardware verification

The HP Color Laser MFP 179fnw used for testing answers HTTP 200 and returns a valid eSCL `ScannerCapabilities` document from `/eSCL/ScannerCapabilities`. It reports platen and simplex ADF inputs, black-and-white/grayscale/RGB modes, 100/200/300 dpi profiles, and a maximum optical resolution of 600 dpi. Its HTTPS advertisement uses a certificate that isn't trusted for its IP address, while the matching HTTP advertisement works; Scan Bridge handles that with the controlled fallback described above. Serial numbers and device UUIDs are intentionally not stored. Record the firmware from its status page before milestone acceptance and keep the output of:

```bash
scanimage -L
scanimage --help --device-name "$SCANNER_DEVICE_ID"
SANE_DEBUG_DLL=255 scanimage -L 2>&1 | grep -i airscan
readlink -f /etc/sane.d/airscan.conf
```

That is the only hardware-dependent check still open. Discovery, parsing, error handling, UI behavior and the real OS process boundary are covered locally with controlled doubles.

## Continuous integration

The [GitHub Actions build workflow](.github/workflows/build.yml) checks the documentation, restores locked dependencies, builds and tests the solution, builds the container, and validates Compose. Pull requests also run the multi-architecture validation job in the [Docker image workflow](.github/workflows/docker-image.yml), which builds every release platform without logging in to Docker Hub or pushing anything.

## Container image publishing

The [Docker image workflow](.github/workflows/docker-image.yml) publishes versioned multi-architecture images to Docker Hub using repository secrets and a repository variable. The workflow doesn't hard-code a Docker Hub account or repository name.

### Required GitHub configuration

Set these in the GitHub repository under **Settings → Secrets and variables → Actions**:

| Kind | Name | Required value |
| --- | --- | --- |
| Repository secret | `DOCKERHUB_USERNAME` | Docker Hub account or namespace used for the image. |
| Repository secret | `DOCKERHUB_TOKEN` | Docker Hub personal access token, not the account password. Grant read and write access for pushing images and updating the repository description; the workflow never deletes tags. If Docker Hub only offers combined scopes, use the smallest scope that includes read and write. |
| Repository variable | `DOCKERHUB_IMAGENAME` | Docker Hub repository name without the namespace, for example `document-management-scan-bridge`. The image is pushed to `${DOCKERHUB_USERNAME}/${DOCKERHUB_IMAGENAME}`. |

Create the Docker Hub repository `${DOCKERHUB_USERNAME}/${DOCKERHUB_IMAGENAME}` before the first publication if it doesn't exist yet, and make sure the token owner has write access. Pushing the release Git tag uses the workflow's automatic `GITHUB_TOKEN` with the job's `contents: write` permission; no extra GitHub token is needed unless repository or organization policy blocks workflow token pushes. The two Docker Hub secrets and the image-name variable are also used by the [Docker Hub description workflow](.github/workflows/dockerhub-description.yml). They are never needed in a deployed `.env` file or in the container image.

### Triggers and platform support

- Pushes to the default branch (`master`) publish a release, unless the change only touches `README.md`, `docs/**`, the Docker Hub description workflow or issue templates.
- `workflow_dispatch` publishes manually when started from the default branch. Manual runs from other branches only run the validation job.
- Pull requests validate release tooling, generate dry-run metadata and tags, and build `linux/amd64`, `linux/arm64` and `linux/arm/v7` without authenticating to Docker Hub or pushing. The validation job has read-only permissions and never references the Docker Hub secrets.
- The published platforms are `linux/amd64`, `linux/arm64` and `linux/arm/v7`. The base images `mcr.microsoft.com/dotnet/sdk:10.0.405-noble` and `mcr.microsoft.com/dotnet/aspnet:10.0.16-noble` support all three architectures, Ubuntu Noble provides `sane-utils` and `sane-airscan` for amd64, arm64 and armhf, and the locked SQLite native runtime includes `linux-arm`. If a future base image or dependency drops support for a platform, update the workflow, this documentation and its verification instead of silently dropping it.

### Tags, metadata, and release flow

| Tag | Meaning |
| --- | --- |
| `vX.Y.Z` | Release version derived from the highest existing `vX.Y.Z` Git tag, starting at `v0.1.0`. Treat it as an immutable release tag. |
| `sha-<full-commit-sha>` | Commit-derived tag for the exact source revision. |
| `latest` | Mutable convenience pointer to the newest successfully published release. Don't use it for reproducible deployments. |

Release publication is serialized with a non-cancelling concurrency group. The version calculation refuses to reuse a Git tag on the current commit or an existing version tag. If the current commit is already tagged as a release, the run reports that revision and publishes nothing.

The image gets `GIT_COMMIT=${{ github.sha }}` as a build argument, so the existing `Build__Commit` application value and the Dockerfile's `org.opencontainers.image.revision` label identify the source revision. Docker metadata also adds OCI labels for the source repository, revision and version. `org.opencontainers.image.licenses` is omitted because this repository currently has no license file. BuildKit provenance (`mode=max`) and SBOM attestations are enabled for the multi-architecture build; the publish job verifies that the runnable platform manifests are present despite the extra attestation entries. If a future Docker Hub or client compatibility problem comes up, disable those options explicitly and record why rather than silently dropping verification.

The Git release tag is only created and pushed after the multi-architecture image push and the remote manifest/platform check succeed. A failed build, push or verification therefore leaves no Git release tag. To recover a failed publication, rerun the failed workflow run or start the workflow manually from the default branch. Since no Git release tag exists for that commit, the rerun calculates the same version, republishes the same image tags, verifies the remote manifest and then creates the Git tag.

This first version of the publishing flow follows the simpler reference implementation and doesn't query Docker Hub for existing tags before building. Docker Hub allows overwriting tags, so a rerun after a partially successful publication or an external tag change can replace Docker Hub tags. Stricter registry-side immutability checks, concurrency/retry guarantees and recovery without republishing are tracked in [US-042](docs/user-stories/042-harden-docker-hub-release-immutability-and-recovery.md). Never overwrite a published release tag by hand; publish changed images under a new version.

### Description synchronization

The [Docker Hub description workflow](.github/workflows/dockerhub-description.yml) runs manually or when `README.md` or that workflow changes on the default branch. It syncs `README.md` to the Docker Hub repository description using the same `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN` and `DOCKERHUB_IMAGENAME` values. A documentation-only change does not trigger an image release. Docker Hub limits the repository README to 25,000 bytes; the action truncates longer content with a warning, so this repository's longer README is synced up to that limit.

### Pulling and inspecting a release

Deploy a pinned version tag instead of `latest`, then check the effective Compose configuration and startup:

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

Release `v0.1.0` is published and verified with `linux/amd64`, `linux/arm64` and `linux/arm/v7` manifests. The publish workflow runs the same check automatically before creating each Git release tag.

## Splitting scan batches into documents

After a simplex or manual-duplex scan, the Review step treats all captured pages as one batch. On desktop, three page cards sit side by side with a narrow vertical grey **Split here** separator between adjacent cards. On mobile, the same control becomes a full-width horizontal separator between stacked cards. Selecting it turns the separator blue and marks an active document boundary; selecting it again removes the boundary. The resulting document cards always cover every page exactly once, in visible order. Rotations and confirmed removals stay page edits, so moving a boundary only changes which document gets those edited pages.

Once the boundaries are set, each document goes through the normal **Review → PDF → Send** path in order. The workflow stepper shows the current document number and total, for example `2/3`, while the batch overview and completion action show how many documents are left. Each document has its own Paperless metadata, PDF, download, upload result, retry controls and confirmed **Skip upload** action. A successfully uploaded or skipped document is immutable and is not regenerated or uploaded again when another document is retried, so a split batch can't be submitted as one Paperless document by accident.

Boundary, metadata, PDF and upload state are stored atomically next to the temporary scan pages using a non-reversible profile key. An ordinary Blazor reconnect keeps the scoped workflow, while a refresh reloads the matching profile's batch state from temporary storage. Clearing `TemporaryStorage:Path` removes this recovery data under the same lifetime policy as source pages and PDFs. The document download route checks the parent scan session before serving a generated child PDF; another profile gets not-found.

## Project status

The MVP is implemented and usable, and Docker Hub images are published.

- Core scanning, manual duplex, anonymous and OpenID Connect profiles, PDF creation, Paperless upload, split batches, resumable scan sessions and the installable PWA are on `master` with tests and CI.
- Multi-architecture images are on [Docker Hub](https://hub.docker.com/r/floibach/document-management-scan-bridge) for `linux/amd64`, `linux/arm64` and `linux/arm/v7`, with `v0.1.0` and `latest` tags.
- Scanner hardware verification is still limited to the HP Color Laser MFP 178/179; see [Supported devices](#supported-devices).
- Open work is tracked in the [user stories](docs/user-stories/README.md). Browser-local timestamps ([US-041](docs/user-stories/done/041-browser-local-date-and-time.md)) and Android PWA background notifications ([US-043](docs/user-stories/done/043-pwa-background-notifications-on-android.md)) are done; remaining items include parallel login providers, Paperless default tags for split documents, workflow reset after the final upload, runtime defaults, Docker Hub release hardening and the optional flatbed wake experiment.
