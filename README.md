# Armor Tailor

A Lethal Company (v81) add-on for two of our mods, [Suit Tailor](https://github.com/9-7-8/LC_SuitTailor) and [Company Armor](https://github.com/9-7-8/LC_CompanyArmor): recolour every armor item the way Suit Tailor recolours the suit. Both are required.

## What it does
- **An Armor tab** next to Suits in Suit Tailor's screen (MoreCompany's cosmetics screen, or Suit Tailor's own screen without MoreCompany). On the left, every armor item Company Armor draws on a body: the eight armor tiers, the Bracing harness, the Weighted boots and the Web cutters (the Gorget is worn under the helmet and has no model). The preview model wears the picked item.
- **Two parts per item, main and trim**, each with Suit Tailor's own editor: a pattern (solid, vertical, horizontal or diagonal stripes, checkerboard, or any black-and-white texture from Suit Tailor's textures folder), two colours, stripe size, and glow (both colours, one of them, or a rainbow that flows over the piece). An item you haven't touched keeps its own look; **Own look** puts one back.
- **Match my suit** gives every item the colours of the suit you're wearing: armor and the harness take the shirt and straps, boots and web cutters the gloves-and-boots part.
- **Share codes** (`AT1-...`): Copy code / Paste code for the whole set, like suit codes.
- **Everyone in the lobby sees your armor in your looks.** Players without Armor Tailor see armor in its own look. Setting `ShowOthersArmorLooks` (General) turns other players' looks off on your screen.

## How it works
- **The tab:** Suit Tailor 0.5.0's `Api.AddTab`. Armor Tailor reuses Suit Tailor's own parts (part, pattern, colour picker, buttons, textures folder, rainbow glow) through Suit Tailor's `InternalsVisibleTo("ArmorTailor")`, so the two editors look and behave the same.
- **Main and trim:** the armor textures are scattered atlases (thousands of small islands), so the item's texture is mapped once, off the main thread: each triangle of the model is drawn into the texture to find which texels the model uses and where each sits on the model. The texture's islands (connected pieces of the model) are sorted into two groups by colour (weighted k-means, k = 2); the bigger group is the main part. A model with one island is split texel by texel; a model in one colour all over has no trim.
- **Patterns run over the piece's shape**, not its texture: height on the piece, and distance around its vertical axis.
- **Painting** keeps the texture's own shading (each texel's brightness against its part's average, as Suit Tailor does for the suit). Without glow, the painted texture goes on a copy of Company Armor's material. With glow, it goes on a copy of the game's own suit material (a shader variant the game ships, as Suit Tailor learned the hard way), with a plain mask and a flat normal map in place of the suit's maps, and a glow map; rainbow glow cycles through Suit Tailor's own code. As in Suit Tailor, glow shows once the game's suit material is known, in a lobby.
- **Bodies:** Company Armor 0.3.0's `Api.Dressed` fires each time a piece is drawn on a body, on every computer; Armor Tailor paints that player's look for that item and swaps the renderers' material. Each drawn item is a `Slot` (`Paint.cs`) that holds a shared `PaintedLook`: one material and its textures per item and look (0.1.2), so two players in the same look, or a body and the designer's preview, use the same ones. It is destroyed at the end of the frame in which its last user lets go (a body dressed again in that frame keeps it).
- **Memory (0.1.2):** painted textures are 512 x 512 with mipmaps, named `ArmorTailor_<item>_<8 hex digits>` (and `..._glow`), uploaded and then made non-readable: 1.4 MB a look, 2.8 MB if it glows, where 0.1.1 held twice that for every player and piece. Only a rainbow glow stays readable (Suit Tailor recolours it). A repaint makes new textures and destroys the old ones. The item's own picture comes from Company Armor 0.3.3's `Api.LookPixels`, once per item; the per-item map (`PieceMap.cs`) keeps that picture, each texel's place on the model and its part: about 3.3 MB an item with a custom look. `CompressArmorLooks` (off by default, not yet compared in the game) compresses with `Texture2D.Compress` (DXT1, about 0.2 MB).
- **Network:** two named messages, like Suit Tailor's worn suits. Each player sends their share code to the host (`ArmorTailor.Mine`); the host keeps everyone's and passes changes on, and the whole table to anyone who joins (`ArmorTailor.Table`).
- **Custom textures** (0.1.1, needs Suit Tailor 0.6.0): the code sent to the lobby (`LookSet.NetCode`) names each custom texture by Suit Tailor's shared id (`TexShare.NetName`: a hash of its pixels, never the file name), and the host notes whose they are (`TexShare.HintIds`). A body painted with an id it doesn't have asks Suit Tailor for it (`TexShare.Want`); when it arrives (`TexShare.Arrived`) every look using it is painted again. Sending, receiving, size limits and the disk cache follow Suit Tailor's *Texture sharing* settings. Players on Armor Tailor 0.1.0 see such a part in colour 1.
- **Saved** in the game's save folder, `SuitTailor/armor-looks.txt` (one share code).

