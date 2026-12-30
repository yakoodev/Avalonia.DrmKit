# Changelog

All notable changes to this project are documented in this file.

The format follows Keep a Changelog and SemVer.

## [12.2.3] - 2026-12-30
Built against Avalonia 12.2.1: this is a DrmKit-only release.
### Fixed
- File explorer: moving a file onto itself through a symbolic link with «Replace» no longer deletes it; nothing is
  written through a link that stands in place of a folder; «not enough space» does not count files that are already
  there; closing the explorer stops a running search and the polling of drives; a drive that refuses to store the
  time of a file does not fail the copy; a damaged FAT folder with repeated names can be read again.

## [12.2.2] - 2026-12-29
Built against Avalonia 12.2.1, as 12.2.1 was: this is a DrmKit-only release.
### Added
- `FileExplorer.ShowAsync(owner, options)`: a touch file explorer over the application window, for devices without
  a system one. Table, tiles and two panes; back/forward/up, path bar, places and flash drives, search, sorting,
  multiple selection, properties and a preview of pictures and text; new folder, rename, delete, copy, move with
  progress, cancel and a question about files with the same name. Modes: browse, pick a file, pick files, pick a
  folder. Rights are given per place (`FileExplorerAccess`, read-only by default); links leading out of the allowed
  places are not followed. Russian and English texts, light and dark, colours are `Fx.*` resources, own `Scale`.
  A file is written under a temporary name and renamed when complete, so a pulled out flash drive leaves no
  half-written file under the real name.

## [12.2.1] - 2026-12-07
### Changed
- Built against Avalonia 12.2.1 (was 12.0.4). The package version now matches the Avalonia version it is built
  against, so the version jumps from 12.1.1 to 12.2.1.
- CI builds with the .NET 10 SDK: the source generators of Avalonia 12.2 are built against Roslyn 4.14, which the
  .NET 8 SDK does not have. The package itself still targets net8.0.
### Fixed
- New digit keyboards: the «Undo changes» key is one row high, and at a large application font scale its
  caption lost the second line (at 1.6× the key read «Отменить» instead of «Отменить изменения»). The caption now
  wraps to the key width and, if it still does not fit, is scaled down (never up) — the same way as on the
  classic keyboard. At 1.0× nothing changes.

## [12.1.1] - 2026-11-24
### Fixed
- `KeyboardOverlay`: the field under the keyboard was lifted by a random amount, so the keyboard could still
  cover it — on an 800×600 screen the digit pad hid half of the field (the lift was 22 px instead of 131), on
  1024×600 the field ended flush with the keyboard. The lift is recalculated several times in a row (on show,
  after the layout, when the keyboard gets its height), and each pass measured the field before the layout pass
  that follows restoring and scrolling; the result depended on the order of the passes. The short classic pad
  hid the bug, the 12.1.0 looks are 305 px high. Now the layout runs before every measurement and the keyboard
  height is re-read after it.
- The lift no longer scrolls the field out of its own scroll area (its top was cut off behind the edge of the
  area): scrolling stops 8 px from the top of the area and the rest of the lift pans the page. The field itself
  is never moved above the top of the screen: on a low screen a large `ExtraSafeGap` gives way first.

## [12.1.0] - 2026-11-24
### Added
- New on-screen keyboard looks next to the classic one: `OnScreenKeyboardStyle.TextVariant` / `DigitVariant`.
  Both default to `Classic`, so an app that sets nothing keeps the keyboard of 12.0.10; changing a setting
  rebuilds an open keyboard at once.
  - Letters, `Phone`: ⇧ and ⌫ at the ends of the third row, a wide space bar, «Done» at the end of the bottom
    row, «Undo changes» in the strip above the keys next to «Hide» (next to «Done» it was hit by mistake).
  - Digits, `Calculator`: 7-8-9 on top, a wide 0 and the decimal separator next to it at the bottom, and a
    column on the right — ⌫, «Undo changes», a «Done» two rows high. At most 620 px wide.
  - Digits, `TwoRows`: two rows of five digits, then ⌫ over the separator, then «Undo changes» over «Done».
    The lowest pad (two key rows), at most 880 px wide.
  - Digits, `Pad`: a 4×4 grid — 1-2-3 on top, ⌫ and the separator in the right column, 0 after 9, the actions
    in a row under the digits.
- The new looks: app-like colours and radii (`Osk.M.*` resources, light and dark), 44–58 px keys by screen
  height, a strip with the field name, its limits and the value before editing («Вес · от 40 до 133 · было 65»)
  and a «Hide» pill; the UI language first; one-shot ⇧ (double tap — Caps Lock); a «?123» layer instead of a
  fixed row of symbols; the full Russian alphabet (х ъ ж э ё were missing).
