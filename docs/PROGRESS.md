# Progress

Read this first when continuing the work. The plan is in [IMPLEMENTATION-PLAN](IMPLEMENTATION-PLAN.md), the commands in [BUILD](BUILD.md), and what the owner must decide before a release in [RELEASE](RELEASE.md).

| Phase | State | Checked by |
| --- | --- | --- |
| 1 Foundation | done | CI on every push |
| 2 Content | done | 51 tests |
| 3 Engine | done | 63 tests, 200 simulated playthroughs |
| 4 Persistence | done | client tests; export, import, a rejected broken file and reset on Android |
| 5 Good.Frame | done | picker, switching and saving with the local player; not yet with a real Good Family |
| 6 Menus | done | every page opened on Android and Windows |
| 7 Board | done | played on Android |
| 8 World | done | played on Android, 17 rendering tests |
| 9 Construction | done | last project delivered, both celebrations, renovation |
| 10 Decoration | done | placing, moving, saved layouts |
| 11 Themes and downloads | done | live download, offline error, removal, preview, use |
| 12 Tutorial and accessibility | done | dark, high contrast, largest text; TalkBack names every cell. A full playthrough with a screen reader is open |
| 13 Adaptive layouts | done | 320 x 569, 360 x 640, 411 x 914, landscape and a 1280 x 800 tablet |
| 14 Release preparation | in the owner's hands | see [RELEASE](RELEASE.md) |

## Verified on 24 December 2026

- Tests: engine 63, client 35, content 51, rendering 17; all passed locally, on Linux and on Windows.
- CI builds: Android release, Windows release, iOS simulator.
- Android 17 emulator: the debug and the trimmed release build. The release starts in 1.4 seconds.
- World drawing for a 984 x 1740 picture: 22.5 ms before and 3.7 ms after the sampling change; zoomed in 55.6 and 11.3 ms. On the emulator a panning frame went from 133 to 48 ms, where Android's own settings app needs 34 ms.
- Player backup on the Android emulator: export, reset everything, restore, restore over existing progress, share sheet, a broken file.
- Windows: started, resized between the split and the single view, and every page opened through UI Automation.

## Not verified

- **How Windows looks.** The computer was locked, so there are no pictures, only the control tree. Mouse, wheel and keyboard were not tried by hand.
- **iOS**: the owner opened 1.0.0 (2.1) from TestFlight on an iPhone; About and Save Data & Backups displayed correctly. 1.0.0 (3.1) with player backups was accepted by App Store Connect on 24 December 2026. Backups on iOS and a full playthrough on a device are open.
- **Real devices**, sound and haptics.
- **Good Family** with several players, PINs and time limits.
- Once, during automated clicking on Windows, the app went back to the player picker without a reason. 36 more steps did not repeat it. Progress is saved on every switch.

## Decisions worth knowing

- The owner approved the app icon on 24 December 2026.
- "Restore Backup" replaces whole zones and suggests keeping those where the device is further. See [GOODMERGEBACKUP](formats/GOODMERGEBACKUP.md).
- "Explore Good Games" and "Good Family" in About open the Good Games website, not the repositories.
- Decorating: tap a decoration in the drawer, then drag or tap its preview in the world, and confirm. Dragging directly out of the drawer is not supported, because the drawer scrolls.
- Flip is hidden and the app brings its own catalog pictures, because the published Garden and Christmas use format version 1.
- On phones shorter than 740 units a tutorial tip takes the place of the item panel, so that the board stays usable.
- "Rate" is missing in About until there is a store page.
- Reopening the world restores the last camera position of that zone.
- Download progress is shown at most a few times a second. Rebuilding the page for every received block once froze the app.
- Images use mipmaps only when they shrink to less than half. They cost six times as much on the processor.
- A screen reader can start while the board is open, so the page checks every two seconds.

## Next

1. The owner's decisions in [RELEASE](RELEASE.md).
2. Mac Catalyst builds of Good.Frame and Good.Family.Client, then the macOS app.
3. A test with a real Good Family on Android, iOS and Windows.
4. New zones and themes, which need the owner's direction. They need no app changes.
