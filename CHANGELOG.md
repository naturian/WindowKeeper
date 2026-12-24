# Changelog

All notable changes to WindowKeeper are listed here. Versions follow this
scheme:

- **Patch** (2.5.x): fixes only; going back to the previous version is safe.
- **Minor** (2.x.0): new features, or a changed storage format that is
  converted automatically.
- **Major** (x.0.0): settings or data need manual work after the update.

Versions before 2.5.0 are described on the
[releases page](https://github.com/naturian/WindowKeeper/releases).

## 2.5.0 (unreleased)

### Before updating

Saved positions are converted to a new profile format on the first start.
Version 2.4.3 and earlier cannot find the converted profiles. Keep a copy of
`%APPDATA%\WindowKeeper\positions.json` if you may want to go back.

### Changed

- Monitor profiles are identified by resolution, layout and DPI scaling only.
  Display names and the taskbar no longer matter. Existing profiles for the
  same setup are merged; the most recently used position wins.
- Windows that were already open when WindowKeeper starts keep their saved
  position until they are moved.

### Fixed

- Reconnecting a monitor could create a new, empty profile, so saved positions
  appeared to be lost.
- Positions assigned by Windows during a display change overwrote the saved
  ones.
- Display, lock and standby events were handled on a separate thread and could
  collide with normal tracking and saving.
- Windows that opened maximized or minimized were never tracked.
- Saving failed when another program briefly locked the file. It is now
  retried, and the backup is kept and used if the main file is missing.
- A locked data file was treated as corrupt.
- Windows could be hidden and shown in an endless loop, for example with the
  taskbar at the top or left.
- An offset additional window could replace the saved main position after a
  restart or after saving the settings.
- "Hide titles" and "Share position" left previously stored window titles on
  disk.
- `--uninstall` left the program files behind when started from the
  installation directory.
- Window titles containing `|` were not matched correctly.
- Double-clicking the tray icon could open a second settings dialog.
- Positions were not written to disk after saving the settings while the
  current profile was empty.
- Windows opened while automatic positioning was disabled were not tracked
  after it was enabled again.
- The language selection was cut off in the settings dialog.
- Leftover temporary files are removed at startup.
