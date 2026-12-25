# Reference fixtures (not production content)

`minimal-zone` is a tiny synthetic fixture, not Garden or player-facing art. It exercises deterministic, branching and different-item recipes, styles, repeatable orders, rewards and placement. Solid one-pixel PNG files are technical placeholders only. `minimal-theme` overrides exactly the background; all other IDs fall back. `save` captures initial board and world state without theme selection. `catalog` uses deliberately non-resolving example.invalid URLs; hash/size values refer to scratch test ZIPs created using sorted entries, ZIP_STORED and fixed default ZIP timestamps. Each folder except catalog represents the root of an archive, without a wrapper directory. No production archive published.

Validation at baseline: JSON Schema draft 2020-12 metaschema checks; all fixture JSON documents validate; manifest SHA-256 matches payload; tested rejecting extra gameplay fields in theme, 3-input recipe, generator energy costs, and traversal path; ZIP archive integrity verified. Cross-file/engine semantics are documented and manually reviewed, not a substitute for a dedicated validator or runtime tests. The production Garden zone and actual art are the next phase.

## Backup

`backup` is a player backup with the progress of `save` and a few settings.

## Version 2

`v2/minimal-zone` is version 1.1.0 of the same zone: `decor.move` may be mirrored and `decor.three` is a style with two requirements. It is a compatible update of `minimal-zone`. `v2/save` belongs to it and holds a partial delivery and a mirrored decoration. `v2/catalog` adds a description and a preview.

The fixtures are stored byte for byte (`.gitattributes`), because their manifests contain hashes. They are now checked by `tests/Good.Merge.Content.Tests`.
