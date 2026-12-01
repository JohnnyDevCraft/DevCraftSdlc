# Theme

## Purpose

Track the active visual theme, design choices, and reusable theme assets for DevCraft.

## Colors

- Primary: Green (Spectre.Console `green`), used for the `Dev` half of the logo and for success and section-title markup
- Secondary: Purple (Spectre.Console `purple`), used for the `Craft` half of the logo
- Accent: Pending
- Surface: Terminal default
- Text: Terminal default

## Typography

- Heading Font: Figgle `Standard` FIGlet font for the ASCII-art `DevCraft` logo
- Body Font: Terminal monospace font

## Components

- Button style: Not applicable (console)
- Card style: Not applicable (console)
- Form style: Terminal.Gui pre-filled field forms and long-text editors, with a Terminal.Gui header
- Menus and prompts: Spectre.Console selection menus and status lines

## Assets

- Logos: ASCII-art `DevCraft` logo rendered by `CliLogoRenderer`, followed by `© 2026 Xelseor LLC`, `Designed and created by JohnnyDevCraft`, and a version line
- Icons: Pending
- Backgrounds: Pending
- Theme Folder: Not started
- Vector Asset Source: Not selected

## Version 2 Desktop Theme (planned)

Operator direction, 2026-11-30, for DevCraft.UI (feature b0570914-2bc9-4b62-9e82-717989f38151, Version 2). Nothing is
built yet. The source is the JohnnyDevCraft brand image, stored as `brand-reference.png` in the feature folder. The
full token table and look-and-feel notes are in that feature's `spec.md`.

- Brand green: `#22D85F` (mid `#1CBB51`, deep `#0E9A43`) - primary accent and accent text
- Brand purple: `#5625D7` (light `#6234DF`, deep `#3815A9`) - fills, selection and large shapes; too dark for small text
- Canvas: `#05050A`; surfaces `#120A26` and `#190449`; green surface `#0F3622`
- Text: `#E2EEF1`
- Look and feel: dark canvas, diagonal angular panels, thin glowing green and purple edge lines, hexagon mesh texture,
  small wide-spaced uppercase labels, split purple and green divider, chevron and `J` mark

## Notes

Console theming focuses on Spectre.Console colors, rule panels, tables, prompts, status output, and ASCII-art banners. Branding constants live in `src/DevCraft.Cli/CliBranding.cs`.
