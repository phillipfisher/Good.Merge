# .goodmergesave portable progress v1

ZIP with manifest.json (type save, formatVersion, zoneId, contentVersion, exportedAt UTC, hashes) and progress.json. This is a single-zone export, not a requirement on the live database format. Base content must be available and compatible before restore. Saves contain stable IDs/state only, never image paths, theme requirements, package scripts, personal account information or asset bytes. Theme preference is deliberately outside save. No online account required. A backup of all zones and settings is a separate format, [.goodmergebackup](GOODMERGEBACKUP.md). Sync is not in v1.

Progress records board dimensions/blocked cells/placements, storage capacity/items, pending rewards/generators, unlocked generators/recipes/projects/decorations, completed project/challenge/order history, active order and construction, selected random target/counters, discovered items/recipes, all owned permanent styles and per-instance decoration IDs, current world placement/fixed-slot style mappings, saved layouts, lifetime statistics, and idempotent reward claim event IDs. Unique instance IDs are UUIDs, same instance cannot exist simultaneously in storage and board/world/inventory. Inventory for movable decorations is ownership minus placed instances. Named saved layouts are snapshots not additional ownership. Validate bounds, references, compatibility, distinct instances, no impossible counts, and reward/claim coherence before restore. Loading an older content-version save into newer compatible zone may add new content without loss or reset; do not load an incompatible or newer save into older content. Preserve previous save until user confirms replacement and staged import succeeds. Writes are atomic after successful actions; no partial consumption or claims. Duplicate saves are not merged; optional conflict UI later. File hashes detect corruption, not malicious editing. Local progress is trusted as player-owned, not an anti-cheat mechanism.

Statistics keys use the exact counter names in the challenges schema; filtered statistics use `statistic:content-id` (e.g. `mergesCompleted:recipe.sprout`). Counters are nonnegative. An unrecorded counter is zero. Claim identity is a stable string per source event and reward definition (e.g. `project:project.one:reward.storage` or `order:<instance-uuid>:reward.points`); pending rewards include the reward ID, action index, event ID and remaining quantity to resume without issuing the completed actions again. Reward claims and pending records commit in the same save transaction; a claimed event is never reissued. IDs are retained across content upgrades.

## Format version 2

`progress.json` additionally requires `constructionContributions`, a list of `{decorationId, itemId | tag, delivered}`:

- One entry per permanent style and requirement selector that has received at least one item. `delivered` is at least 1 and at most the required quantity.
- Only styles that are not owned have entries; completing a style removes them. A style whose list is complete is owned, so a save where every requirement is covered but the style is not owned is invalid.
- Credits belong to their style. Switching the active style neither moves nor refunds them.

A placed decoration may have `mirrorX: true`, in the world and in saved layouts, only when its definition has `allowMirror`.

Migration from version 1: contributions become an empty list and every pose is unmirrored. Nothing else changes, so owned styles, claims and counters are preserved. A version 1 save cannot contain either field. The app always exports version 2.
