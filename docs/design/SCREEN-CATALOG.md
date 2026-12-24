# Complete screen catalog

80 high-fidelity screen and modal/state images. Click a screen name for the full-resolution reference. Dimensions are logical viewport units (images at 2×). The sample data is illustrative, not runtime state. For interactions, see the other design guides.

## Main (3)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [01 · Living main menu](mockups/01-home.jpg) | Shell → eligible active player | Render actual last zone and selected theme. Continue restores last view; profile badge delegates to Good.Frame. | 390×844 |
| [02 · First launch home](mockups/02-home-first.jpg) | No zone started | Bundled Garden available, Start Playing opens real tutorial; no profile creation UI. | 390×844 |
| [03 · Living menu · Christmas](mockups/03-home-christmas.jpg) | After theme activation | Render same placed objects in selected Christmas presentation. | 390×844 |

## Family shell (5)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [04 · Profile picker (host skin)](mockups/04-profile-picker.jpg) | Main menu badge / shell startup | Good.Frame owns this UI and eligibility; sample names/initials only, use real avatar or photo. | 390×844 |
| [05 · Profile PIN (host skin)](mockups/05-profile-pin.jpg) | Good.Frame picker → protected profile | Masked entry delegated to Good.Frame; shown PIN length is illustrative, not fixed. No local management. | 390×844 |
| [06 · Family restriction (host skin)](mockups/06-family-restricted.jpg) | Shell → time exhausted | Save and close session, use Good.Frame restriction and extension flow. No bypass. | 390×844 |
| [79 · Earned avatar frame (host skin)](mockups/79-family-frame-award.jpg) | Game achievement with configured frame reward | Only if a configured frame award exists. Use Good.Frame registry and presentation, never award an avatar or auto-equip; sample ring placeholder. | 390×844 |
| [80 · Family store unavailable (host skin)](mockups/80-family-unavailable.jpg) | Shell → store error | Retry or open Good Family; never treat corruption/incompatible store as empty or bypass PIN. | 390×844 |

## Zones & themes (10)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [07 · Zone library](mockups/07-zones.jpg) | Home → Explore Zones | All catalog entries in progression order; filters do not change eligibility. Current catalog has Garden only. | 390×844 |
| [08 · Zone download state](mockups/08-zone-download.jpg) | Explore Zones → not installed | Download unlocked zone explicitly; preserve local save if previously played. Actual Garden size shown. | 390×844 |
| [09 · Zone download progress](mockups/09-zone-downloading.jpg) | Explore Zones → downloading | Cancellable, verified atomic install; percent from real byte count. | 390×844 |
| [10 · Locked zone card](mockups/10-zone-locked.jpg) | Library → future locked entry | Illustrative locked state only; no fictional zone offered in current catalog. | 390×844 |
| [11 · Completed zone](mockups/11-zone-completed.jpg) | Library → completed filter | Revisit indefinitely, remaining styles and mastery remain available. | 390×844 |
| [12 · Download failed](mockups/12-zone-download-error.jpg) | Download → error | Keep installed content and saves; retry or cancel, no forced network. | 390×844 |
| [13 · Empty filter](mockups/13-zones-empty.jpg) | Zone library → completed, no matches | Clear filter; not an error or paywall. | 390×844 |
| [14 · Zone theme library](mockups/14-themes.jpg) | Home or World → Themes | Static package previews before download. Download never auto-applies; original included. | 390×844 |
| [15 · Global theme library](mockups/15-global-themes.jpg) | Themes → Global themes | Original only in current catalog; show actual eligible global packs when published. | 390×844 |
| [16 · Live theme preview](mockups/16-theme-live-preview.jpg) | Installed theme → Preview | Show player world with temporary theme; leave save untouched until Apply. Cancel restores previous presentation. | 390×844 |

