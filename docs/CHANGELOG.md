# MicMute Version History

Every change increments the app version by `+0.0.1` (`AssemblyVersion` & `AssemblyFileVersion` in `src/MicMute/AssemblyInfo.cs`).

## v1.0.14 — 2026-12-22
- **New Typeface:** Everything, including the mute popup, menus and the tray menu, uses [Figtree](https://fonts.google.com/specimen/Figtree) in three real weights. It is part of `MicMute.exe` (+172 KB), so nothing is installed or downloaded. Letters it lacks, such as Japanese or Cyrillic ones, come from Windows' own fonts.
- **Smooth Text:**
  - Letters keep their true shapes instead of being bent to the pixel grid, and menus no longer have ClearType's colored edges.
  - The smallest text grew from 9–10 to 11.2, and bold gave way to regular, medium and semibold.
  - All text sizes come from `AppFont`: 11.2, 12.2, 13.7 and 15.1. At these sizes the tops of the letters end between two pixel rows, so straight edges stay clean.
- **Switches:** Flat track and knob in the colors of sliders and selected buttons, at the same 52x30 size. Glow, rim, shading and highlight are gone, and the colors fade while the knob slides.
- **Fixes:**
  - The key next to `Press ... to toggle` kept the width of `Insert` after starting with another shortcut, and the status text could lose its last letter. Windows now finish their layout before they appear.
  - A long shortcut was drawn over the label in the tray menu.

## v1.0.13 — 2026-12-22
- **Smoother Animations for Less CPU:**
  - Animations run at an even fraction of the screen's refresh rate, up to 120 fps (90 fps on a 180 Hz screen).
  - Windows fade while their content settles into place, instead of being resized on every frame. Closing to the tray fades too.
  - The popup draws its glow once per state instead of once per frame.
- **Mute Button & Popup:** Unmuting is animated like muting: the slash is drawn or retracted and the color fades. A popup that is still visible changes smoothly to the new state.
- **No More Jumps:** Every animation continues from where it is, so reopening Settings or the menu while it closes no longer flickers.
- **Windows Setting:** With `Settings > Accessibility > Visual effects > Animation effects` off, all changes are immediate. No restart is needed.
- **One Motion System:** All animations go through `UiMotion` with three timings (120, 180 and 260 ms). Control templates name a state (`m:Motion.PressScale="0.965"`) instead of carrying their own storyboards, which removed about 370 lines of XAML.

## v1.0.12 — 2026-12-22
- **Mute Safety:**
  - `Always Muted` / `Always Live` now also reach a microphone that appears after MicMute has started.
  - A muted user stays muted when the microphone changes. A new microphone that is already muted is never unmuted, and the change is shown.
  - Hold mode returns to the state from before the press instead of toggling, so another app changing mute meanwhile can no longer leave the microphone open. Quitting or recording a new shortcut during a press also restores it.
- **Updates:**
  - Updates are announced and installed only after confirmation, and keep the current mute state across the restart.
  - A package is refused unless its SHA-256 can be read and matches. Declined, failed and abandoned downloads are deleted from Temp.
  - After replacing a file in a protected folder, MicMute restarts with normal rights. A failed replacement always restores the previous program.
- **Settings:**
  - Locked files are waited for, damaged ones are restored from `settings.json.bak`, and a file that cannot be read is kept as `settings.unreadable.json` instead of being replaced by defaults.
  - A `settings.json` that belongs to another program is never changed or deleted.
- **Startup:** The administrator startup task no longer stops after 72 hours, runs on battery and uses normal priority. Several Windows users can run MicMute at the same time.
- **Hotkeys:** The shortcut check sleeps between key presses (about 43 wake-ups per second before, none now). The Windows key and keys typed through an input method are recorded correctly, and a key swallowed by another program activates only once. Mouse shortcuts no longer install a keyboard hook.
- **Microphone List:** Added `Windows default`, which follows the Windows setting. The list is refreshed after a reset.
- **Chime:** Plays at the Windows volume by default instead of being reduced by it twice.
- **Memory:** Windows are drawn without loading the graphics driver, startup garbage is returned to Windows, and COM calls no longer load the C# runtime binder.
- **Reliability & Accessibility:** Errors are written to a capped `error.log`, and a single failed UI action no longer closes the app. Added keyboard focus outlines and screen-reader names. XAML files next to the exe are no longer loaded.
- **Tests:** The suite uses fake microphones and never changes the real one.

## v1.0.11 — 2026-11-27
- **Behavioral Antivirus False-Positive Fix:**
  - Removed the idle 10-second `WH_KEYBOARD_LL` unhook/rehook loop in `HotkeyManager.PollLoop` so the app no longer repeatedly reinstalls global low-level keyboard hooks while idle. Dropped hooks still self-heal on demand when `WM_INPUT` raw keyboard traffic or physical polling detects a missed event, or if `_hookId` is missing.

## v1.0.10 — 2026-11-26
- **Audio Feedback Polish:**
  - Initialized sound effect volume from the Windows output volume and updated mute/unmute chimes to warm marimba tones.

## v1.0.9 — 2026-11-25
- **Antivirus False-Positive Mitigation & Startup Hardening:**
  - Removed the hidden `schtasks.exe` CLI shell-out fallback from `StartupManager` (relying cleanly on the built-in Windows Task Scheduler 2.0 COM API `Schedule.Service`) to eliminate heuristic persistence triggers.
  - Guarded `AdminManager.SetRunAsAdmin` with a read-only registry check before opening `AppCompatFlags\Layers` writable, eliminating unnecessary write-mode registry access on startup.
  - Enabled `<Deterministic>true</Deterministic>` builds and added `AssemblyInformationalVersion`.
  - Added [CODE_SIGNING_POLICY.md](../CODE_SIGNING_POLICY.md) and optional [SignPath Foundation](https://signpath.org/) code-signing workflow support in `.github/workflows/release.yml`.

## v1.0.8 — 2026-11-24
- **Animation Performance & OSD Polish:**
  - Eliminated animation jitter and switched OSD transitions to smooth center-origin motion.

## v1.0.7 — 2026-11-22
- **Memory, Handle & Animation Clock Leak Fixes:**
  - Closed the temporary parsed XAML `Window` in `SettingsWindow.InitializeComponent()` so it is no longer pinned in `Application.Current.Windows`.
  - Tracked and stopped the `RepeatBehavior.Forever` hotkey-recording border pulse brush and all infinite update animations on cancel, hide, theme switch, and window close; released `HoldEnd` animation clocks and transient GPU `BitmapCache`s on completion/dismissal; cleared `RenderTargetBitmap` theme crossfade overlays on hide/close.
  - Reused `SoundPlayer` instances across `AudioFeedback.SetVolume()` (eliminating 2 leaked kernel `ManualResetEvent` handles per volume change) and released LOH chime buffers on `Dispose()`.
  - Disposed tray menu GDI `Font`, cleared `NotifyIcon.Icon`, unsubscribed `TaskbarCreated`, and disposed `SettingsManager` in `App.Teardown()`.
  - Detached `HwndSource` hooks and cleared `WM_SETICON`/`SetClassLongPtr` on `WM_DESTROY` while HWNDs are still valid (`MainWindow` & `OsdWindow`), and cancelled/disposed `LatestRefreshCoordinator` retry delays, `HotkeyManager` native resources (with atomic disposal and constructor rollback), and `AudioWorkQueue` handles cleanly.
- **Dead Code & Redundancy Cleanup:**
  - Removed unused P/Invokes (`DestroyIcon`, `ShowWindow` in `MainWindow`), dead `TrimWorkingSet()` no-op, unused `DiagnosticLogger.EnableConsole()`, unused `SettingsManager.SetPortableMode`, unused `AudioController.IsUsingFallback`, unused `UiMotion` constants, unused `ScrollBarThumbDragBrush`, dead hidden `imgAppIcon`, redundant per-button activation lambdas, duplicate `AudioFeedback.SetVolume` scheduling, and unreferenced XAML `x:Name`s.
  - Moved slider `PreviewMouseWheel` forwarding from `MainWindow` into `SettingsWindow` targeting `settingsScrollViewer`, eliminated per-keystroke modifier array allocations in `HotkeyState`, and fixed `schtasks` stdout/stderr pipe redirection in `StartupManager`.

## v1.0.6 — 2026-11-22
- **Unified Modern Motion System (`UiMotion`):** Standardized durations and frozen exponential deceleration / gentle spring curves across all windows, popups, and controls, and raised display refresh pacing cap to `240 FPS` for native `144Hz`/`165Hz`/`240Hz` VSync cadence.
- **Zero-Jitter Transient GPU Caching:** Enabled DPI-aware `BitmapCache` during whole-window and heavy-shadow transitions (`MainWindow`, `SettingsWindow`, `OsdWindow`, modals, dropdowns, app menu) and cleared it on rest so text stays crisp while motion runs smoothly.
- **Hero Mute Button, Toggle Switch & Slider Polish:** Added expanding ripple ring and animated mute slash on the Hero button, separated hover and press/click transforms so they never conflict, replaced linear keyframes with real cubic-bezier/spring curves, and replaced layout-thrashing slider thumb resizing with GPU `ScaleTransform`.
- **Upgraded Popups, Tray Open, OSD & Theme Sync:** Fixed clipped cross-screen tray-open teleport with a clean in-bounds lift, replaced fighting ComboBox `PopupAnimation="Fade"` with code-driven open animation on every open, added smooth close animation for the top-left app menu, added a smoothly gliding segmented pill indicator for OSD Position (`Center | Bottom | Top`), added directional glide entrance/exit for `SettingsWindow`, synchronized Light/Dark theme crossfades across both windows, and added tactile press micro-scale to buttons.

## v1.0.5 — 2026-11-22
- **Fixed Modal Vertical Shift on Check for Updates:** Dismissed transient bottom status toasts immediately before presenting any modal overlay (and removed the redundant bottom toast when showing the `"You're up to date!"` modal), keeping the modal dead-center and fixed with zero vertical jump.

## v1.0.4 — 2026-11-22
- **Simplified Main Window UI:** Streamlined the main window to show only the Hero Mute/Unmute button, Microphone Input selector, Shortcut Key section, and a dedicated Settings toggle row underneath.
- **Interactive Rotating Settings Toggle:** Added a Liquid Glass Settings toggle button with a vector gear icon that smoothly rotates on hover, open, and close interactions.
- **Dedicated Settings Popup Window:** Moved secondary settings (On-Screen Display, Sound Effects, Run on Windows Startup, Start Minimized, Run as Administrator, and Settings Location) into a draggable, owned Liquid Glass Settings popup window with smart adjacent placement, independent laptop adaptive scaling, instant Light/Dark theme sync, and in-window confirmation modals.
- **Native 1.0x Main Window on Laptops:** Compact main window height now fits at native 1.0 scale on common laptop displays without downscaling.

## v1.0.3 — 2026-11-22
- **Fixed Popup Double-Scaling on Laptops:** Removed duplicate `LayoutTransform` bindings from `dropDownBorder` (mic dropdown) and `borderAppMenu` (top-left menu) so WPF's `PopupRoot` scales them once, restoring exact 1:1 mic dropdown width alignment and proper top-left menu sizing.
- **Fixed Blurry Popup & Modal Text:** Isolated `DropShadowEffect` onto sibling background layers so text is never bitmap-rasterized, dynamically switched popup text formatting between `Ideal` (scaled) and `Display` (native 1.0), and enabled `PerMonitorV2` high-DPI mode at startup in `App.Main`.

## v1.0.2 — 2026-11-20
- Responsive laptop adaptive scaling, GitHub auto-updater, DaVinci-style top-left app menu (Startup State, Sync All Mics, Mute Lock), mouse hotkey support, and Hold/Toggle mode.