- Whole-number fields in the new digit looks: the decimal separator key stays in its place dimmed and cannot
  be pressed, so the keys do not jump from field to field (`OnScreenKeyboardStyle.DimSeparatorInIntegerFields`,
  default `true`; `false` leaves its cell empty). In fields that take fractions the key types the separator of
  the current culture.
- `OnScreenKeyboardField.Title` / `Hint` / `CapitalizeWords` attached properties for the text box.
- `OnScreenKeyboardLayouts`, `OnScreenKeyboardKey`, `OnScreenKeyboardGridLayout`: the rows and grids of the new
  looks as plain data, covered by unit tests.

## [12.0.10] - 2026-10-30
### Changed
- «Undo changes» now restores the value the field had before editing began, even if the keyboard was
  hidden and opened again in between: erase everything → «Hide» → tap the field → «Undo changes» brings
  the old value back. The edit session lives while the field keeps focus and ends on «Done», «Undo
  changes», when the focus leaves the field or the field leaves the tree.
- «Hide» keeps the focus on the field (like `Esc`); a tap on it brings the keyboard back.

## [12.0.9] - 2026-10-29
### Added
- Digit pad for numeric fields: a text box whose `TextInputOptions.ContentType` is `Digits` / `Pin`
  gets 7-8-9 / 4-5-6 / 1-2-3 / 0, `Number` also gets the culture decimal separator. The pad is
  centred and at most 840 px wide (full width gave 300 px keys on a 1280 px screen).
- `OnScreenKeyboardLabels` (`Done`, `Hide`, `CancelChanges`): captions of the action keys, Russian or
  English by `CurrentUICulture`, overridable by the app.

### Changed
- The action keys are now three distinct actions in both letter layouts and the digit pad:
  «Done» (sends Enter to the field so forms and `NumericUpDown` accept the value, then closes),
  «Hide» (closes and keeps the text, like `Esc`) and «Undo changes» (restores the text the field had
  when the keyboard opened, then closes). Before there were «Enter» and «Cancel», and «Cancel»
  silently rolled the text back — people used it to get rid of the keyboard and lost their input.

### Fixed
- The keyboard stayed open over the next screen after navigating away while it was open: the field
  was detached from the tree but still counted as visible. It now hides once its field is detached.
- Tapping a text box that already had focus did not bring the keyboard back after it was hidden
  («Hide», `Esc`): the keyboard opened only on `GotFocus`. A tap on the focused field now shows it again.
- Long action captions («Отменить изменения», «Undo changes») were clipped on narrow keys
  (800–1024 px screens): they now wrap to the key width and shrink only if they still do not fit.
  The digit pad stretches up to 840 px instead of sizing itself by its keys.

## [12.0.8] - 2026-10-15
### Added
- The soft cursor can be turned off — for touch-only kiosks where it only gets in the way:
  `SoftCursorOptions.Enabled` (default `true`) for the initial state, env `DRMKIT_SOFT_CURSOR`
  (`0`/`false`/`1`/`true`, takes precedence), and `DrmSoftCursor.IsEnabled` to switch it at
  runtime from any thread. While disabled the cursor stays hidden and mouse movement does not
  bring it back; the layer is still installed, so it can be re-enabled without a restart.

### Fixed
- On-screen keyboard stayed open over the screen when its target text box was hidden (e.g. an
  edit form closed by “Cancel”): focus left without a `LostFocus`. The keyboard now hides once
  the target is no longer effectively visible (checked after each layout pass).
- Tapping the gap between on-screen keyboard keys closed the keyboard: the gaps had no
  background, so the tap fell through to the screen behind and took the focus away. The key
  grid and the overlay border now have a transparent (hit-testable) background.

## [12.0.7] - 2026-07-10
### Added
- Multi-contact touch feedback overlay: a semi-transparent circle per active contact appears on
  `TouchBegin`, follows `TouchUpdate` and fades out (~200 ms, fade + slight scale-up) after
  `TouchEnd`; `TouchCancel` clears indicators immediately. Theme-agnostic (light disc + brighter
  ring), attached to the same TopLevel host panel as the soft cursor, near-zero per-frame
  allocations, and the ~60 Hz animation timer runs only while a fade is in progress.
  - New `DrmTouchOptions`: `ShowTouchFeedback` (default `true`), `TouchFeedbackSizePx` (44),
    `TouchFeedbackOpacity` (0.38), with env overrides `DRMKIT_TOUCH_FEEDBACK`,
    `DRMKIT_TOUCH_FEEDBACK_SIZE`, `DRMKIT_TOUCH_FEEDBACK_OPACITY`.
