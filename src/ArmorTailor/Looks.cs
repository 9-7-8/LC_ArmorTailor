using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SuitTailor;
using UnityEngine;

namespace ArmorTailorMod
{
    /// <summary>One armor item's look: its two parts, main and trim, each a Suit Tailor part (pattern, two colours, glow).</summary>
    internal class ItemLook
    {
        public const int Main = 0, Trim = 1;
        public const int PartCount = 2;
        public Part[] Parts = new Part[PartCount];
        public ItemLook Clone() => new ItemLook { Parts = Parts.Select(p => p.Clone()).ToArray() };
        public bool AnyGlow => Parts.Any(p => p.Glow > 0);
        /// <summary>The ids of Suit Tailor's shared textures (TexShare) this look uses.</summary>
        public IEnumerable<string> TextureIds => Parts.Where(p => p != null && p.Pattern == Pattern.Texture && TexShare.IsId(p.Tex)).Select(p => p.Tex);
    }

    /// <summary>Every armor item's look for one player, by Company Armor id. An item that isn't here keeps its own look.
    /// The whole set fits in a share code ("AT1-" + base64url), which is also how it's saved and sent to other players.</summary>
    internal class LookSet
    {
        public const string Prefix = "AT1-";
        const string Ns = "companyarmor.";
        const byte CodeVersion = 1;
        const int MaxItems = 255, MaxIdBytes = 255;   // each count is one byte in the code
        const int PatternBits = 0x3F, GlowOnShift = 6;   // a part's first byte, as in Suit Tailor's codes: pattern low, which colour glows on top
        public readonly Dictionary<string, ItemLook> Items = new Dictionary<string, ItemLook>();

        public ItemLook Get(string id) => id != null && Items.TryGetValue(id, out var l) ? l : null;
        public LookSet Clone() { var s = new LookSet(); foreach (var kv in Items) s.Items[kv.Key] = kv.Value.Clone(); return s; }

        // AT1-<base64url> of: version 1, item count, then per item: id length, id (utf8; Company Armor's own ids without
        // "companyarmor."), 2 x (pattern | which colour glows << 6, rgb A, rgb B, glow, stripe count, texture name length,
        // texture name): the same part layout as Suit Tailor's ST1 codes.
        public string ToCode() => Prefix + B64(ToBytes());

        /// <summary>The share code sent to other players: custom textures named by Suit Tailor's shared id, never by
        /// their file name, so the others get the texture too. Main thread.</summary>
        public string NetCode()
        {
            var s = Clone();
            foreach (var l in s.Items.Values) foreach (var p in l.Parts) if (p != null && p.Pattern == Pattern.Texture) p.Tex = TexShare.NetName(p.Tex);
            return s.ToCode();
        }

        /// <summary>One item's look, without its id: two items that look the same paint the same.</summary>
        public static string KeyOf(ItemLook l)
        {
            var ms = new MemoryStream();
            foreach (var p in l.Parts) WritePart(ms, p);
            return B64(ms.ToArray());
        }

        byte[] ToBytes()
        {
            var ms = new MemoryStream();
            ms.WriteByte(CodeVersion);
            var items = Items.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(MaxItems).ToList();
            ms.WriteByte((byte)items.Count);
            foreach (var kv in items)
            {
                var id = Encoding.UTF8.GetBytes(Short(kv.Key));
                ms.WriteByte((byte)Math.Min(MaxIdBytes, id.Length)); ms.Write(id, 0, Math.Min(MaxIdBytes, id.Length));
                foreach (var p in kv.Value.Parts) WritePart(ms, p);
            }
            return ms.ToArray();
        }

        static void WritePart(MemoryStream ms, Part p)
        {
            ms.WriteByte((byte)((byte)p.Pattern | ((byte)p.GlowOn << GlowOnShift)));
            ms.WriteByte(p.A.r); ms.WriteByte(p.A.g); ms.WriteByte(p.A.b);
            ms.WriteByte(p.B.r); ms.WriteByte(p.B.g); ms.WriteByte(p.B.b);
            ms.WriteByte((byte)Mathf.RoundToInt(Mathf.Clamp01(p.Glow) * 255f));
            ms.WriteByte(p.Count);
            var tex = p.Pattern == Pattern.Texture ? Encoding.UTF8.GetBytes(Design.ClipTex(p.Tex)) : Array.Empty<byte>();
            ms.WriteByte((byte)tex.Length); ms.Write(tex, 0, tex.Length);
        }

        static string Short(string id) => id.StartsWith(Ns, StringComparison.Ordinal) ? id.Substring(Ns.Length) : id;
        static string Long(string id) => id.IndexOf('.') < 0 ? Ns + id : id;

