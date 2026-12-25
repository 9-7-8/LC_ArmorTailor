#if DEBUG
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using CompanyArmorMod;
using GameNetcodeStuff;
using SuitTailor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ArmorTailorMod
{
    /// <summary>Game test (Debug builds only, "--at-test"). Main menu: the Armor tab in MoreCompany's screen, every item's
    /// texture mapped into main and trim, a colour and a pattern painted onto the preview model, Match my suit, the share
    /// code and the save file. Landed: armor put on (Company Armor's test hook), the look drawn on your own body, glow
    /// and rainbow glow once the game's suit material is known, back to the own look. Two copies over LAN
    /// (--mb-lan-host / --mb-lan-join): each sees the other's looks on their armor, and not with ShowOthersArmorLooks off.
    /// Lines "AT PASS / AT FAIL / AT FACT"; results in BepInEx/at-selftest.txt; pictures BepInEx/at-N-*.png.</summary>
    internal static class SelfTest
    {
        static bool Has(string a) => Environment.GetCommandLineArgs().Contains(a);
        static int passes, fails, pictures;
        static string Out => Path.Combine(Paths.BepInExRootPath, "at-selftest.txt");
        const string Kevlar = "companyarmor.kevlar", Boots = "companyarmor.boots";

        internal static void Hook(GameObject host)
        {
            if (!Has("--at-test")) return;
            File.WriteAllText(Out, "");
            host.AddComponent<Runner>();
            Fact("test = on");
        }

        static void Fact(string s) { Plugin.Log.LogInfo("AT FACT " + s); File.AppendAllText(Out, "FACT " + s + "\n"); }
        static void Check(bool ok, string name, string detail = "")
        {
            if (ok) passes++; else fails++;
            var line = (ok ? "PASS " : "FAIL ") + name + (ok || detail == "" ? "" : ": " + detail);
            if (ok) Plugin.Log.LogInfo("AT " + line); else Plugin.Log.LogError("AT " + line);
            File.AppendAllText(Out, line + "\n");
        }

        static IEnumerator Until(Func<bool> f, float secs)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < secs && !f()) yield return null;
        }

        /// <summary>Average colour of an item's main part in a material's painted texture.</summary>
        static Color32? MainColour(Material m, string id)
        {
            var tex = m != null && m.HasProperty("_BaseColorMap") ? m.GetTexture("_BaseColorMap") as Texture2D : null;
            var map = PieceMap.Get(id);
            if (tex == null || map == null || tex.width != map.W) return null;
            var px = Pixels(tex);
            long r = 0, g = 0, b = 0, n = 0;
            for (int k = 0; k < px.Length; k++) if (map.Region[k] == 1) { r += px[k].r; g += px[k].g; b += px[k].b; n++; }
            return n == 0 ? (Color32?)null : new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
        }
        /// <summary>A texture's pixels, bottom row first. Painted looks aren't readable (0.1.2), so they're read back
        /// from the graphics card.</summary>
        static Color32[] Pixels(Texture2D tex)
        {
            if (tex.isReadable) return tex.GetPixels32();
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var read = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, false);
            read.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = read.GetPixels32();
            UnityEngine.Object.Destroy(read);
            return px;
        }
        static string S(Color32? c) => c.HasValue ? $"({c.Value.r},{c.Value.g},{c.Value.b})" : "none";
        static bool Reddish(Color32? c) => c.HasValue && c.Value.r > c.Value.g + 60 && c.Value.r > c.Value.b + 60;
        static bool Greenish(Color32? c) => c.HasValue && c.Value.g > c.Value.r + 60 && c.Value.g > c.Value.b + 60;
        static bool Blueish(Color32? c) => c.HasValue && c.Value.b > c.Value.r + 60 && c.Value.b > c.Value.g + 40;
        static bool Painted(Material m) => m != null && m.name.StartsWith("ArmorTailor_");

        static ItemLook Solid(Color32 c, float glow = 0, GlowOn on = GlowOn.Both) =>
            new ItemLook { Parts = new[] { new Part { A = c, B = c, Glow = glow, GlowOn = on }, new Part { A = new Color32(30, 30, 30, 255), B = new Color32(30, 30, 30, 255) } } };

        static void SetLooks(params (string id, ItemLook look)[] items)
        {
            var s = new LookSet();
            foreach (var (id, l) in items) s.Items[id] = l;
            Mine.Replace(s);
        }

        class Runner : MonoBehaviour
        {
            bool menuStarted, gameStarted;

            void Update()
            {
                if (!menuStarted && ArmorTab.Last != null)
                {
                    var menu = FindObjectOfType<MenuManager>();
                    if (menu != null && !menu.isInitScene) { menuStarted = true; StartCoroutine(Menu()); }
                }
                var sor = StartOfRound.Instance;
                if (gameStarted || sor == null || sor.localPlayerController == null || !sor.shipHasLanded || RoundManager.Instance == null || !RoundManager.Instance.dungeonCompletedGenerating) return;
                gameStarted = true;
                StartCoroutine(Has("--mb-lan-join") ? Lan(false) : Has("--mb-lan-host") ? Lan(true) : Landed());
            }

            static PlayerControllerB Me => StartOfRound.Instance.localPlayerController;
            static PlayerControllerB Other => StartOfRound.Instance.allPlayerScripts.FirstOrDefault(p => p != null && p != Me && p.isPlayerControlled);

            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                var path = Path.Combine(Paths.BepInExRootPath, $"at-{++pictures}-{name}.png");
                ScreenCapture.CaptureScreenshot(path);
                Fact($"picture = {Path.GetFileName(path)}");
                yield return new WaitForSecondsRealtime(0.4f);
            }

            static void Click(string name)
            {
                var t = Resources.FindObjectsOfTypeAll<Button>().FirstOrDefault(b => b != null && b.name == name && b.gameObject.scene.IsValid());
                if (t != null) t.onClick.Invoke(); else Fact("no button " + name);
            }

            // ---------------- main menu (the smoke test hosts after 20 s) ----------------
            IEnumerator Menu()
            {
                Mine.Replace(new LookSet());
                yield return new WaitForSecondsRealtime(1f);
                if (OwnMenu.Built) OwnMenu.Show(true);   // no MoreCompany: Suit Tailor's own screen
                else Click("ActivateButton");             // MoreCompany's button: opens its cosmetics screen
                yield return new WaitForSecondsRealtime(0.5f);
                Click("SuitTailorTabArmor");
                yield return new WaitForSecondsRealtime(0.5f);
                var tab = ArmorTab.Last;
                var panel = Resources.FindObjectsOfTypeAll<RectTransform>().FirstOrDefault(r => r.name == "SuitTailorExtraArmor" && r.gameObject.scene.IsValid());
                Check(panel != null && panel.gameObject.activeInHierarchy, $"menu: the Armor tab opens next to Suits ({(OwnMenu.Built ? "Suit Tailor's own screen" : "MoreCompany's screen")})");
                var ids = tab.IdsForTest;
                Fact("items: " + string.Join(", ", ids));
                Check(ids.Length == 11 && ids.Contains(Kevlar) && ids.Contains(Boots), "menu: every drawn armor item is listed (8 tiers, harness, boots, web cutters)", ids.Length.ToString());
                yield return Until(() => ids.All(i => PieceMap.Get(i) != null), 12f);
                foreach (var id in ids)
                {
                    var m = PieceMap.Get(id);
                    if (m == null) { Check(false, $"menu: {id} texture mapped", "not ready after 12 s"); continue; }
                    int main = m.Region.Count(r => r == 1), trim = m.Region.Count(r => r == 2);
                    Fact($"{id}: main {main} texels {S(m.MainColour)}, trim {trim} texels {S(m.TrimColour)}, height {m.Height:0.###}");
                    Check(main > 1000, $"menu: {id} has a main part", main.ToString());
                }
                tab.SelectForTest(Array.IndexOf(ids, Kevlar));
                yield return new WaitForSecondsRealtime(0.5f);
                Check(tab.PartsOnModelForTest > 0, "menu: the picked item is worn by the preview model", tab.PartsOnModelForTest.ToString());
                yield return Shot("menu-kevlar-own-look");
                tab.ColourForTest(0, new Color32(220, 20, 20, 255));
                yield return Until(() => Painted(tab.ModelMaterialForTest), 6f);
                var c = MainColour(tab.ModelMaterialForTest, Kevlar);
                Check(Painted(tab.ModelMaterialForTest) && Reddish(c), "menu: red on the main part repaints the preview's vest", $"{tab.ModelMaterialForTest?.name} {S(c)}");
                yield return Shot("menu-kevlar-red");
                tab.PatternForTest(0, Pattern.Horizontal);
                yield return new WaitForSecondsRealtime(1.2f);
                var tex = tab.ModelMaterialForTest?.GetTexture("_BaseColorMap") as Texture2D;
                var map = PieceMap.Get(Kevlar);
                int light = 0, red = 0;
                if (tex != null) { var px = Pixels(tex); for (int k = 0; k < px.Length; k++) if (map.Region[k] == 1) { if (px[k].g > 150) light++; else if (px[k].r > px[k].g + 60) red++; } }
                Check(light > 500 && red > 500, "menu: horizontal stripes paint both colours over the vest", $"light {light}, red {red}");
                yield return Shot("menu-kevlar-stripes");
                // boots: main red, trim green (which part covers what on a dark piece)
                tab.SelectForTest(Array.IndexOf(ids, Boots));
                yield return new WaitForSecondsRealtime(0.3f);
                tab.ColourForTest(0, new Color32(220, 20, 20, 255));
                tab.ColourForTest(1, new Color32(20, 210, 40, 255));
                yield return Until(() => Reddish(MainColour(tab.ModelMaterialForTest, Boots)), 6f);
                Check(Reddish(MainColour(tab.ModelMaterialForTest, Boots)), "menu: the boots' main part paints red", S(MainColour(tab.ModelMaterialForTest, Boots)));
                yield return Shot("menu-boots-red-green");
                tab.MatchForTest();
                yield return new WaitForSecondsRealtime(1.2f);
                var shirt = Library.Worn?.Parts[Design.Shirt];
                var k2 = Mine.Set.Get(Kevlar);
                Check(Mine.Set.Items.Count == ids.Length && k2 != null && shirt != null && k2.Parts[0].A.Equals(shirt.A), "menu: Match my suit gives every item the worn suit's colours",
                    $"{Mine.Set.Items.Count} items, kevlar {S(k2?.Parts[0].A)}, shirt {S(shirt?.A)}");
                yield return Shot("menu-match-suit");
                var code = Mine.Set.ToCode();
                Check(LookSet.TryParse(code, out var back) && back.ToCode() == code, "menu: the share code reads back the same", code.Length + " characters");
                tab.SaveForTest();
                var file = Path.Combine(Application.persistentDataPath, "SuitTailor", Mine.TestFile);
                Check(File.Exists(file) && File.ReadAllText(file) == code, "menu: the looks are saved (test file, never the player's own)");
                Fact($"menu done: {passes} pass, {fails} fail");
            }

            // ---------------- landed, one player ----------------
            IEnumerator Landed()
            {
                yield return new WaitForSecondsRealtime(3f);
                var kevlarDef = CompanyArmorMod.Api.Tiers.First(d => d.Id == Kevlar);
                SetLooks((Kevlar, Solid(new Color32(220, 20, 20, 255))));
                Worn.TestSet(new WornState { Tier = kevlarDef.Tier, Wear = kevlarDef.MaxWear, Pieces = Piece.Boots | Piece.Harness | Piece.WebCutters });
                yield return Until(() => Painted(Wearers.MaterialOn(Me, Kevlar)), 8f);
                var m = Wearers.MaterialOn(Me, Kevlar);
                Check(Painted(m) && Reddish(MainColour(m, Kevlar)), "landed: your worn vest is drawn in your look", $"{m?.name} {S(MainColour(m, Kevlar))}");
                Check(!Painted(Wearers.MaterialOn(Me, Boots)) && Wearers.MaterialOn(Me, Boots) != null, "landed: items without a look of yours keep their own", Wearers.MaterialOn(Me, Boots)?.name);
                yield return OwnPicture("own-kevlar-red");
                Check(Painter.GlowTemplate != null, "landed: the game's suit material is known (glow can show)");
                SetLooks((Kevlar, Solid(new Color32(20, 200, 255, 255), 1f, GlowOn.Rainbow)), (Boots, Solid(new Color32(20, 40, 230, 255), 0.8f)));
                yield return Until(() => { var x = Wearers.MaterialOn(Me, Kevlar); return x != null && x.IsKeywordEnabled("_EMISSIVE_COLOR_MAP") && Painted(Wearers.MaterialOn(Me, Boots)); }, 8f);
                m = Wearers.MaterialOn(Me, Kevlar);
                Check(m != null && m.IsKeywordEnabled("_EMISSIVE_COLOR_MAP") && m.GetTexture("_EmissiveColorMap") != null, "landed: a glowing look gets a glow map", m == null ? "none" : string.Join(" ", m.shaderKeywords));
                Check(Painter.CyclingForTest > 0, "landed: the rainbow glow is cycling", Painter.CyclingForTest.ToString());
                Check(Blueish(MainColour(Wearers.MaterialOn(Me, Boots), Boots)), "landed: the boots take their own look too", S(MainColour(Wearers.MaterialOn(Me, Boots), Boots)));
                yield return OwnPicture("own-rainbow-glow-blue-boots");
                SetLooks();
                yield return new WaitForSecondsRealtime(1f);
                Check(Wearers.MaterialOn(Me, Kevlar) == CompanyArmorMod.Api.LookMaterial(Kevlar), "landed: with no look, the vest is back to its own material", Wearers.MaterialOn(Me, Kevlar)?.name);
                Worn.TestSet(new WornState());
                Fact($"landed done: {passes} pass, {fails} fail");
            }

            /// <summary>A picture of your own body: drawn fully for one rendered frame (in first person it's a shadow only).</summary>
            IEnumerator OwnPicture(string name)
            {
                yield return new WaitForEndOfFrame();
                var rs = Me.GetComponentsInChildren<Renderer>(true).Where(r => r == Me.thisPlayerModel || r.name.StartsWith("CompanyArmor_")).ToList();
                var was = rs.Select(r => r.shadowCastingMode).ToList();
                foreach (var r in rs) r.shadowCastingMode = ShadowCastingMode.On;
                yield return Picture(Me, name);
                for (int i = 0; i < rs.Count; i++) if (rs[i] != null) rs[i].shadowCastingMode = was[i];
            }

            /// <summary>A picture of a player from a test camera two metres in front (or whichever side is clear).</summary>
            IEnumerator Picture(PlayerControllerB at, string name)
            {
                var chest = at.transform.position + Vector3.up * 1.4f;
                Vector3 from = chest + at.transform.forward * 3.2f;
                for (int i = 0; i < 8; i++)
                {
                    var dir = Quaternion.Euler(0f, 45f * i, 0f) * at.transform.forward;
                    if (!Physics.Raycast(chest, dir, 3.4f, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) { from = chest + dir * 3.2f; break; }
                }
                var go = new GameObject("ArmorTailorTestCamera");
                var cam = go.AddComponent<Camera>(); cam.fieldOfView = 50f; cam.nearClipPlane = 0.05f;
                cam.cullingMask = Me.gameplayCamera.cullingMask | (1 << at.thisPlayerModel.gameObject.layer);
                go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                go.transform.position = from; go.transform.LookAt(at.transform.position + Vector3.up * 0.9f);
                var rt = new RenderTexture(960, 720, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();
                var tex = new Texture2D(960, 720, TextureFormat.RGB24, false);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 960, 720), 0, 0); RenderTexture.active = prev;
                var path = Path.Combine(Paths.BepInExRootPath, $"at-{++pictures}-{name}.png");
                File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
                Fact($"picture = {Path.GetFileName(path)}");
                Destroy(tex); cam.targetTexture = null; rt.Release(); Destroy(rt); Destroy(go);
                yield return null;
            }

            // ---------------- two copies over LAN ----------------
            /// <summary>The host wears a red vest and blue boots, the joiner a green vest; each checks the other's.</summary>
            IEnumerator Lan(bool host)
            {
                string who = host ? "lan host" : "lan joiner";
                yield return new WaitForSecondsRealtime(3f);
                yield return Until(() => Other != null, 60f);
                var other = Other;
                Check(other != null, $"{who}: the other player is in the game");
                if (other == null) yield break;
                if (host) SetLooks((Kevlar, Solid(new Color32(220, 20, 20, 255))), (Boots, Solid(new Color32(20, 40, 230, 255))));
                else SetLooks((Kevlar, Solid(new Color32(20, 210, 40, 255))));
                var kevlarDef = CompanyArmorMod.Api.Tiers.First(d => d.Id == Kevlar);
                Worn.TestSet(new WornState { Tier = kevlarDef.Tier, Wear = kevlarDef.MaxWear, Pieces = Piece.Boots });
                // the other's looks from the menu (Match my suit) are already painted: wait for the colours they set now
                Func<Color32?, bool> theirs = host ? (Func<Color32?, bool>)Greenish : Reddish;
                yield return Until(() => theirs(MainColour(Wearers.MaterialOn(other, Kevlar), Kevlar)) && (host || Blueish(MainColour(Wearers.MaterialOn(other, Boots), Boots)))
                                         && (!host || !Painted(Wearers.MaterialOn(other, Boots))), 60f);
                var m = Wearers.MaterialOn(other, Kevlar);
                var c = MainColour(m, Kevlar);
                Check(Painted(m) && (host ? Greenish(c) : Reddish(c)), $"{who}: the other player's vest is drawn in their look", $"{m?.name} {S(c)}");
                if (!host)
                {
                    var b = Wearers.MaterialOn(other, Boots);
                    Check(Painted(b) && Blueish(MainColour(b, Boots)), $"{who}: the host's boots are drawn in the host's look", $"{b?.name} {S(MainColour(b, Boots))}");
                }
                else Check(!Painted(Wearers.MaterialOn(other, Boots)) && Wearers.MaterialOn(other, Boots) != null, $"{who}: the joiner's boots (no look of theirs) keep their own look", Wearers.MaterialOn(other, Boots)?.name);
                yield return Picture(other, host ? "lan-host-sees-joiner" : "lan-joiner-sees-host");
                Plugin.ShowOthers.Value = false;
                yield return new WaitForSecondsRealtime(0.5f);
                Check(Wearers.MaterialOn(other, Kevlar) == CompanyArmorMod.Api.LookMaterial(Kevlar), $"{who}: ShowOthersArmorLooks off: the other's vest keeps its own look", Wearers.MaterialOn(other, Kevlar)?.name);
                Check(Painted(Wearers.MaterialOn(Me, Kevlar)), $"{who}: ShowOthersArmorLooks off: your own vest keeps your look", Wearers.MaterialOn(Me, Kevlar)?.name);
                Plugin.ShowOthers.Value = true;
                yield return Until(() => Painted(Wearers.MaterialOn(other, Kevlar)), 5f);
                Check(Painted(Wearers.MaterialOn(other, Kevlar)), $"{who}: setting back on: their look returns");
                // stay a while so the other side finishes its checks
                yield return new WaitForSecondsRealtime(20f);
                Fact($"{who} done: {passes} pass, {fails} fail");
            }
        }
    }
}
#endif
