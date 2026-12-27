# Expert Mouse Pro 2026

[Download the Windows 11 x64 installer (v0.1.3)](https://github.com/asw2012/-expert-mouse-pro-2026/releases/download/v0.1.3/ExpertMousePro2026-Setup-0.1.3-win-x64.exe) · [Release notes and checksums](https://github.com/asw2012/-expert-mouse-pro-2026/releases/tag/v0.1.3)

A community Windows 11 tray remapper for the **Kensington Expert Mouse Pro**
with four main buttons, a wheel click, and six DirectLaunch buttons.

**Experimental release.** Tested with a USB `047D:1002` trackball on one
Windows 11 PC. Other Kensington models, wireless variants, and every Windows
security configuration are not verified. This is not official Kensington
software and is not affiliated with or endorsed by Kensington.

## Download and install

Download **`ExpertMousePro2026-Setup-<version>-win-x64.exe`** from this
repository's **Releases** page. Use the Setup EXE, not GitHub's source-code ZIP,
if you only want to install and use the app.

1. Double-click Setup and approve Windows' administrator prompt.
2. Review the installation information and choose an installation folder.
3. If USBPcap is missing, setup offers to download its official installer.
   **No driver download or installation happens without consent.** The verified
   official installer then opens visibly so you can review and separately
   accept its driver and USBPcapCMD license screens. Declining or canceling it
   stops setup.
4. Finish setup. If a driver was installed, restart Windows before using
   remapping.
5. Open **Expert Mouse Pro 2026** from the Start menu.
6. Exit X-Mouse Button Control while this app is running. You can keep X-Mouse
   installed as a fallback.
7. If **Enable remapping (administrator)** appears, click it and approve the
   Windows prompt. Saving assignments in the unelevated editor alone leaves
   remapping off.
8. Assign actions, click **Save mappings**, then **Hide to tray**.

The app's .NET Desktop runtime is included in the installer. End users do not
need a .NET SDK or a separate .NET runtime installation.

### Requirements and driver compatibility

- Windows 11 **x64**, not ARM64 or 32-bit Windows.
- An administrator account; USBPcap access requires elevation.
- Kensington Expert Mouse Pro USB hardware ID **VID_047D / PID_1002**.
- Internet access during setup only if the USBPcap driver is missing.

The app uses the independent **USBPcap 1.5.4.0** driver to read reports before
Windows drops the extra button states. The original Kensington drivers are
not installed or distributed.

USBPcap's official compatibility list names Windows 7/8/10, not Windows 11.
It works on the development PC, but a fresh Windows 11 installation may reject
the driver under its signing or Memory Integrity requirements. This project
does **not** disable Secure Boot, Memory Integrity, or signature enforcement.
If Windows rejects the driver, stop rather than weakening those protections.

Setup verifies the USBPcap download against a pinned SHA-256 digest of the
official, Authenticode-verified release, then launches the original installer
interactively; its license acceptance is not skipped or automated. The driver
keeps its own licenses. USBPcap binaries are not embedded in this project's
installer or source tree.

Until the app/installer is signed with a trusted code-signing certificate,
Windows may show an unknown-publisher or SmartScreen warning. GitHub hosting
does not remove those warnings. Release assets include `SHA256SUMS.txt`.

## Features

- A blue **M** above a yellow **26** identifies the app in the tray, windows, and installer.
- Dark theme with Segoe UI Variable fonts (standard Segoe UI fallback on
  systems without the variable fonts).
- Assignments for all **13 controls**: four main buttons, wheel click, two
  wheel directions, and six DirectLaunch buttons.
- Pass-through, disable, mouse button, keyboard shortcut, or application launch.
- Saved mappings, Pause, Reconnect, and optional Start with Windows.
- A focused input-test window to verify shortcuts, clicks, drags, and releases.
- Read-only Raw Input and USB capture diagnostics.

## Screenshots

The settings window shows all 13 assignable controls. The default setup
preserves the four main buttons and wheel while leaving DirectLaunch buttons
disabled:

![Expert Mouse Pro 2026 default button mappings](docs/screenshots/default-mappings.png)

Example assignments show shortcuts and mouse-button actions:

![Expert Mouse Pro 2026 example button mappings](docs/screenshots/example-mappings.png)

These screenshots were rendered with example settings; they do not show
anyone's saved settings.

Mapped mouse actions stay held until release, supporting dragging. Shortcuts
run once on press, for example `Ctrl+C`, `Ctrl+Shift+Esc`, `Win+E`, or `F13`.
Wheel assignments perform a tap per scroll step. Application assignments must
point to an existing `.exe`.

The remapper runs elevated. Applications it launches can inherit that
elevation; only assign trusted executables.

Per-application profiles, arbitrary scripts, and macro sequences are not
implemented.

## Tray, settings, and startup

Double-click the **M26** tray icon to edit assignments. Windows may put it
in the tray overflow under the up-arrow.

**Mapping pauses while the settings window is visible.** Save your changes,
then hide the window to the tray to activate them. **Hide to tray** and
**Open safe test window** offer to save any edited assignments first. Cancel
keeps the editor open. Closing or minimizing hides the window and continues
using the last saved assignments. Use the tray menu's **Exit** to stop the app.

Defaults leave ordinary mouse/wheel behavior unchanged and DirectLaunch
buttons unassigned.

To start automatically, check **Start with Windows**, click **Save mappings**,
and approve its confirmation. This creates a highest-available, interactive
logon task for your account. It is not a SYSTEM service. Uncheck and save to
remove the task. Setup preserves an existing enabled startup choice when
moving the app to its installed location; it does not opt new users in.

The executable remains `ExpertMouse.exe`, even though the display name is
Expert Mouse Pro 2026. Existing settings and startup identities are retained.

Settings and bounded logs are in `%LOCALAPPDATA%\ExpertMousePro`. Invalid
settings show an error and leave remapping off; they are not silently reset.
Use Reset to defaults and Save if you need to repair them.

Uninstall removes the application and startup tasks pointing to that
installation. It leaves personal settings and the shared USBPcap driver
untouched. Other applications, such as Wireshark, may depend on USBPcap.

## Safety limits

- X-Mouse being detected pauses all assignments to avoid competing remappers.
  This app does not kill it or change its configuration.
- Full main-button and wheel remapping requires a local session with the
  trackball as the only Raw Input mouse. DirectLaunch can still work with
  other pointers present.
- With exactly the 11-button Expert Mouse Pro and one unnamed two-button
  mouse in a local session, both upper buttons support **Right** and
  **LaunchApplication**. Over the desktop or a regular window, an app
  assignment launches once per press. Lower buttons, the wheel and other
  upper-button assignments pass through. The hook relies on reported button
  counts because Windows does not identify the source of each click in the
  hook. A driver that reports two buttons but also sends Back or Forward
  events could trigger a right-click or launch the assigned app.
- A named second mouse, unknown button counts on a second pointer, additional
  devices or Remote Desktop keep main buttons and the wheel in pass-through
  mode. The tray and safe test window show which restrictions apply.
- On the primary and secondary Windows taskbars, upper buttons assigned to
  **Right** can open context menus when the pointer checks above allow it.
  The wheel and all other main-button assignments, including app launches,
  pass through on the taskbar. All main-button and wheel mappings pass
  through over the hidden-icons popup and the remapper's own windows and
  menus, keeping settings accessible.
- Release all controls and move the ball once if synchronization is pending.
- Capture failures release mapped outputs, restore ordinary mouse actions,
  notify the user, and retry connection.
- Applications using their own Raw Input can still see original main-button
  events. Secure-desktop and anti-cheat compatibility are not promised.
- `Ctrl+Alt+Delete` cannot be synthesized. Use `Ctrl+Shift+Esc` for Task Manager.
- Do not run another USBPcap capture on the same root hub at the same time.

The remapper does not continuously save USB traces or record keyboard input.
The optional test window records only its own focused input events.

## Verify an assignment

Assign a harmless shortcut such as `F13` to a DirectLaunch button and a mouse
action to one upper main button. Save, then use **Open safe test window**.
Settings hide so mapping can operate in the separate test window.

For **Main - upper left** set to **MouseButton** → **Right**, click the event
list to focus it, then press the upper-left button three times over the list.
Expect one `Mouse DOWN Right` and one `Mouse UP Right` per press. The list
displays events without opening a context menu. A `Hook` line showing
`XButton1` with `suppressed=True` means the original Back event was blocked.
If you see `Mouse DOWN XButton1`, Windows delivered the original Back button.
Check the pointer safety message above the list and hover over the **M26** icon
for the current remapping status. If the tray reports **DirectLaunch only**,
main buttons and the wheel are passing through. If it reports all mappings
active and Back still comes through, use **Reconnect trackball** in the tray
to refresh both USB capture and the mouse hook. Release the buttons and move
the ball once before testing again.

Check for one press/release, no original button event, and a correct release
after a held drag. **Save test events and close** saves that test's events
under `%LOCALAPPDATA%\ExpertMousePro\input-test-events.json`.

The safe test window also lists Raw Input pointer IDs and button counts,
including unnamed pointers, and counts packets while focused. `RAW` lines
can include both original and generated events. A temporary mouse hook
checks Back, Forward and Right over the focused event list. It passes events
through and reports whether another hook suppressed them. `Mouse` lines show
delivered clicks.
The saved events include these diagnostics, but no cursor positions. Zero
packets is inconclusive, and a silent unnamed pointer is not automatically
safe to ignore. This test does not change the main-button safety check.

## Build from source

Build tools: Windows x64, .NET 10 SDK, and PowerShell 7.

```powershell
dotnet build .\ExpertMouse\ExpertMouse.csproj -c Release
& .\ExpertMouse\bin\Release\net10.0-windows\ExpertMouse.exe --self-test
& .\ExpertMouse\bin\Release\net10.0-windows\ExpertMouse.exe --app
```

### Build the installer

Inno Setup 6.7.3 or newer is required. The optional bootstrap script installs
the verified compiler **for the current user** in an ignored build-tools
cache. It does not install USBPcap.

```powershell
.\installer\install-build-tools.ps1
.\installer\build.ps1
```

The build restores a pinned, serviced .NET runtime, publishes a self-contained
Windows x64 app, runs executable checks, compiles Setup, exports original
source, validates the assets, and writes SHA-256 hashes.

Outputs in `dist`:

- `ExpertMousePro2026-Setup-<version>-win-x64.exe`
- `ExpertMousePro2026-Source-<version>.zip`
- `SHA256SUMS.txt`

Build versions and verified dependency URLs/hashes are in
`installer\dependencies.json`. Update them intentionally when servicing a
release. Do not commit caches, published runtime files, captures, signing
keys, or the original Kensington packages.

The included GitHub Actions build workflow produces tested installation
assets. After publishing the source in the intended account/repository,
pushing a version tag such as `v0.1.0` runs the release workflow and creates an
experimental GitHub Release with the Setup EXE, source archive, and checksums.
No workflow runs merely because these files exist locally.

## USB protocol and reconstruction

MouseWorks 5.61/6.22 installers were inspected to identify their filter roles
and supported hardware ID. Their x86 kernel binaries cannot be converted into
x64 drivers by editing an INF. No vendor driver implementation was copied
into this app.

The live device advertises button usages 1..11, but ordinary Windows
`RAWMOUSE` events omit the six DirectLaunch states. USB-level input contains
five bytes; the Windows HID API representation includes an extra report-ID
slot and is six bytes.

Verified stationary single-button USB masks (zero-based byte indexes):

| Control | Byte | Press mask / delta |
| --- | --- | --- |
| Main lower left | 0 | `0x01` |
| Main lower right | 0 | `0x02` |
| Middle / wheel click | 0 | `0x04` |
| Main upper left | 0 | `0x08` |
| Main upper right | 0 | `0x10` |
| Scroll up / down | 3 | signed `+1` / `-1` |
| DirectLaunch 1..6 | 4 | `0x01`, `0x02`, `0x04`, `0x08`, `0x10`, `0x20` |

Button releases in those tests were `0000000000`. The app ignores the motion
bytes for remapping. Simultaneous physical combinations and compatibility
with every target application have not been validated.

Executable checks cover capture framing/filtering, mapping ownership,
suppression pairs, deferred injection, failure cleanup, settings persistence,
startup cleanup scope, branding, fonts, and readable contrast. A live test also
verified a single F13 press/release and a Right-button drag/release without the
original Back-button action.

Optional diagnostics:

```powershell
& .\ExpertMouse\bin\Release\net10.0-windows\ExpertMouse.exe --probe
& .\ExpertMouse\bin\Release\net10.0-windows\ExpertMouse.exe --usb-probe
$results = Join-Path $PWD 'ExpertMouse\captures\my-usb-test.json'
& .\ExpertMouse\bin\Release\net10.0-windows\ExpertMouse.exe --usb-capture $results
```

USB capture requires administrator access and records only the verified
trackball's bus/address. Captures can contain device identities and are
excluded from public source exports.

## License and attribution

The original app source and blue M artwork are **MIT-licensed**; see
[LICENSE](LICENSE). Separate runtime/driver/build-tool notices are in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Proprietary Kensington packages, personal captures, logs, settings, and
credentials are not part of the public source distribution.

References:

- [USBPcap project](https://desowin.org/usbpcap/)
- [USBPcap 1.5.4.0 release and source](https://github.com/desowin/usbpcap/releases/tag/1.5.4.0)
- [USBPcap capture format](https://desowin.org/usbpcap/captureformat.html)
- [Windows HID architecture](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/hid-architecture)
- [RAWMOUSE](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-rawmouse)
- [Inno Setup](https://jrsoftware.org/isinfo.php)