## Gameplay (11)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [17 · Merge board](mockups/17-merge-board.jpg) | Continue / Merge tab | Full board visible. Selected item actions below. Projects, collection, storage are modals. No pan/zoom. | 390×844 |
| [18 · Selected generator](mockups/18-merge-generator.jpg) | Tap permanent generator | Unlimited output, no currency, no cooldown. Generate into first free cell; never recycle/store generator. | 390×844 |
| [19 · Generator outputs](mockups/19-generator-outputs.jpg) | Generator panel → Outputs | Show exact weighted odds from content (80/20), no speculative tiers. | 390×844 |
| [20 · Full board recovery](mockups/20-board-full.jpg) | Generate with no free cell | Inform no space; no RNG advancement/cost. Merge, store if available, or recycle. | 390×844 |
| [21 · Item details and recipe](mockups/21-item-detail.jpg) | Item panel → Details | Show discovered seedling and immediate outcomes; base probability and contextual guarantee if relevant. | 390×844 |
| [22 · Recycle confirmation](mockups/22-recycle-confirm.jpg) | Selected item → Recycle | Confirm exact item, no refund implied; irreversible board item removal only. | 390×844 |
| [23 · Storage modal](mockups/23-storage.jpg) | Merge → Storage | Six spaces unlocked by greenhouse; retrieve into free board cell; full board blocks safely. | 390×844 |
| [24 · Storage locked](mockups/24-storage-locked.jpg) | Before first greenhouse completion | Show unlock requirement, no purchases; do not deposit. | 390×844 |
| [25 · Item collection](mockups/25-collection.jpg) | Merge → Collection | Discovered items and immediate outcome previews; more distant items unknown. | 390×844 |
| [26 · World view](mockups/26-world.jpg) | World tab | Actual 5-project state; unfinished pavilion marker, zoom/pan/reset camera. Tap to inspect; edits only in Decorate Mode. | 390×844 |
| [27 · Inspect built structure](mockups/27-world-inspect.jpg) | World → tap greenhouse | Show current style, own/renovate; enter Decorate mode for edits. | 390×844 |

## Projects (3)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [28 · Projects · Construction](mockups/28-projects-construction.jpg) | Merge or World → Projects | Only unlocked projects actionable; completed projects remain eligible for renovation. Active target persisted. | 390×844 |
| [29 · Projects · Orders](mockups/29-projects-orders.jpg) | Projects → Orders | One active optional order; skip without cost, only atomic fulfillment. Points lifetime stat, not currency. | 390×844 |
| [30 · Projects · Mastery](mockups/30-projects-mastery.jpg) | Projects → Mastery | Permanent achievements and counters; use content conditions, no expiry. | 390×844 |

## Construction (6)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [31 · Construction style selector](mockups/31-construction-styles.jpg) | Projects → choose style / tap site | Use real style costs; select one active style. Separate per-style contributions are planned contract extension. | 390×844 |
| [32 · Construction requirements](mockups/32-construction-deliver.jpg) | Style → requirements | Deliver available distinct items atomically, credit per style. Partial delivery and data format must be implemented first. | 390×844 |
| [33 · Construction celebration](mockups/33-construction-celebration.jpg) | Final requirement delivered | Automatic completion, actual first-completion reward; use idempotent save before animation. | 390×844 |
| [34 · Renovation style selector](mockups/34-renovation.jpg) | World → inspect → Renovate | Reuse style selector: current, owned, in progress, not built. Existing structure remains until replacement completes. | 390×844 |
| [35 · Renovation requirements](mockups/35-renovation-in-progress.jpg) | Select unbuilt style | Preserve old structure until full requirements delivered; no duplicate completion rewards. | 390×844 |
| [36 · Zone completion](mockups/36-zone-celebration.jpg) | Sixth main project completed | Stay playable; only show actual published unlocked next zone, otherwise browse or keep playing. | 390×844 |

