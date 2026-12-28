# HP Color Laser MFP 178/179

## Test scope

On 2026-12-26 a user tested a device reporting **HP Color Laser MFP 178 179** over network HTTP eSCL with the `sane-airscan` backend and an ARM64 Scan Bridge container. The precise model variant and firmware were not recorded. The user confirmed simplex scanning through the automatic document feeder (ADF) after waking the device. Manual duplex, every firmware/variant, and all network configurations have not been verified by this test; this entry is not a guarantee for the whole family.

## Known issue: first ADF scan after sleep may use the flatbed

When a scan was requested while the device was sleeping, the user observed a beep and a flatbed scan even though ADF was selected. A subsequent scan used the feeder. Manually waking the device before scanning resulted in an ADF scan on the first attempt. A capabilities response and eSCL `Idle` status did not reliably prove that the scanner had woken or that the first physical scan would use the feeder. The root cause in device firmware or backend is not established.

### Workaround: wake when inserting paper

1. On the device, open **Menu → System Setup → Machine Setup → Wakeup Event** and select **On**, if this setting is available. The [HP 178/179 user guide](https://www.printabout.nl/download/handleiding/1140439/HP-Color-Laser-179fnw-Laserprinter-EN.pdf) lists this setting on page 128. Menu labels and availability can vary by model or language. Record the previous value before changing it.
2. With the device in power-save mode, insert the document into the ADF. The guide says this event can wake the device when the setting is On. In the user's test, inserting paper caused the display to show **Warming Up**, and eSCL subsequently reported the feeder loaded. The current setting on that particular device was not independently inspected.
3. Wait until the device reports that it is ready, then select ADF in Scan Bridge and start the scan. Verify that the physical feeder takes the paper. The paper-insertion wake event and the first ADF scan after manually waking were observed separately; a complete end-to-end first-scan test following the insertion event remains open.

If paper is already in the feeder while the device sleeps, inserting it again may be necessary to generate the wake event; alternatively wake the device manually using a control-panel button, wait for readiness, and then scan. Do not rely on an eSCL capability or `Idle` response alone to establish that the device is awake. Changing power-saving options can affect energy consumption.

## FAQ: Why is the scanner not found although the printer is reachable?

On 2026-12-28 a user reported that **Search for scanners** returned no device even though the printer answered ping and eSCL. A fresh Scan Bridge instance, with no saved scanner, could not discover it; an existing instance only worked because it still had a saved scanner and generated `airscan.conf`.

**What observed behaviour?**

- Ping and eSCL (`/eSCL/ScannerStatus`, `/eSCL/ScannerCapabilities`) answered HTTP 200.
- Unicast DNS-SD queries to the printer's UDP port 5353 returned valid `_uscan._tcp` PTR/SRV/TXT records, including `rs=eSCL`, `is=platen,adf`, `cs=color,grayscale,binary` and `duplex=F`.
- The printer did not answer multicast mDNS queries to `224.0.0.251`; `avahi-browse -rt _uscan._tcp` could not resolve the service while other LAN devices were visible through mDNS.
- A read-only HTTP GET to the printer's web interface made a `_uscan._tcp` PTR announcement visible, but SRV/TXT resolution still timed out.
- Restarting the printer with the power switch restored normal multicast discovery. `avahi-browse -rt _uscan._tcp` resolved the full service record and Scan Bridge's `/api/scanners` immediately returned the scanner again.

**What should I do?**

Waking the printer is not enough. In this case, waking or sending a request to the printer did not restore multicast discovery; the printer had to be actively restarted (powered off and on again). After the restart, **Search for scanners** found it immediately.

The earlier power-save observation also showed that an eSCL response or `Idle` status does not prove that the printer is fully awake. It can answer unicast HTTP/eSCL requests while ignoring multicast mDNS, and a fresh installation cannot discover it until the printer answers multicast mDNS again. An already saved scanner selection can still work without new discovery. The root cause in the printer firmware is not established. No automatic unicast fallback is implemented in Scan Bridge; manually creating `airscan.conf` or a database entry is a workaround, not a fix (tracked in [US-044](../user-stories/044-deterministic-http-scanner-identification.md)).
