# Version 2 schemas

Version 2 adds three optional capabilities to version 1 and changes nothing else. A folder here lists only the documents that differ; every other document of a version 2 package uses its version 1 schema.

| Document | Added |
| --- | --- |
| `zone/manifest` | `formatVersion` 2 |
| `zone/decorations` | optional `allowMirror` on free-placement decorations |
| `save/manifest` | `formatVersion` 2 |
| `save/progress` | required `constructionContributions`; optional `mirrorX` on placed decorations, also inside saved layouts |
| `catalog/catalog` | `formatVersion` 2; optional `description` and `preview` per entry |

Themes stay on version 1. The app reads versions 1 and 2 and writes version 2 saves. See [the format documents](../../docs/formats/COMMON.md) for the meaning of each field and the migration rules.