## Decoration (8)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [37 · Decorate mode · inventory](mockups/37-decorate-inventory.jpg) | World → Decorate | Scrollable drawer of owned unplaced and buildable items; no accidental edits outside mode. | 390×844 |
| [38 · Place decoration · valid](mockups/38-decorate-place.jpg) | Drawer → select/drag item → valid location | Snap by logical grid. Confirm commits placement, Flip when compatible, Cancel preserves prior state. | 390×844 |
| [39 · Place decoration · invalid](mockups/39-decorate-invalid.jpg) | Placement over occupied/fixed area | Invalid icon and text, not only color. Confirm disabled. No inventory mutation. | 390×844 |
| [40 · Redecorate · selected decoration](mockups/40-decorate-selected.jpg) | Decorate mode → tap placed item | Move or Store, not recycle. Store returns owned instance without refund/loss. | 390×844 |
| [41 · Redecorate · move decoration](mockups/41-decorate-move.jpg) | Placed object → Move | Preview new pose while prior position is retained until confirmation; cancel restores. | 390×844 |
| [42 · Store decoration](mockups/42-decorate-store.jpg) | Placed object → Store | Explicitly return the same instance to inventory; no materials returned. | 390×844 |
| [43 · Build movable decoration](mockups/43-decorate-build.jpg) | Drawer → Build | Per-instance craft. Show requirements from definition; deliver atomically until partial-delivery contract is approved for extras. | 390×844 |
| [44 · Saved layouts](mockups/44-saved-layouts.jpg) | Decorate mode → layouts action | Named snapshots reference owned instances, not extra copies. Apply atomically; invalid/missing ownership blocks. | 390×844 |

## Settings (22)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [45 · Main settings](mockups/45-settings.jpg) | Home gear / Quick Settings → All Settings | Eight approved categories; no profile administration. Scroll at large text sizes. | 390×844 |
| [46 · Gameplay settings](mockups/46-settings-gameplay.jpg) | Settings → Gameplay | All five approved preferences enabled by default; safely replay tutorial without resetting. | 390×844 |
| [47 · Audio & Haptics](mockups/47-settings-audio.jpg) | Settings → Audio & Haptics | Independent enable and volume; defaults 50% music, 75% effects. Mix without interrupting external audio. | 390×844 |
| [48 · Appearance](mockups/48-settings-appearance.jpg) | Settings → Appearance | System default; light/dark interface only. Global/zone themes independent; reduced motion takes precedence. | 390×844 |
| [49 · Accessibility](mockups/49-settings-accessibility.jpg) | Settings → Accessibility | Respect OS accessibility preferences; tier labels, non-color cues, tap-to-merge, high contrast, motion and text. | 390×844 |
| [50 · Storage & Downloads](mockups/50-settings-storage.jpg) | Settings → Storage & Downloads | Device-wide installed content, per-profile saves preserved; counts example. Daily metadata checks, manual downloads only. | 390×844 |
| [51 · Manage downloaded zones](mockups/51-storage-zones.jpg) | Storage & Downloads → Zones | Bundled starter protected. Optional zone packages removable, progress retained; reinstallation restores. | 390×844 |
| [52 · Manage downloaded themes](mockups/52-storage-themes.jpg) | Storage & Downloads → Themes | Remove optional theme; if applied revert to Original; no gameplay changes. | 390×844 |
| [53 · Storage limit](mockups/53-storage-limit.jpg) | Storage & Downloads → Storage limit | Choose proposed presets; prevent optional installs over limit, never silently purge. Family/device authorization where applicable. | 390×844 |
| [54 · Remove optional theme](mockups/54-storage-remove.jpg) | Downloaded themes → Remove | Confirm, revert to Original if active, preserve game progress. | 390×844 |
| [55 · Save Data & Backups](mockups/55-settings-saves.jpg) | Settings → Save Data & Backups | Game-owned save only; no identity or shared credentials. v1 exports single zone; validate and require replacement confirmation. | 390×844 |
| [56 · Export game progress](mockups/56-save-export.jpg) | Backups → Export | Choose zone and native file destination; v1 .goodmergesave is single-zone, unencrypted, assets/credentials excluded. | 390×844 |
| [57 · Import game progress](mockups/57-save-import.jpg) | Backups → Import | Native document picker, parse/validate before staging; required compatible zone content, current profile only. | 390×844 |
| [58 · Confirm replacement](mockups/58-save-conflict.jpg) | Import → review | No automatic merge/duplicate family profile; user explicitly confirms. Keep old save if anything fails. | 390×844 |
| [59 · Invalid or incompatible save](mockups/59-save-invalid.jpg) | Import → validation failure | No mutation. Explain exact validation/compatibility issue and let player choose another file. | 390×844 |
| [60 · Reset zone confirmation](mockups/60-reset-zone.jpg) | Backups → Reset zone | Confirm explicit active player and zone; reset that zone only. Check policy and offer export first. | 390×844 |
| [61 · Reset all progress confirmation](mockups/61-reset-all.jpg) | Backups → Reset all | Only active player Good Merge namespace; policy gate. Never alter Family profiles or other apps. Preserve content installs. | 390×844 |
| [62 · Language](mockups/62-settings-language.jpg) | Settings → Language | System default, English initially; fall back and update immediately. Only actual translations listed. | 390×844 |
| [63 · About Good Merge](mockups/63-settings-about.jpg) | Settings → About | No unsolicited rating prompts. Links to Good Games, Family, privacy and licensed credits; GM tile is temporary textual branding, not app icon. | 390×844 |
| [64 · Technical information](mockups/64-about-technical.jpg) | About → Technical information | Populate actual build, engine, schema and installed content versions. Copy diagnostics without sensitive data. | 390×844 |
| [65 · Credits & licenses](mockups/65-about-licenses.jpg) | About → Credits | Display accurate runtime package notices, artwork provenance and repository license. No fabricated licenses. | 390×844 |
| [66 · Quick Settings](mockups/66-quick-settings.jpg) | Gameplay gear | Music, sound, haptics quick switches; All Settings opens full menu; resume stable play without resetting selection. | 390×844 |

