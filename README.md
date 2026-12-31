# SlicePowerGuard

A small Windows app that keeps your FlexRadio's RF power and tune power at or below the limits you set for each band, behind a password. Useful when someone borrows your radio or operates your station.

This is a personal project by VA3MW.

## Disclaimer: you are on your own

* **This is not a FlexRadio product.** FlexRadio has not reviewed it and does not support it. Please do not contact FlexRadio support about it: [report problems here](#report-a-problem).
* You use it **entirely at your own risk**. It comes with no warranty of any kind, and it may fail to limit power.
* **It has not been tested on MultiFlex.**
* **It is not a hardware interlock.** It corrects a setting after someone raises it, or after the transmit slice changes band (about half a second), so a transmission in that moment can exceed your limit. Do not rely on it as the only protection for an amplifier or antenna system.
* You remain responsible for your radio, amplifier, antennas and other equipment, for any damage to them, and for operating within the terms of your licence.

The app shows this the first time it runs, and you must accept it to continue.

**Version 0.4.8, test build.** Tried on a Maestro. PowerGenius XL switching has so far been tested only against a simulated radio, so try it into a dummy load first. The version shows in the title bar.

![SlicePowerGuard locked](docs/screenshot.png)

## What it does

* Three power values for each band, 160m through 2m: **No PGXL**, **PGXL active** and **Tune**
* Follows the **transmit slice**: the limit comes from that slice's frequency, not the slice you are listening to
* Outside the listed bands, the lowest of your band values applies
* Detects a PowerGenius XL and picks the right RF value automatically
* Watches the radio and pulls power back down if anyone goes over a limit
* Lets the operator turn power **down** at any time
* Password locks the values, the radio address and the Exit button
* Guards every connected SmartSDR, Maestro or front panel station (**not tested on MultiFlex**)
* Runs on the SmartSDR PC or on another PC on the same network

## Requirements

* Windows 10 or 11
* A FlexRadio on SmartSDR v3 or later, with at least one station connected
* LAN or VPN access to the radio. SmartLink is not supported.

## Download and run

1. Get `SlicePowerGuard.exe` from [Releases](../../releases), or build it yourself (see below).
2. Run it. There is no installer. The exe is unsigned, so if SmartScreen appears, choose **More info**, then **Run anyway**.

## Recommended: run it on a separate computer

If you are lending out your radio, run SlicePowerGuard on a **different computer** from the one the borrower uses, somewhere they cannot reach it. Then they cannot terminate the app, delete its settings file or remove the password.

* Any always-on Windows PC on the same network as the radio will do.
* Lock that PC's Windows session when you walk away.
* In Windows power settings, stop it from going to sleep.
* Connect to the radio using either method below, and check that the status box shows the borrower's station.

Running it on the SmartSDR PC is fine for testing, but there it only discourages changes.

## Connect to your radio

Pick **one** of these two methods.

### Method 1: Choose from a list

1. Click **Choose...**
2. Select your radio and click **Use this radio**.

The list only shows radios on the same network segment as the PC. If Windows Firewall asks, allow the app.

### Method 2: Type the IP address

Use this if the list is empty, or the radio is across a VPN or on another subnet.

1. Find the radio's IP address. Look in SmartSDR under **Radio Setup > Network**, or in your router's list of connected devices.
2. In the **Radio IP** box, type only the address, for example `192.168.1.50`. No port number and no `http://`.
3. Enter your power values, then click **Save and lock**. **The app does not connect to a new address until you do this.**
4. The status box should show your station, band, frequency and power. If it says **NOT CONNECTED**, check the address and that this PC can reach the radio.

Tip: set a DHCP reservation in your router so the radio's address does not change.

## Set your limits

1. Enter **No PGXL**, **PGXL active** and **Tune** values (0 to 100) for each band. **All values are percentages of the radio's full power.** On a 100 W radio, 25 is 25 W. With an amplifier, this is the radio's drive level, not the amplifier's output. **PGXL active starts at 10, so set it to your own drive level.**
2. The values are maximums. The app never raises power.
3. Optional: tick **Start with Windows**.
4. Minimizing (or closing the window while locked) always hides the app in the tray: there is no taskbar button, only an icon by the clock (check under the **^** arrow). Optional: tick **Start hidden in the tray** so it also starts that way. Click the icon to open the window, which is still locked. This does not make the app invisible: it still shows in Task Manager.
5. Click **Save and lock**. The first time, you choose a password and confirm that you have **written it down**.

To change anything later, click **Unlock...**. The app locks again after 5 minutes without edits.

## Install (optional)

SlicePowerGuard runs from wherever you saved it. If you like, the **Install...** button (while unlocked) also offers:

- **Install SlicePowerGuard**: asks for administrator permission, copies it to `C:\Program Files\SlicePowerGuard`, adds it to **VA3MW Tools** in the Start menu, offers a desktop shortcut and restarts from there. Your settings are kept. **Start with Windows** then starts the installed copy. Limits are not enforced for the few seconds it takes to restart.
- **Add to VA3MW Tools** and **Add desktop shortcut**: just a shortcut to the copy that is running.

To remove it, close it, then delete that folder and the shortcuts.

## How PGXL detection works

The radio reports the amplifier's state, and SlicePowerGuard follows it.

| PGXL state | RF power limit |
|------------|---------------|
| Not detected, or STANDBY | No PGXL |
| IDLE (operate) or TRANSMIT | PGXL active |
| Power up, self check, fault or unknown | The lower of the two |
| TX antenna not connected to the PGXL (set to NONE) | No PGXL |

The Tune value is used whether or not the PGXL is in operate.

## Power keeps jumping back?

SlicePowerGuard only ever lowers power. If power goes back **up** on its own, or the Tune slider jumps between values, another copy of a guard app is running, possibly on another PC. In Task Manager, end `FlexPowerGuard.exe` (the first test build) and any other copy.

Raising a slider above its limit will always snap back. That is the app working.

For troubleshooting, the app writes `SlicePowerGuard-trace.log` next to the exe (in `%APPDATA%\SlicePowerGuard` for an installed copy), showing what the radio reported and what the app sent.

## Report a problem

**Problems are handled only as [GitHub issues](../../issues)**, not by email, forum or FlexRadio support. Click **Report a problem...** at the bottom of the window. It works while locked too, and each step unlocks the next:

1. **Use the latest version.** The app checks, and links to the download if yours is older. To update, click **Unlock...**, then **Exit**, and start the new exe. If you had installed it, click **Install...** in the new one to replace the old copy. Your settings are kept.
2. **Make it happen again** on that version, then tick the box. It may already be fixed.
3. **Make report** collects your Windows version, settings, status, any recent crash and the recent log in a text file in Documents, and opens it.
4. Read it, then click **Copy report and open GitHub**. Describe the problem in the form, and paste the report into its box. You need a free GitHub account.

Your password is never included. Station names, radio names, call signs, serial numbers and network addresses are replaced with labels such as `[station 1]`. The app sends nothing itself. The trace log is not cleaned up this way, so do not post that file.

## One copy only

Only one copy runs on a PC. A second one, or the old FlexPowerGuard test build, gets a warning. This cannot see copies on **other** PCs, so make sure only one computer is guarding your radio.

## Limitations

* When the PGXL goes from standby to operate, the drive is lowered a moment later. Keying in that instant could overdrive the amplifier.
* If the PGXL drops off the network while still wired and in operate, the radio cannot see it and the No PGXL limit applies.

* A borrower could raise the power and key up in the split second before it is reset.
* This is a deterrent, not a hardware lock. Task Manager can end the app, and deleting `%APPDATA%\SlicePowerGuard\settings.txt` removes the password. For a real lockdown, [run it on a separate computer](#recommended-run-it-on-a-separate-computer).
* The radio keeps the last values after the app closes.
* **There is no password reset.** To recover, end the app in Task Manager, delete `%APPDATA%\SlicePowerGuard\settings.txt` and set everything up again.

## Build from source

Double click `build.cmd`. It uses the C# compiler included with Windows, so Visual Studio is not needed.

| File | Contents |
|------|----------|
| `Core.cs` | Radio connection, discovery, settings and enforcement |
| `App.cs` | The window |
| `Setup.cs` | Install and shortcuts |
| `Report.cs` | Problem report and version check |
| `tests\ReportTests.cs` | Tests for the report, run by `tests\test.cmd` |

It uses the [FlexRadio TCP/IP API](https://github.com/flexradio/smartsdr-api-docs/wiki) on port 4992.
