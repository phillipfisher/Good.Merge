# Visual system

## Direction
A gentle, original, family-friendly garden aesthetic: warm cream surfaces, sage cells, forest-green primary actions, natural item sprites, rounded but compact controls. The active zone's art is the focus. Use the Good Games identity and approved application icon for packaging; the small textual GM tile in the About fixture is **not** a new app icon. Avoid storefront aesthetics: no monetization, urgency, energy meters, badges for marketing, unsolicited prompts or unnecessary counters.

## Proposed reference tokens (logical units)
These are design implementation choices, not a format contract. Native typography, contrast and platform accessibility may require adjustment.

| Role | Light | Dark |
| --- | --- | --- |
| Background | #FAF5E9 | #1B2D25 |
| Paper/surface | #FFFDF7 | #263B30 |
| Primary text | #30483E | #ECF2E6 |
| Secondary text | #57685E | #B9CBBD |
| Outline | #DDDCD0 | #49604F |
| Primary action | #426B4D | #487B51 (adjust to contrast target) |
| Secondary action | #E9EFDF | #334A39 |
| Board tile | #E3EBD7 | #3D5642 |
| Board frame | #72977B | #91BC91 |
| World canvas | #E5EFDF | #284334 |
| Completion/selection accent | #E7B65C | accent with readable contrasting ink |
| Error/destructive | #A03939 | #B94949 |

Use native/system sans serif. Reference body text 15, secondary 13, labels 13–14 semibold, header 22, title 17. Respect system scaling; do not render menu text inside a raster board. Aim for 4.5:1 text and 3:1 interactive boundaries, and test both themes/high contrast. The images are design references rather than measured contrast certification. A minimum 44×44 logical-unit hit target (prefer Android 48dp) applies to standalone controls. Insets: 12–16 on compact devices; 16–24 otherwise. Spacing: 4/8/12/16/24. Cards radius 16; buttons 13; chips 20. Subtle surface separation over heavy shadows. Use native or original consistent line icons instead of the placeholder Unicode glyphs in mockups. Localize text, accessibility names and icons where relevant.

## Components
- Header: back on subpages, zone name and meaningful completion status in play, settings at trailing edge. Respect safe areas, OS back and keyboard navigation.
- Home player badge: Good.Frame-provided identity, avatar/frame, profile switch. Never render PIN or avatar management here.
- Buttons: one primary commit action per group; secondary/outline for navigation/cancel; red destructive action only with explicit context. Disabled is visibly disabled and has a reason. Action states include busy, success, retry and disabled, never rely on color alone.
- Zone/theme cards: actual preview, title, status, progress where applicable, single contextual CTA. Wrap text, protect the CTA from overflow.
- Boards: equal-size logical cells, no perspective; selectable generator marker, selected outline + frame, blocked cell mark, merge hint outline and symbol, no text overlays except optional tier number. Preserve transparent art aspect ratio and readable silhouettes. Show item panel persistently below; action availability from runtime.
- World: layered isometric terrain, sprites and a movable camera, no fake dimensional UI controls. Current placement marker and confirmation overlay remain above artwork; camera reset is a clearly labeled accessible action.
- Modals: bottom sheet on phones, centered bounded panel on large windows; title, close, scrollable body, stable footer. Preserve the underlying page/selection. Confirmation title identifies exact target. System/native document chooser is not a custom recreation.
- Selection: use text and shape as well as green/gold/red. The optional additional indicator preference increases explicit cues; core states remain independently understandable even when disabled.
- Progress: real counts rather than fabricated percentages. Show checked/completed state and words. Animation can never be the only completion feedback.

## Art and motion
Read actual asset IDs and logical geometry from data; resolve theme override → base fallback. No sprite stretching, separate hit geometry from alpha pixels. Keep board/item artwork and interface palette independent. Christmas replaces eligible zone assets, not game rules or the global interface unless a genuine global theme is selected. Use restrained optional environmental animation, merge feedback and celebration; reduced motion suppresses decorative movement, camera tween and particle bursts while retaining immediate state transitions. No music or SFX assets are supplied by this design package.
