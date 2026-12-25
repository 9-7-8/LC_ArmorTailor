# Armor Tailor

Recolour your armor in Lethal Company (v81). Armor Tailor paints every piece of [Company Armor](https://github.com/9-7-8/LC_CompanyArmor) the way [Suit Tailor](https://github.com/9-7-8/LC_SuitTailor) paints your suit: patterns, two colours, glow, even a rainbow. Your whole crew sees it.

![Stripes on the Kevlar vest in the Armor tab](docs/menu-stripes.png)

## What you get
- **An Armor tab** next to Suits in the suit designer. It lists every armor item drawn on your body: the eight armor tiers, the Bracing harness, the Weighted boots and the Web cutters. The preview model wears the item you picked.
- **Two parts per item, main and trim.** Each has a pattern (solid, vertical, horizontal or diagonal stripes, checkerboard, or any black-and-white picture from Suit Tailor's textures folder), two colours, a stripe size and glow (both colours, one of them, or a flowing rainbow).
- **Own look** puts an item back to its normal look. Items you haven't touched keep theirs.
- **Match my suit** gives all your armor the colours of the suit you're wearing.
- **Share codes** (`AT1-...`): copy your whole set and send it to a friend, who pastes it.
- **Everyone in the lobby sees your armor in your looks**, your own pictures included (Suit Tailor sends them, never the file name).

![Rainbow glow on the vest and blue boots, worn](docs/worn-glow.png)

## What it needs
- Lethal Company v81 with BepInEx.
- [Suit Tailor](https://github.com/9-7-8/LC_SuitTailor) 0.6.0 or newer and [Company Armor](https://github.com/9-7-8/LC_CompanyArmor) 0.3.3 or newer. Both are required.
- Nobody is forced to install it. Players without Armor Tailor see armor in its normal look.

It works with or without MoreCompany: the tab sits in MoreCompany's cosmetics screen, or in Suit Tailor's own screen.

## Settings
Two settings, in the BepInEx config file or in LethalConfig in game:
- `ShowOthersArmorLooks` (on): turn it off to see other players' armor in its normal look.
- `CompressArmorLooks` (off): painted looks use less graphics memory. Colours can band slightly.

## Install
Download the zip from [Releases](https://github.com/9-7-8/LC_ArmorTailor/releases) and import it into your mod manager, or unzip it into your profile folder. Install Suit Tailor and Company Armor the same way.

## Known limits
- The Gorget is worn under the helmet and has no model, so it can't be painted.
- Glow shows once you are in a lobby, not in the main menu.
- In the menu preview the Weighted boots show mostly at the soles. On players in game they sit as fitted.
- The leather and Kevlar vests are one colour all over, so they have no trim part.

## Testing
Automated in-game tests only so far: one player with and without MoreCompany, and two copies of the game over LAN on one PC. Sharing your own pictures with the lobby has not been run in the game yet. Not yet played with a second player, so this is a pre-release.

## Licence
GPL-3.0, like Suit Tailor and Company Armor.

Developers: how it works, the patched game methods, the API and the test runs are in [DEVELOPERS.md](DEVELOPERS.md).