## Tutorial & interruption (6)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [67 · Tutorial · generate](mockups/67-tutorial-generate.jpg) | First Garden start / Replay tutorial | Use real zone and real progress. Skip anytime, no disposable tutorial data. | 390×844 |
| [68 · Tutorial · merge](mockups/68-tutorial-merge.jpg) | After first generator interaction | Drag compatible pair, or tap-select + tap; tutorial can advance by actual success. | 390×844 |
| [69 · Tutorial · construction](mockups/69-tutorial-deliver.jpg) | First style requirements | Guide actual delivery; preserve all progress on skip. No forced style choice. | 390×844 |
| [70 · Save failure / interruption](mockups/70-save-failure.jpg) | Save checkpoint failed | Stay in safe current session, retry. Do not switch or navigate after failed save; Family shell manages forced expiry safety. | 390×844 |
| [71 · Discard placement preview](mockups/71-placement-cancel.jpg) | Leave Decorate during unconfirmed placement | Pending preview only; no saved changes lost. Confirm discard or keep editing. | 390×844 |
| [72 · Offline catalog](mockups/72-catalog-offline.jpg) | Refresh failed with cached content | Installed zone remains playable; stale catalog notice, retry when connected. | 390×844 |

## Responsive (6)

| Screen | Entry point | Behavior / implementation note | Viewport |
| --- | --- | --- | --- |
| [73 · Adaptive tablet split view](mockups/73-tablet-split.jpg) | Large usable landscape viewport | Simultaneous board/world; maximize either; board fit and state retained. | 1120×760 |
| [74 · Adaptive desktop split view](mockups/74-desktop-split.jpg) | Desktop wide window | Use keyboard/pointer and normal resize; split view maximization controls. No artificial stretching. | 1440×900 |
| [75 · Small phone Merge view](mockups/75-small-phone.jpg) | Compact phone | All 36 cells visible; top controls and action bar remain reachable. | 320×640 |
| [76 · Tablet zone library](mockups/76-tablet-zone-library.jpg) | Wide Explore Zones | Responsive multiple columns; current catalog has one actual card, second locked example illustrative only. | 1024×768 |
| [77 · Dark mode Merge view](mockups/77-dark-mode.jpg) | Appearance dark / system dark | Dark interface, original item art preserved; selected item contrast and icons retain state. | 390×844 |
| [78 · Large text settings](mockups/78-large-text.jpg) | Accessibility extra-large / platform scale | Use scrolling with enlarged readable labels; no clipping or loss of actions. | 390×844 |
