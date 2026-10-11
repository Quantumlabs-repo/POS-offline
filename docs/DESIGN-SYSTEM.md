# YourPOS Design System

Status: Phase 0 baseline (documentation only). Owner: Design-System Subagent. Implemented in Phase 3 (UI Foundation Agent) and re-reviewed with Taste + Impeccable per CLAUDE.md §3, §9, §43.

Governing spec: `CLAUDE.md` (root). Shared baseline: Phase 0 baseline (modules, permission codes, license modes). Related docs: `ARCHITECTURE.md` (shell/MVVM structure), `SECURITY.md` (permission matrix, login), `LICENSING.md` (license modes, renewal flow), `DATABASE.md` (money/quantity precision). This document references those rather than restating them.

Scope: the customer application `YourPOS.Desktop`. The owner-only `YourPOS.LicenseManager` tool reuses the same token and control dictionaries (see §14.5).

**Owner decisions applied (2026-09-30, ROADMAP U1–U14):** V1 ships **English (LTR) and Arabic (RTL)** with instant runtime switching, Levantine month names and store-configured currency formatting (U1, §13); crash recovery of the single active cart (U4, §9.8), owned by the cashier who started it (U13, §9.8); receipt numbers allocated only at completion (U2, §9.4); moving weighted-average cost (U7, §9.10) with an Owner-only audited correction (U14, §9.10); line removal stays one key, unpermissioned (U8, §10.2); cancelling a non-empty cart is audited (U12, §7.8); the **receipt printer and cash drawer are optional**, configured under **Settings → Hardware** (U10, §8.8), and every printer or drawer affordance appears only when its device is enabled (§7.9, §9.1, §9.5, §10.2); manual Open drawer uses predefined reasons (U11, §9.9). **Taste and Impeccable are mandatory** for every screen (CLAUDE.md §3), and every screen is designed, reviewed and signed off in **both directions (LTR and RTL)**.

---

## Contents

1. Design Read and visual direction
2. Principles
3. Typography
4. Spacing, sizing, shape, elevation, motion
5. Color
6. Iconography
7. Components
8. Application shell
9. Checkout (Register) screen
10. Keyboard map and scanner handling
11. Feedback, empty, loading and error patterns
12. Accessibility requirements and verification
13. Bilingual UI (English + Arabic), RTL, localization and currency
14. WPF implementation mapping
15. Design QA checklist (per screen)
16. Impeccable audit of this document
17. Taste applicability notes
18. Open Questions / Objections for Project Lead

---

## 1. Design Read and visual direction

**Design Read.** Reading this as: an all-day operational point-of-sale and back-office tool for cashiers and small-shop owners working under bright retail light, with a quiet instrument-panel language, leaning toward custom templates on stock WPF controls, Segoe UI, one ink-blue action accent, and a single dark "total slab" as the screen's focal point.

**Impeccable mode:** Operate (every surface in the product). Scanability, consistency and native expectations outrank expression; the brand lives in precise details.

**Taste dials** (reasoned from the brief, not the web baseline of 8/6/4):

| Dial | Register (checkout) | Back office | Why |
|---|---|---|---|
| DESIGN_VARIANCE | 2 | 2 | Predictable, symmetrical, grid-true. Cashiers build muscle memory; surprise costs seconds per sale. |
| MOTION_INTENSITY | 2 | 2 | State feedback only (row added, panel swap, busy). No choreography. |
| VISUAL_DENSITY | 5 | 7 | Checkout needs touch-safe sizes and glanceable totals; back office needs many rows per screen. |

**Physical scene (forces light vs dark).** A cashier stands 40 to 70 cm from a 15.6" to 23.8" screen, often an all-in-one touch PC at 1366x768 or 1920x1080, under fluorescent or LED shop lighting, sometimes near a shop window; the customer glances at the total from about 1 m. Bright ambient light and screen glare favour a light theme with near-black text. Light theme only for V1 (CLAUDE.md §9: dark only if explicitly supported). Tokens are semantic so a dark theme can be added later without touching screens.

**Visual direction: "instrument panel".** Borrowed from the shop counter's own objects, not from web dashboards:

- **The customer pole display** (dark panel, bright numerals, one number that matters) becomes the **total slab**: the only dark block on the checkout screen, holding the amount due in 56 px tabular figures. It is where both cashier and customer look.
- **The printed receipt** (strict columns, right-aligned figures, no ornament) becomes the table language: right-aligned tabular numbers, hairline row dividers, no zebra, no cards.
- **The till keys** (large, labelled, always in the same place) become the function-key buttons: fixed positions, key-cap hints printed on the button.

Everything else is quiet: cool neutral surfaces, 1 px dividers, one accent reserved for the primary action, current selection and focus. Color appears only when it means something (state, money direction, license status).

**What this refuses** (CLAUDE.md §4 "Avoid"): KPI-card dashboards, gradients, rounded card grids, floating toasts over the cart, mobile-style stacked layouts, decorative motion, a second accent color.

### 1.1 Bilingual Design Read (Taste re-run for U1)

**Design Read (bilingual).** Reading this as: an all-day operational point-of-sale and back-office tool for Lebanese and wider Arab-market small shops, run by cashiers and owners who may work in Arabic or English (often both in one shop, with product names in either script), with the same quiet instrument-panel language mirrored for right-to-left reading, leaning toward custom WPF templates, Segoe UI for Latin and digits, a bundled Naskh-derived Arabic UI sans for Arabic script, one ink-blue accent and the dark total slab.

**Does the direction hold in Arabic? Yes, unchanged, with four adjustments.**

1. The direction was built from counter objects (pole display, printed receipt, till keys), not from Latin typographic tricks, so nothing in it depends on the Latin script. There are no all-caps labels, no tracking and no italic emphasis to lose; all of them would break Arabic (letter-spacing breaks cursive joining, Arabic has no case, synthesized italic slants a script that has no italic tradition).
2. **Reading flow mirrors, the model does not change.** In LTR the eye goes scan box (start) > cart > total slab and Pay (end); in RTL the same sequence runs right to left, so the whole Register mirrors: cart on the right, slab and Pay on the left (§9.2). Keyboard users are unaffected (F-keys never move).
3. **Arabic needs more vertical room.** Arabic glyphs carry dots and marks above and below the letter body and look optically smaller than Latin at the same size, so the composite font scales Arabic glyphs ×1.08 and Arabic text styles get more line height (§13.3). Control heights and row heights do **not** change between languages; the scale was already sized with enough slack.
4. **Numbers stay one visual system.** Western digits, tabular, physically right-aligned in columns in both languages (§13.5, §13.6). A shop's figures look identical on screen, receipt and report whichever language the cashier uses.

**Refused for the Arabic UI:** decorative Arabic ornament (arabesque/geometric patterns, calligraphic display lettering in the UI), Kufi display faces for UI text, Arabic-Indic digits by default, per-language layouts that differ beyond mirroring, and machine-translated copy shipped without native review. The brand lives in the same precise details in both languages.

Dials are unchanged (Register 2/2/5, back office 2/2/7): mirroring does not add variance, motion or density.

---

## 2. Principles

Each principle maps to the CLAUDE.md §4 prioritize list and names the rule that enforces it.

| # | Principle | §4 item(s) | Enforcing rules in this doc |
|---|---|---|---|
| P1 | **The scan box always has focus in Register.** Every action returns focus there. | Speed, fast barcode workflows, keyboard accessibility | §10.3 focus rules, §10.4 scanner |
| P2 | **One number dominates.** The amount due is the largest, highest-contrast element on the checkout; nothing competes with it. | Clear financial information, strong hierarchy | §9 total slab, §3 `Type.Money.Total` |
| P3 | **One primary action per surface, big and in a fixed place.** | Large and obvious primary actions | §7.1 buttons, §9.2 action zone |
| P4 | **Inline before modal.** Dialogs only for destructive/financial confirmation or protected authorization. | Avoid unnecessary modals | §7.8 dialogs |
| P5 | **Numbers are typeset for comparison.** Tabular figures, right-aligned, fixed decimals per currency. | Clear financial information | §3.4, §7.6 |
| P6 | **Every control has all its states.** Default, hover, pressed, focused, disabled, loading, error, where applicable. | Consistent component behavior | §7 |
| P7 | **Tokens only.** No literal colors, font sizes or margins in views. | Consistent spacing/typography, avoid random colors | §14.3 lint rule |
| P8 | **Density follows frequency.** Checkout: fewer, larger targets. Back office: more rows, compact controls allowed for mouse-only toolbars. | Efficient use of space, avoid tiny targets, avoid dense screens with no hierarchy | §4.2 sizing |
| P9 | **Explain, don't hide.** Unavailable actions (permission or restricted mode) are shown disabled with the reason, except where the whole area is not permitted. | Low cognitive load, reliability | §8.4, §8.5 |
| P10 | **Failures are specific and recoverable.** Say what happened, what is safe, and what to do next. Never a stack trace. | Reliability, clarity (and §33) | §11 |

---

## 3. Typography

### 3.1 Font decision: Segoe UI (system font), no bundled font

**Decision:** `Segoe UI` for all Latin text and **all digits in both languages**. Arabic-script characters render in the bundled **Noto Sans Arabic UI** (SIL OFL 1.1) through a WPF composite font, `YourPOS.CompositeFont`, declared once in `Typography.xaml`; its chain is Noto Sans Arabic UI (Arabic ranges only) > Segoe UI > Tahoma > Arial. The Arabic decision and its fallback are specified in §13.2. The rest of this subsection is the Latin rationale and is unchanged.

**Why:**

