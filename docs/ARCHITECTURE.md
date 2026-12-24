# Architecture and ownership

## Three independent layers

- `.goodmerge`: immutable self-contained gameplay zone and complete base assets.
- `.goodmergetheme`: optional presentation overrides; cannot define gameplay.
- `.goodmergesave`: portable progress for one zone; no required theme or asset file.

A generic C# engine interprets declarative zone data. Cross-platform mobile (iOS/Android) and desktop are targets. .NET MAUI is the proposed application shell; the rendering/UI framework choice is not a file-format dependency and must be evaluated during implementation. Render a layered 2D isometric scene; no full 3D or scripts required. Keep pure domain rules independent of UI, persistence, rendering, content download and device APIs so they can be tested headlessly.

Good.Merge owns all specifications, schemas, minimal examples and future packager/validator/engine. Good.Merge.Content owns actual zone and theme sources, original artwork, content-specific design notes, catalog and published archives. Content production pins a Good.Merge release or immutable commit of the schemas/validator; it does not own divergent schemas. No production Garden files or game code in this phase.

## Runtime responsibilities

Content loader validates ZIP and JSON, references and compatibility before atomic install. Rule engine evaluates deterministic match/weighted recipes, generation, orders, rewards and achievements. Board state and world state use stable content IDs. Renderer resolves logical assets against selected scope theme then base. Save service maintains atomic local checkpoints and portable import/export. Catalog service discovers available packages and manually/optionally downloads them, validates checksums and avoids automatic theme downloads. Content can be played offline once installed; deleting a zone package may retain its save, with play resuming after reinstall. Manage storage separately from progress, explicit confirmation for deleting saves.

## Implementation sequence

1. Establish and review the v1 protocol (this baseline).
2. Author the Garden source and its first theme in Good.Merge.Content under pinned specs; validate and review all actual art and gameplay reachability.
3. Implement packager/validator and pure C# engine; test rules against reference fixtures and Garden. Then render board/world, input, persistence, catalog and accessibility. Verify mobile/desktop performance and playtest first zone before scaling content.
