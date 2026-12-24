# Common package protocol v1

Normative terms MUST/MUST NOT/SHOULD designate requirements. The schemas under `schemas/v1` define JSON shapes; this document and each format document define semantic checks not expressible in JSON Schema. v1 is a pre-engine baseline, not a released compatibility guarantee until the first validated production release. All formats use ZIP with manifest.json at archive root; UTF-8 JSON without BOM, duplicate keys, NaN or Infinity; case-sensitive filenames and identifiers. ZIP entries use relative slash-separated paths, no leading slash, drive, backslash, dot/dot-dot segments, empty segments, symlinks, encrypted entries, case-fold collisions, or archive nesting. Only stored or deflated files; directory entries are optional. Reject unsupported compression, malformed data and extra entries. No external references, executables, scripts, URLs to assets, or dependencies on other packages in zone payloads. Catalog URLs are a separate exception. ZIP timestamps/order are not semantic.

## Identity/version

Zone and pack identifiers are UUIDs, lower-case canonical textual form; internal IDs are stable lowercase ASCII names (`flower.rose`). IDs are scoped by kind and zone; do not recycle retired IDs. `formatVersion` integer governs wire structure, `contentVersion` is three nonnegative dotted components (no prerelease/build in v1), `minimumEngineVersion` separate. Compare components numerically. Save version is independent of content version. No silently interpreting unknown required features; unknown JSON properties are rejected by v1 schemas. Additive data updates retain IDs, asset contract, prior unlocks and project/reward semantics. Content revisions incompatible with existing saved references are rejected in v1 rather than attempting unimplemented migration. Format-breaking changes require a new schema version.

## Archive integrity and security

Manifest `files` maps every non-manifest payload path to lowercase SHA-256 of its exact uncompressed bytes. No self hash; no unlisted files. Verify all hashes, sizes and schema before use. Optional future publisher authentication is separate; v1 catalog trust uses HTTPS to configured publisher origin and SHA-256 of whole archive. Hashes do not prove identity on their own. No signature format is promised in v1. Read untrusted ZIP with bounded streaming; proposed v1 caps: 4096 payload files, 128 MiB compressed, 256 MiB total uncompressed, 32 MiB per entry, 4 MiB per JSON, 4096×4096 pixels per PNG, 64 MiB decoded image; reject path traversal, duplicate names and zip bombs before extraction. Install into staging, atomic commit only after validation; preserve old package/save on failure. No arbitrary code in packages.

## Assets and locale

PNG (RGBA or RGB) is the required raster format. Optional audio is Ogg Vorbis or WAV PCM; no music required. All zone assets local. JSON keys refer to logical asset IDs, not file paths except the asset registry. A base asset record includes `kind`, path, and for image its logical width/height and anchor normalized to [0,1]. Replacement images inherit base logical dimensions/anchor and visual footprint; pixels may vary but same aspect ratio. Audio overrides retain kind. Unsupported image/audio decode is import error for base assets; invalid theme installation leaves previous selection. All text keys resolve in default locale; other locales may be partial and fall back. Locale files use BCP47-style tags but v1 syntax is restricted by schema. Default English en-US initially; no localized text required in gameplay IDs.

## Format version 2

Version 2 is additive ([schemas/v2](../../schemas/v2/README.md)). A reader accepts every version up to its own and asks for an app update when a package is newer. A version 1 document that contains a version 2 field is invalid, because older readers would reject it too; to use the field, raise `formatVersion`. Publishing version 2 content therefore needs an app that supports it, but published version 1 packages stay valid forever.

"Same aspect ratio" for images allows for both sizes having been rounded to whole units: `|w·lh − h·lw| ≤ max(w + lw, h + lh)`.
