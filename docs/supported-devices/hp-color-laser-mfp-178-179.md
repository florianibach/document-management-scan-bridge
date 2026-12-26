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