- Soft cursor hiding while touching: `HideCursorWhileTouching` (default `true`, env
  `DRMKIT_TOUCH_HIDE_CURSOR`) hides the soft cursor while any touch contact is active; it
  reappears on the next real mouse/relative input.
- `SYN_DROPPED` recovery via `EVIOCGMTSLOTS`: after cancelling all contacts, the kernel per-slot
  state (tracking ids + positions) is queried and contacts that are physically still down are
  re-announced as `TouchBegin` at their current positions — held fingers keep working through a
  resync instead of staying dead until re-touch. On ioctl failure the previous cancel-only
  behavior applies.
- `/dev/input` hotplug: an inotify watcher (`IN_CREATE`/`IN_DELETE`/`IN_ATTRIB`, single watcher
  thread) starts a reader for new `event*` nodes (same init path as startup, including axis
  calibration, with open retries over ~1 s for permission races) and stops/cleans up readers of
  removed nodes, cancelling their active contacts. If inotify is unavailable the failure is
  logged once and the startup device set is kept.

### Changed
- All events produced by one evdev `SYN_REPORT` frame are dispatched as a single
  `Dispatcher.UIThread.Post` (in order, Input priority) instead of one post per event; relative
  mouse motion is accumulated per packet and emitted as one move at the frame boundary (flushed
  early before button/wheel events so ordering is preserved). Nothing is throttled or dropped.

### Fixed
- Keyboard scan-code mapping: evdev code 102 (`KEY_HOME`) was mapped to Right Ctrl, and End,
  PageUp, PageDown and Insert were not mapped at all — on a physical keyboard Home/End did not
  work in text boxes. Codes now follow `linux/input-event-codes.h` (Right Ctrl is 97), plus
  keypad Enter/Divide/Multiply, Scroll Lock, Print Screen, Pause and the Windows/Menu keys;
  the physical-key map got the same fix.
- On-screen keyboard keys were see-through on hover/press: the pressed style set `Opacity`
  0.8 and the Fluent theme replaced the key background with its own semi-transparent brush, so
  the screen behind the keyboard showed through the key. Hover/pressed now use opaque
  `Osk.KeyHoverBackground` / `Osk.KeyPressedBackground` (and `Osk.PrimaryKey*` variants) set
  on the template part; the dark-theme keyboard background is opaque as well.
- A reader thread whose device node vanished no longer spins on zero-byte reads or logs periodic
  read errors; it exits cleanly and cancels the device's remaining contacts.

## [12.0.6] - 2026-07-10
### Added
- Evdev multitouch protocol B support in `DrmUnifiedInputBackend`:
  - Per-slot contact tracking (`ABS_MT_SLOT`, `ABS_MT_TRACKING_ID`, `ABS_MT_POSITION_X/Y`),
    buffered per evdev packet and committed on `SYN_REPORT` as `TouchBegin`/`TouchUpdate`/`TouchEnd`
    with stable per-contact ids (kernel tracking ids). MT axes use their own calibration and the
    existing `SwapXY`/`InvertX`/`InvertY` mapping; the uncalibrated-axis drop rule applies per axis.
  - Slot capacity is read from `EVIOCGABS(ABS_MT_SLOT)` (maximum + 1), with a fallback of 10 slots
    (growing on demand) when the ioctl reports nothing and protocol B is detected at runtime.
  - Single-touch emulation events (`ABS_X`/`ABS_Y`/`BTN_TOUCH`) are ignored on devices that report
    MT slots — they duplicate the first contact. Devices without `ABS_MT_SLOT` keep the previous
    single-touch behavior unchanged (tap/swipe/jitter logic included).
  - Tap classification and move-jitter suppression apply only while exactly one contact is active;
    from the moment a second contact begins, updates are delivered raw so Avalonia's pinch/gesture
    recognizers receive unfiltered points. The final position is still flushed before `TouchEnd`.
  - `SYN_DROPPED` resync now cancels **all** active contacts (`TouchCancel` per contact) and resets
    the slot state before re-arming.
  - Only the first (primary) contact drives the shared soft-cursor position; secondary contacts
    never warp it.
- `MultiTouchSlotTracker` unit tests: two-finger sequences, mid-frame slot switching, tracking id
  reuse, single-slot frames, `SYN_DROPPED` cancellation, slot-count fallback and growth, deferred
  begin, lift-frame position flush, primary-contact rules.

