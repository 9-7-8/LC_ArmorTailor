# Changelog

## 0.1.3
- Code clean-up; no change in behaviour.

## 0.1.2
- Less memory: a painted armor look is now held once, on the graphics card, and shared by everyone wearing the same look, instead of twice for every player and piece. Four players with three painted pieces each: about 17 MB instead of 34 MB (twice those with glow). Nothing looks different.
- When Company Armor redraws armor on a body, the paint it already had goes straight back on instead of being painted again.
- New setting `CompressArmorLooks` (off): compresses painted looks to about a seventh of the memory. Colours can band slightly on smooth shading, so compare before leaving it on.
- Needs Company Armor 0.3.3.

## 0.1.1
- Your own textures on armor now show for the whole lobby: Suit Tailor 0.6.0 sends them to the other players (only the picture, never its file name), with its Texture sharing settings. Needs Suit Tailor 0.6.0.

## 0.1.0
- First version: an Armor tab next to Suits in Suit Tailor's screen to recolour every Company Armor item (eight tiers, harness, boots, web cutters): main and trim parts, each with a pattern, two colours and glow (rainbow too), Own look, Match my suit, share codes. Everyone in the lobby sees your looks; the ShowOthersArmorLooks setting turns other players' looks off on your screen.
