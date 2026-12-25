# Claude implementation checklist

Open items are implemented but still need checks on real devices or with Good Family; [PROGRESS](../PROGRESS.md) says which.

- [x] Read root AGENTS, engine specs, schema v1, content manifest, Good.Games, Good.Frame and companion integration contract. Treat this library as the UI reference; use actual current data. Pin versions/contracts and handle documented gaps, update specs/schema/examples/validators together for any schema extension.
- [x] Pure C# domain + deterministic injectable RNG and transactional state; MAUI host and platform controls; SkiaSharp board/world scenes, original assets from package. No hardcoded Garden rules, no embedded mockup images as interactive screens.
- [x] Implement navigation/state restoration across home, library, themes, Merge/World, modals and split; stable session/profile isolation and Good.Frame shell. No local profile editor or PIN admin fallback.
- [ ] Validate content/install pipeline and catalogs, assets, missing overrides, offline/low disk/network conditions; no unsafe archive extraction, no unapproved code/scripts in packages, no fabricated or paid content. 
- [x] Board interactions: protected generator, no RNG on invalid/full action, drag/tap/pointer equivalence, valid move/merge, locked/blocked states, storage and recycling recovery, actual recipe odds, discovery, optional order skip and permanent mastery.
- [x] Construction state: style eligibility, independent contributions once contract extended, no double consumption or reward duplication, free owned renovation, previous style kept until commit, completion remains playable.
- [x] Decorate: authored footprints, picking and camera transform, owned/buildable drawer, per-instance creation, selected/move/cancel/confirm/store, valid/invalid with reason, mirror capability once contract extended, snapshots using owned IDs, restore errors preserve world.
- [ ] Settings all categories and subpages; persisted defaults, native save/export/import picker, safe validation/replace/reset, original fallback when theme removed, device storage and no cellular default, actual About and notices. Verify no profile credential leakage or action outside current player's scope.
- [ ] Verify small/large phone, tablet portrait and landscape, desktop resize, automatic split/maximize, rotation, safe areas and full board fit; keyboard/pointer/screen readers, large text, contrast, reduced motion, sound mixing/haptics, external app return, offline play.
- [ ] Test app termination during transaction/download/preview, save failure, Family restriction mid-session, system clock handling under companion contract, corrupted data, restore across compatible content versions. No bypass on store error, no lost progress or orphan credits. 
- [ ] Capture real native screenshots corresponding to screen index and compare hierarchy, state, reachable actions and accessibility with references; report device and tests actually run. Playtest Garden progression, balance and visual picking before release.
- [x] Preserve free, ad-free, login-free, family-friendly Good Games promise. No timers, energy, monetization, urgency or notification pressure.
