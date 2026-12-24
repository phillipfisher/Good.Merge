# Game design baseline

Good Merge is an original, free, family-friendly casual merge puzzle and decorating game in the Good Games portfolio. It is offline-first, without ads, purchases, energy meters, artificial waiting, login obligations or fear of missing out. The goal is to challenge planning, not patience or wallets.

## Core loop

1. Open an unlocked zone; start with a populated merge board and undeveloped world. Switch freely between board and world.
2. Tap a permanent movable generator to spawn one weighted random item in a free cell. Generators have unlimited use and no currency cost, cooldown or energy. A full board blocks generation without cost.
3. Drag an item onto another (tap-select + tap alternative for accessibility); move into empty cells or merge permitted pairs. Standard recipes deterministically upgrade, branching recipes select weighted outcomes, and combination recipes combine distinct compatible items. Invalid merges leave state unchanged.
4. Fill construction requirements with obtainable items, consuming them atomically on delivery. Complete a project by building any one permitted decoration; unlock the next projects, generators and other rewards. Canceling orders never consumes items.
5. Decorate the world. Major structures occupy fixed slots, smaller objects use free-placement areas. Own a permanent style once and switch among owned styles freely; per-instance decorations are built separately and can be stored or moved. A renovation keeps the old structure until the new one is completed; removing a decoration does not refund items or erase achievement history. Build alternative designs without clearing the zone. Save and restore layouts subject to currently owned inventory.
6. Complete the main project graph to unlock new zones; completed zones stay playable indefinitely. Return for alternative styles, item/recipe discovery, optional repeatable orders and permanent mastery challenges. Optional orders can be skipped without penalty. Points are a lifetime statistic, not a premium currency.

## Board safety and fairness

Generators cannot be recycled. Every reachable board must have a recovery path: movable items can be recycled (confirmation for destructive actions, especially high tier) and optional storage frees board space. No permanent game-over in the core zone mode. Blocked cells and extra storage can be unlocked. Branching recipes may guarantee a selected required outcome after N misses; only valid outcomes count, counters persist, no paid rerolls. The player selects one active project/order and a relevant target. Audio/haptics can be disabled; avoid interrupting external audio. Automatic local persistence after committed actions, lifecycle checkpoints and atomic saves.

## Themes

A zone is independently playable with its built-in Original theme. Optional zone themes (Christmas, autumn, night, etc.) and global themes (UI/audio) alter presentation only. Switch or delete any installed theme without changing gameplay/save state; missing overrides fall back to base. Themes remain available year-round; never auto-download by default. Seasonal *new gameplay* belongs in a compatible zone content update, not a theme.

## Garden reference design brief (not production content)

The first production zone will be Garden, to be authored and tested later in Good.Merge.Content. Proposed 6×6 board, one seed generator, two seeds and a seedling at start; supply crate unlocked after flower bed, vegetable basket after paths; generators each yield tier 1/2 at 80/20. Six stages: flower beds, paths, vegetable patch, greenhouse (6 storage slots), fountain, pavilion. Each offers three styles (18 in total); eight optional movable decoration types. Main completion unlocks next zone (Farm proposed), not a reset. Flower and vegetable branching at second-tier merges (45/35/20), two identical branch items become bunch/basket, two bunches/baskets become display/crate. Materials: supply bundle → material → panel → frame → kit. Combinations: panel + any flower bunch → flower box; panel + produce basket → produce stand; frame + flower bunch → trellis. 30 item types and three generators planned. Initial aesthetic is layered 2D isometric. Goal of 45–90 minutes for main progression is a playtest hypothesis, not an enforced timer. Balance and final exact zone content are deliberately not finalized here.
