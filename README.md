# Battery Monitor 2.6

Source-based refactor of Itish Nigam's BatteryMonitor (uploaded snapshot 21b127fe568d02ab64910aa2e27afe504f3e2371). Windows WinForms, .NET 10 LTS. MIT license retained. The original upper and lower alert WAV files are unchanged.

## Changes in 2.6

Restored window caption is always `Battery Monitor`; while minimised, the native caption and taskbar label show the live percentage and Windows battery status. Caption updates immediately on minimise/restore and on battery events while minimised. The tray tooltip remains live in every state. Windows uses a shared native caption for the title bar and taskbar label, so an independent live taskbar label while restored is not provided. No additional timers, painting or dependencies. Copyright year in executable metadata is evaluated by MSBuild at build/publish time, not at app runtime.

## Changes in 2.5

Fixed About dialog resource disposal, including missing component containers and repeated disposal. Nullable checking is enabled explicitly in the designer; designer fields are assigned by InitializeComponent. Added publisher metadata (company, title, copyright and repository URLs). Metadata is not a digital signature and does not establish SmartScreen trust. No change to runtime monitoring or UI layout.

## Changes in 2.4

Single-line autosized limits, black Segoe UI typography, white and neutral Metro-style surface, and a charger-action alert lock. Native minimise and tray hide are disabled during the alert; the topmost window remains until the required charger action is detected. About displays the current assembly version automatically. .NET 10 and the publishing layout are unchanged.

## Build and publish (Windows)

