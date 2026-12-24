using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SuitTailor;
using UnityEngine;
using static SuitTailor.PixelMath;

namespace ArmorTailorMod
{
    /// <summary>Paints an item's look onto its texture the way Suit Tailor paints a suit: every texel of a part takes the
    /// part's colour (or pattern), keeping the texture's own shading; glowing parts also get a glow texture. The
    /// painting runs off the main thread.</summary>
    internal static class Paint
    {
        internal class Painted { public Color32[] Albedo, Glow; public Painter.RainbowGlow Rainbow; public int GlowSize; }

        /// <summary>The painting itself (worker thread, no Unity objects).</summary>
        internal static Painted Run(PieceMap m, ItemLook look, int glowSize)
        {
            var outPx = (Color32[])m.Base.Clone();
            bool glow = look.AnyGlow;
            int gs = glowSize;
            var glowAcc = glow ? new float[gs * gs * 3] : null;
            var glowN = glow ? new int[gs * gs] : null;
            float[] rbGain = null, rbPhase = null;
            var texs = look.Parts.Select(p => p.Pattern == Pattern.Texture ? Textures.Get(p.Tex) : null).ToArray();
            for (int k = 0; k < m.Region.Length; k++)
            {
                int r = m.Region[k];
                if (r == 0) continue;
                var p = look.Parts[r - 1];
                float shade = Clamp((float)Math.Sqrt(m.L[k] / m.RefL[r]), 0.6f, 1.35f);
                float u = m.U[k], s = m.S[k];
                float w = m.Height / Math.Max(2, (int)p.Count);
                float a1;
                switch (p.Pattern)
                {
                    case Pattern.Vertical: a1 = Odd(s / w) ? 0f : 1f; break;
                    case Pattern.Horizontal: a1 = Odd(u / w) ? 0f : 1f; break;
                    case Pattern.DiagonalL: a1 = Odd((u + s) * 0.7071f / w) ? 0f : 1f; break;
                    case Pattern.DiagonalR: a1 = Odd((u - s) * 0.7071f / w) ? 0f : 1f; break;
                    case Pattern.Checker: a1 = (Floor(u / w) + Floor(s / w)) % 2 != 0 ? 0f : 1f; break;
                    case Pattern.Texture: var t = texs[r - 1]; a1 = t == null ? 1f : Textures.Sample(t, s / w, u / w); break;
                    default: a1 = 1f; break;
                }
                float ph = (u + s) / m.Height;   // the rainbow flows up the piece, like over the suit
                Color32 c = p.Pattern == Pattern.Rainbow ? Rainbow(ph) : a1 >= 1f ? p.A : a1 <= 0f ? p.B : Lerp(p.B, p.A, a1);
                outPx[k] = new Color32(B(c.r * shade), B(c.g * shade), B(c.b * shade), 255);
                if (!glow || p.Glow <= 0) continue;
                int x = k % m.W, y = k / m.W;
                int e = (y * gs / m.H) * gs + x * gs / m.W;
                if (p.GlowOn == GlowOn.Rainbow)
                {
                    if (rbGain == null) { rbGain = new float[gs * gs]; rbPhase = new float[gs * gs]; }
                    rbGain[e] += p.Glow; rbPhase[e] = ph - (float)Math.Floor(ph);
                    glowN[e]++;
                    continue;
                }
                float g = p.Pattern == Pattern.Solid || p.Pattern == Pattern.Rainbow || p.GlowOn == GlowOn.Both ? 1f : p.GlowOn == GlowOn.First ? a1 : 1f - a1;
                glowAcc[e * 3] += c.r * p.Glow * g; glowAcc[e * 3 + 1] += c.g * p.Glow * g; glowAcc[e * 3 + 2] += c.b * p.Glow * g;
                glowN[e]++;
            }
            var res = new Painted { Albedo = outPx, GlowSize = gs };
            if (glow)
            {
                // texels per glow texel (the same size now: both are 512)
                float per = Math.Max(1f, (float)m.W * m.H / (gs * gs));
                res.Glow = new Color32[gs * gs];
                for (int e = 0; e < res.Glow.Length; e++)
                    res.Glow[e] = new Color32(B(glowAcc[e * 3] / per), B(glowAcc[e * 3 + 1] / per), B(glowAcc[e * 3 + 2] / per), 255);
                if (rbGain != null)
                {
                    var idx = Enumerable.Range(0, rbGain.Length).Where(e => rbGain[e] > 0).ToArray();
                    res.Rainbow = new Painter.RainbowGlow
                    {
                        Index = idx,   // already in the texture's own (bottom-up) order
                        Phase = idx.Select(e => (byte)(rbPhase[e] * 255.99f)).ToArray(),
                        Gain = idx.Select(e => B(Math.Min(1f, rbGain[e] / per) * 255f)).ToArray(),
                    };
                }
            }
            return res;
        }
    }