        public static bool TryParse(string code, out LookSet set)
        {
            set = null;
            if (string.IsNullOrWhiteSpace(code)) return false;
            code = code.Trim();
            if (code.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) code = code.Substring(Prefix.Length);
            try
            {
                var b = UnB64(code);
                int i = 0;
                if (b[i++] != CodeVersion) return false;
                int n = b[i++];
                var s = new LookSet();
                for (int k = 0; k < n; k++)
                {
                    int il = b[i++];
                    var id = Long(Encoding.UTF8.GetString(b, i, il)); i += il;
                    var look = new ItemLook();
                    for (int p = 0; p < ItemLook.PartCount; p++)
                    {
                        var raw = b[i++];
                        var pat = (byte)(raw & PatternBits);
                        var part = new Part
                        {
                            Pattern = pat <= (byte)Pattern.Skeleton ? (Pattern)pat : Pattern.Solid,
                            GlowOn = (GlowOn)(raw >> GlowOnShift),
                            A = new Color32(b[i++], b[i++], b[i++], 255),
                            B = new Color32(b[i++], b[i++], b[i++], 255),
                        };
                        part.Glow = b[i++] / 255f;
                        part.Count = (byte)Math.Max((int)Part.MinCount, (int)b[i++]);
                        int tl = b[i++];
                        part.Tex = tl > 0 ? Design.ClipTex(Encoding.UTF8.GetString(b, i, tl)) : "";
                        i += tl;
                        look.Parts[p] = part;
                    }
                    s.Items[id] = look;
                }
                set = s;
                return true;
            }
            catch { return false; }   // not a share code (bad base64, or cut short): the caller is told so
        }

        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        static byte[] UnB64(string s)
        {
            s = s.Replace('-', '+').Replace('_', '/').Replace(" ", "");
            switch (s.Length % 4) { case 2: s += "=="; break; case 3: s += "="; break; }
            return Convert.FromBase64String(s);
        }
    }

    /// <summary>This player's own armor looks: kept in Suit Tailor's folder (armor-looks.txt, one share code), sent to the
    /// lobby when they change.</summary>
    internal static class Mine
    {
        public static LookSet Set { get; private set; } = new LookSet();
        /// <summary>The looks changed (an edit, a paste, Match my suit). Sent to the lobby a moment later.</summary>
        public static event Action Changed;

        static string FilePath => Path.Combine(Application.persistentDataPath, "SuitTailor", Test ? TestFile : "armor-looks.txt");
#if DEBUG
        // the self-test never touches the looks a player saved (the game's save folder is shared by every profile)
        static bool Test => Environment.GetCommandLineArgs().Contains("--at-test");
        // two copies on one PC (the LAN test) each get their own file
        internal static string TestFile => "armor-looks-selftest" + (Environment.GetCommandLineArgs().Contains("--mb-lan-join") ? "-join" : "") + ".txt";
#else
        const bool Test = false;
        const string TestFile = "";
#endif

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                if (LookSet.TryParse(File.ReadAllText(FilePath), out var s)) Set = s;
                else Plugin.Log.LogWarning($"Couldn't read the armor looks in {FilePath}; starting with the armor's own looks");
            }
            catch (Exception e) { Plugin.Log.LogError($"Couldn't read {FilePath}: {e.Message}"); }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Set.ToCode());
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e) { Plugin.Log.LogError($"Couldn't save {FilePath}: {e.Message}"); }
        }

        /// <summary>Takes a whole new set (paste, Match my suit, the API) and saves it.</summary>
        public static void Replace(LookSet s)
        {
            Set = s ?? new LookSet();
            Save();
            RaiseChanged();
        }

        public static void RaiseChanged()
        {
            try { Changed?.Invoke(); }
            catch (Exception e) { Plugin.Log.LogError("A handler for armor look changes failed: " + e); }
        }

        /// <summary>"Match my suit": every armor item takes the worn suit's parts. Armor and the
        /// harness take the shirt and straps; boots and web cutters the gloves-and-boots part and the straps. Patterns
        /// armor can't show (tanks + bands, skeleton) become plain colour 1.</summary>
        public static LookSet FromSuit(Design suit, IEnumerable<string> ids)
        {
            var s = new LookSet();
            if (suit == null) return s;
            foreach (var id in ids)
            {
                bool gear = id.EndsWith("boots") || id.EndsWith("webcutters");
                bool harness = id.EndsWith("harness");
                var main = suit.Parts[gear ? Design.Gear : harness ? Design.Straps : Design.Shirt];
                var trim = suit.Parts[harness ? Design.Gear : Design.Straps];
                s.Items[id] = new ItemLook { Parts = new[] { ForArmor(main), ForArmor(trim) } };
            }
            return s;
        }

        static Part ForArmor(Part p)
        {
            var c = p.Clone();
            if (c.Pattern == Pattern.TwoTone || c.Pattern == Pattern.Skeleton) c.Pattern = Pattern.Solid;
            return c;
        }
    }
}