## [12.0.5] - 2026-07-09
### Added
- Touch orientation and calibration options in `DrmTouchOptions`:
  - `SwapXY` — swap raw X/Y axes for panels mounted rotated relative to the display.
  - `InvertX` / `InvertY` — invert the final screen coordinate (applied after normalization).
  - `AbsXMin`/`AbsXMax`/`AbsYMin`/`AbsYMax` — explicit raw axis range overrides for panels
    where the `EVIOCGABS` ioctl fails or reports a wrong range.
- Environment variable overrides for all of the above (win over code configuration):
  `DRMKIT_TOUCH_SWAP_XY`, `DRMKIT_TOUCH_INVERT_X`, `DRMKIT_TOUCH_INVERT_Y`,
  `DRMKIT_TOUCH_ABS_X_MIN`, `DRMKIT_TOUCH_ABS_X_MAX`, `DRMKIT_TOUCH_ABS_Y_MIN`, `DRMKIT_TOUCH_ABS_Y_MAX`.
- `Avalonia.DrmKit.Tests` (xunit) covering coordinate mapping, axis calibration precedence,
  environment overrides, and the SYN_DROPPED resync state machine; wired into CI before packing.

### Fixed
- Axis calibration precedence is now: explicit override → kernel `EVIOCGABS` → runtime observation.
  While an axis has no usable range, position updates are dropped with a one-time warning instead of
  emitting raw values as screen coordinates (first touches no longer land at wrong positions).
- `SYN_DROPPED` is now handled: the partial evdev packet and everything up to and including the next
  `SYN_REPORT` are discarded (standard resync), so stale half-frames no longer commit as jumped touches.
  An active touch is cancelled (`TouchCancel`) so a missed lift cannot leave the touch stuck down.
- The frame that carries the touch end now bypasses the move jitter threshold, so `TouchEnd` is
  preceded by an update at the true final position instead of a stale point.
- Touch gesture state moved from shared backend fields into per-device state, so two touch-capable
  devices can no longer corrupt each other's gesture tracking.
- `SYN_MT_REPORT` (and other non-`SYN_REPORT` sync codes) no longer commit frames early.

## [12.0.4] - 2026-06-16
### Changed
- Updated Avalonia packages to 12.0.4.
- Replaced `Avalonia.ReactiveUI` with `ReactiveUI.Avalonia`.
- Removed the unused sample `Avalonia.Diagnostics` package reference.
- Updated sample `TextBox.Watermark` usage to `PlaceholderText`.

### Fixed
- Fixed Avalonia 12 compatibility for ReactiveUI app builder setup.
- Fixed focus clearing for the on-screen keyboard using the Avalonia 12 focus API.

## [1.0.0] - 2026-02-27
### Added
- Official DRM-first input path for physical keyboard text input using XKB-backed `TextInput` flow.
- Runtime debug instrumentation for DRM input (`DRMKIT_DEBUG=1`) including evdev discovery, calibration, and key translation logs.
- Configurable keyboard behavior via `DrmKeyboardOptions`:
  - `UseRoutedControlKeys`
  - `EnableRawControlKeysFallback`
  - `TabAsNavigation`
  - `EnterAsTextFallback`
- On-screen keyboard behavior controls:
  - `KeyboardOverlay.OpenOnProgrammaticFocus`
  - `KeyboardOverlay.OpenOnKeyboardFocus`
  - `KeyboardOverlay.InputGateTimeoutMs`
- Linux runtime setup guidance for non-root use (`video`, `input`, and session/runtime requirements).

### Changed
- Reworked keyboard event pipeline for DRM mode so text is entered via `TextInput` while navigation keys stay routed.
- Improved physical keyboard compatibility in DRM mode (stable typing in focused `TextBox`, including language switch support).
- Updated overlay keyboard focus policy to avoid automatic opening on pure keyboard navigation unless explicitly enabled.
- Refined overlay keyboard lifecycle around focus transitions to reduce conflicts when cycling focus with `Tab`.
- Updated sample behavior and defaults documentation to match current input model.

### Fixed
- Fixed soft keyboard startup state where overlay could appear too early.
- Fixed layout conflict where target `TextBox` could be hidden by the on-screen keyboard.
- Fixed logical tree host/overlay attach instability that caused runtime exceptions on focus.
- Fixed DRM touch/pointer coordinate handling inconsistencies.
- Fixed cancel/rollback semantics so rollback happens only on explicit overlay Cancel action.
- Fixed multiple regressions where keyboard and overlay interactions could clear or restore text unexpectedly.

## [0.1.0] - 2025-11-06
### Added
- Initial public release: DRM startup, evdev keyboard/mouse, on-screen keyboard, and soft cursor.