    /// <summary>One painted look in use: an item on one body (or the designer's preview). It owns its material and
    /// textures, repaints when the look changes, and hands the material to whoever is drawing the item.</summary>
    internal class Slot
    {
        static readonly List<Slot> live = new List<Slot>();
        static Texture2D mask, flat;

        readonly string id;
        string wantKey, haveKey, workKey;
        ItemLook want;
        Task<Paint.Painted> work;
        Material mat;
        bool matGlows;
        Texture2D albedo, glowTex;
        /// <summary>Called with the material each time it's (re)painted.</summary>
        public Action<Material> Ready;

        public Slot(string id) { this.id = id; live.Add(this); }

        public Material Material => mat;

        /// <summary>Paint this look (null: the item's own look: Ready gets Company Armor's material).</summary>
        public void Want(ItemLook look)
        {
            if (look == null)
            {
                want = null; wantKey = null;
                Ready?.Invoke(CompanyArmorMod.Api.LookMaterial(id));
                return;
            }
            want = look.Clone();
            foreach (var t in want.TextureIds) TexShare.Want(t);   // another player's texture: asked for; TextureArrived repaints
            wantKey = LookSet.KeyOf(want) + (look.AnyGlow && Painter.GlowTemplate != null ? "+g" : "");
            if (wantKey == haveKey && mat != null) Ready?.Invoke(mat);
        }

        /// <summary>One of Suit Tailor's shared textures arrived: looks painted without it are painted again.</summary>
        public static void TextureArrived(string id)
        {
            foreach (var s in live)
                if (s.want != null && s.want.TextureIds.Contains(id)) { s.haveKey = null; s.workKey = null; }
        }

