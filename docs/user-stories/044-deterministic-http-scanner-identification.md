# US-044: Deterministic HTTP scanner identification

## User story

**As a** Scan Bridge user whose scanner does not answer multicast mDNS discovery, **I want** to identify it by its network address through its eSCL HTTP metadata, **so that** I can add and use the scanner without restarting the printer or relying on guesswork.

## Problem

The HP Color Laser MFP 178/179 can stay reachable over HTTP/eSCL while it does not answer multicast mDNS queries during sleep or power-save. In that state `/api/scanners` returns no device and a fresh installation cannot select a scanner. The finding is documented in the [HP device notes](../supported-devices/hp-color-laser-mfp-178-179.md). Manually creating `airscan.conf` or copying a saved-scanner row is only a workaround and not a supported setup path.

A deterministic fallback can use protocol metadata instead: an explicit network address plus the device's eSCL `ScannerCapabilities` XML identifies the scanner and its supported capabilities without any AI or fuzzy matching.

## Acceptance criteria

- Under **Settings**, scanner setup offers an explicit action to identify a scanner by entered network address (IPv4 address, IPv6 address or resolvable hostname; optional port with standard 80/443 defaults). It is available independently of the mDNS result and may be suggested when discovery returns no scanners. It does not scan the subnet, scan a configured range or probe other addresses on its own.
- The server constructs the eSCL request from the supplied host and supported eSCL paths such as `/eSCL/ScannerCapabilities`; users cannot submit arbitrary URLs, paths, credentials or query strings. Redirects are not followed, response size and time are bounded, and only the expected XML capabilities document is accepted. HTML, other XML, malformed responses and incomplete capabilities are rejected with an actionable, secret-free diagnostic.
- Identification uses the same validation rules and capability parsing as mDNS-discovered scanners. The result deterministically shows the device metadata returned by eSCL (for example make/model, sources and resolutions) and requires explicit user confirmation before saving. There is no AI/LLM model inference, cloud lookup or fuzzy device matching.
- HTTPS/HTTP behaviour follows the existing scanner endpoint policy: certificate validation is never disabled, HTTPS is validated before an HTTP fallback, and a fallback is allowed only for the documented untrusted-certificate/IP-mismatch case. Timeouts, invalid XML, invalid capabilities and other failures do not trigger a downgrade. The confirmed endpoint is the one stored for later use.
- A confirmed result is stored and activated through the existing selected-scanner path, including generated `airscan.conf`, settings display, profile defaults and the same source checks before scanning. No scan, capability refresh job or other scanner job is started automatically by identification. Duplicate stored scanners or the same already-saved device are detected without creating a second entry.
- The feature must not weaken existing access controls or expose scanner responses, identifiers, credentials or private hostnames in logs or UI diagnostics. It remains usable with an existing saved scanner when mDNS is unavailable and does not change that saved scanner merely because identification is attempted.
- Automated tests cover valid eSCL metadata, HTML/non-XML/malformed/incomplete responses, timeouts, redirect rejection, input validation, duplicate detection, HTTPS/HTTP policy, persistence and `airscan.conf` generation, and success/error UI states. Manual verification covers identifying the HP while it answers eSCL but not multicast mDNS, saving it, and confirming it appears in Settings; no physical scan is required for the metadata test.
- Documentation explains the manual-address fallback, its deterministic eSCL metadata source, its security boundaries, and that it does not replace mDNS discovery or fix a sleeping scanner. The HP device page links to the feature once implemented.

## Out of scope

- Automatic subnet scanning, DHCP/ARP/SNMP/WSD enumeration, an mDNS reflector/proxy or background probing of unknown devices.
- Waking the scanner, cancelling jobs, changing printer power-saving/Bonjour settings or retrying discovery automatically.
- AI/ML classification, fuzzy matching, cloud services or using IPP/SNMP printer-only metadata as a requirement for scanner selection. IPP/SNMP printer identification can be considered separately if a non-eSCL use case appears.
- Changing the existing saved-scanner setup, scan workflow or profile-isolation model.

## Related stories

- US-002: scanner discovery and validation.
- US-014: guided scanner setup and preparation.
- US-021: forgetting a saved scanner.
- US-033, US-039 and US-040: scanner sleep/wake findings and experiments.
- [HP Color Laser MFP 178/179](../supported-devices/hp-color-laser-mfp-178-179.md): sleep-related discovery finding.
