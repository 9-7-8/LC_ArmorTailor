# Armor Tailor

**Your armor, your colours.** Paint every piece of [Company Armor](https://github.com/9-7-8/LC_CompanyArmor) the way [Suit Tailor](https://github.com/9-7-8/LC_SuitTailor) paints your suit: stripes, checks, your own pictures, two colours, glow, even a rainbow. Your whole crew sees it.

Bought a Kevlar vest and it's the same grey as everyone else's? Want your Spartan plate to match your custom suit, or your boots to glow so your friends can find you in the dark? Armor Tailor adds an **Armor tab** next to Suits in the suit designer.

![Painting stripes on a Kevlar vest](https://raw.githubusercontent.com/9-7-8/LC_ArmorTailor/main/docs/menu-stripes.png)

## What you get
- **Recolour every armor item:** all eight armor tiers, from the leather vest to unobtanium plate, plus the Bracing harness, Weighted boots and Web cutters.
- **Main and trim:** every item has two parts, each with its own pattern and colours, the same editor as the suit.
- **Patterns:** solid, vertical, horizontal and diagonal stripes, checkerboard, or any black-and-white picture you put in Suit Tailor's textures folder.
- **Glow:** one colour, both, or a flowing rainbow. Good for finding each other in the facility.
- **Match my suit:** one click and all your armor takes the colours of the suit you're wearing.
- **Share codes:** copy your armor's code and send it to a friend. They paste it and wear the same look.
- **Everyone sees it:** your crew sees your armor in your colours, your own pictures included (Suit Tailor sends them, never the file name).

![A rainbow-glowing vest and blue boots in the ship](https://raw.githubusercontent.com/9-7-8/LC_ArmorTailor/main/docs/worn-glow.png)

## What it needs
- Lethal Company v81.
- [Suit Tailor](https://github.com/9-7-8/LC_SuitTailor) 0.6.0 or newer and [Company Armor](https://github.com/9-7-8/LC_CompanyArmor) 0.3.3 or newer.
- Nobody is forced to install it. Friends without Armor Tailor see the normal armor.

It works with or without MoreCompany: the tab sits in MoreCompany's cosmetics screen, or in Suit Tailor's own screen.

## Settings
Two settings, in the BepInEx config file or in LethalConfig in game: *ShowOthersArmorLooks* (turn it off to see everyone else's armor in its normal look) and *CompressArmorLooks* (painted looks use less graphics memory; colours can band slightly).

## Known limits
- The Gorget is worn under the helmet and has no model, so it can't be painted.
- Glow shows once you are in a lobby, not in the main menu.
- The leather and Kevlar vests are one colour all over, so they have no trim part.

## Testing
Automated in-game tests only so far: one player with and without MoreCompany, and two copies of the game over LAN on one PC. Sharing your own pictures with the lobby has not been run in the game yet. Not yet played with a second player, so this is a pre-release. Every run is on [GitHub](https://github.com/9-7-8/LC_ArmorTailor/blob/main/DEVELOPERS.md#testing-in-detail).

<details><summary>Test runs</summary>

| Date | Version | Players | Result |
|---|---|---|---|
| 2026-12-10 | 0.1.0 | 1 (automated, MoreCompany) | 27 of 27 |
| 2026-12-10 | 0.1.0 | 1 (automated, no MoreCompany) | 27 of 27 |
| 2026-12-10 | 0.1.0 | 2 copies over LAN (automated) | 25 of 25 each, 0 differences |

</details>

## Licence
GPL-3.0, like Suit Tailor and Company Armor.