Install the stable [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or Visual Studio 2026 (18.0 or newer) with the .NET desktop development workload. `global.json` selects the latest installed stable .NET 10 SDK feature band (10.0.100 or newer within .NET 10). The publish script checks the selected SDK before building. Open `BatteryMonitor.sln`, or from PowerShell in this folder run:

```powershell
dotnet build .\BatteryMonitor.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File .\Publish.ps1
```

`Publish.ps1` defaults to a self-contained x64 release and creates a new timestamped directory inside `publish`. No installed .NET runtime is required for that release. Use the framework-dependent option for a smaller package if .NET Desktop Runtime 10 is already installed on target PCs:

```powershell
.\Publish.ps1 -FrameworkDependent
.\Publish.ps1 -Runtime win-arm64
.\Publish.ps1 -OutputDirectory C:\Builds\BatteryMonitor
```

If Group Policy requires signed scripts, use the permitted .NET CLI directly with a new empty output directory instead of changing policy:

```powershell
dotnet publish .\BatteryMonitor.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:SatelliteResourceLanguages=en -p:DebugType=None -p:DebugSymbols=false -o "C:\Itish\Publish-v2.6"
```

The direct CLI does not run the script's additional file validation.  The script builds in a temporary directory, verifies the exact output files, refuses to overwrite a non-empty output directory, then copies the validated layout. Do not publish into an existing installation; copy your customised config and WAV files into the new release as needed.

```text
BatteryMonitor.exe
appsettings.json
Resources/
    Full Battery.wav
    Low Battery.wav
```

Run the EXE from the extracted folder. Keep config and WAV files beside it in the indicated layout. No installer. `BatteryMonitor.exe --tray` starts without opening the main window unless a threshold alert is active. Double-click the tray icon to reopen. Outside an active threshold alert, the Windows minimise button keeps the form minimised; **Minimise to tray** in the tray icon context menu (not a main-window button) disposes the form and releases its graphics. Close or tray Exit asks for confirmation and stops monitoring. The only About control is the `?` next to the developer credit; it opens the original modal About form, with its original logo and description.

Self-contained single-file publishing may extract native runtime libraries into a per-user temporary bundle cache at runtime. It does not create a second distribution folder. No trimming (WinForms and WMI are not safe trimming targets). The framework-dependent build reduces distribution size, not necessarily RAM use.

## Configuration

Root `appsettings.json` is preferred; `Resources/appsettings.json` is accepted as a legacy fallback if the root file is absent. JSON remains compatible with the original `BatteryMonitor` section. Change settings then select **Reload config** from the tray menu (or restart). No background file watcher. Invalid config is reported; previous valid settings are retained during failed loads. Mute toggling is session-only unless saved to JSON. Unmuting does not repeat an alert already issued in that threshold episode.

| Setting | Default | Meaning |
| --- | --- | --- |
| UpperThreshold | 90 | Alert at or above threshold while on AC power, including plugged-in/not charging. |
| LowerThreshold | 15 | Alert at or below threshold while on battery power. |
| FullBatterySound | Resources\\Full Battery.wav | Upper threshold WAV, relative to EXE or absolute path. |
| LowBatterySound | Resources\\Low Battery.wav | Lower threshold WAV. |
| MuteAlerts | false | Disable sound, not visual alerts. |
| AlertDurationSeconds | 30 | Replay original WAV every two seconds, only while alert is active. |
| FallbackPollSeconds | 60 | Backup poll if a driver misses power events; valid range 15–3600. |
| ShowBatteryHealth | true | WMI health calculation on first window open; optional. |
| ShowOnStartup | true | Open window unless started with `--tray`. |

Thresholds must satisfy 0 <= lower < upper <= 100. Battery percentage is provided as an integer by Windows. A threshold alert is issued once per charger-action episode; unplugging after a high alert or plugging in after a low alert resets it. Unknown power source or battery level prevents new alerts but does not clear an existing lock. No sound file is read until needed; missing files generate tray warnings without disabling monitoring.

## Design and performance

- One hidden native message window subscribes to Windows battery percentage and AC/DC notifications. Resume triggers refresh; one fallback timer covers missed events and remaining-time estimates.
- `GetSystemPowerStatus` reads one battery snapshot per refresh. UI and alert state use this same snapshot. Painting never queries power or WMI.
- One tray icon and one `ApplicationContext`. Main form created on demand and disposed on tray minimisation; normal minimise suspends animation but keeps the taskbar title current (`80% | High`, for example). The minimised title and tray tooltip use the original Windows battery status flags; the restored caption is always `Battery Monitor`; the in-app label uses `Status: Charging` while charging, as in the original. No duplicate tray controls or file watchers.
- Horizontal GDI+ battery: animated green gradient and white bolt while charging, at roughly 10 frames per second. Fill never drops below current charge. When unplugged, static fill reflects actual percentage. Palette: 90–100 dark green, 51–89 light green, 26–50 orange, 0–25 red. Palette is independent of configurable alert thresholds.
- Gradient progress bar transitions use the same form timer, roughly 25 FPS only while transitioning. Animations run only while the main form is active, visible and not minimised. On focus loss (including opening About), the shared animation timer stops and the visible battery and progress bar settle at actual charge. Static status updates continue; minimised windows still receive title updates. On activation, animation resumes only if charging or a new progress transition is needed. No idle animation timer; no GIF decoder. Cached battery outline, geometry and gradients are released on resize or disposal.
- Native window border replaces custom painting and drag handlers. Custom accessible checkbox switches retain switch appearance. Layout uses autosized rows, PerMonitorV2 DPI awareness and a single autosized, non-wrapping threshold label in the config panel. Config reveal is intentionally immediate rather than clipped slide animation. No hardcoded expanded height.
- On entry into either threshold condition, the app restores its window, centres it on the foreground monitor and requests native foreground activation. The alert stays latched and topmost until AC power is disconnected (high) or connected (low), even if percentage crosses back or a read is temporarily unknown. Native minimise, system minimise requests and tray hide are blocked while latched; normal minimise and topmost state restore on the charger event (or fallback read). Explicit confirmed Exit remains available; no repeated focus-stealing timer. A threshold closes an open About dialog so the alert can appear. Windows can deny keyboard focus or hide windows in secure desktops, exclusive fullscreen, other topmost apps and Show Desktop; this is not a kiosk or system-wide input lock. Sound duration and mute behaviour are unchanged.
- `System.Text.Json` replaces three configuration packages. Only existing `System.Management` dependency retained for optional WMI health, updated to 10.0.15. WMI is off the UI thread, selects only required fields, matches batteries by instance name, disposes results, caches once per process including unsupported status. Health is N/A if firmware does not expose matching capacities.
- Discharge time uses OS estimate. Charging estimate requires five minutes of observations and actual percentage gain, resets after suspend or charger change, and becomes N/A after prolonged lack of progress. Estimate is approximate and may not reflect OEM charge caps or tapering.
- Asynchronous native WAV playback retains original two-second alert cadence and default 30-second duration. Audio timer only runs during active playback. Mute, required charger action and application exit stop sound.

## Verification status / Windows test checklist

Source and packaging layout were inspected statically. No .NET SDK, PowerShell or Windows UI is available in the preparation environment; build, native notifications, DPI rendering, publishing and CPU/RAM measurements have not been executed. This is complete source for a replacement implementation, not a verified binary or a byte-for-byte UI clone.

Before replacing the original release:

1. Run the build and publish commands above; verify exactly four files in the release tree and launch the EXE. Test self-contained release on a machine without the .NET Desktop Runtime.
2. Toggle View config repeatedly at 100%, 125%, 150%, 175% and 200% display scaling. Move between monitors of different DPI. Both limits must be completely visible and form must resize.
3. Plug/unplug charger; verify charging animation, static colours, percentage and tray tooltip. At 100% verify no charging animation.
4. With the charger connected, switch to another app while leaving Battery Monitor visible: verify animation stops, static percentage remains correct, and animation resumes on activation. Open About and verify animation pauses until it closes. Minimise normally and confirm taskbar title changes immediately to live status and continues updating without animation; restore and confirm caption immediately returns to `Battery Monitor`; minimise to tray using the tray menu and reopen. Verify the footer `?` opens the original About dialog. Open and close it at least 20 times; verify no crash and that the main form remains responsive. Verify no animation ticks in tray and no lingering main-window GDI objects.
5. Test upper/lower thresholds from normal, minimised and tray states, including with full-screen RDP/VM on a secondary monitor. Verify centre placement, foreground request, charger-action topmost release, disabled minimise button, taskbar/system-menu minimise prevention and tray hide prevention, one popup per episode, WAV repeat, mute, missing WAV, and reload config. Unplug after a high alert and plug in after a low alert; verify minimise becomes enabled immediately after the detected event. Reconnect at high threshold to trigger a new high alert. Verify unknown readings and threshold drift do not dismiss the lock. Verify explicit confirmed Exit remains available. Test a laptop with OEM charging cap, no battery, and WMI unavailable.
6. Sleep/resume and start a second process. Test exit from tray and form. Only one tray icon must exist.
7. Compare original and new builds on same PC and conditions. Use Task Manager or Process Explorer for CPU time, private bytes, working set, handles, GDI objects and USER objects over 30 minutes in tray, 5 minutes visible charging, and 100 tray reopen cycles. Working set includes shared runtime pages; compare private bytes as well. No measured RAM or CPU figures are claimed.

## Files

`Program.cs`: single instance and startup; `PowerWindow.cs`: native events and snapshot; `BatteryMonitorContext.cs`: lifetime, tray, alerts and cached UI state; `AlertService.cs`: threshold and audio; `BatteryHealth.cs`: optional WMI and charge estimate; `MonitorForm.cs`: autosized UI and animation scheduling; `BatteryControl.cs`: cached GDI+ battery, progress and toggle; `Settings.cs`: config; `Publish.ps1`: release publishing. Main UI is code-built; `AboutForm.cs`, `AboutForm.Designer.cs` and `AboutForm.resx` restore the original About dialog; `WindowAttention.cs` handles native foreground requests. The embedded GIF remains removed.

Original copyright and MIT license in `LICENSE.txt`.
