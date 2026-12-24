# Navigation and profile/session boundary

## Map
```text
Good.Frame shell (eligible player / selection / PIN / restricted / unavailable)
  └ Home (living last-zone preview OR first-start state)
    ├ Player badge → Good.Frame picker → resume that player's state
    ├ Continue / Start → Merge ⇄ World (or adaptive split)
    │   ├ Projects → Construction / Orders / Mastery
    │   │   └ style list → requirements → completion → return
    │   ├ Merge: item detail / generator outputs / recycle confirm
    │   │         collection / storage (locked, available, full)
    │   ├ World: site / inspect → renovation; Themes → preview/apply
    │   │         Decorate → owned/buildable → place/move/flip/confirm
    │   │                  → select → store; layouts → save/restore
    │   └ gear → Quick Settings → All Settings
    ├ Explore Zones → filters → start/continue/revisit/download/requirements
    ├ Themes → Zone themes / Global themes → download → live preview → apply
    └ gear → Settings → 8 categories (see SETTINGS)
```

## Resume and home
Always show the active eligible player's last zone as a real read-only rendering of their own placed objects, style selection and current theme. First launch uses starter world and Start Playing. Continue resumes the last committed zone and logical view (Merge, World or split/maximized preference), selected active target, world camera and valid selection. Freeze/disable interactive world editing on the home preview, and load gracefully if save or assets unavailable. Back returns to the caller; never reopen a temporary sheet, confirmation, placement ghost, partially typed PIN or tutorial overlay after app relaunch. Persist committed player actions atomically before switching profiles or leaving play. If last zone unavailable, explain and allow reinstall or another eligible zone; do not reset progress.

Explore Zones cards are vertically stacked on compact phones, columns on wider screens. Filters: All, In progress, Not started, Completed, Downloaded. Include only catalog entries, available starter content and eligible locally retained saves; locked catalog zones visible with real completion requirements. Only actual published zones may be started. Completed means main projects complete, not every optional collectible. Downloads are explicit, cancellable and validated before install. Failed or offline refresh preserves last good catalog and play. Original theme is bundled with its zone; optional themes can be viewed using static catalog previews, downloaded and previewed live with the player's own layout before explicit Apply or Cancel. Zone/global themes independent, no requirement to download a theme.

## Good.Frame and Good.Family
Read the current Good.Frame integration contract and Good.Games game registry before implementation (including the registered Good Merge ID). The game hosts the required Good.Frame MAUI UI; screenshots 04–06 and 79–80 illustrate the expected integration surfaces, not new implementations. Good.Family owns create/edit/delete profiles, avatar selection/photo upload, optional profile PIN, Family PIN, parental controls, game permissions, limits, and administrative recovery. All family authority belongs to that companion/shared library; no profile management settings or account/password-reset system in Good Merge. Never add an alternate PIN database, fixed PIN length, guessed fallback login, or a permissive recovery mode. Respect the actual shared profile policy and Good.Frame session enforcement (including transitions and time-limit expiry). Good Merge progress and local game preferences keyed by stable Good.Frame profile identity; shared catalog/packages device-wide, no cross-profile progress or selection leakage. No forced online login. When the shared store is unavailable/migrating/incompatible, provide retry or authorized companion CTA per contract; never assume an error means no profiles. Good.Frame controls whether a local default player is allowed.

Profile selection must display real eligible avatars, configured frames and profile names. PIN entry is masked; Good.Frame validates optional PIN, not the game. Administrative access to family configuration remains in Good.Family, never an in-game bypass. When the active session is no longer authorized, save and hand control back to shell in accordance with its API. Game-earned avatar frame only if configured in the canonical Good.Frame registry/reward contract; an unlock can offer an equip action, not overwrite current choice or grant an avatar. Do not create a new frame registry, hardcode frame award names or invent family settings. Any profile/frame UI chrome in the references can be superseded by the shared canonical implementation.

## Modal and interruption policy
Use one logical modal stack; close returns to previous context. For uncommitted preview placement, exit/back asks to discard or keep editing. Confirmation of destructive/reset/import action must identify the currently affected player/zone and be allowed by applicable policy. During asynchronous commit/download disable duplicate taps, retain context and report failure. If normal save fails, stay in safe current session, retry and prevent voluntary navigation that discards changes. Forced restrictions follow shared session requirements; prioritize secure persisted checkpoint. Use platform-native file pickers. Native permissions/settings screens and external About links are delegated to OS/browser, not duplicated.
