# PeopleHub UI audit and D1 style guide (2026-11-27)

Status: D1 of the design phase. Proposal only. The application UI has not changed. All data is fictional.

## What exists today (measured on the repo at the stage 3 commit)
- One stylesheet, `wwwroot/css/site.css`, 230 lines, with 91 distinct hard-coded hex colours. Variables exist for the main colours only (`--brand` #5b5bd6, `--side` #0f1226, radius 14px).
- Fonts: Inter is named but not shipped, so it falls back to the system font on most devices. Arabic falls back to Noto Arabic or Tahoma, also unshipped. Arabic and Latin therefore look different on every device.
- No dark mode, no `:focus-visible` styles, no `prefers-reduced-motion` handling.
- Spacing, radius and type sizes are repeated literals, not tokens.
- 319 inline `style="..."` attributes across 63 views, so a visual change means editing views, not one stylesheet.
- Direction: the CSS already uses logical properties (no left/right margins or padding), which keeps Arabic right-to-left cheap. This is a strength to keep.
- Layout: dark indigo sidebar plus light content, cards with soft shadows, a demo banner. It is tidy but looks like many generic admin templates, and the brand does not say "people" or "Egypt".

## Proposal (D1)
Open the style guide at `/design/styleguide.html` (static, anonymous, fictional content). It has switches for palette (A, B, C), light and dark, English and Arabic.

- Palettes: **B Nile** (deep teal #0b7a85, warm sand background, amber accent) is recommended. **A Indigo** keeps today's brand, refined. **C Terracotta** is a warmer option. Dark variants exist for all three. Text and button pairs were checked for WCAG AA contrast.
- Type: Inter (Latin) and IBM Plex Sans Arabic (Arabic), both SIL OFL, served from `/fonts` with licence files. Tabular numerals for money and time.
- Tokens first (colour, spacing 4 to 48px, radius 8/12/18, motion 120 and 200ms). Components read tokens only. Logical properties everywhere.
- Components shown: buttons, inputs with error state, badges, KPI cards, table with avatar ring, empty state, skeleton loading, list and detail split, four alert kinds, app shell with sidebar.
- Accessibility: visible focus ring, reduced-motion respected, colour is never the only signal (badges carry text).
- Icons: the app's existing inline SVG icon set is kept for now; any addition must be open licence (Lucide, ISC).

## Not done (later units)
- D2: apply tokens to `site.css`, sign-in page, shell and dashboard, then each module in small pushed units with the 244 render check and pixel inspection.
- D3: dark mode toggle in the app, inline styles moved to classes. Toggle done (see D3 progress); inline-style clean-up still open.
- Decision for Ahmed: pick palette A, B or C (B recommended). Everything else was delegated to the recommendation.

## D2 progress (palette B, Nile)
- Palette B (Nile) was chosen by the owner, relayed by the main agent. The Nile values (teal #0b7a85, sand background, amber accent) are applied as the site-wide CSS variables in `wwwroot/css/site.css`; hard-coded indigo colours in the CSS, layout, org chart, dashboard chart and avatar hues were replaced.
- Fonts: Inter (Latin) and IBM Plex Sans Arabic (Arabic) are now loaded from `/fonts` via `@font-face` in `site.css`. Both are SIL OFL, self-hosted, no CDN. Before this change the site fell back to system fonts.
- Table cells with the `num` class no longer wrap (employee codes and dates).
- Not done yet: dark theme, motion and empty states, per-page polish (D3 to D7). Known open item: the fifth dashboard KPI card sits alone on its row.

## D3 progress (dark theme)
- Dark theme toggle in the top bar (sun/moon button). Route `/Account/Theme?to=dark|light` sets a `ph_theme` cookie (one year, local redirects only) and the layout renders `data-theme` on `<html>`.
- Deviation from the D1 plan, recorded for review: the choice is stored per browser (cookie), not per user account. A per-user setting needs a user preference column and migration; it is left as a later unit.
- `site.css` light surfaces and status tints now read variables (`--surface`, `--surface2`, `--track`, `--t-*`); the dark block redefines them with Nile dark values. Chart grid lines use a class instead of a fixed colour. Chips have dark variants.
- Checks: `tests/browser/theme-toggle.cjs` (default light, toggle, persistence, switch back, open-redirect guard) PASS; 246 role/language renders PASS; EN and AR dark screenshots of dashboard, who-is-away and requests inspected.
- Not covered: the platform console layout and the printable payslip/letter pages keep the light theme. Inline styles in views not yet moved to classes. Dark contrast was checked by eye, not with a contrast tool.

## D4/D5 progress (polish, inline styles)
- Dashboard KPI row fits five cards on one row at 1280 px; the label wraps instead of being cut off. Before, the fifth card sat alone on a second row.
- Motion tokens `--t-fast` (120 ms) and `--t-med` (200 ms) replace the fixed `.15s`; `prefers-reduced-motion` turns transitions and animations off.
- Empty states have a dashed, soft surface instead of bare text.
- Inline styles: 186 of the 386 `style="..."` attributes in views were replaced by utility classes (`mt6` to `mt24`, `mb`, `mb8`, `mb12`, `mb20`, `m0`, `dinline`, `flex1`, `tstart`). About 200 remain (widths, one-off layouts); they are listed by `grep -o 'style="' Views`.
- Checks: 246 renders PASS, platform check PASS, theme toggle PASS; screenshots of dashboard, profile and payroll inspected (EN). Arabic/dark of these pages were not re-inspected in this unit.
- Still open for D6/D7: remaining inline styles, per-page visual review in Arabic and dark, contrast check with a tool, platform console theme.

## D6/D7 progress (Arabic and dark review, platform console)
- D6 review: dashboard, employees, profile, payroll, reports in Arabic with the dark theme, and payroll, attendance in English dark, were screenshotted and inspected; no horizontal overflow on six Arabic dark pages (script check). Defects found and fixed: workflow step pills, outline-danger buttons and status tags had light-theme text colours that were hard to read on dark; they now have dark variants.
- D7: the platform console layout now honours the same theme cookie and has the same toggle (checked in dark: login and company console).
- Still not done: contrast was judged by eye, no contrast tool run; print pages (payslip, letters) stay light by design; the remaining ~200 inline styles; Arabic dark of pages outside the six above.
