using System;
using System.Collections.Generic;
using System.Linq;
using SuitTailor;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArmorTailorMod
{
    /// <summary>The Armor tab next to Suits in Suit Tailor's screen (her pick, 2026-12-10): the armor items on the left,
    /// Suit Tailor's own part editor on the right (Main and Trim, pattern, two colours, glow), the picked item worn by
    /// the preview model. Edits are yours at once: saved, and sent to the lobby a moment later.</summary>
    internal class ArmorTab
    {
        readonly RectTransform panel;
        readonly SkinnedMeshRenderer skin;
        readonly string[] ids;
        RectTransform listContent;
        readonly List<UiButton> rows = new List<UiButton>();
        UiButton resetBtn, slotA, slotB, glowWhich, patternBtn;
        readonly UiButton[] partTabs = new UiButton[2];
        Image swatchA, swatchB;
        TextMeshProUGUI title, status, optionLabel, glowLabel, trimNote;
        Slider optionSlider, glowSlider;
        RectTransform optionSliderRt, patternRow, slotRow, dropList;
        ColorPicker picker;
        int sel, part, slot;
        bool quiet, shown, changed;
        float saveAt = -1;
        GameObject[] onModel = new GameObject[0];
        Slot preview;
        string previewId;

        static readonly string[] PatternLabels = { "Solid", "Vertical stripes", "Horizontal stripes", "Diagonal stripes (left)", "Diagonal stripes (right)", "Checkerboard", "Tanks + bands", "Rainbow", "Texture", "Skeleton" };
        static readonly string[] PartLabels = { "Main", "Trim" };

        /// <summary>Suit Tailor calls this each time it builds a tailor screen (Api.AddTab).</summary>
        internal static Action<bool> Build(RectTransform panel, Transform model)
        {
            var tab = new ArmorTab(panel, model);
            return tab.Shown;
        }

        ArmorTab(RectTransform panel, Transform model)
        {
            this.panel = panel;
            ids = CompanyArmorMod.Api.LookIds;
            skin = model != null ? model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.StartsWith("LOD")).OrderBy(r => r.name).FirstOrDefault() : null;
            Layout();
#if DEBUG
            Last = this;
#endif
            Plugin.Log.LogInfo($"Armor tab added ({ids.Length} items; preview model: {(skin != null ? "yes" : "none")})");
        }

        void Layout()
        {
            // left: the items
            var sr = Ui.ScrollList(Ui.TL("Items", panel, 10, 10, 152, 420), Ui.Field, 152, 28f * 3, out listContent);
            sr.verticalScrollbar = Ui.Scrollbar(Ui.TL("ItemsScroll", panel, 164, 10, 16, 420));
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            for (int i = 0; i < ids.Length; i++)
            {
                int k = i;
                var rt = Ui.Rect("Row" + i, listContent, 0, 0, 146, 26);
                rt.gameObject.AddComponent<LayoutElement>().preferredHeight = 26;
                var b = Ui.Button(rt, "", () => Select(k), 12, framed: false);
                b.Label.alignment = TextAlignmentOptions.Left;
                rows.Add(b);
            }
            Ui.Button(Ui.TL("Match", panel, 10, 438, 170, 32), "Match my suit", MatchSuit, 15);
            var ticker = panel.gameObject.AddComponent<Ticker>();
            ticker.Tick = Tick;
            ticker.Stop = SaveNow;
            panel.gameObject.AddComponent<ArrowKeys>().Step = d => Select(Mathf.Clamp(sel + d, 0, ids.Length - 1));

            // right: the item, its look, the codes
            const float X = 192;
            title = Ui.Text(Ui.TL("Title", panel, X, 10, 230, 30), "", 16, TextAlignmentOptions.Left);
            resetBtn = Ui.Button(Ui.TL("Reset", panel, X + 236, 10, 162, 30), "Own look", ResetItem, 14);
            Ui.Button(Ui.TL("Copy", panel, X, 46, 196, 30), "Copy code", CopyCode, 14);
            Ui.Button(Ui.TL("Paste", panel, X + 202, 46, 196, 30), "Paste code", PasteCode, 14);
            status = Ui.Text(Ui.TL("Status", panel, X, 80, 398, 22), "", 13, TextAlignmentOptions.Left);

            for (int i = 0; i < 2; i++)
            {
                int k = i;
                partTabs[i] = Ui.Button(Ui.TL("Part" + i, panel, X + i * 96, 106, 90, 30), PartLabels[i], () => { part = k; slot = 0; ShowEditor(); }, 13);
            }
            trimNote = Ui.Text(Ui.TL("TrimNote", panel, X + 196, 106, 202, 30), "", 11, TextAlignmentOptions.Left);
            patternRow = Ui.TL("Patterns", panel, X, 144, 398, 30);
            patternBtn = Ui.Button(Ui.TL("Pattern", patternRow, 0, 0, 260, 30), "", ToggleDropdown, 13);
            patternBtn.Label.alignment = TextAlignmentOptions.Left;
            Ui.Button(Ui.TL("TexFolder", patternRow, 266, 0, 132, 30), "Textures folder", Textures.OpenFolder, 12);
            slotRow = Ui.TL("Slots", panel, X, 182, 398, 30);
            slotA = Ui.Button(Ui.TL("A", slotRow, 0, 0, 130, 30), "Colour 1", () => { slot = 0; ShowEditor(); }, 13);
            swatchA = Ui.Box(Ui.TL("SwA", slotA.Button.transform, 100, 5, 24, 20), Color.white);
            slotB = Ui.Button(Ui.TL("B", slotRow, 136, 0, 130, 30), "Colour 2", () => { slot = 1; ShowEditor(); }, 13);
            swatchB = Ui.Box(Ui.TL("SwB", slotB.Button.transform, 100, 5, 24, 20), Color.white);
            slotA.Label.alignment = slotB.Label.alignment = TextAlignmentOptions.Left;
            optionLabel = Ui.Text(Ui.TL("OptLabel", panel, X, 220, 150, 28), "Stripe size", 13, TextAlignmentOptions.Left);
            optionSliderRt = Ui.TL("OptSlider", panel, X + 156, 220, 242, 28);
            optionSlider = Ui.Slider(optionSliderRt, 2, 60, true, OptionChanged);
            picker = new ColorPicker(panel, X, 258, 200);
            picker.Changed += c => { if (!quiet) SetColour(c); };
            glowLabel = Ui.Text(Ui.TL("GlowLabel", panel, X + 246, 412, 92, 20), "Glow", 13, TextAlignmentOptions.Left);
            glowWhich = Ui.Button(Ui.TL("GlowWhich", panel, X + 338, 409, 60, 22), "Both", CycleGlowOn, 11);
            glowSlider = Ui.Slider(Ui.TL("Glow", panel, X + 246, 434, 152, 22), 0, 1, false, GlowChanged);
        }

        // ---------------- showing ----------------
        void Shown(bool on)
        {
            shown = on;
            if (on) { Select(Mathf.Clamp(sel, 0, Math.Max(0, ids.Length - 1))); if (ids.Length == 0) Status("Company Armor has no armor to draw."); }
            else { CloseDropdown(); TakeOffModel(); SaveNow(); }
        }

        void Select(int i)
        {
            if (ids.Length == 0) return;
            sel = i;
            part = 0; slot = 0;
            for (int k = 0; k < rows.Count; k++) Ui.SetOn(rows[k], k == sel);
            RowTexts();
            PutOnModel();
            ShowEditor();
            Status("");
        }

        void RowTexts()
        {
            for (int k = 0; k < rows.Count; k++)
                rows[k].Label.text = (CompanyArmorMod.Api.NameOf(ids[k]) ?? ids[k]) + (Mine.Set.Get(ids[k]) != null ? " *" : "");
        }

        string Id => ids.Length > 0 ? ids[sel] : null;
        ItemLook Look => Mine.Set.Get(Id);

        /// <summary>The look being edited; an item still in its own look starts from its own colours.</summary>
        ItemLook EditLook()
        {
            var l = Look;
            if (l != null) return l;
            var map = PieceMap.Get(Id);
            l = new ItemLook
            {
                Parts = new[]
                {
                    new Part { A = map?.MainColour ?? new Color32(90, 90, 90, 255), B = new Color32(230, 230, 230, 255) },
                    new Part { A = map?.TrimColour ?? new Color32(40, 40, 40, 255), B = new Color32(230, 230, 230, 255) },
                }
            };
            Mine.Set.Items[Id] = l;
            RowTexts();
            return l;
        }

        Part ShownPart
        {
            get
            {
                var l = Look;
                if (l != null) return l.Parts[part];
                var map = PieceMap.Get(Id);
                return new Part { A = part == 0 ? map?.MainColour ?? new Color32(90, 90, 90, 255) : map?.TrimColour ?? new Color32(40, 40, 40, 255), B = new Color32(230, 230, 230, 255) };
            }
        }

        void ShowEditor()
        {
            if (Id == null) return;
            quiet = true;
            CloseDropdown();
            title.text = CompanyArmorMod.Api.NameOf(Id) ?? Id;
            resetBtn.Button.interactable = Look != null; resetBtn.Paint();
            for (int i = 0; i < 2; i++) Ui.SetOn(partTabs[i], i == part);
            var map = PieceMap.Get(Id);
            trimNote.text = map == null ? "Reading the armor's texture..." : map.HasTrim ? "" : "One colour: no trim";
            var p = ShownPart;
            patternBtn.Label.text = "Pattern: " + PatternName(p) + "  ▾";
            bool two = p.Pattern != Pattern.Solid && p.Pattern != Pattern.Rainbow;
            slotB.Button.gameObject.SetActive(two);
            if (!two) slot = 0;
            Ui.SetOn(slotA, slot == 0); Ui.SetOn(slotB, slot == 1);
            swatchA.color = p.A; swatchB.color = p.B;
            bool stripes = p.Pattern >= Pattern.Vertical && p.Pattern <= Pattern.Checker || p.Pattern == Pattern.Texture;
            optionLabel.gameObject.SetActive(stripes); optionSliderRt.gameObject.SetActive(stripes);
            optionLabel.text = p.Pattern == Pattern.Texture ? "Texture size" : "Stripe size";
            optionSlider.value = 62 - p.Count;   // right = bigger
            picker.Set(slot == 0 ? p.A : p.B);
            glowSlider.value = p.Glow;
            glowLabel.text = p.Glow <= 0 ? "Glow: off" : $"Glow {Mathf.RoundToInt(p.Glow * 100)}%";
            glowWhich.Button.gameObject.SetActive(p.Glow > 0);
            glowWhich.Label.text = p.GlowOn == GlowOn.Rainbow ? "Rainbow" : !two ? "Colour" : p.GlowOn == GlowOn.First ? "Colour 1" : p.GlowOn == GlowOn.Second ? "Colour 2" : "Both";
            quiet = false;
            Repaint();
        }

        static string PatternName(Part p)
        {
            if (p.Pattern == Pattern.Texture) return Textures.Get(p.Tex) != null ? $"Texture: {p.Tex}" : $"Texture: {p.Tex} (missing)";
            int i = (int)p.Pattern;
            return i < PatternLabels.Length ? PatternLabels[i] : "Solid";
        }

        // ---------------- editing ----------------
        void Edited()
        {
            changed = true;
            saveAt = Time.unscaledTime + 1f;
            RowTexts();
            resetBtn.Button.interactable = true; resetBtn.Paint();
            Repaint();
        }

        void SetColour(Color32 c)
        {
            var p = EditLook().Parts[part];
            if (slot == 0) p.A = c; else p.B = c;
            if (slot == 0) swatchA.color = c; else swatchB.color = c;
            Edited();
        }

        void OptionChanged(float v)
        {
            if (quiet) return;
            EditLook().Parts[part].Count = (byte)Mathf.Clamp(62 - Mathf.RoundToInt(v), 2, 60);
            Edited();
        }

        void GlowChanged(float v)
        {
            if (quiet) return;
            var p = EditLook().Parts[part];
            p.Glow = v;
            glowLabel.text = v <= 0 ? "Glow: off" : $"Glow {Mathf.RoundToInt(v * 100)}%";
            glowWhich.Button.gameObject.SetActive(v > 0);
            Edited();
        }

        void CycleGlowOn()
        {
            var p = EditLook().Parts[part];
            bool two = p.Pattern != Pattern.Solid && p.Pattern != Pattern.Rainbow;
            p.GlowOn = two ? (GlowOn)(((int)p.GlowOn + 1) % 4) : p.GlowOn == GlowOn.Rainbow ? GlowOn.Both : GlowOn.Rainbow;
            Edited(); ShowEditor();
        }

        void SetPattern(Pattern pat, string tex = "")
        {
            var p = EditLook().Parts[part];
            if (pat == Pattern.Texture && p.Pattern != Pattern.Texture) p.Count = 10;
            else if (pat >= Pattern.Vertical && pat <= Pattern.Checker && p.Pattern == Pattern.Texture) p.Count = 28;
            p.Pattern = pat;
            p.Tex = pat == Pattern.Texture ? tex : "";
            Edited(); ShowEditor();
        }

        void ToggleDropdown()
        {
            if (dropList != null) { CloseDropdown(); return; }
            var p = ShownPart;
            Textures.Refresh();
            var options = new List<(string label, Pattern pat, string tex)>();
            for (int i = 0; i <= (int)Pattern.Checker; i++) options.Add((PatternLabels[i], (Pattern)i, ""));
            if (p.Pattern == Pattern.Rainbow) options.Add((PatternLabels[(int)Pattern.Rainbow], Pattern.Rainbow, ""));
            foreach (var n in Textures.Names) options.Add(($"Texture: {n}", Pattern.Texture, n));
            const float row = 26f;
            float h = Mathf.Min(options.Count * (row + 2) + 6, 300);
            dropList = Ui.TL("PatternList", panel, 192, 176, 260, h);
            Ui.ScrollList(dropList, Ui.Field, 260, (row + 2) * 3, out var content);
            foreach (var o in options)
            {
                var opt = o;
                var rt = Ui.Rect("Opt", content, 0, 0, 254, row);
                rt.gameObject.AddComponent<LayoutElement>().preferredHeight = row;
                var b = Ui.Button(rt, opt.label, () => { CloseDropdown(); SetPattern(opt.pat, opt.tex); }, 13, framed: false);
                b.Label.alignment = TextAlignmentOptions.Left;
                Ui.SetOn(b, p.Pattern == opt.pat && (opt.pat != Pattern.Texture || string.Equals(p.Tex, opt.tex, StringComparison.OrdinalIgnoreCase)));
            }
            if (Textures.Names.Count == 0) Status("No textures yet: put black-and-white PNGs in the textures folder.");
        }

        void CloseDropdown()
        {
            if (dropList == null) return;
            UnityEngine.Object.Destroy(dropList.gameObject);
            dropList = null;
        }

        void ResetItem()
        {
            if (Look == null) return;
            Mine.Set.Items.Remove(Id);
            Edited();
            ShowEditor();
            Status("Back to the armor's own look.");
        }

        void MatchSuit()
        {
            Mine.Replace(Mine.FromSuit(Library.Worn, ids));
            changed = false; saveAt = -1;
            Select(sel);
            Status($"Every armor item now matches '{Library.Worn?.Name}'.");
        }

        void CopyCode()
        {
            GUIUtility.systemCopyBuffer = Mine.Set.ToCode();
            Status("Code copied. Friends can use Paste code to get these armor looks.");
        }

        void PasteCode()
        {
            if (!LookSet.TryParse(GUIUtility.systemCopyBuffer ?? "", out var s)) { Status("No armor code on the clipboard (they start with AT1-)."); return; }
            Mine.Replace(s);
            changed = false; saveAt = -1;
            Select(sel);
            Status($"Pasted looks for {s.Items.Count} armor items.");
        }

        void Status(string s) => status.text = s;

        void Tick()
        {
            if (saveAt >= 0 && Time.unscaledTime >= saveAt) SaveNow();
            // the texture's map finished: show its colours and whether it has trim
            if (shown && Id != null && trimNote.text.StartsWith("Reading") && PieceMap.Get(Id) != null) ShowEditor();
        }

        void SaveNow()
        {
            saveAt = -1;
            if (!changed) return;
            changed = false;
            Mine.Save();
            Mine.RaiseChanged();
        }

        // ---------------- the preview model ----------------
        void PutOnModel()
        {
            if (skin == null || Id == null) return;
            if (previewId == Id && onModel.Length > 0 && onModel.All(g => g != null)) return;
            TakeOffModel();
            onModel = CompanyArmorMod.Api.DressModel(skin, Id);
            previewId = Id;
            preview = new Slot(Id);
            var parts = onModel;
            preview.Ready = m => { foreach (var g in parts) if (g != null && m != null) g.GetComponent<MeshRenderer>().sharedMaterial = m; };
        }

        void Repaint()
        {
            if (preview == null || previewId != Id) PutOnModel();
            preview?.Want(Look);
        }

        void TakeOffModel()
        {
            foreach (var g in onModel) if (g != null) UnityEngine.Object.Destroy(g);
            onModel = new GameObject[0];
            preview?.Destroy();
            preview = null; previewId = null;
        }

#if DEBUG
        internal static ArmorTab Last;
        internal int PartsOnModelForTest => onModel.Count(g => g != null);
        internal Material ModelMaterialForTest => onModel.FirstOrDefault(g => g != null)?.GetComponent<MeshRenderer>().sharedMaterial;
        internal void SelectForTest(int i) => Select(i);
        internal void ColourForTest(int whichPart, Color32 c) { part = whichPart; slot = 0; SetColour(c); }
        internal void MatchForTest() => MatchSuit();
        internal void PatternForTest(int whichPart, Pattern pat) { part = whichPart; SetPattern(pat); }
        internal void SaveForTest() => SaveNow();
        internal string[] IdsForTest => ids;
#endif
    }
}
