# .goodmergebackup player backup v1

One file with everything Good Merge stores about one player: the progress in every zone and the preferences. It is separate from [.goodmergesave](GOODMERGESAVE.md), which holds a single zone. The [common package protocol](COMMON.md) applies, including names, limits, hashes and strict JSON.

| | |
| --- | --- |
| Extension | `.goodmergebackup` |
| MIME type | `application/vnd.goodmerge.backup+zip` |
| Apple type identifier | `com.phillipfisher.goodmerge.backup` |
| Suggested name | `Good Merge <yyyy-MM-dd>.goodmergebackup` |

## Contents

```
manifest.json
settings.json            optional
zones/<zone id>.json     one per zone with progress
```

A backup has no player name, picture, PIN, family rule, device information, downloaded content or images. It is not encrypted. Hashes detect damage, not deliberate changes.

### manifest.json

Schema: [backup/manifest](../../schemas/v1/backup/manifest.schema.json).

| Field | Meaning |
| --- | --- |
| `type` | `backup`. Readers identify a backup by this, not by the file name. |
| `formatVersion` | 1. It is counted separately from zones and saves. A higher number means the app must be updated. |
| `createdAt` | UTC time in whole seconds, such as `2026-12-24T21:45:00Z` |
| `appVersion` | App version that made the file; information only |
| `tutorial` | Next tutorial tip: `Generate`, `Merge`, `Deliver` or `Done` |
| `lastZoneId` | Zone the player used last; optional, and one of `zones` |
| `zones` | One entry per zone file |
| `files` | SHA-256 of every other file |

Each entry in `zones`:

| Field | Meaning |
| --- | --- |
| `zoneId`, `contentVersion` | Zone and the content version that the progress belongs to |
| `progressVersion` | Save format version of the zone file |
| `completed`, `total` | Completed and all completion projects. Used only while the zone is not installed; otherwise the app counts again. |
| `savedAt` | UTC time of the last save |

`zones` and the files under `zones/` must match exactly, and a zone may be listed only once.

### zones/&lt;zone id&gt;.json

The same document as `progress.json` in a [.goodmergesave](GOODMERGESAVE.md) of version `progressVersion`, with the same schema and rules. The app writes the newest version and reads all older ones.

### settings.json

Schema: [backup/settings](../../schemas/v1/backup/settings.schema.json). The player's preferences: gameplay, sound, appearance, accessibility, language and the theme of each zone (`zoneThemes`, as `zone=theme` pairs separated by `;`).

- A missing `language` means the language of the system. Any other missing preference keeps its current value.
- Unknown preferences are ignored, so a newer app's preference never blocks restoring progress. A known preference with an invalid value makes the file invalid.
- A theme that is not installed shows the original art until it is downloaded.

Device settings such as the storage limit and cellular downloads belong to all players and are not included. Neither are the camera position and selection.

## Making a backup

The app saves pending progress first. Progress that is damaged on the device cannot be included; the app names those zones and backs up the rest.

## Restoring

1. The whole file is checked before anything changes. A damaged file is rejected as a whole.
2. Every zone is compared with the device:

| Case | Result |
| --- | --- |
| No progress on the device | Restored |
| The same progress | Nothing to do |
| The backup has at least as many completed projects | Restored, unless the player turns it off |
| The device has more completed projects | Kept, unless the player turns it on |
| The zone is not installed | Can be restored; playable after the download |
| The progress needs a newer version of the zone | Cannot be restored until the zone is updated |
| The progress does not fit the installed zone | Cannot be restored |

3. The player can also leave out the settings. Replacing existing progress needs a confirmation.
4. The chosen zones replace the progress of the **active player**, whoever made the backup. A zone is replaced as a whole; two states of one zone are never mixed. Zones that are not in the backup stay.
5. All chosen zones change together or not at all, even if the app is stopped halfway: the new progress is prepared in a copy of the folder, which then takes its place. Settings follow after that.
6. The tutorial never goes back to an earlier tip.

[examples/backup](../../examples/backup) is a complete unpacked example. `goodmerge validate <file>` checks a backup.
