# MicMute Version History

Every change increments the app version by `+0.0.1` (`AssemblyVersion` & `AssemblyFileVersion` in `src/MicMute/AssemblyInfo.cs`).

## v1.0.18 — 2026-12-24
- **New Tray Menu:**
  - The menu of the tray icon is now part of the app instead of an imitation drawn by Windows Forms. It has the same card, rows, icons, badges and smooth text as the menu in the title bar, and always the same theme as the app, light or dark.
  - The shortcut is always shown in full; long ones used to be left out. The menu can be used with the arrow keys, Enter and Escape, and opens beside the taskbar instead of over it.
- **Less Memory:** Without the Windows Forms menu and its own copy of the typeface, MicMute starts with about 1 MB less. The menu is only built when it is first opened.
- **Cleanup:** Removed about 350 lines that drew the old menu.

## v1.0.17 — 2026-12-23
- **Blocked Shortcut Alert:**
  - While a window with administrator rights is in front, such as Task Manager, Windows hides every key press from programs with normal rights, so the shortcut does nothing. MicMute now says so in a notification, once per start. Clicking it opens `Settings` at `Run as Administrator`, which makes the shortcut work there too.
  - The new switch `Blocked Shortcut Alert` in `Settings` turns it off. With administrator rights nothing is blocked, so the switch rests.
  - MicMute only hears from Windows that another window came to the front, never reads a key for this, and stops listening once it has told you.
- **Less Memory Over Time:** MicMute no longer grows while it is used. Every mute left about 0.2 MB of garbage, and .NET waited for about the size of the processor's cache (often 32 MB or more) before cleaning up. It now does so after 4 MB: 60 mutes add under 2 MB instead of 12. The clean-up in the tray also runs when the window is minimized, and the sounds are only loaded while they are switched on.
- **Fixes:** With administrator rights, the tray icon did not follow a change of the taskbar color. Notifications are signed "MicMute" instead of "MicMute.App".

## v1.0.16 — 2026-12-23
- **One Look for Both Themes:**
  - The light and dark theme fill the same roles with the same steps in brightness, in neutral greys. Red means muted or destructive and nothing else. All colors come from `Theme.cs`: 21 instead of 55 names, shared by the windows, the mute popup and the tray menu.
  - Windows are solid. The light one let a third of the desktop shine through.
  - Text is equally easy to read in both themes. The faintest light text had a contrast of 2.5 to 1, now everything has at least 4.5.
- **Cleaner Shapes:** The mic button and the sliders are flat like the switches. Buttons are raised and fields are sunken, so it is clear what can be clicked. Only windows, cards and menus keep an outline.
- **One Icon Set:** All icons are drawn with the same line on the same grid (`AppIcon`), with one microphone for the button, the popup, the tray and the app.
  - The tray icon is a small copy of the mic button. It follows the color of the Windows taskbar instead of MicMute's own theme.
  - The app icon is a dark tile with a red slash, in nine sizes from 16 to 256 pixels.
- **Keys Are Never Held Back:**
  - MicMute no longer uses a keyboard hook. With a hook, Windows keeps back every key, for every program, until MicMute has answered: 5 to 10 ms now and then while its windows were being drawn, and about 20 ms, at worst 300 ms, while a high-priority program used the whole processor. MicMute now receives a copy of the key (Raw Input) that nobody waits for.
  - The shortcut has its own thread, so muting no longer waits for a window that is being drawn, or for settings that are being saved.
  - A key that another program deliberately swallows no longer reaches MicMute either.
- **Details:** Tooltips follow the theme, both sliders start at the same position, and the Settings icon lights up while Settings is open.
- **Lighter:** Without gradients, glows and highlights, muting takes about 20% less CPU.
- **Tests:** New tests check that both themes stay equally readable, that no window brings its own colors or icons, and that MicMute uses nothing that could hold back or change keyboard and mouse input.

## v1.0.15 — 2026-12-23
- **.NET 10:** Built with .NET 10, which gets security fixes until November 2028. The small package now needs the .NET 10 Desktop Runtime; the standalone one brings its own.
- **Smoother Animations:**
  - Animations follow the screen again instead of being capped at a fraction of its refresh rate. WPF paces capped animations with a coarse timer, so almost every one had late frames: 18% of frames came more than 20 ms after the last, now 0.5%.
  - Changing the theme no longer makes the window jump for a moment. The picture of the old theme was squeezed inside the window's border; it now lies exactly over the original. Both windows share this code (`ThemeCrossfade`), which also takes about a third less CPU.
- **Less Memory:** The standalone version waits in the tray with about 21 MB instead of 101 MB and starts faster. Its exe is no longer compressed, so it does not have to be unpacked into memory. The download stays about the same size, but the exe takes 156 MB on disk instead of 66 MB.
- **Cleanup:** Removed the tray icon position lookup, whose result was never used, and the text patterns that edited the window files at every start.
- **Releases:** Both published files are started once before a release goes out.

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
