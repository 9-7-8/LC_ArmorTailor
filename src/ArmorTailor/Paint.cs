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

        // the same numbers Suit Tailor paints suits with
        const float ShadeMin = 0.6f, ShadeMax = 1.35f;   // how far the texture's own shading may darken or lighten a painted colour
        const float Diagonal = 0.7071f;                  // 1 / sqrt(2): diagonal stripes as wide as straight ones

        /// <summary>The painting itself (worker thread, no Unity objects).</summary>
        internal static Painted Run(PieceMap m, ItemLook look, int glowSize)
        {
            var outPx = (Color32[])m.Base.Clone();
            bool glow = look.AnyGlow;
            int gs = glowSize;
            // The glow texture is the size of the piece's own texture (both 512), so each glow texel has one texel
            // under it and is written straight. A bigger piece texture would be averaged down through sums.
            bool oneToOne = m.W == gs && m.H == gs;
            var glowPx = glow ? Black(gs * gs) : null;
            var glowAcc = glow && !oneToOne ? new float[gs * gs * 3] : null;
            float[] rbGain = null, rbPhase = null;
            var texs = look.Parts.Select(p => p.Pattern == Pattern.Texture ? Textures.Get(p.Tex) : null).ToArray();
            for (int k = 0; k < m.Region.Length; k++)
            {
                int r = m.Region[k];
                if (r == 0) continue;
                var p = look.Parts[r - 1];
                float shade = Clamp((float)Math.Sqrt(Lum(m.Base[k]) / m.RefL[r]), ShadeMin, ShadeMax);
                float u = m.U[k], s = m.S[k];
                float w = m.Height / Math.Max((int)Part.MinCount, (int)p.Count);
                float a1;
                switch (p.Pattern)
                {
                    case Pattern.Vertical: a1 = Odd(s / w) ? 0f : 1f; break;
                    case Pattern.Horizontal: a1 = Odd(u / w) ? 0f : 1f; break;
                    case Pattern.DiagonalL: a1 = Odd((u + s) * Diagonal / w) ? 0f : 1f; break;
                    case Pattern.DiagonalR: a1 = Odd((u - s) * Diagonal / w) ? 0f : 1f; break;
                    case Pattern.Checker: a1 = (Floor(u / w) + Floor(s / w)) % 2 != 0 ? 0f : 1f; break;
                    case Pattern.Texture: var t = texs[r - 1]; a1 = t == null ? 1f : Textures.Sample(t, s / w, u / w); break;
                    default: a1 = 1f; break;
                }
                float ph = (u + s) / m.Height;   // the rainbow flows up the piece, like over the suit
                Color32 c = p.Pattern == Pattern.Rainbow ? Rainbow(ph) : a1 >= 1f ? p.A : a1 <= 0f ? p.B : Lerp(p.B, p.A, a1);
                outPx[k] = new Color32(B(c.r * shade), B(c.g * shade), B(c.b * shade), 255);
                if (!glow || p.Glow <= 0) continue;
                int e = oneToOne ? k : ((k / m.W) * gs / m.H) * gs + (k % m.W) * gs / m.W;
                if (p.GlowOn == GlowOn.Rainbow)
                {
                    if (rbGain == null) { rbGain = new float[gs * gs]; rbPhase = new float[gs * gs]; }
                    rbGain[e] += p.Glow; rbPhase[e] = ph - (float)Math.Floor(ph);
                    continue;
                }
                float g = p.Pattern == Pattern.Solid || p.Pattern == Pattern.Rainbow || p.GlowOn == GlowOn.Both ? 1f : p.GlowOn == GlowOn.First ? a1 : 1f - a1;
                float gr = c.r * p.Glow * g, gg = c.g * p.Glow * g, gb = c.b * p.Glow * g;
                if (oneToOne) glowPx[e] = new Color32(B(gr), B(gg), B(gb), 255);
                else { glowAcc[e * 3] += gr; glowAcc[e * 3 + 1] += gg; glowAcc[e * 3 + 2] += gb; }
            }
            var res = new Painted { Albedo = outPx, Glow = glowPx, GlowSize = gs };
            if (glow)
            {
                float per = Math.Max(1f, (float)m.W * m.H / (gs * gs));   // texels under each glow texel
                if (glowAcc != null)
                    for (int e = 0; e < glowPx.Length; e++)
                        glowPx[e] = new Color32(B(glowAcc[e * 3] / per), B(glowAcc[e * 3 + 1] / per), B(glowAcc[e * 3 + 2] / per), 255);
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

        static Color32[] Black(int n)
        {
            var px = new Color32[n];
            var black = new Color32(0, 0, 0, 255);
            for (int i = 0; i < n; i++) px[i] = black;
            return px;
        }
    }

    /// <summary>One item painted in one look: a material and its textures, shared by every body (and the designer's
    /// preview) showing that item in that look. Painted off the main thread when first asked for, painted again into
    /// the same material when a shared texture it was waiting for arrives, destroyed once nothing uses it.</summary>
    internal class PaintedLook
    {
        static readonly Dictionary<string, PaintedLook> all = new Dictionary<string, PaintedLook>();
        static readonly List<string> unused = new List<string>();
        static bool anyUnused;
        static Texture2D mask, flat;

        // the HDRP/Lit properties set here
        const string BaseColorMap = "_BaseColorMap", MainTex = "_MainTex", EmissiveColorMap = "_EmissiveColorMap";
        const string EmissiveColor = "_EmissiveColor", EmissiveColorLdr = "_EmissiveColorLDR";
        const string Metallic = "_Metallic", Smoothness = "_Smoothness";
        const float DefaultMetallic = 0.2f, DefaultSmoothness = 0.4f;   // when Company Armor's material doesn't say
        const float CullBack = 2f;        // UnityEngine.Rendering.CullMode.Back
        const int Aniso = 4;              // as Suit Tailor's suits
        /// <summary>Ends the key of a look painted onto the glowing kind of material (see <see cref="Slot"/>).</summary>
        internal const string GlowSuffix = "+g";

        readonly string id, name;
        readonly ItemLook look;
        int users;
        Task<Paint.Painted> work;
        bool stale;     // a texture it was painted without arrived
        bool glows;     // its material is the glowing kind (decided when it's first painted)
        Texture2D albedo, glow;

        /// <summary>The look's key (see <see cref="Slot"/>): two slots with the same item and key share one of these.</summary>
        public readonly string Key;
        /// <summary>Null until it has been painted.</summary>
        public Material Material { get; private set; }
        /// <summary>Painting it threw: it will never have a material.</summary>
        public bool Failed { get; private set; }

        PaintedLook(string id, ItemLook look, string key)
        {
            this.id = id; this.look = look; Key = key;
            name = $"ArmorTailor_{id.Substring(id.LastIndexOf('.') + 1)}_{ShortId(key)}";
        }

        static string Index(string id, string key) => id + "|" + key;

        /// <summary>Eight hex digits that tell this look's material and textures from another's.</summary>
        static string ShortId(string key)
        {
            const uint FnvOffset = 2166136261, FnvPrime = 16777619;   // FNV-1a, 32 bits
            uint h = FnvOffset;
            foreach (char c in key) h = (h ^ c) * FnvPrime;
            return h.ToString("x8");
        }

        /// <summary>The painted look for an item, started if nobody has it yet. Give it back with <see cref="Release"/>.</summary>
        public static PaintedLook Take(string id, ItemLook look, string key)
        {
            if (!all.TryGetValue(Index(id, key), out var p)) all[Index(id, key)] = p = new PaintedLook(id, look.Clone(), key);
            p.users++;
            return p;
        }

        /// <summary>One user less. With none left it's destroyed at the end of the frame's pump, so a body that is
        /// dressed again in the same frame keeps its paint.</summary>
        public void Release()
        {
            if (--users <= 0) anyUnused = true;
        }

        /// <summary>One of Suit Tailor's shared textures arrived: looks painted without it are painted again.</summary>
        public static void TextureArrived(string texture)
        {
            foreach (var p in all.Values)
                if (p.look.TextureIds.Contains(texture)) p.stale = true;
        }

        /// <summary>Every frame, before the slots: start or finish painting.</summary>
        public static void PumpAll()
        {
            foreach (var p in all.Values)
            {
                try { p.Pump(); }
                catch (Exception e) { p.Fail(e); }
            }
        }

        /// <summary>Every frame, after the slots: destroy the looks nothing uses any more.</summary>
        public static void Sweep()
        {
            if (!anyUnused) return;
            anyUnused = false;
            foreach (var kv in all) if (kv.Value.users <= 0) unused.Add(kv.Key);
            foreach (var k in unused) { all[k].Destroy(); all.Remove(k); }
            unused.Clear();
        }

        void Pump()
        {
            if (work == null)
            {
                if (Failed || (Material != null && !stale)) return;
                var map = PieceMap.Get(id);
                if (map == null) return;   // still being worked out
                stale = false;
                work = Task.Run(() => Paint.Run(map, look, Painter.GlowSize));
                return;
            }
            if (!work.IsCompleted) return;
            var done = work; work = null;
            if (done.IsFaulted) Fail(done.Exception.GetBaseException()); else Upload(done.Result);
        }

        void Fail(Exception e)
        {
            Plugin.Log.LogError($"Painting an armor look ({name}) failed: {e}");
            work = null;
            Failed = true;
        }

        /// <summary>Painted pixels become new textures on the look's material (made the first time); the textures it
        /// had are destroyed. Only a rainbow glow stays readable: Suit Tailor recolours it.</summary>
        void Upload(Paint.Painted p)
        {
            var map = PieceMap.Get(id);
            if (Material == null)
            {
                glows = p.Glow != null && Painter.GlowTemplate != null;
                var own = CompanyArmorMod.Api.LookMaterial(id);
                Material = glows ? new Material(Painter.GlowTemplate) : new Material(own);
                Material.name = name;
                if (glows) SetUpGlow(Material, own);
            }
            var oldAlbedo = albedo; var oldGlow = glow;
            albedo = NewTexture(map.W, map.H, p.Albedo, name, keep: false);
            albedo.anisoLevel = Aniso;
            Material.SetTexture(BaseColorMap, albedo);
            if (Material.HasProperty(MainTex)) Material.SetTexture(MainTex, albedo);
            glow = null;
            if (glows && p.Glow != null)
            {
                bool cycles = p.Rainbow != null && p.Rainbow.Index.Length > 0;
                glow = NewTexture(p.GlowSize, p.GlowSize, p.Glow, name + "_glow", keep: cycles);
                Material.SetTexture(EmissiveColorMap, glow);
                if (cycles)
                {
                    var topDown = new Color32[p.Glow.Length];   // Suit Tailor's cycling takes the glow top row first
                    for (int y = 0; y < p.GlowSize; y++) Array.Copy(p.Glow, y * p.GlowSize, topDown, (p.GlowSize - 1 - y) * p.GlowSize, p.GlowSize);
                    Painter.CycleGlow(glow, topDown, p.Rainbow);
                }
            }
            if (oldAlbedo != null) UnityEngine.Object.Destroy(oldAlbedo);
            if (oldGlow != null) UnityEngine.Object.Destroy(oldGlow);   // its rainbow cycling stops by itself
        }

        /// <summary>A texture from painted pixels. keep: it stays readable and uncompressed (a rainbow glow). Otherwise
        /// only the graphics card keeps it, compressed if the CompressArmorLooks setting is on.</summary>
        static Texture2D NewTexture(int w, int h, Color32[] px, string name, bool keep)
        {
            bool compress = !keep && Plugin.Compress.Value && w % 4 == 0 && h % 4 == 0;
            // without an alpha channel Texture2D.Compress picks DXT1, half the size of DXT5
            var t = new Texture2D(w, h, compress ? TextureFormat.RGB24 : TextureFormat.RGBA32, true, false) { name = name };
            t.SetPixels32(px);
            if (!compress) { t.Apply(true, !keep); return t; }
            t.Apply(true, false);   // mipmaps first: they can't be made from compressed pixels
            t.Compress(false);
            t.Apply(false, true);
            return t;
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
            if (m.HasProperty(BaseColorMap)) m.SetTextureScale(BaseColorMap, Vector2.one);
            float metal = own != null && own.HasProperty(Metallic) ? own.GetFloat(Metallic) : DefaultMetallic;
            float smooth = own != null && own.HasProperty(Smoothness) ? own.GetFloat(Smoothness) : DefaultSmoothness;
            foreach (var (prop, v) in new[] { ("_MetallicRemapMin", metal), ("_MetallicRemapMax", metal), ("_SmoothnessRemapMin", smooth), ("_SmoothnessRemapMax", smooth),
                                              ("_AORemapMin", 1f), ("_AORemapMax", 1f), ("_NormalScale", 1f),
                                              ("_DoubleSidedEnable", 0f), ("_CullMode", CullBack), ("_CullModeForward", CullBack) })
                if (m.HasProperty(prop)) m.SetFloat(prop, v);
            m.SetColor(EmissiveColor, Color.white);
            if (m.HasProperty(EmissiveColorLdr)) m.SetColor(EmissiveColorLdr, Color.white);
        }

        static Texture2D Plain(Color32 c, bool linear, string name)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, linear) { name = name };
            t.SetPixels32(Enumerable.Repeat(c, 16).ToArray());
            t.Apply(false, true);
            UnityEngine.Object.DontDestroyOnLoad(t);
            return t;
        }

        void Destroy()
        {
            if (Material != null) UnityEngine.Object.Destroy(Material);
            if (albedo != null) UnityEngine.Object.Destroy(albedo);
            if (glow != null) UnityEngine.Object.Destroy(glow);   // its rainbow cycling stops by itself
            Material = null; albedo = glow = null;
        }
    }

    /// <summary>One place an item is drawn: on one body, or on the designer's preview. It asks for the look to show,
    /// holds the shared <see cref="PaintedLook"/> for it while it's shown, and hands the material to whoever is drawing
    /// the item each time it changes.</summary>
    internal class Slot
    {
        static readonly List<Slot> live = new List<Slot>();

        readonly string id;
        string wantKey;
        ItemLook want;
        PaintedLook have, next;   // showing now; being painted to show next
        /// <summary>Called with the material each time there's a new one to show.</summary>
        public Action<Material> Ready;

        public Slot(string id) { this.id = id; live.Add(this); }

        public Material Material => have?.Material;

        /// <summary>Show this look (null: the item's own look: Ready gets Company Armor's material).</summary>
        public void Want(ItemLook look)
        {
            if (look == null)
            {
                want = null; wantKey = null;
                Ready?.Invoke(CompanyArmorMod.Api.LookMaterial(id));
                Drop();
                return;
            }
            want = look.Clone();
            foreach (var t in want.TextureIds) TexShare.Want(t);   // another player's texture: asked for; when it arrives the look is painted again
            wantKey = LookSet.KeyOf(want) + (look.AnyGlow && Painter.GlowTemplate != null ? PaintedLook.GlowSuffix : "");
            if (have != null && have.Key == wantKey) Ready?.Invoke(have.Material);
            else Pump();   // a look that's already painted (another body has it, or this one just had) shows at once
        }

        /// <summary>Every frame: paint what's wanted, then let go of what nothing shows any more.</summary>
        public static void PumpAll()
        {
            PaintedLook.PumpAll();
            for (int i = live.Count - 1; i >= 0; i--)
            {
                try { live[i].Pump(); }
                catch (Exception e) { Plugin.Log.LogError("Showing an armor look failed: " + e); }
            }
            PaintedLook.Sweep();
        }

        void Pump()
        {
            // the game's suit material (which can glow) turned up: glowing looks are painted again, with their glow
            if (want != null && want.AnyGlow && Painter.GlowTemplate != null && wantKey != null && !wantKey.EndsWith(PaintedLook.GlowSuffix)) wantKey += PaintedLook.GlowSuffix;
            // one look at a time: while one is being painted, a newer edit waits its turn
            if (next == null && want != null && wantKey != null && wantKey != have?.Key) next = PaintedLook.Take(id, want, wantKey);
            if (next == null) return;
            if (next.Failed) { next.Release(); next = null; wantKey = have?.Key; return; }   // keeps what it shows
            if (next.Material == null) return;
            if (next.Key != wantKey) { next.Release(); next = null; return; }   // the look changed while it was painted
            var old = have;
            have = next; next = null;
            Ready?.Invoke(have.Material);
            old?.Release();
        }

        void Drop()
        {
            have?.Release(); next?.Release();
            have = next = null;
        }

        /// <summary>Lets go of its look (the item came off, or its body is gone).</summary>
        public void Destroy()
        {
            live.Remove(this);
            Ready = null;
            want = null; wantKey = null;
            Drop();
        }
    }
}