- **Licensing:** Segoe UI ships with every supported Windows 10 and Windows 11 edition. We reference it; we never redistribute the file, so no font license is needed in the installer.
- **Script coverage:** Latin, Greek, Cyrillic, Arabic and Hebrew in one family, so any script a user types (e.g. a French product name) always has a system fallback. For Arabic, which is a first-class V1 language (U1), Segoe UI's Arabic is the fallback, not the primary face (§13.2).
- **Consistency across Windows 10 and 11:** `Segoe UI Variable` exists only on Windows 11 and cannot be redistributed; using it would make the same build look different on Windows 10 all-in-ones, which are still common in small shops. Rejected.
- **Operate mode:** Impeccable's product guidance explicitly permits system fonts and "one family is often right". A single well-tuned sans carries headings, labels, data and totals.
- **Bundled Latin alternatives considered:** Inter (OFL, has `tnum`, no Arabic, and Taste discourages it as a default), Noto Sans (OFL; would replace a font every Windows user already reads daily for no legibility gain), IBM Plex (on Impeccable's over-used list). None beats the system font for Latin on this brief. Bundling is justified only for Arabic (§13.2).

Weights used: Regular (400), Semibold (600). Bold (700) only for `Type.Money.Total`. No Light/Semilight weights (they render thin under glare and some Segoe UI light weights default to proportional figures).

### 3.2 Type scale (WPF device-independent pixels, 1 DIP = 1/96 in)

Ratio about 1.15 between adjacent text steps (Impeccable Operate guidance: 1.125 to 1.2), with a deliberate jump for money display roles. Fixed sizes; never fluid.

| Token (Style key) | Size | Weight | Line height | Use |
|---|---|---|---|---|
| `Type.Caption` | 12 | Regular | 16 | Metadata, helper text, key-cap hints, secondary line in cart rows. Minimum size in the product. |
| `Type.Caption.Strong` | 12 | Semibold | 16 | Badges, key-cap labels. |
| `Type.Body` | 14 | Regular | 20 | Default text, form inputs, dense grid cells. |
| `Type.Body.Strong` | 14 | Semibold | 20 | Labels, grid headers, regular buttons. |
| `Type.BodyLarge` | 16 | Regular | 22 | Cart grid cells, checkout inputs, dialog body. |
| `Type.BodyLarge.Strong` | 16 | Semibold | 22 | Large buttons, cart line totals, section headings in forms. |
| `Type.Title` | 20 | Semibold | 28 | Page titles, dialog titles, XL button labels. |
| `Type.TitleLarge` | 24 | Semibold | 32 | Blocking-state headings (DB unavailable, no shift open). |
| `Type.Money.Medium` | 20 | Semibold | 28 | Subtotal/discount/tax values in totals slab, totals rows in reports. Tabular. |
| `Type.Money.Large` | 32 | Semibold | 40 | Payment panel: tendered, remaining, change. Tabular. |
| `Type.Money.Total` | 56 | Bold | 64 | Amount due on the total slab only. Tabular. Auto-shrinks to 40 minimum (see §9.3). |
| `Type.Code` | 12 | Regular | 16 | SKU/barcode second line in cart rows, receipt numbers in captions, key-cap text. Always LTR, Segoe UI, tabular. **Script-invariant** (same in both languages). |

The sizes above are the **English (Latin) scale**. Arabic glyphs are scaled ×1.08 by the composite font and the Arabic UI swaps in taller line heights for the text roles (`Caption`, `Body`, `BodyLarge`, `Title`, `TitleLarge`); see §13.3. `Type.Money.*`, `Type.Code` and `Grid.Cell.Numeric` render only digits and Latin codes and are **script-invariant**: identical in both languages.

Rules:

- Headings use weight + size; never color alone. Only one `Type.Title` per page.
- No ALL CAPS labels, no letter-spaced eyebrow labels (Impeccable craft-floor ban). Sentence case everywhere, including grid headers and buttons.
- **No `FontStyle="Italic"` and no non-zero character spacing anywhere** (WPF would synthesize an oblique Arabic and spacing breaks cursive joining). Text is never justified (`TextAlignment="Justify"` banned; it inserts kashida-less gaps in Arabic).
- `TextOptions.TextFormattingMode="Ideal"` (default) for sizes of 16 and above; `Display` mode for 12 and 14 to keep small text crisp at 100% DPI. Set in the base `TextBlock`/`TextBox` styles, not per view.
- `TextOptions.TextRenderingMode="ClearType"` on the window root. Never place text inside an element that has an `Effect` (WPF drops ClearType for the subtree; see §4.5).
- Line height is set with `LineHeight` + `LineStackingStrategy="BlockLineHeight"` in the text styles so rows align to the 4 px grid.

### 3.3 Reading measure

Prose (help text, dialog body, empty states) max width 560 DIP (about 70 characters at 14 px). Grids and forms are not bound by measure.

### 3.4 Tabular figures for money and quantities

Requirement: every money, quantity, count, date and time value in grids, totals and inputs uses tabular (fixed-width) figures so columns align and totals do not "jitter" as they change.

How in WPF:

- `Typography.NumeralAlignment="Tabular"` is set in every `Type.Money.*` style, the `Grid.Cell.Numeric` cell style, and the `MoneyBox`/`QuantityBox` templates. WPF applies this through the OpenType `tnum` feature, so it only works when the font supports `tnum`.
- Segoe UI supports `tnum` and `pnum` (confirmed by public DirectWrite documentation of the family). Some Segoe UI weights default to proportional figures while Regular defaults to tabular, which is why the property is set explicitly on every numeric style instead of relying on the default, and why Light/Semilight weights are excluded.
- `Typography.NumeralStyle="Lining"` is set alongside it.
- Digits are always rendered by Segoe UI (the composite font maps U+0030–U+0039 and number punctuation to Segoe UI, §13.2), so the tabular test below covers Arabic UI too. `NumberSubstitution.Substitution="European"` on the window root guarantees WPF never substitutes Arabic-Indic digit shapes (§13.5).

**Mandatory verification in Phase 3** (a test, not an assumption): a UI unit test renders `"1111111.11"` and `"0000000.00"` with each numeric style (Regular, Semibold, Bold) on a real Windows agent and asserts equal `ActualWidth` within 0.5 DIP. If a weight fails, that weight is removed from numeric styles (fallback: Semibold for all money roles). The test result is recorded in this document's change log.

---

## 4. Spacing, sizing, shape, elevation, motion

### 4.1 Spacing scale (4-based)

| Token | DIP | Typical use |
|---|---|---|
| `Space.0.5` | 2 | Focus ring gap, icon-to-badge nudges |
| `Space.1` | 4 | Label to input, icon to text in compact controls |
| `Space.2` | 8 | Icon to text in buttons, gap between related buttons, cell padding (dense) |
| `Space.3` | 12 | Input horizontal padding, cell padding (regular), gap within a field group |
| `Space.4` | 16 | Between form fields, panel inner padding (dense), gap between button groups |
| `Space.5` | 20 | Large button horizontal padding |
| `Space.6` | 24 | Panel inner padding (regular), dialog padding, gap between form sections |
| `Space.8` | 32 | Space above a section heading, page padding at 1920 wide |
| `Space.10` | 40 | Blocking-state vertical spacing |
| `Space.12` | 48 | Empty-state top offset |

Rhythm rules (Impeccable layout): tight inside groups (4 to 8), generous between groups (16 to 24); space above a heading is at least 1.5x the space below it (e.g. 24 above, 8 below). Page padding: 24 at widths < 1600 DIP, 32 above. No other values; `Thickness` resources are composed from these (see §14.2).

### 4.2 Control and row sizing

| Size | Height | Horizontal padding | Label style | Allowed in | Hit target |
|---|---|---|---|---|---|
| Compact | 28 | 12 | `Type.Body` | Back-office toolbars and grid filter rows only (mouse contexts). Never in Register, never for destructive actions. | 28 visual; 32 with margin |
| Regular | 36 | 16 | `Type.Body.Strong` | Default for back office, forms, dialogs. | 36 |
| Large | 48 | 20 | `Type.BodyLarge.Strong` | Register actions, payment method buttons, blocking-state actions. | 48 (touch) |
| XL | 64 | 24 | `Type.Title` | Register "Pay" and "Complete sale" only. | 64 |

- **Touch minimum:** every control a cashier uses in Register or Payment is at least 48 x 48 DIP (exceeds the 44 px floor) with at least 8 DIP between adjacent targets.
- Minimum button width: Regular 88, Large 112. Labels never wrap (Taste "CTA wrap ban"); if a translation would wrap, the button grows. Button widths are never fixed to the English label; Function buttons in a grid share the column width and are verified with the longer of the EN/AR label (§13.7).
- Text inputs: Regular 36, Large 48, scan box 56.
- Checkbox/radio glyph 20 x 20 inside a 36-high clickable row (label is part of the target).

Grid row heights:

| Grid context | Row height | Header height | Cell text |
|---|---|---|---|
| Dense (reports, audit log, stock movements) | 32 | 36 | `Type.Body` |
| Regular (products, inventory, customers, purchases) | 40 | 40 | `Type.Body` |
| Cart (Register) | 56 (two lines: name `Type.BodyLarge`, line height 22 EN / 28 AR; code `Type.Code` 12/16) | 36 | `Type.BodyLarge` |

Row and control heights are **the same in both languages**; the Arabic line heights in §13.3 were chosen to fit inside them (e.g. Arabic cart row: 28 + 16 = 44 of 56; Arabic dense row: 24 of 32).
| Payment lines (Payment panel) | 48 | none | `Type.BodyLarge` |

### 4.3 Minimum viewport and DPI

The app is PerMonitorV2 DPI-aware (app manifest). Real devices produce these DIP viewports:

| Physical | Scale | DIP viewport | Support level |
|---|---|---|---|
| 1920 x 1080 | 100% | 1920 x 1080 | Full |
| 1920 x 1080 | 125% | 1536 x 864 | Full |
| 1366 x 768 | 100% | 1366 x 768 | Full (design reference) |
| 1920 x 1080 | 150% | 1280 x 720 | Full (minimum design viewport) |
| 1366 x 768 | 125% | 1093 x 614 | Degraded: Register switches to its compact layout (§9.6); back-office pages scroll vertically; nothing is clipped or hidden. |

Every screen is designed and reviewed at 1280 x 720 DIP and 1920 x 1080 DIP, **in LTR (English) and RTL (Arabic)**.

### 4.4 Shape (one radius system)

| Element | Radius |
|---|---|
| Buttons, inputs, combo boxes, badges, key-caps, focus rings | 4 |
| Dialogs, popups (combo dropdown, menus, tooltips) | 6 |
| Grids, panels, rail, total slab, banners, status bar | 0 (full-bleed regions separated by 1 px borders) |

No pills. No other radii. This is the Taste "shape consistency lock" and answers CLAUDE.md §4 "avoid excessive rounded cards".

### 4.5 Elevation

Only floating layers get elevation: dialogs, dropdown popups, context menus, tooltips.

- `Elevation.Popup`: shadow color `#1A2433` at 18% opacity, blur 12, offset Y 4.
- `Elevation.Dialog`: `#1A2433` at 24% opacity, blur 24, offset Y 8, plus scrim `Brush.Scrim` (`#141A23` at 40%) behind the dialog.
- Implementation: the shadow is drawn by a separate `Border` behind the content (shadow host), never by an `Effect` on the content container, because `Effect` disables ClearType for the subtree.
- Everything in the main window is flat: regions are separated by `Brush.Border.Subtle` 1 px lines and surface tone changes, not shadows.

### 4.6 Motion

- Honor Windows "Show animations" (`SystemParameters.ClientAreaAnimation`); when off, all transitions are instant.
- Allowed transitions (all ease-out cubic):
  - Hover/pressed color change: 80 ms.
  - Payment panel swap and dialog appear: 120 ms opacity (no slide).
  - Last-added cart row highlight: `Brush.Highlight.Added` fading to transparent over 700 ms (feedback: "this is the line that changed").
  - Skeleton loading rows appear only if loading exceeds 300 ms (prevents flash).
- Forbidden: page transitions, entrance animations, animated totals (counting up), pulsing, spinners in content areas.

---

## 5. Color

### 5.1 Strategy

Restrained (Impeccable): cool neutrals plus one accent. Accent `Color.Accent` (ink blue `#2046C8`) is reserved for: the primary button on a surface, current selection, focus rings, links, the active nav item. Status colors appear only for status. Money is near-black by default; negative money is red with a minus sign; only change-due and positive variances use green.

### 5.2 Tokens (light theme)

All ratios computed with the WCAG 2.x relative-luminance formula (script kept in the Phase 0 scratchpad; to be re-run as a unit test in Phase 3, see §12.3). AA thresholds: 4.5:1 text, 3:1 large text (18.66 px Semibold / 24 px Regular and up), 3:1 non-text UI and focus indicators.

**Surfaces**

| Token | Hex | Use |
|---|---|---|
| `Color.Surface.Canvas` | `#F3F5F8` | Window background, page background |
| `Color.Surface.Base` | `#FFFFFF` | Grids, inputs, forms, dialogs, cart. Pure white is deliberate: maximum text contrast under glare (Taste deviation, see §17). |
| `Color.Surface.Panel` | `#E8ECF1` | Nav rail, grid headers, toolbars, status bar, shortcut hint bar |
| `Color.Surface.Hover` | `#EEF1F5` | Row hover, ghost/secondary button hover |
| `Color.Surface.Pressed` | `#E2E7ED` | Secondary button pressed |
| `Color.Surface.Selected` | `#DBE5FB` | Selected grid row, active nav item fill |
| `Color.Surface.Disabled` | `#EEF1F5` | Disabled input and button fill |
| `Color.Surface.Slab` | `#141A23` | Total slab (Register), payment summary block. The only dark surface. |
| `Color.Scrim` | `#141A23` at 40% | Behind dialogs |
| `Color.Highlight.Added` | `#FFF0D2` | Last-added cart row (fades out) |

**Text**

| Token | Hex | On Base | On Canvas | On Panel | On Selected |
|---|---|---|---|---|---|
| `Color.Text.Primary` | `#151A21` | 17.48 | 16.00 | 14.73 | 13.83 |
| `Color.Text.Secondary` | `#475160` | 8.03 | 7.36 | 6.77 | 6.36 |
| `Color.Text.Muted` (placeholders, helper text) | `#5B6573` | 5.91 | 5.41 | 4.98 | 4.67 |
| `Color.Text.Disabled` | `#8C95A2` | 3.03 | 2.77 | - | - |
| `Color.Text.OnAccent` / `OnDanger` / `OnSlab` | `#FFFFFF` | - | - | - | - |
| `Color.Text.OnSlab.Secondary` | `#AEB8C5` | 8.71 on Slab | | | |

Disabled text is exempt from WCAG contrast (1.4.3 inactive components) and is intentionally lower; disabled state is also conveyed by the absence of a border/fill and by `IsEnabled=false` for assistive technology.

**Borders**

| Token | Hex | Contrast | Use |
|---|---|---|---|
| `Color.Border.Subtle` | `#D4DAE2` | 1.41 on Base (decorative) | Row dividers, region dividers. Never the only boundary of an interactive control. |
| `Color.Border.Control` | `#7D8796` | 3.63 on Base, 3.33 on Canvas, 3.06 on Panel | Input, combo, secondary-button borders (meets 3:1 non-text). |
| `Color.Border.ControlHover` | `#475160` | 8.03 on Base | Input hover border |

**Accent and focus**

| Token | Hex | Contrast |
|---|---|---|
| `Color.Accent` | `#2046C8` | White text on it 7.58; as text on Base 7.58, Canvas 6.94, Panel 6.39, Selected 5.99 |
| `Color.Accent.Hover` | `#1A3AAB` | White text 9.39 |
| `Color.Accent.Pressed` | `#15308C` | White text 11.45 |
| `Color.Accent.Subtle` | `#E6ECFB` | Accent text on it 6.41; primary text 14.78 (ghost hover, info-ish chips) |
| `Color.Focus` | `#15308C` | 11.45 on Base, 10.49 on Canvas, 9.65 on Panel, 9.06 on Selected |

Focus ring vs primary button: `#15308C` on `#2046C8` is only 1.51:1, so the ring is drawn **outside** the control with a 2 DIP gap filled by the surrounding surface (see §7.1). The ring is therefore adjacent to the surface, not the button, and keeps at least 9:1.

**Status**

| Role | Foreground (text/icon) | Subtle background | Fg on Base | Fg on subtle bg | Solid fill (buttons/banners) |
|---|---|---|---|---|---|
| Success | `#12703A` | `#E2F3E8` | 6.17 | 5.35 | `#12703A` with white text 6.17 |
| Warning | `#8A5300` | `#FFF0D2` | 6.33 | 5.62 | `#F2B13A` with `#2B1D00` text 8.70 |
| Danger | `#B42318` | `#FCE8E6` | 6.57 | 5.58 | `#B42318` with white 6.57; hover `#962015` (8.35); pressed `#7C1A11` |
| Info | `#1F5BA8` | `#E3EDFA` | 6.73 | 5.69 | not used as a fill |

Primary text on every subtle background is at least 14.7:1.

**Money**

| Token | Value | Rule |
|---|---|---|
| `Color.Money.Default` | = `Text.Primary` | All ordinary amounts. Not green. |
| `Color.Money.Negative` | = Danger fg `#B42318` | Refunds, negative variance, discounts in reports. Always also prefixed with a minus sign (U+2212) so meaning never depends on color. |
| `Color.Money.Positive` | = Success fg `#12703A` | Only where "positive" is a meaningful state: cash-over variance, positive profit deltas in reports. |
| `Color.Money.Change.OnSlab` | `#6FD99A` | Change due on the dark slab: 10.04 |
| `Color.Money.Negative.OnSlab` | `#FF9C8F` | Remaining/owing on the dark slab: 8.66 |

**License / restricted-mode banner**

| State (baseline license modes) | Background | Text | Contrast | Dismissible |
|---|---|---|---|---|
| Warning (approaching expiry) | Warning subtle `#FFF0D2` | Primary `#151A21` | 15.52 | Yes, once per business day |
| Grace (expired, full function) | Warning fill `#F2B13A` | `#2B1D00` | 8.70 | No |
| Restricted (incl. suspected clock rollback) | `#8F1D14` (`Color.Banner.Restricted`) | White | 8.92 | No |

### 5.3 Color rules

- Views reference **brush** tokens (`Brush.*`), never `Color.*` directly and never hex literals.
- Never convey state by color alone: status always pairs color with an icon and/or text; negative money always has a minus sign; selection has an outline for the focused row (§7.6).
- No second accent, no gradients, no opacity-stacked colors for text (contrast becomes context-dependent).
- Charts (Phase 12): primary series `Color.Accent`, comparison series `Color.Text.Secondary`, status colors only for status. Full chart palette is a Phase 12 Taste + Impeccable decision.

---

## 6. Iconography

**Decision:** bundle **Fluent UI System Icons** (Microsoft, MIT license) as vector `Geometry` resources in `Icons.xaml`, Regular style only (Filled style only for the active nav item and for status icons at 16 px where the regular stroke is too light).

Why not Segoe Fluent Icons / Segoe MDL2 Assets fonts: Segoe Fluent Icons ships only with Windows 11; Windows 10 has MDL2 Assets with a different glyph set and code points. A font-glyph approach would render differently (or not at all) across the supported OS range. Bundling the MIT-licensed geometry gives identical icons everywhere, scales perfectly at every DPI, and is tintable with our brush tokens. The MIT notice goes into the third-party notices file (Deployment).

Rules:

- Sizes: 16 (in compact/regular controls, grid cells, badges, status bar), 20 (nav rail, large buttons, input adornments), 24 (XL buttons, banners, blocking states), 48 (empty and blocking states only).
- Source the matching size variant of each icon (the family ships 16/20/24/48 drawings); do not scale a 24 drawing down to 16.
- Icons inherit `Foreground` of their control; no multicolor icons.
- Only icons from this family. No emoji, no Unicode symbols as icons, no hand-drawn paths (Taste + Impeccable ban).
- Icon-only buttons are allowed only in grid rows and toolbars and must have `AutomationProperties.Name` and a tooltip that includes the shortcut.
- Keep a curated list (about 60 icons) in `Icons.xaml` with semantic keys (`Icon.Search`, `Icon.Barcode`, `Icon.Cart`, `Icon.Warning`, `Icon.Lock`, `Icon.Printer`...), never the upstream file names in views.
- **RTL mirroring is declared per icon, not per use.** WPF mirrors every `Path`/`Image` under `FlowDirection="RightToLeft"`, which would flip a barcode or a check mark. The `Icon` control therefore renders with `FlowDirection="LeftToRight"` by default and mirrors only when its catalog entry sets `MirrorInRtl=True`. The directional list is in §13.4.

---

## 7. Components

Common state vocabulary for every interactive component: **Default, Hover, Pressed, Focused (keyboard), Disabled, Loading, Error** (where the state can occur). Hover never is the only affordance (touch screens have no hover).

### 7.1 Buttons

Variants (all share the size table in §4.2 and radius 4):

| Variant | Default | Hover | Pressed | Disabled | Use |
|---|---|---|---|---|---|
| Primary | Fill `Accent`, text white | Fill `Accent.Hover` | Fill `Accent.Pressed` | Fill `Surface.Disabled`, text `Text.Disabled`, no border | The one main action on a surface (Save, Pay, Complete sale). Max one per surface. |
| Secondary | Fill `Surface.Base`, 1 px `Border.Control`, text `Text.Primary` | Fill `Surface.Hover` | Fill `Surface.Pressed` | as Primary disabled | Everything else that is a real action (Cancel, Export, Qty). |
| Danger | Fill Danger `#B42318`, text white | `#962015` | `#7C1A11` | as Primary disabled | Confirming a destructive/financial action inside a confirmation dialog. Never as a first-level button on a page. |
| Ghost | Transparent, text `Accent` | Fill `Accent.Subtle` | Fill `#D5DFF8` | Text `Text.Disabled` | Tertiary, toolbar, "Clear filters", links inside text. |
| Function (Register) | Secondary Large + key-cap in top-left corner | as Secondary | as Secondary | as Secondary + lock icon when restricted | Register action grid. |

Focused (all variants): 2 DIP ring `Brush.Focus` drawn outside the button with a 2 DIP gap (total 4 DIP outset), radius 6. Implemented as the global `FocusVisualStyle` (keyboard focus only, as WPF does by default). Mouse and touch clicks do not show the ring.

Loading: label stays, a 16 px indeterminate progress glyph replaces the leading icon, button becomes non-interactive, width does not change. Used for Save, Complete sale, Backup now.

Content rules: verb-first labels, 1 to 3 words ("Complete sale", "Save product", "Open shift"); Arabic labels use the verbal noun (masdar) form, e.g. "إتمام البيع" (§13.10). One label per intent across the whole app ("Cancel sale" everywhere, never "Void sale" in one place and "Abort" in another), enforced by shared `Common.*` resource keys. Access keys (`_Save`) on dialog and form buttons **in English only**: Arabic labels carry no access keys, because Alt+letter depends on the active keyboard layout; keyboard parity in Arabic comes from Tab/Space, Enter/Esc and the layout-independent shortcuts (§13.9). Button order (Windows convention): end-aligned, primary first then Cancel: `[Save product] [Cancel]` at the right in LTR; WPF mirrors it to `[Cancel] [Save product]` at the left in RTL (primary still first in reading order).

### 7.2 Text input

- Height 36 (Large 48), padding 12 h, radius 4, fill `Surface.Base`, border 1 px `Border.Control`.
- Hover: border `Border.ControlHover`.
- Focused: border 2 px `Accent` (inner 1 px added via a second border so text does not shift). Caret `Text.Primary`, selection fill `Accent` at 30%.
- Error: border 2 px Danger, error icon 16 px at right inside the field, message below (§7.12).
- Disabled: fill `Surface.Disabled`, border `Border.Subtle`, text `Text.Disabled`.
- Read-only: fill `Surface.Canvas`, border `Border.Subtle`, text `Text.Primary`, still focusable and selectable (for copying).
- Placeholder uses `Text.Muted` (5.91:1). Placeholders are hints, never labels.

### 7.3 Money and quantity inputs (`MoneyBox`, `QuantityBox`)

Custom controls deriving from `TextBox`:

- Right-aligned, tabular figures, `Type.Body` (Regular) or `Type.BodyLarge` (Large). The editing area is always `FlowDirection="LeftToRight"` and **physically right-aligned in both languages** (same rule as numeric grid columns, §13.6); only the control's position in the layout mirrors.
- Currency symbol is a non-editable adornment positioned per the store's currency setting (prefix or suffix); the symbol is not typed or parsed. Prefix/suffix are **physical** (prefix = left of the digits) in both languages, so a price looks the same on screen, receipt and report (§13.5).
- Decimal places from the store currency's minor units (e.g. 2 or 0); quantities up to 3 decimals only if the product is sold by weight, otherwise integers.
- Select-all on focus (keyboard and mouse), so typing replaces.
- Accepts both the culture decimal separator and `.`; rejects letters at input; formats with group separators on commit (focus lost/Enter), not while typing.
- No spinner arrows. In `QuantityBox`, Up/Down change by 1 (or by 0.1 kg step for weighed products).
- Validation on commit: range and precision errors show as inline errors; the value is never silently rounded. Rounding strategy follows `DATABASE.md` (AwayFromZero at line level).
- Negative values are allowed only where the domain allows them (e.g. variance display is read-only; inputs are non-negative by default).

### 7.4 Search box

- Text input with 16 px search icon on the left and a Clear (x) ghost button on the right when not empty; Esc clears, second Esc leaves the field.
- Debounce 200 ms; results appear in the page's own grid (list pages) or in the Register search panel; no floating results popup except combo-style pickers.
- Placeholder names the searchable fields: "Search by name, SKU or barcode". `AutomationProperties.Name="Search products"`.
- A scanned barcode into a list page's search box (detected per §10.4) opens the exact product if exactly one match.
- **Mixed scripts:** the query may be Arabic or Latin. The input's reading direction follows the first strong character typed (§13.8); the search icon sits at the UI start edge and Clear at the end edge (both mirror with the layout). Arabic matching is normalization-tolerant (alef variants, taa marbuta, alef maqsura, tatweel and diacritics are folded; rule owned by `DATABASE.md`), so "احمد" finds "أحمد". Placeholder: "Search by name, SKU or barcode" / "ابحث بالاسم أو رمز الصنف أو الباركود".

### 7.5 ComboBox and pickers

- Closed: like text input with a 16 px chevron. Height 36 (48 in Register/Payment).
- Popup: `Surface.Base`, 1 px `Border.Control`, radius 6, `Elevation.Popup`, item height 32 (48 in Register), max height 320 with scroll.
- Item states: hover `Surface.Hover`, selected `Surface.Selected` + check icon, keyboard-focused item has the focus outline.
- Short fixed lists (< 8 items, e.g. payment source, unit): non-editable combo. Large lists (customers, suppliers, categories): editable picker with type-ahead filtering, "No matches" row, and optional "Create new..." row when permitted.
- Checkboxes, radio buttons: 20 px glyph, `Border.Control` outline, checked fill `Accent` with white check; label clickable; row height 36 (48 in Register dialogs). Toggle switches are not used (a checkbox is clearer for "saved on Save" semantics); an Enabled/Disabled device switch (§8.8) is therefore a checkbox whose label names the device ("Use a receipt printer").
- **Radio list:** a vertical group of radio rows for 2 to 5 mutually exclusive, labelled choices that need to be read (Open drawer reasons, drawer connection). Arrow keys move and select within the group, Tab leaves it. With no default selection, the group is one Tab stop and Up/Down or Space select the first choice. Optional helper line per option in `Type.Caption`, `Text.Muted`, under its label. Mirrors in RTL (glyph at the right).

### 7.6 DataGrid (tables)

One templated `DataGrid` style for all tables. Structure:

- Header: fill `Surface.Panel`, `Type.Body.Strong` in `Text.Secondary`, bottom border 1 px `Border.Control`, height per §4.2. Sortable headers show a 12 px arrow for the active sort; header is a button (keyboard: focus header, Space to sort).
- Rows: fill `Surface.Base`, 1 px bottom divider `Border.Subtle`, no vertical grid lines, no zebra striping.
- Cell padding: 8 h (dense), 12 h (regular, cart).
- Text columns aligned to the UI start edge (left in LTR, right in RTL). **Numeric columns physically right-aligned in both languages, header too**, `Grid.Cell.Numeric` style (tabular, lining, LTR run); in RTL the column *order* mirrors (line total becomes the leftmost column) but digits inside each cell stay flush right so decimal points and units line up (rationale §13.6). Money columns show no currency symbol per cell; the header states the currency when it is not obvious (e.g. "Price (USD)" / "السعر (USD)"). Dates: store's short date format (numeric, Western digits, Gregorian), fixed width, LTR run; times per the store time format.
- User-entered text cells (product, customer, supplier names) use auto direction (§13.8): shaped in their own script's direction, aligned to the UI start edge.
- Negative amounts: minus sign + `Money.Negative`.
- Hover: `Surface.Hover`. Selected: `Surface.Selected`. Keyboard-focused row (read-only grids, full-row selection): additional 1 px inset outline `Brush.Focus` (so selection is not signalled by the 1.26:1 fill alone). Editable grids use a focused-cell outline 2 px `Focus` instead.
- Status columns use badges (§7.10), not colored text.
- Row actions: an "Actions" column with icon buttons is avoided; primary row action = Enter/double-click opens detail; secondary actions live in the page toolbar acting on the selection and in a context menu (Shift+F10 / Menu key).
- **Empty state:** inside the grid body, centered in the top third: 48 px icon in `Text.Muted`, one-line heading `Type.BodyLarge.Strong`, one sentence what to do, one Secondary button when there is an action ("Add product"). Separate copy for "no data yet" vs "no results for these filters" (the latter offers "Clear filters").
- **Loading:** after 300 ms, 8 skeleton rows (bars of `Surface.Panel` at the column widths). No spinner overlay.
- **Error:** inline Danger alert above the grid body ("Couldn't load sales. The database didn't respond.") with Retry; previous data stays visible but marked stale via the alert.
- Performance: row and column virtualization with recycling on; large sets (sales history, audit log, stock movements) are paged server-side (page size 100, "Showing 1-100 of 4,312" + Previous/Next) so the UI never loads unbounded rows.
- Column widths: fixed for numbers/dates/status, star for the main text column; user resizing allowed in back office; column sets are not user-configurable in V1.
- Totals row (reports): pinned below the grid, top border 1 px `Border.Control`, `Type.Body.Strong` values aligned to their columns.

### 7.7 Forms and layout

- Labels above inputs (`Type.Body.Strong`, `Text.Primary`), 4 DIP label-to-input gap, 16 DIP between fields, 24 DIP between sections, section heading `Type.BodyLarge.Strong` with 24 above / 8 below.
- Single column, max width 560 DIP for text fields. Short related fields sit side by side in a 2-column row (Price and Average cost (read-only, §9.10); Sale unit and Min stock), each min 160 DIP. In RTL the pair mirrors (first field on the right).
- Field direction by type (§13.8): names/notes/addresses auto; barcode, SKU, phone, email, username, password, reference codes, money and quantities fixed LTR.
- Mark optional fields with "(optional)" in the label; required is the default and gets no asterisk.
- Helper text below the field, `Type.Caption`, `Text.Muted`.
- Action bar: bottom of the form, pinned (does not scroll away), right-aligned `[Save] [Cancel]`, `Surface.Base` with a 1 px top border. Ctrl+S saves, Esc cancels (with an unsaved-changes confirmation only if the form is dirty).
- Editing pattern: list page -> detail/edit page in the same shell (breadcrumb "Products / Coca-Cola 330 ml"). Side panels/drawers are not used for full entity editing in V1.
- Cards are allowed only for: the dashboard's grouped figures (Phase 12, decided there) and the login panel. Never nested; never as the default container for form sections (use headings and spacing).

### 7.8 Dialogs

**Use a dialog only for:**

1. Confirming destructive or financial actions: Cancel sale (non-empty cart only; see below), Process refund, Close shift (shows expected vs counted), Restore backup, Deactivate user, Discard unsaved changes.
2. Protected authorization: manager approval (for `sales.discount.override`, `cash.drawer.open` and `sales.draft.void` for Cashiers, and other override-eligible actions in `SECURITY.md` §7.2) and step-up re-authentication (`SECURITY.md` §6.5; e.g. Correct average cost, §9.10). The approver enters **username + password**; there is no PIN in V1 (D13). Approval and step-up are always a **section inside the dialog that needs them** (reason + approval, or form + password), never a second stacked dialog (B10).
3. Short, blocking choices that cannot live inline: the unfinished-sale prompt when a draft belongs to another user (§9.8; also covers the switch-user case, `SECURITY.md` §6.4). Barcodes are unique store-wide, so a scan never needs a "which product?" choice.

**Cancel sale (F9) confirmation (U12).** On an **empty cart F9 does nothing**: no dialog, no message, no audit row. On a non-empty cart: title "Cancel this sale?", body "7 items, 44.68, will be removed. Nothing is recorded as sold. The saved copy of this cart is deleted too.", buttons Danger "Cancel sale" / safe "Keep sale". Confirming writes `cart.cancelled` (cashier, time, line count, quantity, approximate total; exact metadata `{cartId, itemCount, quantityTotal, approxTotal, currency, reasonCode?}` in `SECURITY.md` §13.1); the dialog says nothing about auditing (it is not a threat to the cashier, it is the record). **Reason slot: placeholder.** The dialog reserves an optional reason area between the body and the buttons; whether it is shown, which reasons it offers and whether one is required is a **Phase 7 decision made with Taste + Impeccable** (the audit schema already carries an optional `reasonCode`). If Phase 7 adds it, it reuses the Open drawer radio-list pattern (§9.9) so the two reason dialogs behave the same.

Not dialogs: payment (inline panel, §9.4), product search at checkout (inline panel), errors (inline/status bar), success messages (status bar).

Spec:

- In-window overlay (content layer above a `Scrim`), not a separate OS `Window`. Keeps full-screen Register intact, keeps focus trapped reliably and works on touch.
- Width 440 (confirmation) or 560 (form dialog); padding 24; radius 6; `Elevation.Dialog`.
- Title `Type.Title` phrased as the action/question ("Cancel this sale?"), body `Type.BodyLarge` stating the consequence with specifics ("7 items, total 44.68, will be removed. Nothing is recorded as sold."), then buttons right-aligned.
- Destructive confirmation: danger button names the action ("Cancel sale"), safe button names the alternative ("Keep sale"). **Initial focus is on the safe button; Enter and Esc both choose the safe option.** The destructive action needs a click/tap, its access key (Alt+C, English UI only), or Tab to it + Space (both languages).
- Focus is trapped (`KeyboardNavigation.TabNavigation="Cycle"`), restored to the invoking element (or scan box in Register) on close.
- Dialog open/close is announced to UI Automation (window pattern on the overlay root, `AutomationProperties.Name` = title).

### 7.9 Status bar messages (instead of toasts)

No floating toasts (they cover the cart and the grid). All transient feedback goes to the **status bar message region** (bottom start of shell and Register: left in LTR, right in RTL):

- Success/info: icon + one sentence, auto-clears after 6 s ("Product saved." / "Receipt S-000123 printed.").
- Warning/error: icon + sentence + optional action link, persists until dismissed or replaced by a newer message of equal or higher severity ("Receipt didn't print: printer is offline. Retry print").
- Undo appears here for reversible quick actions ("Removed Coca-Cola 330 ml. Undo (Ctrl+Z)").
- Exposed to Narrator via `AutomationProperties.LiveSetting` (Polite for success/info, Assertive for errors) and a `LiveRegionChanged` automation event.

End side of the status bar: persistent system indicators (last backup age, DB state when degraded, and hardware as below). Each is a small icon + short text; clicking opens the related settings page if permitted.

**Hardware indicators follow the effective device state (U10).** A device that is not in use leaves no trace on screen: it is a store choice, not a fault.

| Device state | Printer indicator | Drawer indicator |
|---|---|---|
| Disabled | None | None |
| Enabled, healthy | "Printer ready" (Neutral) | None (the drawer has no idle status) |
| Enabled, failing | "Printer offline" (Warning), plus the persistent Retry print message after a failed receipt | Persistent Warning message after a failed opening (`CashDrawerUnavailable`, §9.5) |
| `ConfigurationError` (U15: invalid, missing or unreadable settings; drawer through a disabled printer) | Persistent Warning: "Receipt printer configuration is invalid…" (`Hardware.Notice.ReceiptPrinter.*`) | Persistent Warning: "Cash drawer configuration is invalid. Cash drawer functions are unavailable until the configuration is corrected." or the dependency text (`Hardware.Notice.CashDrawer.*`). Link to Settings → Hardware only with `settings.device.manage`; otherwise "Ask a manager to check Settings → Hardware." |
| `Unavailable` (U15: not responding, or drawer whose printer is not ready) | "Printer offline" (Warning); sales still complete | Persistent Warning explaining the dependency or that the drawer is not responding; use the drawer key |

### 7.10 Badges

- Height 20, padding 8 h, radius 4, `Type.Caption.Strong`. Subtle background + matching foreground from the status table (e.g. Warning: `#FFF0D2` / `#8A5300`).
- Variants: Neutral (`Surface.Panel` / `Text.Secondary`), Info, Success, Warning, Danger.
- Always text (optionally with a 12 px icon). Never a bare colored dot.
- Examples: "Low stock", "Inactive", "Refunded", "Closed", "Restricted".

### 7.11 Alerts and banners

- **Inline alert** (inside a page or panel): subtle status background, 16 px icon, `Type.Body` text, optional action button (Ghost) at the right, 1 px border in the status foreground at 30%. Full width of its container. No thick colored left borders (Impeccable ban).
- **Shell banner** (license states only, §8.4): full window width, 40 high, 24 px icon, one line of text, action button at the right; colors from the license table.
- Never stack more than one shell banner; the most severe license state wins.

### 7.12 Validation messages

- Validate on commit (field loses focus or Enter) and on Save; never on each keystroke (except format rejection in numeric boxes).
- Message below the field, `Type.Caption`, Danger foreground, 16 px error icon, linked to the input via `AutomationProperties.HelpText` (and `Validation.Errors` for the automation peer).
- On Save with errors: focus moves to the first invalid field; a summary inline alert appears at the top only when there are more than 3 errors or errors outside the viewport.
- Copy names the problem and the fix: "Barcode 5449000000996 is already used by Coca-Cola 330 ml." not "Invalid value".

### 7.13 Navigation rail (back office)

See §8.2.

### 7.14 Key-cap hint (`KeyHint`)

Small inline element showing a shortcut: `Type.Caption.Strong`, `Text.Secondary`, 1 px `Border.Control`, radius 4, padding 4 h, height 18. Used on Function buttons, the shortcut hint bar and tooltips. Tooltips always end with the shortcut ("Pay (F12)" / "دفع (F12)"). Key names are **never translated and always LTR** ("F12", "Ctrl+B", "Del", "Esc"): they name physical keycaps, which are printed in Latin on Arabic keyboards too. The KeyHint's position mirrors (top-start corner of a Function button: top-left in LTR, top-right in RTL); its text does not.

---

## 8. Application shell

### 8.1 Two modes, one window

The app has one main window with two top-level modes:

1. **Register** (checkout): full-window, no nav rail, its own compact header. Optimized for the cashier. Optionally full-screen/kiosk (setting).
2. **Back office**: shell with a nav rail at the start edge (left in LTR, right in RTL) + page content. For managers/owners and for cashiers' permitted read screens.

**Decision rationale:** a shell page for checkout would waste 200+ DIP of width on a rail the cashier never uses and invite accidental navigation mid-sale; a separate window would complicate focus, dialogs and license gating. One window with a mode switch keeps state (the open cart survives a quick look at the product list) and makes the Register the cashier's default "home".

- Users whose role has `sales.create` land in **Register** after login; others land in the **Dashboard** (if `dashboard.view`) or the first permitted page.
- Switch: `Ctrl+B` "Back office" from Register, `Ctrl+R` "Register" from back office (F12 is reserved for Pay inside Register; see §10). The cart in progress is kept in memory while switching; the rail's Register item shows a "1 open sale" badge.

### 8.2 Back-office layout

```
+------------------------------------------------------------------------------------------+
| [logo] Main St. Store      Products                      Shift open 08:02 | Rana Khoury v |  48 top bar
+------------------------------------------------------------------------------------------+
| (license banner, only when not Full)                                                     |  40
+--------------+---------------------------------------------------------------------------+
| Register  ^R |  Products                                              [Add product]      |
|              |  [Search by name, SKU or barcode      ] [Category v] [Status v]           |
| Sales        |  +---------------------------------------------------------------------+ |
| Returns      |  | Name                    SKU      Category   Price   Stock  Status   | |
| Products     |  | ...                                                                  | |
| Inventory    |  +---------------------------------------------------------------------+ |
| Purchases    |                                                                          |
| Suppliers    |                                                                          |
| Customers    |                                                                          |
| Expenses     |                                                                          |
| Cash & shifts|                                                                          |
| Reports      |                                                                          |
| Dashboard    |                                                                          |
| ------------ |                                                                          |
| Settings     |                                                                          |
| Users        |                                                                          |
| Audit log    |                                                                          |
| Backup       |                                                                          |
| License      |                                                                          |
+--------------+---------------------------------------------------------------------------+
| Product saved.                                   Printer ready | Last backup 2 h ago     |  28 status bar
+------------------------------------------------------------------------------------------+
```

- Product import (CSV) is **not in V1**; it is a future feature (the untrusted-input rules in `SECURITY.md` §8 would apply), so the Products page has no Import action.
- **Nav rail:** start edge (left in LTR, right in RTL), 216 DIP wide (184 in compact layout), `Surface.Panel`, items 40 high with 20 px icon + `Type.Body` label, grouped with a 1 px divider (Operations above, Administration below). No collapse-to-icons mode in V1 (labels beat memorized icons for occasional users). Active item: `Surface.Selected` fill, `Accent` icon (Filled), `Type.Body.Strong` text. Keyboard: `Ctrl+1..9` jump to the first nine items in order; arrow keys move within the rail.
- Items appear only if the user holds the corresponding view permission (e.g. `products.view`, `audit.view`). Order is fixed.
- **Top bar (48):** store name, current page title (`Type.Title` lives in the page header, the top bar shows only breadcrumb context), right side: **shift indicator** ("Shift open 08:02" or "No open shift", Warning badge when the shift has been open more than 16 h), **license chip** when not Full ("Expires in 12 days" / "Grace: 5 days left" / "Restricted"), **user menu** (name + role; Lock `Ctrl+L`, Sign out, Change password, **Language** submenu "English" / "العربية", §13.11).
- **Page header:** `Type.Title` page name at the start edge; page-level actions at the end edge (one Primary max). Filters row below. Content area padding 24.
- **Status bar (28):** message region at the start edge; backup age, DB state and the hardware indicators (only for enabled devices, §7.9) at the end edge. The wireframe's "Printer ready" appears only when a receipt printer is enabled.

**Back office in RTL (Arabic).** The whole shell is one `FlowDirection="RightToLeft"` tree at the window root, so WPF mirrors it without per-view work: rail on the right with icons to the right of labels; page title at the right, page actions and the Primary button at the left; filters flow right to left; breadcrumb reads "المنتجات ‹ Coca-Cola 330 ml" with a mirrored chevron; the vertical scroll bar moves to the left edge; status messages at the right, system indicators at the left; form action bars end-aligned to the left. What does not mirror: digits and money inside cells (§13.6), non-directional icons (§13.4), key-caps, LTR fields (§13.8). `Ctrl+1..9` still counts rail items top to bottom.

### 8.3 Register header (compact, 44)

Store name | "Register" | shift indicator | cashier name + role (this is the **user menu**: Lock, Sign out, Change password, Language) | license chip (if not Full) | keyboard input-language chip | clock (HH:mm) | "Back office Ctrl+B" ghost button (only if the user has any back-office permission). Order runs from the start edge; it mirrors in RTL.

- **Keyboard input-language chip** ("EN" / "AR", `Badge` Neutral): shown only when Windows has more than one input language installed. It is read-only and mirrors `InputLanguageManager.Current.CurrentInputLanguage`, because in kiosk mode the Windows taskbar indicator is hidden and cashiers typing a product name need to know which script Alt+Shift / Win+Space has selected. It is independent of the UI language (§13.11) and has nothing to do with scanning (scans are layout-independent, `ARCHITECTURE.md` §11.5).

### 8.4 License status and restricted mode

Mapping from license modes (baseline; behavior owned by `LICENSING.md`):

| Mode | Shell banner | Chip | Register | Write actions elsewhere |
|---|---|---|---|---|
| Full | none | none | normal | normal |
| Warning | Subtle warning banner: "Your license expires on 14 Oct 2026. Renew license" (dismissible per day) | "Expires in N days" (Warning badge) | normal | normal |
| Grace | Warning fill banner: "Your license expired on 14 Oct 2026. Selling continues for N more days. Renew license" (not dismissible) | "Grace: N days left" (Warning) | normal + banner inside Register header area | normal |
| Restricted | Restricted banner: "License expired. Selling and stock changes are paused. Your data is safe and viewable. Renew license" | "Restricted" (Danger) | Blocking state (below) | Visible but disabled with lock icon + tooltip "Paused: license expired" |
| Restricted (suspected clock rollback) | Restricted banner: "The system clock looks wrong, so selling is paused. Check the date and time, then restart YourPOS. Details" | "Restricted" | Blocking state | as above |
| Invalid (no license, device mismatch, bad file) | Restricted banner with the reason in plain language and "Open license screen" (first run: the Activation screen, `LICENSING.md` §9.1) | "License problem" (Danger) | Blocking state | as above (same allow-list as Restricted, D7) |

Register blocking state in Restricted/Invalid mode: replaces the scan/cart area with `Type.TitleLarge` "New sales are paused", one sentence of reason, Primary "Renew license" (if `license.manage`) or text "Ask the store owner to renew the license." An open cash session can still be closed from this state ("Close shift" Secondary); **when a receipt printer is enabled** the last receipt can be reprinted (F7), per D7; and **when a cash drawer is enabled** it can be opened ("Open drawer" Secondary, F11, needed to count cash before closing; U5/U11, §9.9). With a device disabled its button is absent (U10). If an unfinished sale is saved (U4), one line under the reason says so: "An unfinished sale (7 items) is saved. It comes back when selling resumes." with a Ghost "Clear saved sale" (Clear is allowed in Restricted; Complete is not).

**What stays enabled in Restricted/Invalid** (authoritative list: `LICENSING.md` §6.2; D5–D7, R1, R9): sign in/out, lock, change own password, regenerate recovery code; manager approval and step-up dialogs; all viewing, reports, dashboard, CSV export and "Verify inventory"; Back up now and Verify backup; receipt reprint and Retry print (printer enabled only); Close shift (an already-open session only); License screen actions (renew/import, clock reset, request code); machine settings (Settings → Hardware: printer, drawer, scanner, sounds, Test print and Test drawer; receipt layout; backup folder/schedule — `settings.device.manage`); Open drawer only while the drawer is enabled; clearing the own unfinished sale and voiding another user's draft (`sales.draft.void`, U13); and in Users only **Reset password, Unlock, Disable**. Everything else that writes (new sale, return, purchase, stock adjustment, average-cost correction, product/category/customer/supplier edits, expenses and expense void, cash in/out, open shift, business settings, create user, role changes, restore) is shown disabled with the lock icon and "Paused: license" tooltip.

Rule P9: blocked actions stay visible and disabled with the reason; never hide them (users would think features vanished). Exception: menu/rail items for areas the user has no permission to see at all are hidden.

### 8.5 Permission-disabled actions

Disabled for missing permission shows a lock icon and a tooltip "Requires Manager permission" (role name from `SECURITY.md`). Where a manager-approval flow exists (discount override), the action stays enabled and opens the approval dialog instead.

### 8.6 Database unavailable

The app is offline by design; there is no connectivity indicator. The only infrastructure state shown is the **local database**:

- At startup, if PostgreSQL is unreachable: full-window blocking state (no shell): 48 px icon, "Can't reach the YourPOS database", one sentence ("The database service on this computer isn't responding. It may still be starting."), automatic retry every 5 s with visible countdown, Primary "Retry now", Ghost "Show details" (error category and time only, no connection string or stack trace, per CLAUDE.md §33/§34).
- During use: the status bar DB indicator switches to Danger "Database unavailable"; actions that need the DB fail with an inline error and keep user input (the cart stays in memory; forms keep values; the crash-recovery draft cannot be saved while the DB is down, which the draft-save warning states, §9.8). Complete sale shows its own error in the payment panel (§9.5).
- Recovery is automatic; a success message "Database connection restored." is posted.

### 8.7 Login and lock screens

Login: canvas background, centered 360-wide panel (`Surface.Base`, radius 6, the one permitted card), store name `Type.Title`, username + password (Large inputs, both fixed LTR), Primary "Sign in" (Large), error inline under the password. Below the panel (outside the card, centered): the **language toggle**, a two-segment control `English | العربية`, each segment labelled in its own language and script so it is findable by someone who cannot read the current UI language; Regular height 36, segments min 112 wide, current language shown as selected (`Surface.Selected` + check-free bold label), `AutomationProperties.Name` "Language / اللغة". Behavior in §13.11. Lock (`Ctrl+L`): same panel with the locked user preselected; the open cart survives the lock; the language toggle is hidden on the lock screen (the session keeps its language). Detailed identity rules belong to `SECURITY.md`; these screens get their own Taste + Impeccable pass in Phase 4.

#### 8.7a Phase 4 identity screens as built

All use Phase 3 styles and tokens only (no new styles or tokens): `Card.Login` for sign-in, forced password change and the lock screen; `Large` inputs, fixed left-to-right (`InputAssist.Direction=Ltr`) for username, password and codes; the error inline under the field that failed (`Field.Error`, assertive live region), the generic sign-in error under the password. The language toggle is two `Button` segments (the current one `Button.Primary`, the other `Button.Secondary`, each named in its own script, `Size.Segment.MinWidth`) below the card; the first-run wizard shows the same toggle in its header. First run is a single column on the canvas (no cards): `Form.SectionHeading`, one step at a time, "Step n of 4", Back secondary and the step's primary action `IsDefault`; the recovery code is a read-only `TextBox.Code.Large` with an "I have saved it" check that enables the final button. Users is a dense `DataGrid` with a toolbar (search, show disabled, actions for the selected row), a status `Badge` per row (Active success, Disabled neutral, Locked danger, Must change password warning) and the four states (skeleton, empty, no matches, error with retry). Roles is a role picker plus permission checkboxes grouped by area (`Form.SectionHeading`), Owner-reserved permissions disabled. Identity dialogs: Form chrome with the labelled fields and, where the action needs it, the "Your password" field above the actions; disable is a destructive confirm (danger primary, password field).

Taste/Impeccable review (static, translated to WPF): Taste's landing-page directives do not apply to these operational forms; its transferable gates were checked: one accent, one radius system via tokens, no decorative elements, no em dashes in copy, no cards inside cards, every state present. Impeccable audit: labels tied to inputs (`AutomationProperties.LabeledBy`), errors announced (live region), initial focus on the first input, Enter = primary and Esc = cancel in dialogs, destructive default is the safe button, no color-only status (every badge has text), copy states the consequence ("Their history is kept and you can enable the account again"). Not rendered here: **[Win]** review in EN and AR at 100/125/150 %.

### 8.8 Settings → Hardware (U10)

Primary goal: tell YourPOS which devices this PC actually has, and prove each one works, without having to understand devices the store does not own. The page replaces the former "Settings > Devices" name everywhere. It edits **machine-local settings** (`appsettings.machine.json`, `UpdateMachineSettingsCommand`), permission **`settings.device.manage`** (Owner, Manager), and stays fully usable in Restricted/Invalid mode (§8.4). Mechanics (effective states, adapters) are owned by `ARCHITECTURE.md` §15; this section is the screen.

**Layout.** Back-office settings page, single-column form (max 560, §7.7), page title "Hardware" / "الأجهزة", one helper line under it: "These settings apply to this computer only." Four sections in this order (most consequential first): **Receipt printer**, **Cash drawer**, **Barcode scanner**, **Sounds**. Pinned action bar `[Save] [Cancel]`, Ctrl+S / Esc (§7.7). Saved changes apply at once (no restart); status message "Hardware settings saved. They apply right away."

```
Hardware
These settings apply to this computer only.

Receipt printer                                        [Ready]      <- badge only when enabled
[x] Use a receipt printer
    Printer            [ EPSON TM-T20III Receipt        v ]
    Paper width        ( ) 80 mm   ( ) 58 mm
    [Test print]   Test page sent to the printer.

Cash drawer
[x] Use a cash drawer
    Connection         (o) Through the receipt printer
                           The drawer cable plugs into the printer.
                       ( ) Direct (separate device)
                           The drawer has its own USB or serial trigger.
    > Advanced signal settings                                       <- collapsed disclosure
    [Test drawer]  Opens the drawer and records it in the audit log.

Barcode scanner
    [Scanner test]  > Advanced detection settings

Sounds
[x] Play a sound for each scan and error

                                                    [Save] [Cancel]
```

**Receipt printer section.**

- Heading `Type.BodyLarge.Strong` with a status badge at the end edge **only when the saved setting is enabled**: "Ready" (Success), "Not responding" (Warning). Disabled shows no badge.
- Checkbox "Use a receipt printer" / "استخدام طابعة الإيصالات" (the Enabled/Disabled switch; checkbox per §7.5). **Unchecked (the fresh-install default):** the fields below collapse and one helper line replaces them: "Sales complete without printing. Reprint and Retry print are hidden." Nothing else is required and nothing is validated.
- Checked: **Printer** (non-editable combo of the Windows printers installed on this PC; required; if the saved name is no longer installed, inline error "This printer isn't installed on this computer. Choose another printer."), **Paper width** (radio pair `80 mm` / `58 mm`, default 80; values are LTR runs), and **Test print** (Secondary, `TestPrintCommand`).

**Cash drawer section.**

- Checkbox "Use a cash drawer" / "استخدام درج النقود". Unchecked (default): fields collapse; helper "The drawer is not opened automatically, and Open drawer (F11) is hidden."
- Checked: **Connection** radio list (§7.5): "Through the receipt printer" (default; helper "The drawer cable plugs into the printer.") or "Direct (separate device)" (helper "The drawer has its own USB or serial trigger."). **Direct** reveals **Port** (combo of the COM ports present, required).
- **Advanced signal settings** disclosure (collapsed by default; Ghost chevron row, Enter/Space toggles, chevron mirrors in RTL): **Pin** (radio `Pin 2` / `Pin 5`, default 2), **Pulse on** and **Pulse off** (`QuantityBox`, integer ms, defaults 100/100; ranges owned by `ARCHITECTURE.md` §15), and Ghost "Restore defaults". The disclosure stays collapsed on page open unless a value differs from its default or is invalid; then it opens and says why.
- **Test drawer** (Secondary, `TestCashDrawerCommand`), helper "Opens the drawer and records it in the audit log." (audited as `cash_drawer.opened` with the system-only reason `HARDWARE_TEST`, which never appears in the Open drawer dialog).

**The drawer-requires-printer dependency (error prevention, not an error after the fact).** The combination *drawer on + Through the receipt printer + printer off* is explained **the moment it appears** (unchecking the printer, or checking the drawer while the printer is off), as a Warning inline alert inside the Cash drawer section, directly under Connection:

> This drawer opens through the receipt printer. Turn on the receipt printer, or choose Direct connection.
> [Turn on receipt printer]  [Use direct connection]

- The two Ghost actions do exactly what they say: the first checks "Use a receipt printer" and moves focus to Printer; the second selects Direct and moves focus to Port. The alert disappears as soon as the combination is valid.
- Save stays enabled (§7.12: validate on Save), but **the invalid combination is never saved**: Save turns the alert to Danger, moves focus to it, and writes nothing (`Hardware.DrawerRequiresPrinter` maps to this same copy). The "Through the receipt printer" option is not disabled when the printer is off, because a disabled radio cannot say why.
- If the file was edited by hand into this state, the page opens showing the same alert, and the rest of the app treats the drawer as `ConfigurationError` (`DrawerRequiresPrinter`; §7.9, §9.9).

**Diagnostics rules (both Test buttons).** A test uses the **saved** settings, so a Test button is enabled only when its device is enabled in the saved settings and its section has no unsaved changes; otherwise it is disabled with the helper "Save your changes to test them." (P9). The result appears inline to the end of the button, not in the status bar, because the user is looking there: success "Test page sent to the printer." / "Drawer opened."; failure "The printer didn't respond. Check that it's on, has paper and is connected." / "The drawer didn't open. Check its cable (or the port for a direct drawer), then test again." Test buttons show in-button loading (§7.1) and never block the page.

**Barcode scanner and Sounds.** The Scanner test (§10.4) and the detection timings (under an "Advanced detection settings" disclosure; canonical values in `ARCHITECTURE.md` §11.5) live here; so does the checkbox "Play a sound for each scan and error" with a Ghost "Play test sounds".

**Keyboard and RTL.** Tab order follows the sections top to bottom; Space toggles checkboxes; arrows move within radio lists; Enter/Space on a disclosure toggles it; Ctrl+S saves from anywhere on the page. In RTL the whole page mirrors (labels and checkboxes at the right, badges and test results to the left of their buttons); printer names, port names (`COM3`), `80 mm` and millisecond values stay LTR runs (§13.8).

**States to design and review (Phase 13/16, Taste + Impeccable, LTR and RTL):** fresh install (both off, the most common view for a shop without devices: two short sections, no warnings); printer only; printer + drawer through printer; drawer direct without printer; the dependency alert; a missing printer; Test print/Test drawer success and failure; no permission (page not in the rail, per §8.2); Restricted mode (fully enabled).

---

## 9. Checkout (Register) screen

Primary goal: add the right items and take payment in the fewest keystrokes, with the total readable by cashier and customer at a glance.

### 9.1 Zones

Zone positions below are given for LTR; in RTL every zone mirrors (start = right). See the RTL wireframe in §9.2.

1. **Scan zone** (top start): scan box (56 high, `Type.BodyLarge`, barcode icon, placeholder "Scan or type barcode, or F2 to search") + "last action echo" line under it (`Type.Body`, e.g. "Added Coca-Cola 330 ml, 1 x 1.50"). The scan box always holds focus.
2. **Cart grid** (left, fills height): columns `#`, Item (name 16 px + SKU/barcode 12 px muted on second line), Qty, Unit price, Discount (only when any line has one), Line total. Row 56. Newest line appended at the bottom, auto-selected, scrolled into view, highlighted with `Highlight.Added` fading out. The Register never shows a sale or receipt number for the cart in progress (U2): numbers exist only after Complete sale (§9.4).
3. **Customer strip** (top end): "Customer: Walk-in" or attached name + phone; "F4 Attach/Change" ghost.
4. **Total slab** (end column, dark `Surface.Slab`): item count and units, Subtotal, Discount (if any, as negative), Tax (if configured, with rate), then **Amount due** in `Type.Money.Total` white. Secondary lines `Type.Money.Medium` in `Text.OnSlab.Secondary`.
5. **Action zone** (end column, below slab): Pay (XL Primary, "Pay F12"), then a 2x3 grid of Function buttons (Large): Quantity F3, Discount F5, Customer F4, Remove Del, Reprint F7, More (menu: Cancel sale F9, Price check, Return F8, Open drawer F11). Maximum six visible secondary actions (cognitive load: at most about four to six choices at the decision point). **Hardware-dependent items (U10):** Reprint F7 is present only when a receipt printer is enabled; when it is absent, More moves into its slot and the sixth cell stays empty (the other four keep their positions, so muscle memory survives). Open drawer F11 is in the More menu only when a cash drawer is enabled; when the drawer is `ConfigurationError` or `Unavailable` (U15) it is listed but disabled with the reason, for example "The cash drawer opens through the receipt printer, which is turned off. Ask a manager to check Settings → Hardware." (P9).
6. **Shortcut hint bar** (bottom, 32, `Surface.Panel`): key-caps for the most used shortcuts (never F7 or F11 for a disabled device); end side DB status and the hardware indicators of §7.9 (status bar merged into this bar in Register). The wireframes below show the printer-enabled case; with the printer disabled, "Printer ready" and the Reprint button are absent.

### 9.2 Wireframe (1366 x 768 DIP, Register)

```
+----------------------------------------------------------------------------------------------------+
| Main St. Store  Register   Shift open 08:02   Rana Khoury, Cashier   [Grace: 5 days]  14:32  Back office ^B |  44
+---------------------------------------------------------------+------------------------------------+
| [|||] Scan or type barcode, or F2 to search                     | Customer: Walk-in     F4 Attach    |  56
| Added Coca-Cola 330 ml, 1 x 1.50                               +------------------------------------+
+---------------------------------------------------------------+|####################################|
|  #  Item                                 Qty   Price    Total  ||  7 items (9 units)                 |
|  1  Coca-Cola 330 ml                      2    1.50     3.00  ||  Subtotal                 42.25    |
|     5449000000996                                              ||  Discount                 -2.00    |
|  2  Bread, white 500 g                    1    1.25     1.25  ||  Tax 11%                   4.43    |
|     2000000012345                                              ||                                    |
|  3  Olive oil 1 L                         1   12.90    12.90  ||  Amount due                        |
|     ...                                                        ||                 44.68              |  (56 px, white on dark)
|  7  Apples, kg                        1.250    2.40     3.00  ||####################################|
|  >  (selected, newest)                                         | [          Pay         F12       ] |  64
|                                                                | [Quantity F3 ] [Discount F5 ]      |  48
|                                                                | [Customer F4 ] [Remove  Del ]      |  48
|                                                                | [Reprint  F7 ] [More ...    ]      |  48
+---------------------------------------------------------------+------------------------------------+
| F2 Search  F3 Qty  F4 Customer  F5 Discount  Del Remove  F9 Cancel sale  F12 Pay | Printer ready  |  32
+----------------------------------------------------------------------------------------------------+
  left column: star width (min 720)                                  right column: 400 fixed (360 compact)
```

**RTL (Arabic) wireframe, 1366 x 768 DIP.** Same zones, mirrored by the root `FlowDirection="RightToLeft"`. Arabic UI labels are shown as their English gloss because Markdown bidi rendering scrambles Arabic inside fixed-width drawings; the product "Bread, white 500 g" stands for an Arabic-script product name (rendered right to left in its cell, §13.8). Everything numeric is drawn exactly as it renders.

```
+----------------------------------------------------------------------------------------------------+
| Back office ^B  14:32  [AR]  [Grace: 5 days]  v Rana Khoury, Cashier   Shift open 08:02  Register  Main St. Store |  44
+------------------------------------+---------------------------------------------------------------+
|   Attach F4     Customer: Walk-in  |                    Scan or type barcode, or F2 to search [|||] |  56
|                                    |                               Added Coca-Cola 330 ml, 1 x 1.50 |
+------------------------------------+---------------------------------------------------------------+
|####################################|  Total   Price    Qty                                 Item   # |
|                 7 items (9 units)  |   3.00    1.50      2                     Coca-Cola 330 ml   1 |
|  42.25                   Subtotal  |                                              5449000000996     |
|  −2.00                   Discount  |   1.25    1.25      1                   Bread, white 500 g   2 |
|   4.43                    Tax 11%  |                                              2000000012345     |
|                                    |  12.90   12.90      1                        Olive oil 1 L   3 |
|                        Amount due  |                                                    ...         |
|              44.68                 |   3.00    2.40  1.250                           Apples, kg   7 |
|####################################|                                   (selected, newest)       <   |
| [ F12               Pay          ] |                                                                |  64
|     [ F5 Discount ] [ F3 Quantity ] |                                                                |  48
|     [ Del Remove  ] [ F4 Customer ] |                                                                |  48
|     [ ... More    ] [ F7 Reprint  ] |                                                                |  48
+------------------------------------+---------------------------------------------------------------+
| Printer ready | Pay F12  Cancel sale F9  Remove Del  Discount F5  Customer F4  Qty F3  Search F2  |  32
+----------------------------------------------------------------------------------------------------+
  left column (end): 400 fixed (360 compact)                          right column (start): star width (min 720)
```

What the RTL drawing fixes as rules:

- **Mirrors:** zone order (cart and scan box at the right, slab and actions at the left); grid column order (`#` rightmost, line total leftmost); the selected-row marker; labels in the slab at the right edge; Function-grid order (Quantity is first, so rightmost); key-cap position (top-start = top-right); hint-bar order (most-used key at the right); status text vs. indicators.
- **Does not mirror:** digits, decimal points, minus signs and the "1 x 1.50" echo token; numeric cells stay flush physical-right inside their columns (§13.6), which is why "3.00" and "12.90" align on the decimal point; barcodes/SKUs (`Type.Code`, LTR) sit at the start edge under the name; key names ("F12", "Del", "^B").
- **Slab values:** each slab row is label (start edge) + value in a fixed 160 DIP value cell at the end edge, digits flush right inside it, so Subtotal/Discount/Tax align on the decimal point in RTL exactly as in LTR. Amount due keeps its own centered/fitted block (§9.3).
- The customer faces the same slab from about 1 m; its position moving to the left in Arabic is fine because the amount is still the only dark block on screen (P2).

### 9.3 Total slab rules

- Amount due uses `Type.Money.Total` (56 Bold tabular, white). If the formatted amount does not fit the 352 DIP content width (large-denomination currencies, e.g. "99,999,999.00"), it scales down (Viewbox, `StretchDirection="DownOnly"`) to a floor of 40 DIP; below that it wraps never, truncates never: the slab grows in height instead.
- Currency symbol at `Type.Money.Medium` size beside the amount, not at 56, on the physical side given by `symbolPosition` in both languages (§13.5). The amount + symbol pair is one `FlowDirection="LeftToRight"` block.
- The amount updates instantly (no animation). `AutomationProperties.LiveSetting="Polite"` announces "Amount due 44.68" after changes settle (300 ms).
- Empty cart: slab shows "Amount due 0.00" in `Text.OnSlab.Secondary` and the cart shows the ready state (§9.7).

### 9.4 Payment flow (inline panel)

Pay (F12) is enabled when the cart has at least one line. It swaps the right column into the **Payment panel** (120 ms fade); the cart stays visible, dimmed to 60% and read-only; the scan box is disabled (scans are rejected with a status message "Finish or go back from payment before scanning.").

```
+------------------------------------+
| Payment                  Esc  Back |
|####################################|
|  Amount due               44.68    |  Money.Large on slab
|  Paid                      0.00    |
|  Remaining                44.68    |  OnSlab negative color while > 0
|####################################|
| [ Cash    Ctrl+1 ] [ Card  Ctrl+2 ] |  Large, selected = Primary style
| Amount received                    |
| [                        50.00  ]  |  MoneyBox Large, prefilled with remaining, selected-all
| [Exact] [45.00] [50.00] [100.00]   |  quick-tender (Large Secondary, next round-ups)
| Payment lines                      |
|  Cash                     50.00 x  |  48 rows, removable before completion
|####################################|
|  Change                    5.32    |  Money.Large, change color on slab
|####################################|
| [      Complete sale   Enter     ] |  XL Primary
+------------------------------------+
```

V1 scope:

- **Cash:** amount received defaults to remaining; quick-tender buttons: Exact, then the next three "round-ups" computed from the currency's `cashDenominations` setting (`DATABASE.md` §11). Change = received minus remaining, shown large in `Money.Change.OnSlab`.
- **Card:** recorded method only (the card terminal is standalone). Amount defaults to remaining and cannot exceed it; optional "Reference" field (terminal approval code, max 20 characters). No card numbers are ever entered or stored.
- **Split payment: in.** Enter commits the current method/amount as a payment line; remaining updates. A sale has **at most one Cash payment line** (domain rule, `ARCHITECTURE.md` §3.4): committing another Cash amount **merges** it into the existing Cash line (amount received and applied amount are added up; the line shows the total). After a Cash line exists, the next method defaults to **Card**; otherwise it defaults to Cash. Complete sale is enabled when remaining is 0 or cash overpays (change). Only cash can produce change.
- Out of V1: store credit, vouchers, on-account, foreign-currency tender (single currency per store; §18 item 4).
- **Complete sale** (Enter when enabled, or tap): button shows Loading; on success (commit per CLAUDE.md §13), the panel shows a 1.5 s success state in place ("Sale S-000123 completed. Change 5.32") while the enabled devices act in the fixed order commit → print (printer enabled) → open drawer (drawer enabled and the sale has a Cash line; attempted even if printing failed, §9.9). **The success copy never mentions printing**: the same sentence is correct with or without a printer, and a print or drawer failure is reported separately (§9.5), so the success state never promises something that did not happen. Then Register resets to an empty cart with focus in the scan box. The change amount stays visible in the echo line until the next scan ("Last sale S-000123: change 5.32") so the cashier can still read it while counting.
- **Receipt numbers appear only here (U2).** The number is allocated inside the Complete-sale transaction, so the first place it can appear is the success state; carts, the restored-draft banner, the Payment panel, the Cancel-sale dialog and the Register header never show a number or a placeholder like "Sale #—". A failed Complete shows no number (none was consumed). A print failure never changes the number (§9.5).
- Esc / Back returns to the cart with payment lines discarded. Payment lines are never persisted before Complete, not even in the crash-recovery draft (U4, §9.8); after a restore, tender is re-entered.
- RTL: the Payment panel mirrors like the rest of the end column (method buttons: Cash at the right; quick-tender order runs right to left starting with Exact); all amounts, including the MoneyBox, stay LTR and physically right-aligned.

### 9.5 Checkout error states

| Situation | Presentation | Recovery |
|---|---|---|
| Unknown barcode | Scan box border turns Danger; echo line: "No product with barcode 5449000000123." with error sound; the text stays selected so the next scan replaces it. Not modal. | "F2 Search" hint in the message; "Add product" link if `products.manage`. |
| Inactive product | Echo line warning: "Olive oil 1 L is inactive and can't be sold." | Manager reactivates in back office. |
| Out of stock / would go negative | Governed by the `inventory.allow_negative_stock` setting (D3, default **allow with warning**). Allowed: line is added with a Warning badge showing the resulting stock (e.g. "Stock −1") in the row and an echo warning ("Only 0 in stock. Sale will make stock negative."); non-blocking. Setting off: echo error and the line is not added (the server re-checks at Complete sale). | Allowed: none needed; negative items head the low-stock list. Blocked: receive stock or ask a manager. |
| Quantity invalid (e.g. decimal for unit product) | Inline error under the Quantity editor. | Correct value. |
| Discount above permitted limit | Discount editor shows the limit; exceeding opens Manager approval dialog. | Manager credentials or lower discount. |
| Complete sale fails (validation, DB) | Payment panel keeps all lines; inline Danger alert in the panel: "The sale wasn't saved. The database didn't respond. Nothing was recorded; you can try again." Button returns to enabled. | Retry; Back to cart. Never a partial sale (§13). |
| Printer failure after sale (printer enabled; `PrinterUnavailable`) | Sale is complete and keeps its number (success state still shown). Status bar persistent warning: "Receipt for S-000123 didn't print: printer is offline. Retry print". Printer indicator turns Warning. Next sale can start immediately. For a cash sale the drawer is still attempted (§9.9). | Retry print, or Reprint later (F7, permission `sales.receipt.reprint`). |
| Drawer didn't open after a cash sale or cash refund (drawer enabled; `CashDrawerUnavailable`) | Sale is complete and keeps its number. Status bar persistent warning, cause-specific: "Cash drawer didn't open: the printer isn't reachable. Open drawer (F11) or use the drawer key." (through printer) / "Cash drawer didn't open: the drawer device isn't responding. Open drawer (F11) or use the drawer key." (direct). | Open drawer F11 (§9.9) or the drawer's manual key. Never affects the sale. |
| Printer or drawer disabled | Not an error: nothing is printed or opened, no indicator, no message; Reprint F7, Retry print and Open drawer F11 are absent (U10). | None needed. |
| Drawer `ConfigurationError` / `Unavailable` (U15: invalid or unreadable settings, drawer through a disabled or not-ready printer, drawer not responding) | Selling works. Persistent status-bar Warning (§7.9); Open drawer visible but disabled with the explanation; no automatic opening. | Settings → Hardware (§8.8), or the drawer key. |
| Unfinished sale restored after a crash | Info banner above the cart; changed prices highlighted (§9.8). | Continue, or Cancel sale (F9). |
| Draft owned by another user | Blocking dialog (§9.8): cannot be continued by anyone but its owner. | Void (Manager/Owner, or Cashier with manager approval; audited) or Sign out. |
| Crash-recovery save failing | Status bar persistent warning (§9.8); selling continues. | Clears itself when the next save succeeds. |
| No open shift | Register blocking state: "Open a shift to start selling" + Primary "Open shift" (if `cash.session.open`) else "Ask a manager to open a shift." | Open shift flow (Phase 8). |
| Restricted license | Blocking state (§8.4). | Renew. |

### 9.6 Compact Register layout (window height < 700 or width < 1200 DIP)

Right column 360; cart rows 48 with the code line hidden (code available in tooltip and in the row's automation name); Money.Total 48; Function grid rows 48 unchanged (touch targets never shrink); shortcut hint bar shows the five most used keys only.

### 9.7 Ready state (empty cart)

Cart area: large barcode icon (48, muted), "Ready to scan", sub-line "Scan an item or press F2 to search." Last sale summary (number, total, change, and Reprint F7 when a printer is enabled) below it for 2 minutes after a sale. No marketing, no tips carousel.

### 9.8 Crash recovery and ownership of the active cart (U4, U13)

There is exactly one active cart and no parking (no "hold sale" action, F6 stays unassigned). The cart is saved as a draft on every mutation, off the UI thread (`ARCHITECTURE.md`/`DATABASE.md` own the mechanics). The design goal: recovery is visible and honest, and never slows scanning.

**Restore for the same user (normal case).** On Register load, if the draft belongs to the signed-in user and the current open shift, the cart comes back and an **inline Info alert** sits between the scan zone and the cart grid (not a shell banner; shell banners are reserved for license states, §7.11):

```
(i) Unfinished sale restored: 7 items, repriced at today's prices. 2 prices changed.   [Dismiss]
```

- Copy variants: no price changes: "Unfinished sale restored: 7 items, repriced at today's prices."; items removed: "…1 item was removed because it can no longer be sold: Olive oil 1 L." (inactive/deleted products are dropped at restore and named here, never silently).
- Each **price-changed line** gets a Warning badge "Price changed" / "تغيّر السعر" in the row and its second line reads "Was 1.40" (`Type.Caption`, `Text.Secondary`; the old price in an LTR run) instead of the barcode; the barcode moves to the row tooltip and automation name. Badge and line stay until the sale completes or the line is removed; they are facts about the line, not notifications.
- The alert does not take focus (the scan box keeps it, P1), is announced once (`LiveSetting="Polite"`), and disappears on Dismiss, on Complete sale, or on Cancel sale. Nothing about it blocks selling.
- Discounts come back as entered and are re-validated at Complete as usual (an over-limit discount opens the approval dialog then). Payments never come back; tender is re-entered (§9.4).
- The restored cart has **no receipt number** (U2).

**A draft belongs to the cashier who started it (U13).** It is restored only for its owner. Nobody else can continue, edit or take it over, not even with approval; there is no transfer in V1, so every sale's cashier is the person who rang it. Anyone else opening the Register (including after a switch user) gets the §7.8 case 3 blocking dialog (width 440) and **cannot sell until the draft is resolved**:

```
Unfinished sale by Rana Khoury
----------------------------------------------
Started          Today 14:32
Items            7
Approx. total    44.68   (at the prices then)

Only Rana Khoury can continue this sale. To sell now, sign out so
Rana can finish it, or void it. Nothing was sold or charged.

                          [Void sale]  [Sign out]
```

- Facts use the label-value pattern (no plurals, figures in LTR runs): owner (in the title), start time, line count, approximate total. "Approx." because the draft is not re-priced for someone who cannot continue it. No receipt number (U2).
- **Manager / Owner** (`sales.draft.void`): Danger "Void sale" and safe "Sign out" (initial focus; Enter and Esc choose it).
- **Cashier**: the Danger button reads "Void (manager approval)" / "إبطال (بموافقة المدير)". Choosing it expands the Manager approval section **inside the same dialog** (approver username + password, §7.8 case 2) and focus moves to the username; the Danger button becomes "Approve and void". Esc first collapses the approval section, then chooses Sign out. Wrong credentials show the standard inline approval error.
- If the signed-in user has any back-office permission, a Ghost "Back office" is added before the two buttons, so a manager who came for reports is not forced to void or sign out.
- Voiding deletes the draft, writes `cart.voided` (with the draft owner and, for a Cashier, the approving Manager), posts "Unfinished sale voided." and lands on an empty Register. Allowed in every license mode.
- **Own draft from a closed shift** (`ARCHITECTURE.md` §11.4): it is not another user's draft, so there is no dialog. The owner's cart is restored as in the normal case; if no shift is open, the Register shows the "No open shift" blocking state (§9.5) with one extra line "Your unfinished sale (7 items) is kept. It comes back when a shift is open." and a Ghost "Clear saved sale" (`VoidCartCommand`, own cart, no approval, audited `cart.voided`). Another user's draft from a closed shift follows the other-user rules above.

**Draft-save failure.** Never blocks scanning and never becomes a dialog. Status bar persistent Warning: "Couldn't save this cart for recovery. Selling continues, but if YourPOS closes unexpectedly this cart may be lost." It clears automatically on the next successful save (with a Polite info "Cart recovery is working again.").

**Restricted mode.** The draft is kept, Complete is blocked, Cancel sale / "Clear saved sale" is allowed (§8.4).

**Cancel sale (F9)** deletes the draft as well; its confirmation dialog, the empty-cart no-op and the audited `cart.cancelled` record are specified in §7.8 (U12).

### 9.9 Cash drawer (U5, U10, U11)

The drawer is **optional hardware** (U10). What the cashier sees depends only on the effective drawer state from Settings → Hardware (§8.8):

| Drawer state | Automatic opening | Open drawer (F11) |
|---|---|---|
| Disabled (default) | Never | Hidden from the More menu, the shortcut hints, the F1 sheet and the Register blocking state; **the key is inert** (no dialog, no message). |
| Enabled | After cash sales and cash refunds | Available as below. |
| `ConfigurationError` / `Unavailable` (U15) | Never | Visible in the More menu but **disabled**, with the reason, for example "The cash drawer opens through the receipt printer, which is turned off. Ask a manager to check Settings → Hardware." (P9). Pressing F11 posts the same sentence to the status bar. |

**Automatic.** After a committed sale with a Cash payment (or a return with a cash refund), the order is fixed: **commit → print (only if the printer is enabled) → open drawer (only if the drawer is enabled)**. The drawer is attempted **whether or not printing succeeded**, because change must be given. Card-only documents, print retries and reprints never open the drawer, and a document opens it at most once. No extra UI on success; the success state is enough. Failure: `CashDrawerUnavailable` status-bar Warning (§9.5 table); the sale is never affected.

**Manual "Open drawer"** (the "No sale" drawer open, drawer enabled):

- Entry points: **F11** in Register (all contexts except while a dialog is open or the Payment panel is committing), the More menu ("Open drawer F11"), and the Register blocking state for Restricted/Invalid (allowed in Restricted while the drawer is enabled, so cash can be counted before closing a shift). F11 sits apart from the frequent keys; an accidental press is harmless because the action needs a reason.
- **Dialog "Open cash drawer"** / "فتح درج النقود" (440 wide, §7.8):

```
Open cash drawer
----------------------------------------------
Reason
  [1] ( ) Give change
  [2] ( ) Check or count cash
  [3] ( ) Correct a payment mistake
  [4] ( ) Other

Note (optional)
[                                            ]

                         [Open drawer]  [Cancel]
```

- **Reason** is a radio list (§7.5) with 48-high rows (Register touch size) and **no preselected option**, so every audit row records a deliberate choice. The four reasons and their codes are fixed (`GIVE_CHANGE`, `CASH_CHECK`, `CORRECTION`, `OTHER`; labels from `DrawerReason.<CODE>` resources). Initial focus is on the group; **1–4** (top-row or numpad digits, bound to virtual keys so they work under an Arabic layout) select a reason directly, shown as key-caps before each label. The system-only `HARDWARE_TEST` reason (Test drawer, §8.8) is never offered.
- **Note**: Large input, auto direction (§13.8), 0–200 characters, label "Note (optional)". Selecting **Other** changes the label to "Note" (required) with helper "Say why the drawer is opened." and requires 3–200 characters; switching back to another reason makes it optional again and keeps what was typed. A character count appears under the field only from 180 characters.
- Primary "Open drawer", Secondary "Cancel". Enter submits from the radio group or the note. Validation on submit (§7.12): no reason → "Choose a reason." with focus on the group; Other without a note → "Add a short note (at least 3 characters) when the reason is Other." with focus on the note.
- **Cashier** (no `cash.drawer.open`): the same dialog with the Manager approval section below the note (approver username + password, §7.8 case 2), Primary "Approve and open". Reason, note and approval are one dialog, never two (B10).
- Result: status "Cash drawer opened." (info). Failure: inline error in the dialog, cause-specific ("The cash drawer didn't open: the printer isn't reachable. Check its power and cable, or use the drawer key." / "The cash drawer didn't open: the drawer device isn't responding. Check its cable, or use the drawer key.") with Retry; the dialog stays open and keeps the reason and note.
- Every attempt, successful or not, is audited as `cash_drawer.opened` with reason code, note, outcome and approver (the cashier never sees a mention of it in the dialog).

### 9.10 Cost display (U7)

- Products and Inventory show **"Average cost"** / "متوسط التكلفة", never "Cost" or "Last cost". In the product form it is **read-only**, next to Price, with helper "Updated automatically by purchases and returns." and a Ghost link "Cost history" (stock movements with their unit cost). Grids show it at the currency's minor units; the product detail and the grid tooltip show the full 4-decimal value (e.g. "1.2375"), because rounding it would mislead margin decisions.
- **Initial stock** entry requires **Unit cost** (MoneyBox, required, helper "Used to start the average cost."). Positive adjustments show, read-only, "Valued at the current average cost 1.2375"; negative adjustments and damage show no cost field (they do not change the average).
- A purchase line that changes the average shows, after receiving, "Average cost updated: 1.2000 > 1.2375" in the purchase detail (Phase 6 designs the screen).
- **Correct average cost (U14, Phase 5).** The only manual path to the average. A Ghost action "Correct average cost" / "تصحيح متوسط التكلفة" sits next to the read-only Average cost field on the product detail. It is enabled for the **Owner only** (`inventory.cost.correct`, not override-eligible); users who can open the product form but are not Owner see it disabled with "Requires Owner permission" (P9, §8.5); in Restricted/Invalid it is disabled with "Paused: license". It opens a 560-wide form dialog (§7.8 case 2):

```
Correct average cost: Olive oil 1 L
----------------------------------------------
Current average cost     1.2375
Quantity on hand         48

New average cost
[                                   1.3000 ]
Reason
[ Opening stock was entered at the wrong cost ]

Only future sales and stock postings use the new cost.
Past sales, their profit and the stock history are not changed.

Confirm with your password
[ •••••••• ]
                          [Correct cost]  [Cancel]
```

  - Current average (full 4 decimals) and quantity on hand are read-only facts. **New average cost** is a `MoneyBox` with 4 decimals, required, ≥ 0 (initial focus). **Reason** is required, 3–200 characters, auto direction. The consequence sentence is always visible (not a tooltip): historical sales and movement costs are never rewritten, which is what makes the action safe to offer.
  - Step-up re-authentication is a section inside the dialog (the Owner's own password, `SECURITY.md` §6.5), not a second dialog.
  - Validation: same value as the current average → "The new cost is the same as the current one."; missing reason → "Add a reason (at least 3 characters)."
  - Primary "Correct cost" (not Danger: it changes one number going forward and destroys nothing). Result: status "Average cost corrected: 1.2375 > 1.3000." The product detail updates in place; the correction is audited as `product.cost_corrected` and appears in the audit log, not in stock movements.

### 9.11 Line removal (U8)

Removing a line from the unfinished cart is one key with no dialog and no permission: **Del** removes the selected line when the scan box is empty (when it has text, Del edits the text, like Numpad +/-), or tap the row's Remove function. Feedback is the status-bar Undo ("Removed Coca-Cola 330 ml. Undo (Ctrl+Z)", 10 s). There is no manual unit-price override anywhere in the Register (Price column is not editable); a completed sale is never edited, only corrected by a return.

---

## 10. Keyboard map and scanner handling

### 10.1 Global (all modes)

| Key | Action | Notes |
|---|---|---|
| F1 | Keyboard shortcuts sheet (overlay listing this map) | Lists only what works on this PC: F7/F11 appear only for enabled devices |
| Ctrl+L | Lock | Cart survives |
| Ctrl+B | Back office (from Register) | If permitted |
| Ctrl+R | Register (from back office) | If `sales.create` |
| Ctrl+1..9 | Jump to nav rail item 1..9 | Back office |
| Ctrl+F | Focus page search box | Back office |
| Ctrl+S | Save current form | |
| Ctrl+N | New item on list pages (Add product, Add supplier...) | If permitted |
| Esc | Close overlay/dialog (safe option) > clear current search/scan text > nothing | Esc never cancels a sale or discards a saved record |
| Enter | Activate default action of the focused context | Never a destructive default |
| Shift+F10 / Menu key | Context menu on grid row | |
| Alt+letter | Access keys on buttons/fields in forms and dialogs | |

Avoided keys: **F10** (Windows reserves it for menu activation), **Alt alone**, **Ctrl+W/Ctrl+Q** (accidental close), Windows-key combinations.

### 10.2 Register

| Key | Action |
|---|---|
| (typing / scanner) | Goes to the scan box; Enter adds item |
| `n*` then scan/Enter | Quantity multiplier: "3*" then scan adds 3 |
| F2 | Search product panel (inline, replaces the cart area; Enter adds selected result, Esc returns) |
| F3 | Quantity of selected line (inline editor in the row) |
| F4 | Attach / change customer (inline picker in the customer strip) |
| F5 | Discount for selected line; Shift+F5 discount for whole sale |
| F7 | Reprint last receipt (`sales.receipt.reprint`). **Only when a receipt printer is enabled**; otherwise the key is inert and F7 appears nowhere (U10) |
| F8 | Return / refund mode (`returns.create`; flow designed in Phase 10) |
| F9 | Cancel sale: on a non-empty cart, confirmation dialog, audited `cart.cancelled`, also deletes the crash-recovery draft (§7.8, U12); on an empty cart, nothing happens |
| F11 | Open cash drawer (predefined reason, note required for Other; Cashier via manager approval; allowed in Restricted; §9.9). **Only when a cash drawer is enabled**: disabled drawer → key inert and hidden everywhere; `ConfigurationError`/`Unavailable` → visible but disabled with the reason (U10, U15) |
| F12 | Pay |
| F6 | Unassigned in Register (no parked sales in V1, U4). Not reused, so it stays free for a future feature. |
| Up / Down | Move cart selection (scan box keeps focus) |
| Numpad + / Numpad - | Increase / decrease quantity of the selected line (only when scan box is empty) |
| Del | Remove selected line, only when the scan box is empty; no confirmation, no permission (U8); Undo in status bar, Ctrl+Z, for 10 s |
| Ctrl+Z | Undo last line removal/quantity change (before payment only) |

Payment panel: Ctrl+1 Cash, Ctrl+2 Card, Enter commit amount / Complete sale when remaining is 0, Esc Back, Tab moves Method > Amount > Quick tender > Lines > Complete.

**Keyboard in RTL (Arabic UI) and with an Arabic keyboard layout.**

- **All shortcuts are identical in both UI languages.** They are bound as `KeyBinding`s on virtual keys (`Key.F12`, `Key.B` + Ctrl), never on typed characters, so Ctrl+B, Ctrl+S, Ctrl+Z, Ctrl+L work whether the active Windows keyboard layout is English, French or Arabic. The quantity multiplier `*` is accepted from the numpad (layout-independent) and from the typed character.
- **Arrow keys are physical.** Up/Down are unchanged. Left/Right in mirrored grids, the rail, segmented controls and quick-tender rows move to the visually adjacent element (Left = next item in RTL), which is WPF's native behavior under `FlowDirection="RightToLeft"` and what Arabic Windows users expect. In text boxes, Left/Right follow the text's visual order (native).
- **Tab order follows reading order:** right to left, then down, in RTL. It is the same logical order as LTR (WPF mirrors visually, not logically), so no per-language tab indexes exist.
- **Scanner input is always LTR and Western** regardless of UI language; the scan box is fixed LTR (§13.8) and detection is layout-independent (`ARCHITECTURE.md` §11.5, Scanner test in Settings → Hardware).
- The UI language switch has **no keyboard shortcut** on purpose: Alt+Shift and Win+Space already switch the *Windows input language*, and a similar app shortcut would be confused with it.

### 10.3 Focus management rules

1. Register: after any action (add, quantity edit committed, discount applied, dialog closed, customer attached, payment finished or cancelled) focus returns to the scan box. Clicking empty areas or the cart grid does not steal focus from the scan box (cart grid is `Focusable="False"` for pointer; selection is driven by Up/Down routed from the scan box).
2. Any printable keystroke in Register when focus is on a non-text element is routed into the scan box (window-level `PreviewTextInput`).
3. Back office: on page open, focus goes to the page search box (list pages) or the first field (forms). After Save, focus stays on the form's first field and a status message confirms.
4. Tab order follows visual reading order: top bar is skipped by default (reachable via F6 region cycling: rail > page header > content > status bar).
5. Dialog close restores focus to the invoker.
6. Focus is never lost to the window (no "focus on nothing" after a panel closes); a unit test asserts `Keyboard.FocusedElement` after each Register command.

### 10.4 Barcode scanner (keyboard wedge) coexistence

Assumptions: USB/Bluetooth HID scanners emulating a keyboard, configured to send an Enter suffix (documented in the setup guide). No scanner SDK in V1.

- **Keyboard layout:** the app does **not** rely on switching the input language (`InputLanguageManager`) to protect scans. The scanner must be set to a layout-independent or layout-compatible mode (documented in the setup guide), and **Settings → Hardware** (§8.8) offers a **Scanner test**: scan the printed reference barcode; the screen shows the received text next to the expected one, and flags garbled input (e.g. Arabic or AZERTY characters in place of digits) with the fix. `InputMethod.IsInputMethodEnabled="False"` stays on the scan box and barcode fields to keep IMEs out.
- **Detection (for routing, not validation):** the detector specification is canonical in `ARCHITECTURE.md` §11.5 (each inter-key interval ≤ `MaxInterKeyMs` 35 ms, whole burst ≤ `MaxBurstMs` 300 ms, at least `MinLength` 4 characters, Enter suffix; all machine settings under Settings → Hardware). This section only defines how detected scans are routed.
- **Register:** all input goes to the scan box regardless; Enter adds whether scanned or typed. Scans during Payment or while a dialog is open are rejected with an error sound and status message (never silently typed into a money field).
- **Back office:** scans go to the focused field if it is a barcode or search field; if focus is in any other text field (e.g. product name), the burst is removed from that field and routed to the page search (list pages) or rejected with a status message "Scanned 5449000000996. Put the cursor in a barcode field to use it." (never corrupts a name or price).
- Sounds: distinct short success and error sounds (Settings → Hardware, can be muted), because cashiers watch the item, not the screen.

---

## 11. Feedback, empty, loading and error patterns

| Pattern | Where | Rule |
|---|---|---|
| Status message | Status bar | Transient success/info (6 s); persistent warning/error until resolved or dismissed. |
| Inline alert | Top of page/panel/grid | Errors that block that area; includes Retry when retry makes sense. |
| Field error | Under the field | Validation (§7.12). |
| Blocking state | Replaces a whole area | No shift, restricted license, DB unavailable, no permission for a deep-linked page. Icon 48, `Type.TitleLarge` heading, one sentence, one action. |
| Empty state | Inside grids/lists | Two kinds: "nothing yet" (teaches, offers the create action) and "no results" (offers Clear filters). |
| Loading | Grids: skeleton after 300 ms. Buttons: in-button progress. Long operations (backup, restore, report export): inline progress bar with percentage or step text and Cancel where cancellable. | No full-screen spinners except app startup. |
| Confirmation | Dialog | Only per §7.8. |

Error copy template: **what happened** + **what is safe/unchanged** + **what to do**. Categories follow CLAUDE.md §33 (validation, database unavailable, printer unavailable, cash drawer unavailable (`CashDrawerUnavailable`, U10), backup failure, license failure, configuration failure, unexpected error). Unexpected errors show "Something went wrong. Your data wasn't changed. Error reference E-7F3A21." with the reference matching the log entry; never exception text.

---

## 12. Accessibility requirements and verification (CLAUDE.md §37)

### 12.1 Requirements

1. **Keyboard:** every action reachable by keyboard; logical tab order; no traps except intentional dialog focus cycling; shortcuts for all frequent checkout operations (§10).
2. **Visible focus:** `FocusVisualStyle` ring (2 DIP `Focus`, 2 DIP gap) on every focusable control; inputs show a 2 DIP accent border; grid rows/cells show focus outlines. The default dotted WPF focus visual is replaced globally.
3. **Contrast:** all text at or above 4.5:1 (large text 3:1), control boundaries and focus indicators at or above 3:1, per §5.2.
4. **Readable sizes:** minimum text 12 DIP; body 14; cart 16; totals 20 to 56.
5. **Targets:** 48 DIP minimum in Register/Payment; 36 regular elsewhere; compact 28 only in mouse-oriented back-office toolbars.
6. **Clear status messages:** status bar and totals are live regions; errors are text, not color.
7. **Not color alone:** icons/text/signs accompany every color meaning.
8. **UI Automation:** `AutomationProperties.Name` on icon-only buttons and inputs without visible labels (scan box: "Barcode"); `LabeledBy` for label/input pairs; `HelpText` for field errors; `AcceleratorKey` set to the shortcut on buttons ("F12"); `LiveSetting` on status bar, echo line and amount due; grid rows expose meaningful names ("Coca-Cola 330 ml, quantity 2, total 3.00").
9. **Scaling:** layouts verified at 100%, 125%, 150% DPI (§4.3). In-app **Interface size** setting (100% / 115% / 130%) implemented as a `LayoutTransform` scale on the window root, because WPF does not follow the Windows "Make text bigger" setting.
10. **High contrast:** when `SystemParameters.HighContrast` is true, the app loads `Brushes.HighContrast.xaml`, which maps every `Brush.*` token to `SystemColors` brushes (Window, WindowText, Highlight, HighlightText, GrayText, Hotlight). Cheap because tokens are semantic; icons use `Foreground` and follow automatically.
11. **Motion:** honor "Show animations" off (§4.6).
12. **Sound:** audio cues always duplicated visually.
13. **Language tagging (Arabic):** the window root's `Language` (xml:lang) is `ar` or `en` to match the UI language, so UI Automation reports the right `Culture` and Narrator picks an Arabic or English voice. User-entered text elements with auto direction (§13.8) also set their own `Language` from the detected script, so an English product name inside the Arabic UI is read by the English voice. All `AutomationProperties.Name`/`HelpText` values come from resources (never English literals in an Arabic UI); `AcceleratorKey` stays the untranslated key name ("F12").
14. **Arabic legibility floor:** no Arabic text below 13 DIP effective size (12 DIP `Caption` × 1.08 composite scale, §13.3); contrast tokens are unchanged and apply equally (the thinner Arabic strokes are the reason for the size floor, not for a color change).
15. **Focus order follows `FlowDirection`** (§10.2); focus rings are symmetric outsets and need no mirroring.

### 12.2 Verification in WPF (per screen, Phase 3 onward)

- **Accessibility Insights for Windows** FastPass on every screen (no failures allowed to ship).
- **Narrator smoke test** of the Register flow: scan, change quantity, pay cash, complete; and one back-office form. Run **in English and in Arabic** (the Arabic run needs a Windows Arabic speech voice installed on the test machine).
- **Keyboard-only walkthrough** of every screen's primary task (mouse unplugged), in both directions, once with an Arabic keyboard layout active.
- **DPI matrix** screenshots at 1366x768@100%, 1920x1080@125%, 1920x1080@150%, 1366x768@125% attached to the screen's PR, **for LTR and RTL** (8 screenshots per screen).
- **High contrast** (Windows "Night sky" and "Desert") screenshots for Register, a list page and a form.
- **UI automation tests** (FlaUI or equivalent, owned by the test foundation) cover the §35 critical workflows by keyboard only.

### 12.3 Automated design tests (Phase 3)

- Contrast test: loads `Colors.xaml`, computes ratios for every declared foreground/background pair in a pair table, fails below threshold.
- Tabular figure test (§3.4).
- Token lint (§14.3).
- Focus test for Register commands (§10.3 rule 6), run in both UI languages, including after a live language switch.
- Localization tests (§13.12): no literal UI text in XAML/ViewModels, resource-key parity en/ar, plural-category completeness, placeholder parity, and the bidi/number-shape render tests.

---

## 13. Bilingual UI (English + Arabic), RTL, localization and currency

V1 ships **English (LTR)** and **Arabic (RTL)**, switchable at runtime without restart (owner decision U1). This section is the design contract for both; the mechanics (`ILocalizationService`, `{loc:Tr Key}` markup extension, error codes mapped in Desktop) are owned by `ARCHITECTURE.md`. Arabic is not a translation pass at the end of each phase: every screen is designed, built and signed off in both directions (§15).

### 13.1 Architecture touchpoints the design relies on

- All UI text lives in `YourPOS.Desktop` resources: `Strings.resx` (neutral = English) and `Strings.ar.resx`. No other layer produces user-facing text: Application/Domain return **error codes + parameters**, enums/lookups are **codes**, audit events are **codes**; Desktop maps each to a resource key (§13.10). ViewModels hold codes and arguments, never finished strings, so everything on screen (including an error already displayed) re-renders when the language changes.
- XAML binds text through `{loc:Tr Key}` (binding-based, updates live). `x:Static` and `StaticResource` are not used for text because they do not update at runtime.
- Switching language sets, on the main window root: `FlowDirection` (`RightToLeft` for ar), `Language` (xml:lang `ar` / `en`), `NumberSubstitution.Substitution="European"`, and `CurrentUICulture`. Number, money and date **formats** do not follow the UI culture; they follow store settings (§13.5).
- Log files stay English and language-neutral (event codes, error references); they are never localized.

### 13.2 Arabic typeface: bundled Noto Sans Arabic UI, via a composite font

**Decision.** Arabic-script text renders in **Noto Sans Arabic UI** (Regular, SemiBold, Bold; static TTF from the pinned notofonts release), **bundled** with the app. Latin text and **all digits** render in Segoe UI. Both are combined in one WPF composite font, `YourPOS.CompositeFont`, which is the only `FontFamily` any style references:

| Composite font map | Unicode ranges | Target (in order) | Scale |
|---|---|---|---|
| Arabic | U+0600–06FF, U+0750–077F, U+08A0–08FF, U+FB50–FDFF, U+FE70–FEFF | Noto Sans Arabic UI > Segoe UI > Tahoma | 1.08 (tune 1.00–1.12 in Phase 3) |
| Everything else (incl. U+0030–0039, `.` `,` `%` `−` `+` currency signs) | default map | Segoe UI > Tahoma > Arial | 1.00 |

**Why bundle instead of relying on Segoe UI's Arabic (which exists on Windows 10 and 11):**

- **Legibility at POS sizes under glare.** Segoe UI's Arabic is serviceable but was drawn to sit beside Segoe's Latin, so Arabic word bodies look optically small at 12–16 DIP next to the same-size Latin, and the dots that distinguish letters (ب ت ث ن ي) become the first detail lost at arm's length. A dedicated Naskh-derived UI sans with open counters and clear dot placement is the safer read for a cashier at 40–70 cm. The composite `Scale` then brings Arabic to optical parity with Latin **everywhere**, including Arabic product names inside the English UI.
- **"UI" variant = vertical metrics that fit UI line boxes.** The UI flavour of Noto Sans Arabic is built to fit Latin-like line heights, so Arabic does not clip in 32/36/48 DIP controls.
- **Identical rendering on Windows 10 and 11** (same reason the icons are bundled, §6).
- **Licensing:** SIL Open Font License 1.1 permits bundling and redistribution with commercial software; the font may not be sold by itself (we do not). The OFL text ships in the third-party notices (Deployment). The Reserved Font Name is irrelevant because we do not modify the font.
- **Alternatives rejected:** Noto Kufi Arabic (geometric Kufi; weaker letter differentiation at small sizes, reads as display type); IBM Plex Sans Arabic (on Impeccable's over-used list, and designed to pair with Plex Latin, which we do not use); Tahoma/Arial Arabic (dated, heavy); Segoe UI Arabic as the primary (kept as fallback, see above).
- **Digits never come from the Arabic face.** Mapping digits to Segoe UI keeps the tabular-figure guarantee (§3.4) valid in both languages and makes a price look identical everywhere.

**Weights:** Regular for text, SemiBold for `.Strong` roles and titles. Arabic has no italic and no case; neither is ever simulated (§3.2 rules).

**Phase 3 verification (tests, not assumptions):** (1) the composite font resolves an embedded font target by pack URI and renders Arabic with Noto and digits with Segoe UI (glyph-run font check); (2) a side-by-side render sheet (Segoe UI Arabic vs Noto Sans Arabic UI at 12/14/16/20 DIP, 100% and 125%, ClearType) is reviewed by a native reader and recorded in the change log; (3) the `Scale` value is fixed from that sheet. **Fallbacks, decided now:** if the composite font cannot target an embedded font, the installer installs the OFL font per-machine and the map targets it by family name; if the pinned release lacks the UI variant, use Noto Sans Arabic with the same maps (the Arabic line heights in §13.3 already leave room).

### 13.3 Arabic type scale: same sizes, scaled glyphs, taller lines

Font-size tokens are **the same in both languages**. Optical size parity comes from the composite font's Arabic `Scale` (×1.08 on Arabic glyphs only). The Arabic UI swaps only the **line-height** tokens, via `Typography.Arabic.xaml` (text styles reference `LineHeight.*` with `DynamicResource` so the swap is live; font sizes stay `StaticResource`).

| Style | Size (both) | Effective Arabic glyph size | Line height EN | Line height AR | Why |
|---|---|---|---|---|---|
| `Type.Caption` / `.Strong` | 12 | ≈13 | 16 | 20 | Marks above/below letters need room; 13 effective is the Arabic floor (§12 item 14). |
| `Type.Body` / `.Strong` | 14 | ≈15 | 20 | 24 | Fits dense rows (32) and Regular controls (36). |
| `Type.BodyLarge` / `.Strong` | 16 | ≈17 | 22 | 28 | Cart name line: 28 + `Type.Code` 16 = 44 of the 56 row. |
| `Type.Title` | 20 | ≈21.5 | 28 | 32 | |
| `Type.TitleLarge` | 24 | ≈26 | 32 | 36 | |
| `Type.Money.*`, `Type.Code`, `Grid.Cell.Numeric` | unchanged | n/a (digits/Latin) | unchanged | unchanged | Script-invariant. |

Rules: prose measure stays 560 DIP (Arabic words are shorter on average, lines still read well); Arabic headings use SemiBold, never Bold (Bold Arabic closes counters at 20 DIP); an Arabic word is never split by a hyphen or broken mid-word; `TextTrimming` is the only overflow tool (§13.7). Stress case in every review: Arabic product names in the **English** UI (they use EN line heights; the "UI" metrics and the 1.08 scale must still clear descenders in the 56 cart row and 40 regular row).

### 13.4 Mirroring rules (WPF)

`FlowDirection` is set **once, at the window root** (and on the in-window dialog/popup hosts, which WPF does not always inherit into: popups, tooltips, context menus, adorners are set explicitly by their base styles). No view sets `FlowDirection` except the controlled exceptions in the "does not mirror" column, and no view uses `Left`/`Right` to mean "start"/"end" (under RTL, WPF already maps `HorizontalAlignment`, `Margin`, `Padding`, grid column order, `DockPanel.Dock`, horizontal `StackPanel` order and `TextAlignment` to the mirrored side).

| Mirrors in RTL | Does NOT mirror (element forced `LeftToRight` or physical rule) |
|---|---|
| Whole window layout: nav rail to the right, page title right / actions left, form label edges, action bars and dialog button groups end-aligned to the left | Digits, money, quantities, percentages, dates and times in numeric form, receipt/document numbers (S-000123), phone numbers, barcodes, SKUs, card references, license/recovery codes, usernames, emails, file paths |
| Register zones (cart right, slab + actions left), Function-grid order, hint-bar order, status bar (message right, indicators left) | Numeric cell and MoneyBox alignment: physically right in both directions (§13.6) |
| DataGrid column order, row selection marker, vertical scroll bar (moves left), horizontal scroll origin | Key names on key-caps and in tooltips ("F12", "Ctrl+B") |
| Chevrons (breadcrumb separator, submenu arrow, "next"), back/forward arrows, undo/redo, sign-in/sign-out arrows, export/"open in" arrow, list-indent, cart | Non-directional icons: barcode, printer, check mark, close ×, warning, info, error, lock, search magnifier, clock, calendar, person, settings, cash drawer, banknote, plus/minus, database/backup, keyboard, sort arrows (vertical), up/down steppers |
| Progress bars and in-button progress (fill from the right; indeterminate motion runs right to left) | The total slab's amount block and payment amounts (LTR blocks) |
| Split/drop-down buttons (chevron segment at the end edge) and combo-box chevrons | Receipt previews and other raster images (rendered already in their own layout, §13.13) |
| Checkbox/radio glyph to the right of its label; switch-free, so nothing else | Chart axes: time/number axes keep left-to-right order (Phase 12 confirms with Taste + Impeccable) |
| Text-box caret side, placeholder side, search icon (start) and Clear button (end) | Focus rings, badges, radii, shadows (symmetric by construction) |

### 13.5 Numerals, money, dates and times

- **Western digits 0–9 in both languages** for money, quantities, barcodes, receipt numbers, dates and times (owner ruling). `NumberSubstitution.Substitution="European"` on the window root stops WPF from substituting Arabic-Indic shapes based on the Windows regional settings; a render test asserts it (§13.12). If a user *types* Arabic-Indic digits (٠–٩) into a numeric field, they are accepted and normalized to Western digits on commit (friendly to Arabic-layout typing), never stored or displayed as typed.
- **Every numeric token is an isolated LTR run** inside RTL text so the minus sign, currency symbol, decimal point and group separators never reorder. In composed layouts this is a separate element with `FlowDirection="LeftToRight"` (the preferred form: values in their own `TextBlock`/`Run`). Inside localized sentences with placeholders, the formatter wraps each numeric/code argument in Unicode isolates (U+2066 LRI … U+2069 PDI); **if the Phase 3 render test shows WPF's bidi engine ignores isolates**, it uses embedding (U+202A LRE … U+202C PDF) followed by U+200E LRM instead. The app never writes bidi control characters into stored data.
- **Minus sign** U+2212, always physically left of the digits ("−2.00") in both languages; negative money keeps `Money.Negative` color (§5.2).
- **Currency symbol position is physical and store-defined** (`symbolPosition`: prefix = left of the digits, suffix = right), identical in both UI languages, on screen, receipts and reports. The symbol belongs to the money token (inside the LTR run). Rationale: a store's price format is a business setting the owner sees on price tags and receipts; making it flip with the cashier's UI language would make the same till show two formats. Settings > Currency shows a live preview in both languages. (Units of measure are different: "kg"/"كغ" are words of the UI language and sit outside the number run, so in Arabic "1.250 كغ" reads number-then-unit right to left.)
- **Percentages:** "11%" as one LTR run, Western percent sign, in both languages.
- **Dates:** Gregorian calendar in both languages, always (the formatter sets `GregorianCalendar` explicitly, because some Arabic cultures default to Hijri). Grids and inputs use the store's numeric short date (default `dd/MM/yyyy`), Western digits, LTR run. Long dates in sentences use month names in the UI language; Arabic uses the **Levantine month names** (كانون الثاني، شباط، آذار …). **Decided for V1 (U1, confirmed 2026-09-30):** Levantine names only, no month-name setting.
- **Times:** store setting 24 h or 12 h; 12 h markers are "AM/PM" in English and "ص/م" in Arabic. Durations and relative ages ("2 h ago" / "منذ ساعتين") use plural-aware resources (§13.10).
- **Number format** (decimal and group separators, minor units) comes from the `currency` setting in both languages (§13.14), never from `CurrentCulture`, so "1,234.50" is the same string in English and Arabic UI. Bindings never use `StringFormat` for money, quantities or dates; they go through the formatting service.

### 13.6 Numeric alignment in RTL tables: physically right, in both directions

**Decision:** numeric cells, numeric headers, totals rows, slab values and money/quantity inputs are **physically right-aligned in both LTR and RTL**. The column **order** mirrors; the alignment of digits inside a cell does not.

**Why:**

1. Western digits are an LTR string in both languages. With tabular figures and fixed decimals, decimal points and units line up only when the right ends of the numbers (least significant digits) align. Aligning to the RTL end edge (physical left) would line up the *first* digits instead, putting "3.00" and "12.90" one digit out of step, which breaks P5 for every money column.
2. This is how figures are written in Arabic-language ledgers and on receipts that use Western digits: the column sits where the layout puts it, the figures align on their units.
3. One rule for both languages keeps the tabular test, totals rows and receipt columns identical, and there is no per-language alignment to get wrong.

**Consequence that works in our favor:** in RTL the numeric columns land at the left of the table, and the line-total column (last) sits at the far left, next to the slab, exactly mirroring LTR where it sits at the far right next to the slab. Numeric header text (Arabic) aligned physically right lands on its natural start edge, so it reads correctly.

Implementation note: `Grid.Cell.Numeric`, the totals row and `MoneyBox`/`QuantityBox` set `FlowDirection="LeftToRight"` + `HorizontalContentAlignment="Right"` on the cell content (not on the column), so the column still mirrors with the grid.

### 13.7 Text expansion, contraction and truncation

- Arabic UI strings are usually as short as or shorter than English in characters, but taller and sometimes wider in glyph width; Arabic phrasing for errors can be longer. Budget remains **35% expansion over English** for every text container, and each screen is checked with the **longer** of the two strings (and with pseudo-localization, §13.12).
- No fixed-width text containers. Buttons grow (min widths §4.2); Function buttons in the Register grid share a column width that is verified against the longer label in both languages; labels never wrap.
- Grid header text never truncates: column min width = the wider of the EN/AR header.
- **Truncation is allowed only for user data** (product/customer/supplier names, notes, addresses, reasons) with `TextTrimming="CharacterEllipsis"`; the ellipsis appears at the end of the text in its own direction; the full value is in the tooltip and the automation name. Never truncate money, quantities, codes, dates, button labels, headers, badges, or messages.
- Messages and helper text wrap within the 560 DIP measure; dialogs grow in height, never scroll horizontally.

### 13.8 Direction of user-entered text and inputs (mixed direction)

Product, customer and supplier names are one field in any script (owner ruling: no per-language duplicate fields). Direction therefore follows **content**, and alignment follows the **UI**:

| Field / display type | Reading direction | Alignment | IME | Examples |
|---|---|---|---|---|
| User text, **auto** | From the first strong character (Arabic → RTL, Latin → LTR); empty → UI direction; updates live while typing | UI start edge | On | Product/customer/supplier/category names, notes, addresses, reasons (drawer, adjustments, returns), store name, receipt footer |
| Search (list pages, F2 panel) | Auto | UI start edge | On | Mixed-script queries; Arabic-normalized matching (§7.4) |
| Scan box | **LTR fixed** | UI start edge | Off | Register scan/typed barcode (placeholder in UI direction) |
| Codes | LTR fixed | UI start edge | Off | Barcode, SKU, card reference, license and recovery codes, username |
| Phone, email | LTR fixed | UI start edge | Off | "+961 1 234 567" |
| Password | LTR (`PasswordBox`) | UI start edge | Off | |
| Money, quantity | LTR fixed | **Physically right** (§13.6) | Off | `MoneyBox`, `QuantityBox` |
| Dates | LTR text; the calendar popup mirrors | UI start edge | Off | Date pickers, Western digits, Gregorian |

"Auto" is one attached behavior (`TextDirection.Auto`) used by both `TextBox` and display `TextBlock`/grid cells: it sets the element's `FlowDirection` from the content, keeps the text at the UI start edge by compensating `TextAlignment`, and sets `Language` from the detected script (§12 item 13). This keeps names like "Coke (330 ml)" from rendering as "(Coke (330 ml" in an Arabic row, and an Arabic name from reordering its trailing digits in an English row. It is presentation only; stored text is exactly what the user typed.

### 13.9 Keyboard and scanner in RTL (summary)

Specified in §10.2: shortcuts identical in both languages and bound to virtual keys (layout-independent); arrow keys are physical in mirrored grids; tab order follows reading order; scanner input always LTR/Western (`ARCHITECTURE.md` §11.5); no app shortcut for switching UI language (Alt+Shift / Win+Space belong to Windows' input-language switch); access keys only in English UI (§7.1). The Register header's input-language chip tells the cashier which keyboard script is active (§8.3).

### 13.10 Localization content rules

**No hardcoded UI strings.** Every visible or announced string (text, tooltips, placeholders, automation names/help text, dialog titles, status messages, enum and code displays, window titles, receipt labels) comes from resources. Key names (F12) come from a key-gesture formatter, not literals.

**Resource key convention:** `<Area>.<Element>.<Role>`, PascalCase segments, dot-separated, general to specific:

| Kind | Pattern | Examples |
|---|---|---|
| Screen text | `<Area>.<Element>.<Role>` | `Checkout.Pay.Button`, `Checkout.Scan.Placeholder`, `Checkout.Slab.AmountDue.Label`, `Products.Page.Title` |
| Shared intents (one label per intent, §7.1) | `Common.<Intent>.<Role>` | `Common.Save.Button`, `Common.Cancel.Button`, `Common.Retry.Link` |
| Error codes from Application/Domain | `Error.<Code>` | `Error.Sale.PriceChanged`, `Error.Db.Unavailable` |
| Enums / lookups | `Enum.<Type>.<Code>` | `Enum.PaymentMethod.Cash`, `Enum.MovementType.InitialStock`, `Enum.Role.Cashier` |
| Audit events (code kept verbatim) | `Audit.Event.<code>` | `Audit.Event.cash_drawer.opened`, `Audit.Event.cart.voided` |
| Permissions | `Permission.<code>` | `Permission.cash.drawer.open` |
| Plural families | `<Key>.<cldr-category>` | `Checkout.Slab.ItemCount.one`, `.two`, `.few`, `.many`, `.other`, `.zero` |
| Accessibility-only | `<Area>.<Element>.A11yName` | `Checkout.Scan.A11yName` ("Barcode" / "الباركود") |

**Placeholders are named, never positional:** `"Added {product}, {quantity} x {price}"`, so translators can reorder and see meaning. Each placeholder is typed (text / number / money / code / date) in a key comment; number, money, code and date arguments are formatted by the formatting service and isolated LTR automatically (§13.5). Placeholder names must match across `en` and `ar` (parity test).

**Plural forms.** Arabic has six CLDR plural categories (zero, one, two, few, many, other); English uses one and other. Messages with a count are a plural family keyed by category. A small WPF-free `PluralRules` class in `YourPOS.Presentation.Localization` implements the CLDR integer rules for `en` and `ar` (ar: 0 → zero; 1 → one; 2 → two; n mod 100 in 3–10 → few; n mod 100 in 11–99 → many; else other), covered by unit tests; non-integer counts (weights) always select `other`. The parity test requires exactly {one, other} for `en` and all six for `ar`. **Design rule to keep plurals rare:** in dense UI prefer the label-value pattern that needs no plural ("Items: 7" / "الأصناف: 7"); use plural families only in sentences (status messages, dialog bodies, empty states).

**Arabic copy tone:** Modern Standard Arabic, concise and operational, like good shop signage. No colloquial dialect in UI text, except established retail terms (باركود). Buttons use the verbal noun (masdar), which is short and gender-neutral: "إتمام البيع", "حفظ المنتج", "فتح الوردية". Status messages use the impersonal passive: "تم حفظ المنتج." Requests use "يُرجى + masdar": "يُرجى فتح وردية لبدء البيع." (avoids gendered imperatives). Error copy keeps the §11 template in the same order: what happened, what is safe, what to do, e.g. "تعذّر حفظ عملية البيع. لم تستجب قاعدة البيانات. لم يُسجَّل أي شيء، ويمكن المحاولة مجددًا." Arabic punctuation in Arabic strings (، ؛ ؟), guillemets «» for quoted names; digits Western; no Arabic-Indic digits in resources. Product names are never translated.

**Exports (CSV):** column headers in the exporting user's UI language; values culture-invariant (dot decimal, no group separators, ISO dates) so spreadsheets parse them; UTF-8 with BOM so Excel shows Arabic correctly.

**Glossary (source of truth for both languages).** New terms are added here before they appear in resources. Arabic entries are the design proposal and **must be reviewed by a native Arabic speaker familiar with Lebanese retail before Phase 3 sign-off** (§18).

| English | Arabic | Notes |
|---|---|---|
| Register (checkout screen) | نقطة البيع | Mode name in header and rail |
| Back office | الإدارة | |
| Sale | عملية بيع / البيع | "عملية بيع" in sentences |
| Unfinished sale | عملية بيع غير مكتملة | Draft (U4); never "sale #" |
| Item (cart line) | صنف (أصناف) | |
| Product | منتج (منتجات) | |
| Category | فئة (فئات) | |
| Barcode | باركود | Retail loanword, preferred over الرمز الشريطي |
| SKU | رمز الصنف | |
| Quantity | الكمية | |
| Price / Unit price | السعر / سعر الوحدة | |
| Line total (cart column) | المجموع | |
| Subtotal | المجموع الفرعي | |
| Discount | الخصم | |
| Tax | الضريبة | "الضريبة 11%" |
| Amount due | المبلغ المستحق | Slab |
| Pay | دفع | F12 button |
| Payment method (tender type) | طريقة الدفع | |
| Cash / Card | نقدًا / بطاقة | Methods |
| Amount received (tendered) | المبلغ المستلم | |
| Paid | المدفوع | |
| Remaining (still owed) | المتبقي للدفع | Distinct from change |
| Change (given back) | الباقي للعميل | Never just "الباقي" (ambiguous with remaining) |
| Complete sale | إتمام البيع | |
| Cancel sale | إلغاء البيع | |
| Void sale (another user's draft) | إبطال البيع | Distinct intent from Cancel |
| Keep sale | الإبقاء على البيع | Safe button |
| Receipt | إيصال | |
| Receipt number | رقم الإيصال | Value stays Latin, e.g. S-000123 |
| Reprint / Reprint marker | إعادة طباعة / نسخة مكررة | |
| Return (goods) / Return document | إرجاع / مرتجع | |
| Refund | استرداد المبلغ | |
| Customer / Walk-in customer | العميل / عميل نقدي | |
| Supplier | المورّد | |
| Purchase | فاتورة شراء / المشتريات | |
| Stock / Low stock | المخزون / مخزون منخفض | |
| Stock adjustment | تسوية المخزون | |
| Average cost | متوسط التكلفة | U7 |
| Shift (cash session) | الوردية | Open / Close: فتح الوردية / إغلاق الوردية |
| Cash drawer / Open drawer | درج النقود / فتح الدرج | U5 |
| Open cash drawer (dialog title) | فتح درج النقود | §9.9 |
| Drawer reasons: Give change / Check or count cash / Correct a payment mistake / Other | إعطاء الباقي للعميل / تفقّد النقد أو عدّه / تصحيح خطأ في الدفع / سبب آخر | U11; keys `DrawerReason.<CODE>`; "الباقي للعميل" as in Change |
| Note / Note (optional) | ملاحظة / ملاحظة (اختياري) | |
| Hardware (settings page) | الأجهزة | Settings → Hardware (U10, §8.8) |
| Receipt printer (short: Printer) | طابعة الإيصالات (الطابعة) | Short form in the status bar |
| Use a receipt printer / Use a cash drawer | استخدام طابعة الإيصالات / استخدام درج النقود | The Enabled/Disabled checkboxes |
| Printer ready / Printer offline | الطابعة جاهزة / الطابعة غير متصلة | Status indicator |
| Paper width | عرض الورق | Values "80 mm" stay LTR |
| Connection: Through the receipt printer / Direct (separate device) | طريقة التوصيل: عبر طابعة الإيصالات / توصيل مباشر (جهاز منفصل) | |
| Port / Advanced signal settings | المنفذ / إعدادات الإشارة المتقدّمة | Port values (COM3) stay LTR |
| Test print / Test drawer | طباعة تجريبية / تجربة الدرج | Diagnostics |
| Retry print | إعادة محاولة الطباعة | Distinct from Reprint (إعادة طباعة) |
| Void (manager approval) / Approve and void | إبطال (بموافقة المدير) / موافقة وإبطال | U13 |
| Correct average cost | تصحيح متوسط التكلفة | U14 |
| Cash in / Cash out | إيداع نقدي / سحب نقدي | |
| Expected / Counted / Difference | النقد المتوقع / النقد المعدود / الفرق | |
| Expense | مصروف (مصروفات) | |
| Manager approval | موافقة المدير | |
| Reason | السبب | |
| Price changed | تغيّر السعر | Badge (U4) |
| Ready to scan | جاهز للمسح | |
| Sign in / Sign out / Lock | تسجيل الدخول / تسجيل الخروج / قفل | |
| License / Restricted mode / Renew license | الترخيص / الوضع المقيّد / تجديد الترخيص | |
| Backup / Restore | نسخة احتياطية / استعادة | |
| Settings | الإعدادات | |
| Language / English / Arabic | اللغة / English / العربية | Language names always in their own script |

### 13.11 Runtime language switch UX

- **Where:** (1) login screen toggle `English | العربية` (§8.7); (2) user menu > Language in the back-office top bar and in the Register header (§8.2, §8.3); (3) Settings > Store > **Default language** (`settings.manage`, audited as a settings change). The first-run wizard has the same toggle at its top, defaulting to Arabic when the Windows display language is Arabic, otherwise English.
- **Which language applies:** after sign-in, the user's preference, else the store default. The login screen opens in the language of the last session on this PC (machine-local, non-sensitive), else the store default, else English. Choosing a language on the login screen and then signing in **saves it as that user's preference** (an explicit choice); if the toggle was not touched and the user's preference differs, the shell opens in the preference.
- **Instant, no restart, nothing lost.** Switching flips `FlowDirection`, swaps line-height tokens and re-evaluates `{loc:Tr}` bindings in place (target under 250 ms at 1366x768); no navigation, no ViewModel reload. Preserved: the cart and crash-recovery draft, the Payment panel's entered amounts and lines, form fields and their dirty state, visible validation messages (re-rendered from codes), grid selection, scroll position, search text and filters, the current status message (re-rendered). Focus returns to the element that had it (Register: the scan box). The switch is reachable only when no dialog is open. No animation; the flip is the feedback.
- **Saved** to the user's preference immediately from the user menu; it is a personal display preference, not an audited event.
- **Does not change:** receipt language (store setting, §13.13), the Windows keyboard input language, number/currency/date formats (store settings), or stored data.

### 13.12 Localization quality gates

1. **No literal UI text** in XAML (`Text`, `Content`, `Header`, `ToolTip`, `Title`, `Watermark`/placeholder, `AutomationProperties.Name/HelpText` with a non-binding literal fail the token-lint test, §14.3 rule 5) and no user-facing string literals in ViewModels (analyzer or test, chosen in Phase 1/3).
2. **Resource-key parity:** every key in `en` exists in `ar` and vice versa; placeholder names match; plural families complete (§13.10).
3. **Pseudo-localization (Debug builds only):** `qps-ploc` (accented, +40% longer, bracketed) catches hard-coded text and truncation; `qps-plocm` (mirrored pseudo) exercises RTL layout for reviewers who do not read Arabic. Neither ships in Release.
4. **Render tests (Windows agent):** digits render as Western under `ar` (NumberSubstitution); "−2.00", "S-000123", "+961 1 234 567" and "11%" keep their glyph order inside an RTL sentence (isolate/embedding test, §13.5); the composite font maps Arabic to Noto and digits to Segoe UI (§13.2).
5. **Screenshot review** of every screen in LTR and RTL at 100/125/150% (§15), with Taste + Impeccable reviewing both directions.
6. **Native review** of all Arabic strings against the glossary before each phase's UI sign-off.

### 13.13 Receipt language and layout

- **Receipt language is a store setting** (`en` | `ar`, Settings > Receipt, `settings.manage`), independent of any cashier's UI language; reprints use the current setting (numbers, amounts and dates are the same committed data; only labels change) and carry the reprint marker ("REPRINT" / "نسخة مكررة").
- **Rendering (owner ruling; Phase 13 owns the adapter):** the receipt is laid out with WPF text (same composite font, correct Arabic shaping and bidi) into a bitmap at the printer's resolution and sent as ESC/POS raster graphics, never through printer code pages. Reference geometry at 203 dpi: **576 dots** printable width on 80 mm paper, **384 dots** on 58 mm.
- **Raster type guidance:** pure black on white, 1-bit output; render with grayscale anti-aliasing then threshold at 50% (no dithering on text). Minimum text height ≈ 3 mm: body 24 dots Latin / 26 dots Arabic (the composite scale covers it), line spacing 1.25 × (1.4 × for Arabic lines); store name 34 dots SemiBold; **Total 44 dots Bold**; separators are 2-dot rules, not dashed characters. Item names wrap in full (never truncated on paper: the receipt is the customer's record).
- **Layout (80 mm), both directions.** English receipt reads left to right; the Arabic receipt is the mirror: labels at the right, the amount column at the left; **amounts right-aligned inside their column in both** (§13.6); receipt number, date/time, phone, "2 x 1.50" tokens are LTR runs; item names use auto direction.

```
English (en)                              Arabic (ar), shown as English gloss, mirrored
+----------------------------------+      +----------------------------------+
|          Main St. Store          |      |          Main St. Store          |
|       12 Hamra St, Beirut        |      |       12 Hamra St, Beirut        |
|        Tel 01 234 567            |      |            01 234 567 Tel        |
|==================================|      |==================================|
| Receipt S-000123                 |      |                 S-000123 Receipt |
| 30/09/2026 14:32   Cashier Rana  |      |  Rana Cashier   30/09/2026 14:32 |
|----------------------------------|      |----------------------------------|
| Coca-Cola 330 ml                 |      |                 Coca-Cola 330 ml |
|   2 x 1.50                  3.00 |      |  3.00                  2 x 1.50  |
| Bread, white 500 g               |      | Bread, white 500 g (Arabic name) |
|   1 x 1.25                  1.25 |      |  1.25                  1 x 1.25  |
|----------------------------------|      |----------------------------------|
| Subtotal                   42.25 |      | 42.25                   Subtotal |
| Discount                   −2.00 |      | −2.00                   Discount |
| Tax 11%                     4.43 |      |  4.43                    Tax 11% |
| Total                      44.68 |      | 44.68                      Total |  (Total: 44 dots Bold)
| Cash                       50.00 |      | 50.00                       Cash |
| Change                      5.32 |      |  5.32                     Change |
|==================================|      |==================================|
|     Thank you for shopping       |      |       Thank you for shopping     |
+----------------------------------+      +----------------------------------+
```

58 mm uses the same structure with the amount column narrowed and the "qty x price" token on its own line; if an amount would not fit, the label wraps, never the amount. Settings > Receipt shows the rendered raster preview for the chosen language and both paper widths.

### 13.14 Currency and formatting settings

- **Currency:** `symbol`, `symbolPosition` (prefix/suffix, physical, §13.5), `minorUnits` (0–3), `decimalSeparator`, `groupSeparator` and `cashDenominations` come from the `currency` setting (`DATABASE.md` §11; CLAUDE.md §26). Symbol, position and separators are **store-configured** (U1, confirmed); for example a Lebanese pound store configured with symbol `ل.ل.`, suffix, `,` grouping and 0 minor units shows `150,000 ل.ل.` identically in the English and Arabic UI. No component assumes 2 decimals or a "$" prefix, and nothing hardcodes LBP or any other currency. Totals must fit 8 integer digits plus separators (see §9.3).
- Dates/times: store time zone; timestamps shown in local business time (per baseline UTC storage); formats per §13.5.

---

## 14. WPF implementation mapping

### 14.1 UI library decision: none. Custom templates on stock WPF controls.

| Option | Verdict | Reason |
|---|---|---|
| **Custom ResourceDictionaries + ControlTemplates on stock controls** | **Chosen** | Full control of density, focus visuals, grid behavior and touch sizes; no third-party dependency to outlive; nothing to "override 90% of" (Taste honesty rule). Stock controls keep their UI Automation peers. |
| .NET 9/10 built-in Fluent theme (`ThemeMode`) | Rejected for V1 | Windows 11 visual language (rounded, airy, Mica) that looks foreign on Windows 10 all-in-ones; its API was introduced as experimental (WPF0001 diagnostic) and is still evolving; control metrics are tuned for general apps, not a dense grid + 48 px touch checkout; adopting it and then overriding most metrics is the pattern Taste explicitly calls dishonest. Re-evaluate for V2. |
| WPF-UI (lepoco, MIT) | Rejected | Well maintained but opinionated Windows 11/Fluent shell (NavigationView, Mica, custom title bar); we would fight its paddings and depend on its release cadence for a 10-year commercial product. |
| ModernWpf (MIT) | Rejected | Effectively unmaintained; no long-term assurance. |
| Commercial suites (Telerik, DevExpress, Syncfusion) | Rejected | Licensing cost/terms per developer, heavy dependency, default looks are exactly "generic admin dashboard". |

Only MVVM infrastructure (CommunityToolkit.Mvvm, per baseline) and the MIT icon geometry are third-party in the UI layer.

### 14.2 ResourceDictionary structure

```
src/YourPOS.Desktop/
  Themes/
    Theme.xaml                  merges the dictionaries below, in this order
    Tokens/
      Colors.xaml               Color resources only (Color.*)
      Brushes.xaml              SolidColorBrush (Brush.*), frozen, referencing Color.*
      Brushes.HighContrast.xaml same keys mapped to SystemColors (swapped at runtime)
      Typography.xaml           FontFamily (YourPOS.CompositeFont), FontSize.*, LineHeight.* (EN), Type.* TextBlock styles
      Typography.Arabic.xaml    LineHeight.* overrides for the Arabic UI (swapped at runtime, §13.3)
      Spacing.xaml              Space.* (double), Thickness.* (Pad.Control, Pad.Panel, Gap.Field...), CornerRadius.*
      Sizes.xaml                Size.Control.* heights, Size.Row.*, Size.Icon.*, Size.Rail.Width
      Elevation.xaml            shadow parameters, scrim
      Icons.xaml                Geometry resources (Icon.*)
    Controls/
      FocusVisual.xaml          global FocusVisualStyle
      Button.xaml               implicit Button style (= Secondary) + Button.Primary/Danger/Ghost/Function, size variants
      TextBox.xaml              implicit TextBox, PasswordBox
      MoneyBox.xaml, QuantityBox.xaml, SearchBox.xaml   templates for custom controls
      ComboBox.xaml, CheckBox.xaml, RadioButton.xaml
      DataGrid.xaml             DataGrid, headers, rows, cells, Grid.Cell.Numeric, skeleton rows, empty state host
      ScrollBar.xaml            12 px thumb, Panel track, 16 px in Register (touch)
      ToolTip.xaml, ContextMenu.xaml
      Dialog.xaml               DialogHost overlay, scrim, dialog chrome
      Badge.xaml, Banner.xaml, InlineAlert.xaml, KeyHint.xaml, EmptyState.xaml, BlockingState.xaml
      NavRail.xaml, StatusBar.xaml, TotalSlab.xaml
  Fonts/
    YourPOS.CompositeFont       Arabic ranges > Noto Sans Arabic UI; everything else > Segoe UI (§13.2)
    NotoSansArabicUI-Regular.ttf, -SemiBold.ttf, -Bold.ttf, OFL.txt
  Localization/
    Strings.resx                neutral = English
    Strings.ar.resx             Arabic
    (Debug only) pseudo-locales qps-ploc, qps-plocm (§13.12)
```

- `App.xaml` merges only `Themes/Theme.xaml`.
- Tokens use `StaticResource` (light-only, fastest lookup). Two runtime swaps exist: High Contrast (brushes that must swap are referenced with `DynamicResource` inside control templates only, not in views) and the UI language (`LineHeight.*` referenced with `DynamicResource` inside the `Type.*` styles only). Text itself comes from `{loc:Tr}` bindings, never from resource dictionaries.
- Brushes are frozen (`po:Freeze="True"`).
- Custom controls (`MoneyBox`, `QuantityBox`, `SearchBox`, `Badge`, `InlineAlert`, `KeyHint`, `EmptyState`, `BlockingState`, `TotalSlab`, `DialogHost`) live in `YourPOS.Desktop/Controls` with templates in `Themes/Controls`.

### 14.3 Naming conventions and rules

Resource keys are dot-separated, PascalCase segments, from general to specific:

| Kind | Pattern | Examples |
|---|---|---|
| Color | `Color.<Role>.<Variant>` | `Color.Surface.Canvas`, `Color.Text.Muted`, `Color.Status.Danger.Subtle` |
| Brush | `Brush.<Role>.<Variant>` | `Brush.Accent.Hover`, `Brush.Money.Negative`, `Brush.Banner.Restricted` |
| Font size | `FontSize.<Role>` | `FontSize.Body`, `FontSize.Money.Total` |
| Text style | `Type.<Role>[.Strong]` | `Type.Caption`, `Type.Money.Large` |
| Spacing | `Space.<n>`, `Thickness.<Purpose>` | `Space.4`, `Thickness.Pad.Panel` |
| Size | `Size.<Thing>.<Variant>` | `Size.Control.Large`, `Size.Row.Cart` |
| Control style | `<Control>.<Variant>[.<Size>]` | `Button.Primary.XL`, `DataGrid.Dense` |
| Icon | `Icon.<Name>` | `Icon.Barcode`, `Icon.Lock` |

Rules (enforced):

1. **No per-screen ad-hoc styles.** Views may not declare `<Style>` or `ControlTemplate` in their own `Resources`. A needed variant is added to `Themes/Controls` and documented here.
2. **No literals in views** for color (`#` hex, named colors), `FontSize`, `FontWeight`, `FontFamily`, non-zero `Margin`/`Padding` numbers, `CornerRadius`, `Height` of controls. Allowed literals: `0`, `Auto`, `*` grid lengths, and fixed column widths in grids.
3. Enforcement: a unit test scans `Views/**/*.xaml` with regexes for the forbidden patterns and fails the build; exceptions require an inline `<!-- design-exception: reason -->` comment reviewed by the Design QA subagent.
4. Implicit styles give every stock control the system look by default, so a developer who drops a `Button` gets the Secondary style, not WPF chrome.
5. **No literal UI text in views** (U1): `Text`, `Content`, `Header`, `ToolTip`, `Title`, placeholder and `AutomationProperties.Name/HelpText` must be `{loc:Tr ...}` or a binding. The same token-lint test enforces it (§13.12).
6. **No physical direction words in views:** views do not set `FlowDirection` (except the controlled LTR exceptions implemented inside `Grid.Cell.Numeric`, `MoneyBox`, `QuantityBox`, `Icon`, code/LTR field styles and the `TextDirection.Auto` behavior), and do not use `FontStyle="Italic"`, character spacing or `TextAlignment="Justify"` (§3.2).

### 14.4 Implementation notes

- No `Effect` on elements containing text (ClearType); shadows only via shadow-host borders on floating layers.
- `UseLayoutRounding="True"` and `SnapsToDevicePixels="True"` on the window root to keep 1 px lines crisp at 125%/150%.
- Standard Windows title bar (no custom `WindowChrome`) for back office; Register full-screen mode hides it by `WindowStyle=None` + `WindowState=Maximized` only when the kiosk setting is on.
- Minimum window size 1024 x 600 DIP.
- Window root carries `FlowDirection`, `Language`, `NumberSubstitution.Substitution="European"` and `TextOptions` settings; popups, tooltips, context menus and the dialog host set `FlowDirection`/`Language` in their base styles because WPF popups do not reliably inherit them (§13.4).

### 14.5 LicenseManager tool

Uses the same `Themes/` dictionaries (linked or packaged as a shared UI assembly decided in `ARCHITECTURE.md`). It is an owner tool: back-office layout only, no Register.

---

## 15. Design QA checklist (per screen, mirrors CLAUDE.md §43)

A screen is complete only when every applicable box is checked, with evidence (screenshot or test name) in the PR.

1. [ ] **Business flow:** primary goal completed end to end with real-shaped data (long names, 8-digit amounts, 0-decimal and 2-decimal currencies, weighed quantities).
2. [ ] **Empty states:** "nothing yet" and "no results" both designed, with the right action.
3. [ ] **Loading states:** skeleton after 300 ms; buttons show in-button loading; no content spinners.
4. [ ] **Error states:** DB unavailable, validation, permission-denied, restricted license, printer and drawer failure (where relevant), using §11 copy template.
5. [ ] **Validation states:** field errors under fields, first invalid field focused on Save, messages name the fix.
6. [ ] **Keyboard navigation:** mouse-free completion; tab order = visual order; focus visible everywhere; shortcuts listed in F1 sheet; Register focus returns to scan box. Repeated in RTL and with an Arabic keyboard layout active (shortcuts still work).
7. [ ] **Scaling/layout:** screenshots at 1366x768@100, 1920x1080@125, 1920x1080@150, 1366x768@125 (degraded) and Interface size 130%, **each in LTR (English) and RTL (Arabic)**; nothing clipped; buttons do not wrap in either language.
8. [ ] **Typography:** only `Type.*` styles; one `Type.Title` per page; numbers tabular and physically right-aligned in both directions; Arabic text uses the composite font and Arabic line heights; no Arabic below 13 DIP effective; Arabic product names checked in the English UI too.
9. [ ] **Spacing:** only `Space.*`/`Thickness.*`; group rhythm (tight within, generous between); 24 above section headings.
10. [ ] **Alignment:** columns and field edges line up on the 4 px grid; numeric headers align with numeric cells; action bar end-aligned (right in LTR, left in RTL).
11. [ ] **Component consistency:** only library components; one Primary per surface; same label for same intent across the app; token lint test passes.
12. [ ] **Accessibility:** Accessibility Insights FastPass clean; Narrator reads names/values; high contrast screenshot; contrast test passes; targets meet §4.2.
13. [ ] **Taste review:** Design Read still holds; no dashboard-template tells (KPI cards, gradients, decorative dots, eyebrow labels, cards as default container); copy self-audit done (plain, specific, no filler verbs).
14. [ ] **Impeccable review:** hierarchy (squint test finds the primary action and key number first), density fits frequency, all states present, Nielsen heuristics spot-check, cognitive load at most 4 to 6 visible choices at a decision point.
15. [ ] **Refinements applied** and re-checked (max two review rounds per Impeccable's bounded-pass rule), with remaining items logged, not silently dropped.
16. [ ] **Bilingual / RTL (U1):** every string from resources (lint + parity tests green); mirroring matches §13.4 (directional icons flipped, non-directional not; digits, codes, key-caps not reordered); mixed-direction data checked (English names in Arabic UI, Arabic names in English UI, names ending in punctuation or digits); Western digits and correct minus/currency position inside Arabic sentences; plural messages checked at 0, 1, 2, 3, 11 and 100 in Arabic; truncation only on user data; language switched live on this screen without losing state or focus; native-speaker review of Arabic copy done.
17. [ ] **Taste + Impeccable in both directions:** items 13 and 14 are performed on the LTR and the RTL screenshots; a finding in one direction is fixed and re-checked in both.
18. [ ] **Optional hardware (U10), where the screen shows printer or drawer affordances:** reviewed with printer and drawer both disabled (no indicator, no F7/F11, no Retry print, no printing in success copy), both enabled, and drawer `ConfigurationError`/`Unavailable` (visible-disabled with the reason; U15).

---

## 16. Impeccable audit of this document

Method: `DEGRADED: single-context` (specification review, not a rendered build). There is no rendered UI yet and Impeccable's detector reads HTML/CSS only, so it has no verdict on WPF; the audit below is a design-director review of the draft against Impeccable's craft floor, Operate-mode guidance, colorize/typeset/layout rules, the native audit dimensions and the Nielsen/cognitive-load references. Impeccable's `init` (PRODUCT.md) was not run because this task's write boundary is this single file; the product context it would capture is in §1 and the baseline. Phase 3 must rerun critique/audit on the implemented screens with screenshots.

### 16.1 Findings on draft v1 and revisions

| # | Severity | Finding (draft v1) | Rule | Revision in this version |
|---|---|---|---|---|
| 1 | P1 | Total panel was an accent-blue block with white text; it competed with the blue Pay button for "primary" and spent the accent on decoration. | Operate color: accent for action/selection/state only; one primary per surface | Total became the dark neutral **slab**; Pay is the only accent block on the checkout (§9). |
| 2 | P0 | Focus ring color on the primary button measured 1.51:1 against the button fill. | 3:1 focus indicator | Ring drawn outside with a 2 DIP surface gap; adjacent contrast at least 9.06:1 (§5.2, §7.1). |
| 3 | P1 | Placeholder/helper text used `#8C95A2` (3.03:1 on white). | 4.5:1 text incl. placeholders | New `Text.Muted` `#5B6573` (5.91 on Base, 4.67 on Selected); `#8C95A2` kept only for disabled (§5.2). |
| 4 | P1 | Input borders used the divider color `#D4DAE2` (1.41:1), so fields were invisible under glare. | 3:1 non-text UI boundary | Split into `Border.Subtle` (decorative) and `Border.Control` `#7D8796` (3.63 / 3.33 / 3.06) (§5.2). |
| 5 | P1 | Grid selection signalled only by a fill at 1.26:1 against white. | Not color alone; 3:1 state indicator | Added focused-row inset outline in `Focus` color and automation selection state (§7.6). |
| 6 | P1 | Payment was a separate modal window. | "Modal as first thought" ban; CLAUDE.md §4 | Inline Payment panel in the right column; cart stays visible read-only (§9.4). |
| 7 | P1 | Floating toasts in the bottom-right covered cart rows and the Pay area on 1366x768. | Overlays must not obscure the task | Replaced with status-bar messages + inline alerts; one feedback vocabulary app-wide (§7.9). |
| 8 | P1 | Base body text 12 DIP (WPF default) and cart rows at 14. | Readable sizes at 40 to 70 cm under glare; §37 | Body 14, cart 16, minimum 12 for captions only (§3.2). |
| 9 | P2 | Cart rows 48 with two lines of text clipped descenders at 125% DPI. | Text must fit at every supported scale | Cart rows 56; compact layout drops the second line instead of shrinking the row (§4.2, §9.6). |
| 10 | P1 | Total at 72 DIP overflowed for 8-digit amounts in large-denomination currencies at 1280 DIP width. | Stress with real content; CLAUDE.md §26 | 56 DIP with DownOnly scaling to a 40 DIP floor, slab grows rather than truncates (§9.3). |
| 11 | P2 | Twelve function buttons on screen at once (F1 to F12 grid). | Cognitive load: at most about 4 to 6 choices at a decision point; recognition over recall | One XL Pay + six Large functions (incl. More); rarer actions in More and the F1 sheet; hint bar lists the top keys (§9.1). |
| 12 | P1 | F10 assigned to "Pay". | Platform conformance: F10 activates the Windows menu mode | Pay moved to F12; F10 on the avoid list (§10.1). |
| 13 | P2 | Badges were pills while buttons/inputs were 4 px. | Shape consistency lock | Single radius system: 4 controls/badges, 6 floating layers, 0 regions (§4.4). |
| 14 | P2 | Restricted mode hid write buttons. | Visibility of system status; recognition | Actions stay visible, disabled with lock icon and reason; banner explains what is paused and that data is safe (§8.4). |
| 15 | P2 | Grid header labels were uppercase, letter-spaced 11 px. | Craft-floor eyebrow/tracked-label ban; 12 px floor | Sentence case, `Type.Body.Strong`, `Text.Secondary` (§7.6). |
| 16 | P2 | Shadows planned via `DropShadowEffect` on panels. | Native rendering quality (ClearType loss under Effects); depth only where it clarifies | Main window flat; shadows only on floating layers via shadow-host borders (§4.5). |
| 17 | P2 | Destructive confirmation defaulted focus to the danger button. | Error prevention | Safe button focused; Enter and Esc choose safe (§7.8). |
| 18 | P3 | Scanner input could land in a product name field in back office. | Error prevention; harden edge cases | ScanDetector routes or rejects bursts outside barcode/search fields (§10.4). |
| 19 | P2 | Change due disappeared the moment the sale reset. | User control; peak-end at the most stressful moment (counting change) | Change stays in the echo line until the next scan; ready state shows the last sale for 2 minutes (§9.4, §9.7). |

### 16.2 Spec-level heuristic scores (after revision)

| # | Heuristic | Score | Note |
|---|---|---|---|
| 1 | Visibility of system status | 4 | Shift, license, printer, DB, backup age, amount due live region. |
| 2 | Match with real world | 3 | Till/pole-display metaphors; payment vocabulary needs cashier testing in target locale. (Raised to 4 in §16.4 after the Arabic UI.) |
| 3 | User control and freedom | 3 | Undo for line removal, Back from payment; no "park sale" in V1 (open question). (Raised to 4 in §16.4 after crash recovery.) |
| 4 | Consistency and standards | 4 | One token set, implicit styles, Windows button order, lint-enforced. |
| 5 | Error prevention | 3 | Safe defaults, scan routing; out-of-stock policy undecided. (Raised to 4 in §16.4: D3 decided, draft protection, reason-gated drawer.) |
| 6 | Recognition over recall | 3 | Key-caps on buttons, hint bar, F1 sheet; F-keys still need learning. |
| 7 | Flexibility and efficiency | 4 | Full keyboard map, multiplier, quick tender, touch parity. |
| 8 | Aesthetic and minimalist | 3 | Restrained; to be verified on rendered screens. |
| 9 | Error recovery | 4 | Specific, safe-state copy with retry paths; printer failure isolated from sale. |
| 10 | Help and documentation | 2 | F1 shortcut sheet only; no in-app help for back office in V1. |
| **Total** | | **33/40** | Good; weakest is help, acceptable for V1. |

Cognitive load checklist (Register): single focus pass, chunking pass, grouping pass, hierarchy pass, one thing at a time pass (payment panel), minimal choices pass after finding 11, working memory pass (change retained), progressive disclosure pass (More menu). 0 failures.

### 16.3 Persona checks

- **Impatient power user (experienced cashier):** can complete scan, quantity, pay cash, complete without touching the mouse; no confirmation on the happy path. Pass.
- **First-timer (new cashier, day one):** every function button shows its key and label; ready state tells them what to do. Pass, pending usability test.
- **Accessibility-dependent (low vision owner doing reports):** Interface size 130% + high contrast mapping + 14 px body. Pass on spec; verify in Phase 3.
- **Stress tester (Riley):** 8-digit totals, 0-decimal currency, 200-line cart (virtualized), scanner during payment, DB loss mid-payment, printer offline, clock rollback. Covered in §9.5, §8.6, §10.4.

### 16.4 Bilingual (EN/AR, LTR/RTL) and owner-decision audit (2026-09-30)

Method: same `DEGRADED: single-context` specification review, now applied to §1.1, §3, §7, §8, §9.2 (RTL), §9.8–§9.11, §10.2 and §13, **in both directions**, against Impeccable's `harden` (i18n: expansion, RTL, character sets, date/number formatting, pluralization), `typeset` (face, language, fallback, stress), `clarify` (copy, pluralization, dynamic values), `layout`, the craft floor and the Nielsen/cognitive-load references, plus Taste's anti-default and copy self-audit rules. Findings are against draft v2 of these sections (written first, then audited); every revision is already in the text above.

| # | Severity | Finding (draft v2) | Rule | Revision in this version |
|---|---|---|---|---|
| B1 | P0 | Numeric cells aligned to the RTL end edge (physical left), so "3.00" and "12.90" no longer aligned on the decimal point. | Numbers typeset for comparison (P5); stress with real content | Numeric content physically right-aligned in both directions; only column order mirrors (§13.6, §7.6). |
| B2 | P1 | WPF mirrors every `Path` under RTL: barcode, printer and check-mark icons rendered flipped. | Native rendering quality; icons must keep meaning | `Icon` renders LTR by default; only catalog entries with `MirrorInRtl` flip; explicit list in §13.4 (§6). |
| B3 | P1 | Under an Arabic Windows regional format, WPF can substitute Arabic-Indic digit shapes, contradicting the Western-digits ruling and the scanner/receipt consistency. | Harden: number formatting; owner ruling | `NumberSubstitution.Substitution="European"` at the root + render test; typed Arabic-Indic digits normalized on commit (§13.5). |
| B4 | P1 | Minus sign and currency symbol reordered inside Arabic sentences ("2.00−", "$" jumping sides). | Bidi correctness; clear financial information | Every numeric/code token is an isolated LTR run (isolates, with embedding fallback verified in Phase 3); currency position physical and store-defined (§13.5). |
| B5 | P1 | Arabic sizes were first raised per style in a language dictionary: Arabic product names in the **English** UI stayed small, and two size systems had to be maintained. | Typeset: tune to face and language; one system | Optical parity moved into the composite font's Arabic `Scale` (applies everywhere); the Arabic UI swaps only line heights (§13.2, §13.3). |
| B6 | P1 | English names ending in punctuation ("Coke (330 ml)") scrambled in Arabic rows; Arabic names with trailing digits reordered in English rows. | Harden: mixed scripts | `TextDirection.Auto` for user text: direction from content, alignment from UI, `Language` set for Narrator (§13.8, §12 item 13). |
| B7 | P1 | "Change" and "Remaining" both translated as "الباقي": the two most important numbers during payment became ambiguous. | Clarify: one term per concept; peak-stress moment | Glossary fixes "المتبقي للدفع" vs "الباقي للعميل" (§13.10). |
| B8 | P1 | The restored-draft notice was a modal on every Register load after a crash, blocking the next customer. | Inline before modal (P4); scan box keeps focus (P1) | Inline Info alert, no focus steal; modal only when the draft is someone else's and must be voided (§9.8). |
| B9 | P2 | Restore banner said "2 prices changed" without showing which lines. | Visibility of system status; recognition over recall | Per-line "Price changed" badge and "Was 1.40" line until the sale ends (§9.8). |
| B10 | P2 | Cashier drawer open chained two dialogs (reason, then manager approval). | Cognitive load; one thing at a time | One dialog with reason + approval section (§7.8, §9.9). |
| B11 | P2 | Open drawer first placed on F6, which is region cycling in back office. | Consistency and standards | F11 (free in both modes); F6 stays unassigned in Register (§10.2). |
| B12 | P2 | Del removed the selected line even while text was in the scan box. | Error prevention | Del removes only when the scan box is empty (§9.11, §10.2). |
| B13 | P2 | Access keys (Alt+letter) planned on Arabic labels; unusable with an Arabic keyboard layout and invisible under Arabic shaping. | Keyboard parity across languages | Access keys in English only; Arabic parity via Tab/Space/Enter/Esc and virtual-key shortcuts (§7.1, §10.2). |
| B14 | P2 | A Ctrl+Shift+L "switch language" shortcut was proposed; it collides conceptually (and by habit) with Windows' Alt+Shift input-language switch. | Platform conformance | No app shortcut; toggle on login screen and user menu (§13.11). |
| B15 | P2 | Language toggle labelled in the current UI language ("Arabic"), unfindable by a user who does not read English. | Recognition; accessibility | Each option labelled in its own language and script: `English | العربية` (§8.7). |
| B16 | P2 | Arabic copy drafted with masculine imperatives. | Clarify: audience-appropriate tone | Masdar for buttons, impersonal passive for status, "يُرجى + masdar" for requests (§13.10). |
| B17 | P2 | Count messages built as "N item(s)"; Arabic needs six forms. | Harden: pluralization | CLDR plural families + parity test; label-value pattern in dense UI avoids most plurals (§13.10). |
| B18 | P2 | Kiosk mode hides the Windows input-language indicator, so a cashier could type Latin into a search meant for an Arabic name without noticing. | Visibility of system status | Read-only input-language chip in the Register header (§8.3). |
| B19 | P2 | A "Sale #" placeholder in the Register header contradicted U2 (numbers only at completion). | Match with real world; owner rule | Numbers appear first in the success state; never on carts/drafts/dialogs (§9.4). |
| B20 | P3 | Currency symbol side flipped with the cashier's UI language, so one till showed two price formats. | Consistency | Physical, store-defined position with a two-language preview (§13.5). |
| B21 | P3 | Receipt mock truncated long item names. | Receipt is the customer's record | Names wrap in full on paper; only the label wraps if space is short, never an amount (§13.13). |

**Heuristic re-score (both directions):** Match with real world 3 > 4 (native Arabic UI, Lebanese month names and retail terms, pending native review); User control and freedom 3 > 4 (crash recovery with undoable outcomes; parking deliberately out, U4); Error prevention 3 > 4 (D3 decided, draft protection, reason-gated drawer, Del guard). Others unchanged. **Total 36/40.** Help and documentation stays 2 (F1 sheet only; it is localized and mirrors).

**Cognitive load (Register, RTL):** single focus, chunking, grouping, hierarchy (slab still the only dark block), one-thing-at-a-time (payment), minimal choices (six functions + More, unchanged; Open drawer lives in More), working memory (change retained, restored-draft facts on the lines themselves), progressive disclosure: pass. 0 failures.

**Persona checks (added):**

- **Arabic-first cashier, Beirut:** signs in with the toggle labelled in Arabic, sells with the same F-keys, reads Western-digit totals as on every Lebanese price tag, sees "الباقي للعميل" large on the slab. Pass on spec; native usability test required.
- **Bilingual owner:** switches to English in back office mid-shift without losing the cashier's cart; reports show identical figures in both languages. Pass.
- **Stress tester (Riley), bilingual:** Arabic name with trailing digits in the English UI; English name ending in ")" in the Arabic UI; 8-digit total with a suffix Arabic currency symbol in RTL; plural messages at 0/1/2/3/11/100; Arabic keyboard layout active during Ctrl+B and scanning; language switch while the Payment panel holds two payment lines; crash with a price change in between. Covered by §13.5, §13.8, §13.10, §13.11, §9.8; verified by the §13.12 tests.

**Open for the rendered-build audit (Phase 3):** composite-font resolution and `Scale`, bidi isolate support in WPF's text engine, Narrator Arabic voice behavior on mixed-language rows, RTL popup/tooltip inheritance, and the Arabic receipt raster legibility on a real 80 mm printer (Phase 13).

### 16.5 V1 finalization audit (U10–U14, 2026-09-30)

Method: same `DEGRADED: single-context` specification review (no rendered UI; no PRODUCT.md, this document is the design authority), applied with Impeccable's `clarify` (copy, errors, consequences), `harden` (edge states, i18n), Operate-mode guidance and the Nielsen/cognitive-load references to §7.5, §7.8, §7.9, §8.8, §9.1, §9.4, §9.5, §9.8–§9.10 and §10.2, in LTR and RTL. Taste's copy self-audit and anti-default rules were applied to the same text. Each finding is against the first draft of these changes; the revision is already in the text.

| # | Severity | Finding (draft) | Rule | Revision |
|---|---|---|---|---|
| C1 | P1 | With the printer disabled, the Register still showed "Printer ready"-style indicators and a Reprint button that could only fail. | Visibility of system status; don't show affordances that cannot work | Affordances follow the effective device state; a disabled device leaves no trace (§7.9, §9.1, §10.2). |
| C2 | P1 | The success state said "Printing receipt…" for every sale. | Clarify: success never promises what may not happen | Success copy is device-neutral; failures are reported separately (§9.4). |
| C3 | P1 | The drawer-requires-printer rule surfaced only as a Save error, after the user had configured both sections. | Error prevention over error messages | Explained the moment the combination appears, with two one-click fixes; Save still refuses it (§8.8). |
| C4 | P2 | The "Through the receipt printer" option was greyed out when the printer was off. | P9 explain, don't hide; a disabled radio cannot say why | Option stays selectable; the inline alert explains (§8.8). |
| C5 | P2 | Pin and pulse fields were always visible, so a shop with a plain printer-driven drawer faced four technical fields. | Progressive disclosure; cognitive load | Advanced signal settings collapsed unless a value is non-default or invalid (§8.8). |
| C6 | P2 | Test print ran against unsaved form values, so a passing test could describe settings that were never saved. | Error prevention; honest status | Tests use saved settings and are disabled with "Save your changes to test them." while the section is dirty (§8.8). |
| C7 | P1 | The drawer reason defaulted to "Give change", so a hurried cashier would record that reason for everything. | Error prevention; meaningful audit data | No preselection; digits 1–4 make a deliberate choice as fast as a default (§9.9). |
| C8 | P2 | "Other" with an optional note produced audit rows with no explanation. | U11 ruling | Other makes the note required (3–200), with the label and helper changing in place (§9.9). |
| C9 | P2 | Hiding Reprint reflowed the whole function grid. | Muscle memory; consistency | Only More moves into the vacated slot; the first four buttons keep their positions (§9.1). |
| C10 | P1 | The other-user draft dialog offered "Continue with manager approval". | U13: no transfer in V1 | Removed; only Void (Manager/Owner, or Cashier with approval in the same dialog) and Sign out (§9.8). |
| C11 | P2 | The other-user draft showed a re-priced total, implying the sale could still be completed at today's prices. | Clarify: facts, not implications | "Approx. total … (at the prices then)", in the label-value pattern that also avoids Arabic plurals (§9.8). |
| C12 | P2 | F9 on an empty cart opened "Cancel this sale?" with nothing to cancel. | Don't ask needless questions | F9 on an empty cart does nothing and writes no audit row (§7.8, U12). |
| C13 | P2 | The average-cost correction dialog did not say what happens to past sales, making the Owner hesitate or assume the worst. | Clarify: name the consequence | A permanent sentence states that past sales, profit and stock history are unchanged (§9.10). |
| C14 | P3 | The correction used a Danger button. | Danger is for destructive actions only (§7.1) | Primary "Correct cost"; the step-up password carries the weight (§9.10). |

Heuristic scores are unchanged (36/40); error prevention and status visibility, already 4, gain the most. **Cognitive load (Register):** the drawer dialog presents 4 labelled choices + 1 optional field (within 4–6), and a store without devices sees fewer choices than before. Pass.

**Open for the rendered-build audit (Phase 5, 7, 13, 16):** radio-list touch comfort at 48 rows with Arabic labels; the Hardware page's fresh-install view (both sections collapsed) reviewed with Taste for emptiness vs. calm; Cancel-sale reason slot (Phase 7).

---

## 17. Taste applicability notes

`design-taste-frontend` is written for landing pages and portfolios and states it is "not dashboards, not data tables". It was applied contextually:

**Applied**

- **Brief inference and one-line Design Read** (§0): done in §1, including audience, scene and aesthetic family.
- **Dials** (§1): set explicitly from the brief (2/2/5 and 2/2/7) instead of the web baseline 8/6/4, with reasons.
- **Anti-default discipline** (§0.D, §9): no AI-purple, no gradients, no glass, no three-equal-card rows, no decorative status dots, no eyebrow labels, no em-dash flourishes in UI copy.
- **Design-system honesty rule** (§2.A): the Microsoft/enterprise row would point to Fluent; the WPF equivalent (built-in Fluent theme) was evaluated and rejected precisely because we would override most of it, which Taste calls dishonest. Documented in §14.1.
- **Color calibration and consistency lock** (§4.2): one accent, one neutral temperature (cool), accent used identically everywhere.
- **Shape consistency lock** (§4.4): single documented radius system.
- **Cards only when elevation means hierarchy** (§4.4): cards limited to login and dashboard groups.
- **Full state cycles, button/form contrast checks, CTA wrap ban, one label per intent** (§4.5): §7 and §15.
- **Labels above inputs, no placeholder-as-label** (§4.6): §7.2, §7.7.
- **Motion must be motivated; reduced motion** (§5, §6.B): §4.6, mapped to the Windows animation setting.
- **Copy self-audit and no filler verbs** (§4.9): error copy template §11, QA item 13.
- **Icons from one real library, no hand-rolled SVG, no emoji** (§3.C, §9.E): Fluent UI System Icons (MIT). Taste's preferred web libraries (Phosphor etc.) are React packages; the equivalent rule "one real family, consistent stroke" is what transfers.
- **Pre-flight check**: the relevant items (Design Read, dials, system honesty, theme lock, color lock, shape lock, button/form contrast, wrap ban, duplicate intent, copy audit, motion motivated, states, cards omitted, icons, no AI tells) were run on this document; all pass.
- **Bilingual re-run (U1, §1.1):** the brief-inference step was repeated for a bilingual Lebanese/Arab-market audience; the Design Read, dials, color lock, shape lock and anti-default list hold unchanged in Arabic. Taste's anti-default discipline was extended to the Arabic surface: no decorative arabesque/calligraphy, no Kufi display type in UI text, no per-language layout divergence. The copy self-audit now covers Arabic copy (masdar buttons, no filler, one term per concept via the glossary, §13.10). The pre-flight check was re-run on both directions; all pass, with the Phase 3 render verifications listed in §16.4 still open.

**Does not transfer (and why)**

- Hero rules, bento grids, logo walls, marquees, testimonials, section-layout repetition, zigzag caps, scroll cues: landing-page composition; the product has no marketing surfaces.
- React/Next/Tailwind/Motion/GSAP stack, Core Web Vitals, breakpoints: web-specific. WPF equivalents are DPI scaling (§4.3), virtualization (§7.6) and responsiveness of the UI thread.
- "Real images required": imagery is not content in a POS; product photos are out of V1 scope.
- "Dark mode mandatory for consumer pages": the product is not consumer-facing and CLAUDE.md §9 limits V1 to light unless explicitly supported; decided by the physical scene (§1).
- "No pure #FFFFFF": deliberately deviated for data surfaces (grids, inputs, forms) to maximize text contrast under shop glare; the canvas and panels are tinted so the page is not flat white.
- "Inter discouraged / Geist, Satoshi preferred": web font advice. For a Windows operational tool, the system font is the right call for Latin (Impeccable Operate permits it explicitly), and the Arabic script gets a bundled OFL UI face chosen for legibility, not fashion (§13.2). Taste's font lists do not cover Arabic at all.
- Taste has no RTL or localization guidance (it targets landing pages). The RTL rules come from Impeccable `harden` (logical start/end instead of left/right, mirrored directional icons, pluralization, locale formatting), translated to WPF: `FlowDirection` at the root replaces CSS logical properties, and the icon catalog's `MirrorInRtl` replaces `[dir=rtl]` transforms (§13.4).
- VISUAL_DENSITY 8 to 10 "mandatory font-mono for numbers": replaced by tabular figures in the proportional UI font, which aligns columns without the costume of monospace (Impeccable craft-floor).
- "Avoid border on every row": a landing-page spec-table rule; in operational data grids a 1 px divider aids row tracking across wide tables. Kept, at the subtlest border token, with no vertical lines and no zebra.

---

## 18. Open Questions / Objections for Project Lead

Decided and removed since the Phase 0 version: **Arabic/RTL in V1** (U1: English + Arabic, §13), **park/hold sale** (U4: no parking; F6 unassigned), **cart persistence across a crash** (U4: single active draft, §9.8), **line removal permission/audit** (U8/D17: neither, §9.11), **cash drawer** (U5, §9.9), **cost method** (U7, §9.10), **optional printer and drawer** (U10, §8.8), **cart-cancel audit** (U12, §7.8), **average-cost correction** (U14, §9.10). Items 2, 3, 6 and 7 below are kept with their numbers (other docs cite them) and marked resolved. Earlier resolved items (D3, D7, D13, split payment) remain as recorded in `ROADMAP.md`.

1. **Native Arabic review of the glossary and copy (blocking for Phase 3 UI sign-off).** §13.10's Arabic terms are a design proposal. Needed: a native speaker familiar with Lebanese retail to confirm, in particular, "الباقي للعميل" (change), "المتبقي للدفع" (remaining), "عميل نقدي" (walk-in), "نقطة البيع" (Register), "الإدارة" (Back office), "إيصال" vs "فاتورة" for the receipt, and "الوردية" (shift). Who provides this reviewer?
2. **Arabic month names.** **Resolved (U1, confirmed 2026-09-30):** Levantine month names (كانون الثاني …) in V1; no month-name setting (§13.5).
3. **Currency symbol position (§13.5).** **Resolved (U1, confirmed 2026-09-30):** symbol, position and separators are store-configured and physical, identical in both UI languages; example `150,000 ل.ل.`; no hard-coded LBP (§13.14).
4. **Bundled Arabic font (§13.2).** Noto Sans Arabic UI (OFL 1.1) adds three TTF files and an OFL notice to the installer. Deployment owner to confirm the third-party notices file and, if the composite-font embedded target fails the Phase 3 test, the per-machine font install fallback.
5. **Narrator in Arabic.** Arabic screen reading needs a Windows Arabic speech voice (language feature). Should `DEPLOYMENT.md` document installing it, or is Arabic Narrator support best-effort in V1?
6. **Open-drawer reason.** **Resolved (U11):** predefined reasons `GIVE_CHANGE`, `CASH_CHECK`, `CORRECTION`, `OTHER` + optional note (0–200), required (3–200) for Other; radio list with no preselection (§9.9). Free text is gone.
7. **Other-user draft dialog.** **Resolved (U13):** a draft belongs to its creator; nobody else can continue or modify it, even with approval; no transfer. Actions: Void (Manager/Owner; Cashier via manager approval in the same dialog) and Sign out, plus Back office when permitted (§9.8).
8. **Chart axes in RTL** (Phase 12): default keeps time/number axes left-to-right (numbers read LTR); to be confirmed by the Phase 12 Taste + Impeccable pass with an Arabic-reading reviewer.
9. **Customer-facing second display** (pole display or second monitor): out of V1 per the one-screen assumption; the total slab is designed so a customer display view could reuse it later (it would show the receipt language, not the cashier's UI language).
10. **Kiosk full-screen for Register:** proposed as a setting (default off). Confirm it is wanted; it hides the Windows title bar and taskbar (the input-language chip, §8.3, compensates for the hidden taskbar indicator).
11. **Tabular-figure and bidi verification** (§3.4, §13.12) must run on a real Windows machine in Phase 3; fallbacks are decided (Semibold money styles; LRE/PDF + LRM instead of isolates). No objection, but these are unverified assumptions until then.
12. **Impeccable workflow artifacts:** Impeccable expects `PRODUCT.md` (via `init`) and a documenter-generated `DESIGN.md` + `.impeccable/design.json` after a build. This document is the governing design spec required by CLAUDE.md; recommend Phase 3 runs Impeccable `init` to create `PRODUCT.md` from §1/§1.1 and the baseline (recording both languages), and treats this file as the source of truth rather than adding a parallel DESIGN.md.
13. **Cross-doc alignment (for the agent owning the other docs):** this document now relies on `ARCHITECTURE.md` for `ILocalizationService`/`{loc:Tr}`, the `TextDirection.Auto` behavior's home in Desktop, `OpenDrawerCommand` + `cash.drawer.open`, the checkout draft (U4) and the raster receipt path; on `DATABASE.md` for `users.preferred_language`, the store default/receipt language settings and the Arabic search normalization; on `SECURITY.md` for the `cash.drawer.open`, `sales.draft.void`, `inventory.cost.correct` and `settings.device.manage` matrix rows; on `ARCHITECTURE.md` §15 for `IHardwareProfile` effective states, `ICashDrawer`, `TriggerCashDrawerCommand`, `TestPrintCommand`/`TestCashDrawerCommand` and `Hardware.DrawerRequiresPrinter`; on `DEPLOYMENT.md` for the OFL notice. §-numbers referenced by other docs (§7.8, §9.4, §9.5, §10.2, §10.4, §13) are unchanged in meaning; §8.8 (Settings → Hardware) is new; §13 is now the full bilingual section.

---

### Change log

- Phase 0: initial design system (this document). Contrast ratios computed from the hex values listed; to be re-verified by the Phase 3 contrast test.
- Phase 0 review fixes: removed the "barcode matches several products" dialog (barcodes are unique, R19) and the Products `[Import]` action (no import in V1, R19); split payment merges extra Cash entries into the single Cash line and defaults the next method to Card (R18); quick tender uses `cashDenominations` and currency formatting fields per `DATABASE.md` §11 (R17); scanner handling no longer relies on `InputLanguageManager`, adds a Scanner test, and references `ARCHITECTURE.md` §11.5 as the canonical detector spec (R20); Restricted-mode enabled list aligned with `LICENSING.md` §6.2 (R1, R9).
- 2026-09-30, owner decisions U1–U9: English + Arabic (RTL) with runtime switching: new §1.1 bilingual Design Read (Taste re-run); §13 rewritten as the bilingual/RTL contract (Noto Sans Arabic UI via composite font, Arabic line heights, WPF mirroring rules, Western digits and LTR isolation, numeric cells physically right-aligned in both directions, mixed-direction text, keyboard in RTL, resource-key/placeholder/plural conventions, Arabic tone, EN/AR glossary, runtime switch UX, localization quality gates, receipt language and raster layout); RTL Register wireframe (§9.2) and back-office RTL note (§8.2); login language toggle, user-menu Language, input-language chip (§8.3, §8.7); `Type.Code` added (§3.2); icon mirroring flag (§6); accessibility language tagging (§12); token lint extended to literal text and direction (§14.3); QA items 16–17 (both directions). U4: crash-recovery banner, price-changed lines, other-user draft void dialog, draft-save warning (§9.8). U5: automatic drawer kick after cash sales, F11 Open drawer with reason and manager-approval variant, drawer error states, allowed in Restricted (§9.9, §8.4, §10.2). U2: receipt number only after completion (§9.4). U7: Average cost display and initial-stock unit cost (§9.10). U8: Del single-key removal, only when the scan box is empty (§9.11). Impeccable audit §16.4 (B1–B21, score 36/40); Taste notes and Open Questions updated.
- 2026-09-30, owner decisions U10–U14 (V1 finalization), Design-System Subagent with Impeccable (§16.5, C1–C14): **U10** printer and drawer optional: new §8.8 Settings → Hardware (replaces "Settings > Devices" everywhere; checkbox switches, drawer connection Through printer/Direct, advanced signal disclosure, inline drawer-requires-printer explanation with one-click fixes and blocked save, Test print/Test drawer on saved settings, scanner and sounds); hardware indicators per effective state (§7.9); Reprint F7, Retry print and Open drawer F11 shown only for enabled devices, `Misconfigured` visible-disabled (§9.1, §10.2, §8.4); device-neutral success copy and fixed commit → print → drawer order (§9.4, §9.9); `CashDrawerUnavailable`, disabled and `Misconfigured` rows (§9.5, §11). **U11** Open drawer dialog with four predefined reasons (radio list, no preselection, digits 1–4) and note required for Other (§9.9, §7.5). **U12** Cancel sale audited, no-op on empty cart, Phase 7 reason slot placeholder (§7.8, §10.2). **U13** draft ownership: other-user dialog with facts, Void / Void (manager approval) / Sign out, no transfer; own closed-shift draft restored, cleared from the No-open-shift state (§9.8). **U14** Owner-only Correct average cost dialog with step-up (§9.10). U1 confirmations: Levantine month names decided, currency example `150,000 ل.ل.` (§13.5, §13.14). Glossary extended; QA item 18; open questions 2, 3, 6, 7 resolved.
- 2026-10-10, Phase 3 implementation (structurally verified on Linux; nothing rendered, see ROADMAP Phase 3 [Win] list): resources in `src/YourPOS.Desktop/Themes` match §14.2 (tokens, 24 control dictionaries, `Theme.xaml` as the only merge in `App.xaml`; `Brushes.HighContrast` and `Typography.Arabic` are runtime overlays applied by `ThemeResources`/`ThemeWiring`). Deviations and additions: (1) no implicit `TextBlock` style, the `Window.Root` style carries font, size and color instead; (2) `KeyHint` also accepts a pre-formatted `Text` (shortcut sheet, status bar); (3) `Brush.Shadow` is deliberately absent from the high-contrast overlay; (4) new styles `MenuItem.Option` (user-menu Language items), `Window.Notice`, `Splash.Root`, `Divider.Vertical`, `Shell.Content(.Padded)`, `Page.Title`, `StatusBar.*`, `Dialog.*`; (5) the status message region follows the rule: latest transient message while active, otherwise the most severe active condition (device warnings, draft-save failure, database unavailable); (6) dialogs are in-window overlays with focus trap and focus restore (`DialogHostView`), the language switch is disabled while one is open; (7) the F1 sheet lists only shortcuts that work on this PC (`IShortcutCatalog`); (8) startup is a Presentation state machine (`StartupViewModel`: splash, database check with 5 s auto-retry and countdown, migrations pending, configuration problem, display settings, license read, `IStartupGate`s for Phase 4) rendered full-window without shell chrome. Automated gates: `tests/YourPOS.Application.Tests/Design` (contrast pairs and documented hex values, token lint, shadow hosts, resource-key resolution and order, high-contrast/Arabic overlay parity, numeric styles tabular and LTR, view-template coverage) plus the localization gates (named-placeholder parity, plural-family completeness, Presentation literal keys exist).
- 2026-10-11, Phase 5 implementation: Products (list + in-place editor), Categories, Inventory (stock levels / movement ledger tabs) and the stock-adjust and correct-average-cost dialogs use only Phase 3 controls and styles (DataGrid numeric cell styles, Badge, SearchBox, EmptyState, SkeletonRows, InlineAlert, Button.* styles); cost columns/actions are hidden for users who may not see cost; no new tokens. Structurally verified on Linux only; visual LTR/RTL review is [Win].
