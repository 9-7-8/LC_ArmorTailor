# Armor Tailor

**Your armor, your colours.** Paint every piece of [Company Armor](https://github.com/9-7-8/LC_CompanyArmor) the way [Suit Tailor](https://github.com/9-7-8/LC_SuitTailor) paints your suit: stripes, checks, your own textures, two colours, glow, even a rainbow. Your whole crew sees it.

Bought a Kevlar vest and it's the same grey as everyone else's? Want your Spartan plate to match your custom suit, or your boots to glow so your friends can find you in the dark? Armor Tailor adds an **Armor tab** right next to Suits in the suit designer.

## What you can do
- **Recolour every armor item:** all eight armor tiers, from the leather vest to unobtanium plate, plus the Bracing harness, Weighted boots and Web cutters.
- **Main and trim:** every item has two parts, each with its own pattern and colours, the same editor as the suit.
- **Patterns:** solid, vertical, horizontal and diagonal stripes, checkerboard, or any black-and-white picture you put in Suit Tailor's textures folder. Your crew sees your pictures too: Suit Tailor sends them (never the file name), with its *Texture sharing* settings.
- **Glow:** make one colour, both, or a flowing rainbow glow. Great for finding each other in the facility.
- **Match my suit:** one click and all your armor takes the colours of the suit you're wearing.
- **Share codes:** copy your armor's code and send it to a friend; they paste it and wear the same look.
- **Everyone sees it:** your crew sees your armor in your colours. Friends without Armor Tailor see the normal armor, so nobody is forced to install it.

The preview model on the right wears the piece you're painting, so you see every change straight away.

![Painting stripes on a Kevlar vest](https://raw.githubusercontent.com/9-7-8/LC_ArmorTailor/main/docs/menu-stripes.png)

![A rainbow-glowing vest and blue boots in the ship](https://raw.githubusercontent.com/9-7-8/LC_ArmorTailor/main/docs/worn-glow.png)

## Needs
- [Suit Tailor](https://github.com/9-7-8/LC_SuitTailor) 0.6.0 or newer
- [Company Armor](https://github.com/9-7-8/LC_CompanyArmor) 0.3.0 or newer

Works with or without MoreCompany (the tab sits in MoreCompany's cosmetics screen, or in Suit Tailor's own screen), and with LethalConfig for its one setting: *ShowOthersArmorLooks* (turn it off to see everyone else's armor in its normal look).

## Testing
Automated in-game tests only so far (one player with and without MoreCompany, and two copies over LAN on one PC); nobody has played it by hand yet, so this is a pre-release. Details and every run are on [GitHub](https://github.com/9-7-8/LC_ArmorTailor#testing).

<details><summary>Test runs</summary>

| Date | Version | Players | Result |
|---|---|---|---|
| 2026-12-10 | 0.1.0 | 1 (automated, MoreCompany) | 27 of 27 |
| 2026-12-10 | 0.1.0 | 1 (automated, no MoreCompany) | 27 of 27 |
| 2026-12-10 | 0.1.0 | 2 copies over LAN (automated) | 25 of 25 each, 0 differences |

</details>
