# AutoActions

**English** | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md)

## Introduction

AutoActions automates display, audio and program actions on **Windows 10/11**. Create a profile, assign it to applications, and run its actions when an application starts, closes, gains focus or loses focus.

This is [Squarelan/AutoActions](https://github.com/Squarelan/AutoActions), a Chinese-localized fork of [Codectory/AutoActions](https://github.com/Codectory/AutoActions). The current desktop interface uses **WPF + .NET 10 + WPF-UI 4.3.0** with Fluent styling; it is not a native WinUI 3 application.

## Download and use

Get version **1.11.4** from the [release page](https://github.com/Squarelan/AutoActions/releases/tag/1.11.4):

| Architecture | Self-contained download |
| --- | --- |
| x64 | [Release_AutoActions_1.11.4_x64.zip](https://github.com/Squarelan/AutoActions/releases/download/1.11.4/Release_AutoActions_1.11.4_x64.zip) |
| x86 | [Release_AutoActions_1.11.4_x86.zip](https://github.com/Squarelan/AutoActions/releases/download/1.11.4/Release_AutoActions_1.11.4_x86.zip) |

Both ZIP packages include the required runtime: **you do not need to install .NET separately to run the release**.

1. Download the package for your Windows architecture and extract the entire archive to a writable folder.
2. Run `AutoActions.exe`, create a profile and assign applications to it. Choose the events and actions you need.
3. Optionally enable startup at sign-in or create action shortcuts. With close-to-tray enabled, closing the main window keeps AutoActions running in the system tray; use the tray menu to exit completely.

### Upgrading safely

Before upgrading, **fully exit the old version and back up the entire installation directory**, including `UserSettings.json`. Keep your settings, logs, backups and custom files. For a manual update, extract the new package into the installation directory only while AutoActions is stopped, preserving those user files.

- **From 1.11.0, 1.11.1, 1.11.2 or 1.11.3:** in-app updating through the graphical updater is supported. Reopen the old version after making your backup if you choose this route.
- **From 1.10.2:** the first update still runs the installed legacy updater. It can read the new package's **14-entry exact-file cleanup allowlist**, but does **not** gain the newer updater's transactional rollback protection for that first update.
- Cleanup targets known obsolete program files, not every file absent from the new package. Unknown configuration, log and custom files are not swept away.
- The complete **1.10.2 end-to-end upgrade has not been run**. Compatibility checks are not a guarantee of loss-free upgrades on every machine; keep the full backup until you have checked the new installation.

See the [historical upgrade compatibility analysis and its limits](docs/verification/2026-09-08-upgrade-compatibility.md) and the [exact-file cleanup follow-up](docs/verification/2026-09-08-font-tray-upgrade.md). The former includes a historical empty-allowlist snapshot, not the current package's cleanup policy.

## Improvements in 1.11.4

The **2026-12-26 hotfix** resolves a WPF `DataBindEngine` regression introduced in **1.11.3**:

- **Restores Settings switches and dropdowns:** `DisplayManagerBase.GlobalAutoActions` was accidentally made read-only in `1.11.3` while `MonitorManagerView.xaml` bound a `ToggleSwitch` (`BindsTwoWayByDefault`) to it, aborting WPF's binding attachment queue and leaving `UserAppSettingsView` unbound (existing `UserSettings.json` files were never wiped). Restores the `GlobalAutoActions` setter delegating to `SelectedHDR`, sets read-only `ToggleSwitch` bindings in `MonitorManagerView.xaml` and `StatusView.xaml` to `Mode=OneWay`, and adds `AuditFix.MonitorManagerAndSettingsBindingsSucceed`.

See the [1.11.4 release verification record](docs/verification/2026-12-26-release-1.11.4.md) for the live 5-tab binding probe and regression results.

## Improvements in 1.11.3

The **2026-12-26 maintenance and security revision** builds on **1.11.2** with broad correctness, interop, security and stability fixes:

- **Exact executable path matching:** process monitoring queries full executable paths on demand (`QueryFullProcessImageName`) so executables sharing the same filename in different folders no longer cross-trigger profiles. Name-matching fallback is preserved when the path is inaccessible (e.g., anti-cheat/PPL) or configured as `.lnk`. Also fixes `ApplicationFrameHost` foreground UWP window detection.
- **Native HDR, display, audio and icon interop fixes:** rewrites `HDRController.dll` (Windows 11 24H2 build check `26100`, `UseNewApi()` call fix, real `QueryActiveDisplayConfig` sizing and target filtering, `_GetColorDepth` and leak fixes); restores `DEVMODEA` 156-byte sequential layout, Optimus/non-NVIDIA resilience and thread-safe `DisplayManager`; fixes CoreAudio `IMMEndpoint` `[PreserveSig]`, `Blob`/`PropVariant` layouts, COM cleanup, AB-BA deadlock and safe volume callbacks; fixes `IconHelper.SHFILEINFO` to use `CharSet.Unicode` matching `SHGetFileInfoW`, eliminating a ~340-byte stack buffer overflow causing x86 `AccessViolationException` when loading file icons.
- **Updater hardening and dependency upgrade:** enforces HTTPS and trusted GitHub host allowlists (`github.com` / `*.githubusercontent.com`) across manual redirect hops, adds idle timeouts, download/extraction size and entry caps, `QueryFullProcessImageName` PID verification, read-only attribute cleanup and scoped reparse-point checks. Upgrades `Newtonsoft.Json` from `13.0.1` to `13.0.4` (fixes CVE-2024-21907; 0 known vulnerabilities).
- **Lifecycle, UI and hygiene fixes:** fixes `FixAssignments` infinite loop, daemon/settings lifecycle issues, tray cross-thread marshaling and disposal, `ApplicationItem` GDI+ file-lock leak, XAML/theme consistency, build script and localization issues, removes stray tracked files, and adds **18 new regression tests** (`Process.*` and `AuditFix.*`, bringing the suite to **328 cases**).

See the [1.11.3 release verification record](docs/verification/2026-12-26-release-1.11.3.md) for specific results and limitations. **UI layout is unchanged from 1.11.2**, and Windows 10, physical HDR hardware, multi-monitor DPI switching and the full `1.10.2` end-to-end upgrade have not been hardware-certified.

## Improvements in 1.11.2

The **2026-09-10 revision** builds on the Fluent interface and graphical updater already available in **1.11.0**, retaining the **1.11.1** tray and window-stability improvements:

- **Updater in four languages:** **46 interface strings** support English, German, Simplified Chinese and Traditional Chinese. When launched from AutoActions, the updater inherits the main application’s `CurrentUICulture` through the child-process environment; standalone launch follows the system culture. Technical exception details retain their original text, and the existing **four-/five-argument upgrade protocol is unchanged**.
- **Native Windows 11 corners:** the main window, standard dialogs and updater request `DWMWCP_ROUND`. Windows controls the radius and square corners when maximized or snapped.
- **Duplicate caption buttons fixed:** `WindowChrome` owns its DWM glass margins; the Mica helper no longer overwrites them, including the actual Information/Log and other modal `DialogService.ShowDialog` paths.
- **Rounded, multi-size icons:** the ICO contains **10 sizes: 16/20/24/32/40/48/64/96/128/256 px**, with transparent outer corners. Sizes up to 64 px use a simplified waveform; 96 px and larger retain the full wordmark.
- **Rounded startup/update splash image:** the existing image uses a **16 DIP corner radius** with transparent outer corners; **display duration is unchanged**.

See the [1.11.2 release verification record](docs/verification/2026-09-10-release-1.11.2.md) for specific results and limitations. **Windows 10 and physical-monitor DPI switching have not been fully certified.**

## Improvements in 1.11.1

The **2026-09-09 UI and stability revision** includes:

- **A more compact tray menu:** the primary menu starts at approximately **132 DIP**. Submenus stay aligned with their parent item and open on the opposite side near screen edges.
- **Window state memory:** the main window remembers its size, position and maximized state. Failed saves remain pending for retry; moving or resizing the window no longer triggers display or audio settings updates.
- **Native window transitions and caption feedback:** WPF window chrome retains native Windows support for minimize, maximize and restore transitions. Caption buttons provide **120 ms** state feedback; animations respect Windows system animation settings. This timing describes caption feedback, not a fixed duration for Windows window transitions.
- **Existing workflows retained:** closing to the tray and the graphical updater remain available.

See the [UI and stability verification notes](docs/verification/2026-09-09-ui-polish.md) for the checked behavior and known limits.

## Features

| Feature | What it does |
| --- | --- |
| Profiles and events | Group actions for application start, close, focus gained and focus lost events. |
| Display actions | Toggle HDR; change resolution, refresh rate and color depth; select which monitors to control. |
| Audio actions | Change the default playback or recording device. |
| Program actions | Run programs or scripts, or terminate running processes. |
| Reference actions | Reuse an existing profile's actions. |
| Application assignment | Assign the same profile to multiple applications. |
| Action shortcuts | Run actions from the status view or tray menu. |
| Compatibility mode (restart) | For games that require HDR before launch, such as Cyberpunk 2077, stop the process on first detection, enable HDR and restart it. |
| Startup and tray operation | Start at user sign-in and keep running when the main window closes to the tray. |
| Graphical updater | Update through a graphical interface, subject to the upgrade precautions above. |

## Screenshots

These are the latest **1.11.2** screenshots of the **real WPF interface**, captured with a demonstration configuration. The on-screen UI is **Simplified Chinese**, and no private user configuration was used. These are not the historical upstream 1.9.6 images. The tray image combines the two real popup surfaces at their measured positions; these composites and `RenderTargetBitmap` (RTB) captures show WPF layout/state, not certification of native DWM corners, Mica composition or animation trajectories.

![AutoActions 1.11.2 main window in the light theme with a Simplified Chinese demo configuration](Screenshots/1.11.2/main-light.png)

*Main window — light theme.*

![AutoActions 1.11.2 main window in the dark theme with a Simplified Chinese demo configuration](Screenshots/1.11.2/main-dark.png)

*Main window — dark theme.*

![AutoActions 1.11.2 light-theme tray menu using demonstration settings](Screenshots/1.11.2/tray-light.png)

*Compact system tray menu — light theme.*

![AutoActions 1.11.2 display action editor for a demonstration profile](Screenshots/1.11.2/display-action.png)

*Display action editor.*

![AutoActions 1.11.2 graphical updater with a Simplified Chinese interface](Screenshots/1.11.2/updater.png)

*Graphical updater.*

## Languages

Choose the interface language **inside the application settings**:

- **Automatic** — follow the Windows system locale.
- **English**
- **Deutsch**
- **简体中文** (`zh-Hans`)
- **繁體中文** (`zh-Hant`)

**Restart AutoActions after changing the language.** You can select a language manually; the interface is not restricted to your Windows language.

## Build and verify

Prerequisites: **PowerShell 7**, the **.NET 10 SDK**, and the **Visual Studio Desktop C++ toolchain** on Windows. `Build.ps1` defaults to **v143**. Install the prerequisites yourself; the scripts do not automatically install missing SDKs, runtimes or C++ toolchains.

Run these commands from the repository root in PowerShell 7:

```powershell
.\scripts\run_verification.ps1 -Platforms x64 -Configurations Release
.\Build.ps1 -Publish -Platforms x64,x86 -OutputRoot .\Releases\1.11.4
```

- If you use a different **already installed** C++ toolchain, append `-PlatformToolset` to the `Build.ps1` command, for example `-PlatformToolset v145`.
- Publishing **refuses to overwrite existing packages** in the output directory. Choose another output directory if the target packages already exist.
- Running **x86 tests** requires the **x86 .NET 10 Desktop Runtime**. Without it, use `-BuildOnly` with `run_verification.ps1` to check compilation without running the regression tests. This developer requirement does not apply to running the self-contained release ZIPs.
- Build success is not an all-tests-pass claim. Some interactive desktop runs hit the known `Fluent.ActionEditor` foreground-window handle assertion; consult the [1.11.4 verification results and limitations](docs/verification/2026-12-26-release-1.11.4.md) and [historical upgrade compatibility evidence](docs/verification/2026-09-08-upgrade-compatibility.md) for the actual scope.

## License and modification notices

Licensed under the [GNU General Public License v3.0](LICENSE). Original copyright **© Heiko Thome (Codectory)**; Chinese localization by **Squarelan**. Upstream attribution and GPLv3 licensing are retained.

**Modification notices (GPL v3 §5a):**

- **2026-07-21:** Squarelan added Simplified Chinese (`zh-Hans`) and Traditional Chinese (`zh-Hant`) translations in `ProjectLocales.zh-Hans.resx`, `ProjectLocales.zh-Hant.resx`, `Locale.zh-Hans.resx` and `Locale.zh-Hant.resx`, registered in the corresponding `.csproj` files. The full GPL license text (`LicenseContent`) remains untranslated and falls back to English.
- **2026-09-09:** this fork includes the **1.11.1** WPF UI and stability revisions: compact and aligned tray menus, window state persistence with save retries, native window transition support, caption-button feedback, and updated documentation and screenshots. The application remains WPF + .NET 10 + WPF-UI 4.3.0.
- **2026-09-10:** **1.11.2** adds four-language updater localization, native Windows 11 corners, duplicate-caption fixes, ten-size icons and rounded startup/update images, with updated documentation and screenshots.
- **2026-12-26:** **1.11.3** adds exact executable path matching, native `HDRController.dll`/Display/CoreAudio interop fixes, `SHFILEINFO` Unicode ABI fix (resolving x86 stack corruption), updater security hardening, `Newtonsoft.Json 13.0.4` (CVE-2024-21907), daemon/tray/UI stability fixes, and 18 new regression tests.
- **2026-12-26:** **1.11.4** fixes the `GlobalAutoActions` read-only `TwoWay` binding regression that broke `UserAppSettingsView` bindings on `1.11.3`, sets read-only `ToggleSwitch` bindings to `Mode=OneWay`, and adds `AuditFix.MonitorManagerAndSettingsBindingsSucceed`.