## Patched game methods
| Type::Method | Patch kind | Can skip original? | Why |
|---|---|---|---|
| `StartOfRound::Start` | Postfix | No | Registers the two named messages, sends your looks. |
| `StartOfRound::OnDestroy` | Prefix | No | Unregisters them and lets every painted material go. |

Everything else goes through Suit Tailor's and Company Armor's APIs.

## For other mods
`ArmorTailorMod.Api`: `LocalCode` / `SetLocalCode` (your looks as a share code), `CodeOf(player)`, `ItemsIn(code)`, and the `LocalChanged` event. Best effort: documented, may change before 1.0.

## Settings
| Section | Key | Default | What |
|---|---|---|---|
| General | ShowOthersArmorLooks | true | Draw other players' armor in the looks they picked. Off: their armor keeps its own look on your screen. |
| General | CompressArmorLooks | false | Compress painted looks in graphics memory (about 0.2 MB instead of 1.4 MB each). Colours can band slightly; rainbow glows are never compressed. |

Shown in LethalConfig when it's installed. LobbyCompatibility: client optional.

## Testing
Lethal Company v81, on one Windows PC, with Modpack Builder's Core essentials and Blame Finder. **No human multiplayer play has been done yet**: GitHub pre-releases only until two people have played it.

**0.1.1 (shared textures) builds but hasn't been run in the game yet.** To check with two players: A puts a texture from their own folder (one B doesn't have) on the Kevlar vest's main part and wears the vest; B sees the texture on A's vest, and so does a player who joins later. B's Suit Tailor log says `texture ~… arrived`.

Automated in-game self-test (Debug build only, `--at-test`; never in a release), all on 2026-12-10 with Suit Tailor 0.5.0 and Company Armor 0.3.0 (Debug builds):

| Run | What | Result |
|---|---|---|
| One player, with MoreCompany ([log](test-logs/2026-12-10-solo-morecompany/)) | Main menu: the Armor tab in MoreCompany's screen, all 11 items listed and mapped (main/trim per item below), red on the Kevlar vest and on the boots repaints the preview, horizontal stripes, Match my suit, share code round trip, save file. Landed: your worn vest in your look, items without a look keep theirs, glow map once the game's suit material is known, rainbow glow cycling, boots in their own look, back to the own material | 27 of 27; Blame Finder: only LethalLevelLoader's known `globalTimeSpeedMultiplier` error |
| One player, no MoreCompany ([log](test-logs/2026-12-10-solo-own-screen/)) | The same, in Suit Tailor's own screen (Suits and Armor tabs) | 27 of 27; Blame Finder: the same one error |
| Two copies over LAN ([logs](test-logs/2026-12-10-lan/)) | Host: red vest and blue boots; joiner: green vest. Each sees the other's vest in their look, the joiner sees the host's boots, the host sees the joiner's boots (no look of theirs) in their own look; with ShowOthersArmorLooks off the other's vest is back to its own look and your own keeps yours; on again, theirs returns | 25 of 25 on each side; 0 differences between the two games; 0 "Only the server can reparent" errors; Blame Finder: LethalLevelLoader's error and two game errors from two copies sharing one PC's save files |

The first LAN run failed 2 checks on each side: the test read the other player's vest before their new looks arrived (it was already painted in the menu's Match my suit look). The test now waits for the colours; the mod was unchanged.

Main and trim found per item (texels of a 512 x 512 texture): leather and Kevlar vest one colour (no trim); aluminum and heavy steel plate 101,829 / 14,488; steel plate 16,500 / 1,900; Spartan 18,113 / 9,147; vibranium 58,548 / 54,776; unobtanium 9,771 / 5,793; harness 4,987 / 3,218; boots 86,361 / 39,360 (the front of the boot is trim); web cutters 18,678 / 8,639.

Known: in the menu preview the Weighted boots are placed from the preview model's own toes and heels (menu models stand in a resting pose, where the hand-set fit sinks under the feet), so they show mostly at the soles; on players in game they sit as fitted.

![Stripes on the Kevlar vest in the Armor tab](docs/menu-stripes.png)
![Rainbow glow on the vest and blue boots, worn](docs/worn-glow.png)
![What the other player sees over LAN](docs/lan-joiner-sees-host.png)

## License
GPL-3.0, like Suit Tailor and Company Armor.
