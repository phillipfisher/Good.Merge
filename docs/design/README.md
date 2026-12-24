# Good Merge — screen design library

**Implementation reference for Claude Code** · pre-engine · December 2026

This is the approved direction for the Good Merge UI, expressed as high-fidelity static screen and state references. The actual Garden and Christmas Garden artwork is used throughout. Build the experience in C# with .NET MAUI for the shell, adaptive UI and native services, and SkiaSharp for board/world rendering. Do not ship the mockup HTML as the app or hardcode the example player, content IDs, quantities or styles.

| Main menu | Merge board | World | Decorate |
| --- | --- | --- | --- |
| [![Main menu](mockups/01-home.jpg)](mockups/01-home.jpg) | [![Merge board](mockups/17-merge-board.jpg)](mockups/17-merge-board.jpg) | [![World](mockups/26-world.jpg)](mockups/26-world.jpg) | [![Decoration inventory](mockups/37-decorate-inventory.jpg)](mockups/37-decorate-inventory.jpg) |

## Start here

- [Complete screen catalog](SCREEN-CATALOG.md) — each image, its entry point, state and expected behavior.
- [Visual system](DESIGN-SYSTEM.md) — tokens, controls, accessible states and art guidelines.
- [Navigation and profile boundaries](NAVIGATION.md) — complete flow, resume, modals and Good.Frame / Good.Family integration.
- [Gameplay, construction and decorating](GAMEPLAY.md) — detailed interactions, recovery and transaction rules.
- [Settings and companion integration](SETTINGS.md) — defaults, data ownership, native sheets and subpages.
- [Adaptive layouts](RESPONSIVE-LAYOUTS.md) — compact phone, portrait, tablet, desktop, light/dark and text sizing.
- [Contract gaps](CONTRACT-GAPS.md) — explicit follow-up schema/engine work needed for approved interaction changes. Do not silently change v1.
- [Implementation checklist](IMPLEMENTATION-CHECKLIST.md) — acceptance criteria for Claude.
- [Asset provenance](ASSET-PROVENANCE.md) and [reproducible mockup source](source/README.md).
- [Machine-readable index](screen-index.json) and [render verification](render-check.json).

The shared [Good Games](https://github.com/phillipfisher/Good.Games) repository remains the authority on portfolio branding, and [Good.Frame](https://github.com/phillipfisher/Good.Frame) on shared profile/session UI and family enforcement. [Good.Family](https://github.com/phillipfisher/Good.Family) is the separate companion app for managing family profiles. Good Merge must never implement a second profile editor.

The existing [game design](../GAME-DESIGN.md), [architecture](../ARCHITECTURE.md), format specifications and schemas remain the normative data contracts. The screenshots express interaction intent; an explicitly documented contract gap must be resolved with a versioned change and tests before implementing that feature. Screenshots are illustrative fixture states, not a playable prototype or proof of correct engine behavior. The render check is a web-layout check, not native-device acceptance.
