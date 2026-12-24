# Implementation plan

The target is the app described by [GAME-DESIGN](GAME-DESIGN.md) and [design/](design/README.md). [PROGRESS](PROGRESS.md) records the state of each phase.

## Structure

| Project | Responsibility | May depend on |
| --- | --- | --- |
| `Good.Merge.Engine` | Definitions, rules, validation of content and state. Pure C#, injected randomness. | nothing |
| `Good.Merge.Content` | Packages, schemas, saves, catalog, the store of installed content. | Engine |
| `Good.Merge.Client` | One player's session: progress files, settings, view state, downloads, sound synthesis. No UI. | Engine, Content |
| `Good.Merge.Rendering` | Board and world drawing, camera, picking. SkiaSharp only. | Engine |
| `Good.Merge.App` | .NET MAUI screens, platform code, Good.Frame host. | all, Good.Frame |
| `Good.Merge.Cli` | `goodmerge` validate, pack and simulate, for authors. | Content |

Rules every phase follows:

- The engine never names a zone's content. Its rule tests use the synthetic fixture zone.
- An action returns a new state or a failure. It is written to disk before the interface shows it.
- Schemas in `schemas/` are the contract: the app evaluates the same files it documents.
- Players, PINs, limits and avatar frames belong to Good.Family and Good.Frame.

## Phases

1. **Foundation:** solution, conventions, format version 2, fixtures.
2. **Content:** packages, validation, install store, author CLI.
3. **Engine:** merge, generators, orders, projects, decorations, layouts, challenges; automated playthroughs.
4. **Persistence:** crash-safe progress, settings, import, export, reset.
5. **Good.Frame:** players, session save and close, badge, time notices.
6. **Menus:** home, zones, settings and their subpages.
7. **Board:** drawing, drag, tap to merge, keyboard, item and generator panels, sheets.
8. **World:** isometric drawing, camera, picking.
9. **Construction:** styles, deliveries, renovation, celebrations.
10. **Decoration:** placing, moving, storing, building, layouts.
11. **Themes and downloads:** catalog, installs, live preview.
12. **Tutorial and accessibility.**
13. **Adaptive layouts:** phone, tablet and desktop, split view.
14. **Release preparation:** performance, CI, notices, native checks.

Each phase ends with its tests passing. Phases with screens also need the app to run and a comparison with the design images.
