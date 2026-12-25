# Architecture and ownership

## Three independent layers

- `.goodmerge`: immutable self-contained gameplay zone and complete base assets.
- `.goodmergetheme`: optional presentation overrides; cannot define gameplay.
- `.goodmergesave`: portable progress for one zone; no required theme or asset file.
- `.goodmergebackup`: all progress and settings of one player.

A generic C# engine interprets declarative zone data. Cross-platform mobile (iOS/Android) and desktop are targets. The app is a .NET MAUI shell with SkiaSharp scenes; neither is a file-format dependency. [IMPLEMENTATION-PLAN](IMPLEMENTATION-PLAN.md#structure) lists the projects and their dependencies. Render a layered 2D isometric scene; no full 3D or scripts required. Keep pure domain rules independent of UI, persistence, rendering, content download and device APIs so they can be tested headlessly.

Good.Merge owns all specifications, schemas, minimal examples and the packager, validator, engine and app. Good.Merge.Content owns actual zone and theme sources, original artwork, content-specific design notes, catalog and published archives. Content production pins a Good.Merge release or immutable commit of the schemas/validator; it does not own divergent schemas.

## Runtime responsibilities

Content loader validates ZIP and JSON, references and compatibility before atomic install. Rule engine evaluates deterministic match/weighted recipes, generation, orders, rewards and achievements. Board state and world state use stable content IDs. Renderer resolves logical assets against selected scope theme then base. Save service maintains atomic local checkpoints and portable import/export. Catalog service discovers available packages and manually/optionally downloads them, validates checksums and avoids automatic theme downloads. Content can be played offline once installed; deleting a zone package may retain its save, with play resuming after reinstall. Manage storage separately from progress, explicit confirmation for deleting saves.

## Implementation sequence

Done; [PROGRESS](PROGRESS.md) has the state of each part.

1. Establish and review the v1 protocol (this baseline).
2. Author the Garden source and its first theme in Good.Merge.Content under pinned specs; validate and review all actual art and gameplay reachability.
3. Implement packager/validator and pure C# engine; test rules against reference fixtures and Garden. Then render board/world, input, persistence, catalog and accessibility. Verify mobile/desktop performance and playtest first zone before scaling content.
