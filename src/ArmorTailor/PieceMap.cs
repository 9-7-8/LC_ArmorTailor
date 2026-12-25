using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace ArmorTailorMod
{
    /// <summary>What painting needs to know about one armor item's texture, worked out once per item, off the main
    /// thread: which texels the model uses and where each sits on the model (so stripes run over the piece's shape,
    /// not its scattered texture), and which of them are the main part and which the trim.
    /// Main and trim: the texture's islands (connected pieces of the model) are sorted into two groups by colour; the
    /// bigger group is the main part. A model with one island is split texel by texel instead.</summary>
    internal class PieceMap
    {
        public int W, H;
        /// <summary>Per texel, bottom row first (as the texture stores it): 0 = not on the model, 1 = main, 2 = trim.</summary>
        public byte[] Region;
        /// <summary>Per texel: height on the piece (U) and distance around it (S), in the model's own units.</summary>
        public float[] U, S;
        public float Height = 1f;
        /// <summary>The item's own picture: where painting starts, and (by its brightness) the shading it keeps.</summary>
        public Color32[] Base;
        /// <summary>Average brightness of the main part and the trim (index 1 and 2), for keeping the texture's shading.</summary>
        public float[] RefL = new float[3];
        /// <summary>Average colour of the main part and the trim: where a new look starts.</summary>
        public Color32 MainColour, TrimColour;
        public bool HasTrim;

        const float UvGrid = 8192f;        // texture places closer than this count as the same place when joining islands
        const int UvKeyBits = 20;          // room for one grid coordinate in an island key
        const float EdgeSlack = 0.001f;    // a texel centre this far outside a triangle still counts as on it
        const int SeamTexels = 2;          // how far paint spreads past every island's edge
        const int GroupRounds = 12;        // k-means passes: plenty for two groups
        const double SameColour = 24;      // group centres closer than this (of 255): one colour, no trim
        const double MinRefL = 0.02;       // keeps the shade (a division by it) finite on a black part

        static readonly Dictionary<string, Task<PieceMap>> maps = new Dictionary<string, Task<PieceMap>>();

        /// <summary>The map for an item, once it's ready (null until then, or if the item has no model). Starts the
        /// work the first time it's asked for; call from the main thread.</summary>
        public static PieceMap Get(string id)
        {
            if (id == null) return null;
            if (!maps.TryGetValue(id, out var t)) maps[id] = t = Start(id);
            return t != null && t.IsCompleted && !t.IsFaulted ? t.Result : null;
        }

        static Task<PieceMap> Start(string id)
        {
            try
            {
                var mesh = CompanyArmorMod.Api.LookMesh(id);
                var px = CompanyArmorMod.Api.LookPixels(id, out int w, out int h);
                if (mesh == null || px == null) { Plugin.Log.LogWarning($"{id}: no model or texture to paint"); return null; }
                // read on the main thread; the rest runs on a worker
                var verts = mesh.vertices; var uvs = mesh.uv; var tris = mesh.triangles;
                return Task.Run(() =>
                {
                    try { return Build(verts, uvs, tris, px, w, h); }
                    catch (Exception e) { Plugin.Log.LogError($"{id}: couldn't map the texture: {e}"); throw; }
                });
            }
            catch (Exception e) { Plugin.Log.LogError($"{id}: couldn't read the model: {e.Message}"); return null; }
        }

        /// <summary>The work itself (worker thread, no Unity objects).</summary>
        internal static PieceMap Build(Vector3[] verts, Vector2[] uvs, int[] tris, Color32[] px, int w, int h)
        {
            var m = new PieceMap { W = w, H = h, Base = px, Region = new byte[w * h], U = new float[w * h], S = new float[w * h] };

            // the model's own frame: height from its lowest point, distance around its vertical axis
            float minY = float.MaxValue, maxY = float.MinValue, minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var v in verts) { minY = Math.Min(minY, v.y); maxY = Math.Max(maxY, v.y); minX = Math.Min(minX, v.x); maxX = Math.Max(maxX, v.x); minZ = Math.Min(minZ, v.z); maxZ = Math.Max(maxZ, v.z); }
            float cx = (minX + maxX) / 2, cz = (minZ + maxZ) / 2, radius = Math.Max(0.001f, Math.Max(maxX - minX, maxZ - minZ) / 2);
            m.Height = Math.Max(0.001f, maxY - minY);

            // islands: triangles joined by a shared vertex, or by the same place on the texture
            int nt = tris.Length / 3;
            var parent = Enumerable.Range(0, nt).ToArray();
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }
            var byVertex = new Dictionary<int, int>();
            var byUv = new Dictionary<long, int>();
            for (int t = 0; t < nt; t++)
                for (int c = 0; c < 3; c++)
                {
                    int vi = tris[t * 3 + c];
                    if (byVertex.TryGetValue(vi, out var o)) Join(t, o); else byVertex[vi] = t;
                    var uv = uvs[vi];
                    long key = ((long)Mathf.RoundToInt(Frac(uv.x) * UvGrid) << UvKeyBits) | (long)Mathf.RoundToInt(Frac(uv.y) * UvGrid);
                    if (byUv.TryGetValue(key, out var o2)) Join(t, o2); else byUv[key] = t;
                }
            var island = new int[w * h];
            for (int i = 0; i < island.Length; i++) island[i] = -1;

            // every triangle drawn onto the texture: which island, and where on the model
            for (int t = 0; t < nt; t++)
            {
                int i0 = tris[t * 3], i1 = tris[t * 3 + 1], i2 = tris[t * 3 + 2];
                var a = Px(uvs[i0], w, h); var b = Px(uvs[i1], w, h); var c = Px(uvs[i2], w, h);
                float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Math.Abs(area) < 1e-9f) continue;
                int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.x, Math.Min(b.x, c.x)))), x1 = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(a.x, Math.Max(b.x, c.x))));
                int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.y, Math.Min(b.y, c.y)))), y1 = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(a.y, Math.Max(b.y, c.y))));
                int isl = Find(t);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float qx = x + 0.5f, qy = y + 0.5f;
                        float l1 = ((qx - a.x) * (c.y - a.y) - (c.x - a.x) * (qy - a.y)) / area;
                        float l2 = ((b.x - a.x) * (qy - a.y) - (qx - a.x) * (b.y - a.y)) / area;
                        float l0 = 1 - l1 - l2;
                        if (l0 < -EdgeSlack || l1 < -EdgeSlack || l2 < -EdgeSlack) continue;
                        var p = verts[i0] * l0 + verts[i1] * l1 + verts[i2] * l2;
                        int k = y * w + x;
                        island[k] = isl;
                        m.U[k] = p.y - minY;
                        m.S[k] = (float)Math.Atan2(p.x - cx, p.z - cz) * radius;
                    }
            }
            // and two texels past every edge, so filtering never shows the old colour along a seam
            for (int pass = 0; pass < SeamTexels; pass++)
            {
                var grow = (int[])island.Clone();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int k = y * w + x;
                        if (island[k] >= 0) continue;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                            int n = ny * w + nx;
                            if (island[n] < 0) continue;
                            grow[k] = island[n]; m.U[k] = m.U[n]; m.S[k] = m.S[n];
                            break;
                        }
                    }
                island = grow;
            }

            // main and trim: islands sorted into two colour groups
            var sums = new Dictionary<int, double[]>();   // island -> r, g, b, count
            for (int k = 0; k < island.Length; k++)
            {
                if (island[k] < 0) continue;
                if (!sums.TryGetValue(island[k], out var s)) sums[island[k]] = s = new double[4];
                s[0] += px[k].r; s[1] += px[k].g; s[2] += px[k].b; s[3]++;
            }
            if (sums.Count >= 2)
            {
                var keys = sums.Keys.ToList();
                var cols = keys.Select(i => new[] { sums[i][0] / sums[i][3], sums[i][1] / sums[i][3], sums[i][2] / sums[i][3] }).ToList();
                var weight = keys.Select(i => sums[i][3]).ToList();
                var group = TwoGroups(cols, weight);
                var groupOf = new Dictionary<int, int>();
                for (int j = 0; j < keys.Count; j++) groupOf[keys[j]] = group[j];
                for (int k = 0; k < island.Length; k++) if (island[k] >= 0) m.Region[k] = (byte)(groupOf[island[k]] + 1);
            }
            else
            {
                // one island: split texel by texel
                var idx = Enumerable.Range(0, island.Length).Where(k => island[k] >= 0).ToList();
                var cols = idx.Select(k => new double[] { px[k].r, px[k].g, px[k].b }).ToList();
                var group = TwoGroups(cols, idx.Select(_ => 1.0).ToList());
                for (int j = 0; j < idx.Count; j++) m.Region[idx[j]] = (byte)(group[j] + 1);
            }

            // averages per part
            var acc = new double[3, 5];
            for (int k = 0; k < m.Region.Length; k++)
            {
                int r = m.Region[k];
                if (r == 0) continue;
                acc[r, 0] += px[k].r; acc[r, 1] += px[k].g; acc[r, 2] += px[k].b; acc[r, 3] += SuitTailor.PixelMath.Lum(px[k]); acc[r, 4]++;
            }
            for (int r = 1; r <= 2; r++)
            {
                double n = Math.Max(1, acc[r, 4]);
                m.RefL[r] = (float)Math.Max(MinRefL, acc[r, 3] / n);
                var c = new Color32((byte)(acc[r, 0] / n), (byte)(acc[r, 1] / n), (byte)(acc[r, 2] / n), 255);
                if (r == 1) m.MainColour = c; else m.TrimColour = c;
            }
            m.HasTrim = acc[2, 4] > 0;
            return m;
        }

        /// <summary>Two groups of colours (weighted k-means, k = 2, started from the darkest and the lightest). Returns 0
        /// for the bigger group (the main part) and 1 for the other. Colours too alike to tell apart are all main.</summary>
        static int[] TwoGroups(List<double[]> cols, List<double> weight)
        {
            int n = cols.Count;
            var g = new int[n];
            if (n < 2) return g;
            double Lum(double[] c) => 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
            var order = Enumerable.Range(0, n).OrderBy(i => Lum(cols[i])).ToList();
            var cen = new[] { (double[])cols[order[n / 5]].Clone(), (double[])cols[order[n - 1 - n / 5]].Clone() };
            for (int it = 0; it < GroupRounds; it++)
            {
                for (int i = 0; i < n; i++) g[i] = Dist(cols[i], cen[0]) <= Dist(cols[i], cen[1]) ? 0 : 1;
                var sum = new double[2, 4];
                for (int i = 0; i < n; i++) { for (int c = 0; c < 3; c++) sum[g[i], c] += cols[i][c] * weight[i]; sum[g[i], 3] += weight[i]; }
                for (int j = 0; j < 2; j++) if (sum[j, 3] > 0) for (int c = 0; c < 3; c++) cen[j][c] = sum[j, c] / sum[j, 3];
            }
            if (Math.Sqrt(Dist(cen[0], cen[1])) < SameColour) return new int[n];   // one colour all over: no trim
            double w0 = 0, w1 = 0;
            for (int i = 0; i < n; i++) if (g[i] == 0) w0 += weight[i]; else w1 += weight[i];
            if (w1 > w0) for (int i = 0; i < n; i++) g[i] = 1 - g[i];
            return g;
        }

        static double Dist(double[] a, double[] b) { double d = 0; for (int c = 0; c < 3; c++) d += (a[c] - b[c]) * (a[c] - b[c]); return d; }
        static float Frac(float x) => x - (float)Math.Floor(x);
        static float Wrap(float x) => x >= 0f && x <= 1f ? x : Frac(x);   // tiled UVs only: 1.0 stays on the edge
        static Vector2 Px(Vector2 uv, int w, int h) => new Vector2(Wrap(uv.x) * w, Wrap(uv.y) * h);
    }
}