        /// <summary>Every frame: start or finish painting.</summary>
        public static void PumpAll()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                try { live[i].Pump(); }
                catch (Exception e) { Plugin.Log.LogError("Painting an armor look failed: " + e); live[i].work = null; live[i].wantKey = live[i].haveKey; }
            }
        }

        void Pump()
        {
            // the game's suit material (which can glow) turned up: repaint glowing looks
            if (want != null && want.AnyGlow && Painter.GlowTemplate != null && wantKey != null && !wantKey.EndsWith("+g")) wantKey += "+g";
            if (work != null)
            {
                if (!work.IsCompleted) return;
                var done = work; var key = workKey; work = null;
                if (!done.IsFaulted && key == wantKey) { Upload(done.Result); haveKey = key; Ready?.Invoke(mat); }
            }
            if (want == null || wantKey == null || wantKey == haveKey) return;
            var map = PieceMap.Get(id);
            if (map == null) return;   // still being worked out
            var look = want; workKey = wantKey;
            work = Task.Run(() => Paint.Run(map, look, Painter.GlowSize));
        }

        void Upload(Paint.Painted p)
        {
            bool glows = p.Glow != null && Painter.GlowTemplate != null;
            var map = PieceMap.Get(id);
            if (mat == null || matGlows != glows)
            {
                if (mat != null) UnityEngine.Object.Destroy(mat);
                var own = CompanyArmorMod.Api.LookMaterial(id);
                mat = glows ? new Material(Painter.GlowTemplate) : new Material(own);
                mat.name = "ArmorTailor_" + id;
                matGlows = glows;
                if (glows) SetUpGlow(mat, own);
            }
            if (albedo == null) albedo = new Texture2D(map.W, map.H, TextureFormat.RGBA32, true, false) { name = "ArmorTailor_" + id, anisoLevel = 4 };
            albedo.SetPixels32(p.Albedo);
            albedo.Apply(true, false);
            mat.SetTexture("_BaseColorMap", albedo);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedo);
            if (!glows) return;
            if (glowTex == null) glowTex = new Texture2D(p.GlowSize, p.GlowSize, TextureFormat.RGBA32, true, false) { name = "ArmorTailor_glow_" + id };
            glowTex.SetPixels32(p.Glow);
            glowTex.Apply(true, false);
            mat.SetTexture("_EmissiveColorMap", glowTex);
            if (p.Rainbow != null && p.Rainbow.Index.Length > 0)
            {
                var topDown = new Color32[p.Glow.Length];   // Suit Tailor's cycling takes the glow top row first
                for (int y = 0; y < p.GlowSize; y++) Array.Copy(p.Glow, y * p.GlowSize, topDown, (p.GlowSize - 1 - y) * p.GlowSize, p.GlowSize);
                Painter.CycleGlow(glowTex, topDown, p.Rainbow);
            }
            else Painter.CycleGlow(glowTex, p.Glow, null);   // stops any rainbow this texture had
        }

        /// <summary>A copy of the game's suit material, made into armor: the suit's keywords with the glow map on (a
        /// shader variant the game ships), a plain mask and flat normals in place of the suit's own maps, and the
        /// armor's shine.</summary>
        static void SetUpGlow(Material m, Material own)
        {
            if (mask == null)
            {
                mask = Plain(new Color32(255, 255, 0, 255), false, "ArmorTailor_mask");      // metallic, occlusion, no detail, smoothness: all from the remaps below
                flat = Plain(new Color32(128, 128, 255, 255), true, "ArmorTailor_flat");    // a flat normal map, read either way (RG, or AG with x times alpha)
            }
            m.shaderKeywords = Painter.GlowKeywords;
            if (m.HasProperty("_MaskMap")) m.SetTexture("_MaskMap", mask);
            if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", flat);
            if (m.HasProperty("_DetailMap")) m.SetTexture("_DetailMap", null);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_BaseColorMap")) m.SetTextureScale("_BaseColorMap", Vector2.one);
            float metal = own != null && own.HasProperty("_Metallic") ? own.GetFloat("_Metallic") : 0.2f;
            float smooth = own != null && own.HasProperty("_Smoothness") ? own.GetFloat("_Smoothness") : 0.4f;
            foreach (var (prop, v) in new[] { ("_MetallicRemapMin", metal), ("_MetallicRemapMax", metal), ("_SmoothnessRemapMin", smooth), ("_SmoothnessRemapMax", smooth),
                                              ("_AORemapMin", 1f), ("_AORemapMax", 1f), ("_NormalScale", 1f),
                                              ("_DoubleSidedEnable", 0f), ("_CullMode", 2f), ("_CullModeForward", 2f) })
                if (m.HasProperty(prop)) m.SetFloat(prop, v);
            m.SetColor("_EmissiveColor", Color.white);
            if (m.HasProperty("_EmissiveColorLDR")) m.SetColor("_EmissiveColorLDR", Color.white);
        }

        static Texture2D Plain(Color32 c, bool linear, string name)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, linear) { name = name };
            t.SetPixels32(Enumerable.Repeat(c, 16).ToArray());
            t.Apply(false, true);
            UnityEngine.Object.DontDestroyOnLoad(t);
            return t;
        }

        /// <summary>Lets go of the material and textures (the item came off, or its body is gone).</summary>
        public void Destroy()
        {
            live.Remove(this);
            Ready = null;
            if (glowTex != null) Painter.CycleGlow(glowTex, new Color32[0], null);
            if (mat != null) UnityEngine.Object.Destroy(mat);
            if (albedo != null) UnityEngine.Object.Destroy(albedo);
            if (glowTex != null) UnityEngine.Object.Destroy(glowTex);
            mat = null; albedo = glowTex = null;
        }
    }
}
