// Hallow Keys 2.22 - reads QR codes in a picture, on this PC (for "Scan QR code on this page" in the browser extension and Hallow
// Browser, and "Scan QR from screen" in the editor). Nothing is fetched or sent anywhere, and nothing it reads is logged.
// Written from the QR code specification (ISO/IEC 18004) - no outside library:
//  - a local threshold per 8x8 block (light and dark pages, soft edges, any contrast), then the three finder patterns (the 1:1:3:1:1
//    rows, checked down and across), every plausible trio of them tried as a code (so several codes, turned or mirrored codes, dark
//    mode pages with light-on-dark codes and busy screenshots all work), the bottom-right alignment pattern when there is one, and a
//    perspective grid through them;
//  - format bits (BCH, both copies), version bits for version 7+, the 8 masks, the zig-zag codeword order, blocks de-interleaved and
//    Reed-Solomon error correction over GF(256) (Berlekamp-Massey, Chien search, Forney), then the numeric, alphanumeric, byte, Kanji
//    and ECI segments;
//  - when nothing is found: the inverted picture, a 3x3 median (noisy pictures) and a half-size copy.
// Versions 1-40, error correction L, M, Q and H.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace HallowKeys
{
    public class GrayImage
    {
        public int W, H; public byte[] Px;   // luminance, row by row (0 = black)
        public GrayImage(int w, int h) { W = w; H = h; Px = new byte[w * h]; }
        public GrayImage Crop(int x, int y, int w, int h)
        {
            x = Math.Max(0, x); y = Math.Max(0, y); w = Math.Min(W - x, w); h = Math.Min(H - y, h);
            if (w <= 0 || h <= 0) return null;
            var g = new GrayImage(w, h);
            for (int r = 0; r < h; r++) Buffer.BlockCopy(Px, (y + r) * W + x, g.Px, r * w, w);
            return g;
        }
    }

    public static class QrRead
    {
        public const int MaxSide = 8192;

        // ---- pictures in: PNG / JPEG / BMP bytes, or a "data:image/...;base64," address (transparent parts count as white)
        public static GrayImage FromBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 8) return null;
            try { using (var ms = new MemoryStream(bytes)) using (var bmp = new Bitmap(ms)) return FromBitmap(bmp); }
            catch { return null; }
        }
        public static GrayImage FromDataUrl(string url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) return null;
            int c = url.IndexOf(";base64,", StringComparison.OrdinalIgnoreCase); if (c < 0) return null;
            byte[] b; try { b = Convert.FromBase64String(url.Substring(c + 8)); } catch { return null; }
            return FromBytes(b);
        }
        public static GrayImage FromBitmap(Bitmap bmp)
        {
            if (bmp == null || bmp.Width < 1 || bmp.Height < 1 || bmp.Width > MaxSide || bmp.Height > MaxSide) return null;
            int w = bmp.Width, h = bmp.Height; var g = new GrayImage(w, h);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    for (int x = 0; x < w; x++)
                    {
                        int b = row[x * 4], gr = row[x * 4 + 1], r = row[x * 4 + 2], a = row[x * 4 + 3];
                        int lum = (r * 299 + gr * 587 + b * 114) / 1000;
                        g.Px[y * w + x] = (byte)((lum * a + 255 * (255 - a)) / 255);
                    }
                }
            }
            finally { bmp.UnlockBits(data); }
            return g;
        }

        // ---- every QR code text in the picture (each once, in the order found)
        public static List<string> Read(GrayImage g)
        {
            var found = new List<string>();
            if (g == null || g.W < 21 || g.H < 21) return found;
            var bits = Binarize(g.Px, g.W, g.H);
            Attempt(bits, g.W, g.H, found);
            if (found.Count == 0) { for (int i = 0; i < bits.Length; i++) bits[i] = !bits[i]; Attempt(bits, g.W, g.H, found); }   // light code on a dark page
            if (found.Count == 0)
            {
                var med = Median(g); var mb = Binarize(med.Px, med.W, med.H);
                Attempt(mb, med.W, med.H, found);
                if (found.Count == 0) { for (int i = 0; i < mb.Length; i++) mb[i] = !mb[i]; Attempt(mb, med.W, med.H, found); }
            }
            if (found.Count == 0 && g.W >= 84 && g.H >= 84)
            {
                var half = Half(g); var hb = Binarize(half.Px, half.W, half.H);
                Attempt(hb, half.W, half.H, found);
                if (found.Count == 0) { for (int i = 0; i < hb.Length; i++) hb[i] = !hb[i]; Attempt(hb, half.W, half.H, found); }
            }
            return found;
        }

        static GrayImage Median(GrayImage g)
        {
            var o = new GrayImage(g.W, g.H); var win = new int[9];
            for (int y = 0; y < g.H; y++)
                for (int x = 0; x < g.W; x++)
                {
                    int n = 0;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int yy = Math.Min(g.H - 1, Math.Max(0, y + dy)), xx = Math.Min(g.W - 1, Math.Max(0, x + dx));
                        win[n++] = g.Px[yy * g.W + xx];
                    }
                    Array.Sort(win); o.Px[y * g.W + x] = (byte)win[4];
                }
            return o;
        }
        static GrayImage Half(GrayImage g)
        {
            var o = new GrayImage(g.W / 2, g.H / 2);
            for (int y = 0; y < o.H; y++) for (int x = 0; x < o.W; x++)
                    o.Px[y * o.W + x] = (byte)((g.Px[2 * y * g.W + 2 * x] + g.Px[2 * y * g.W + 2 * x + 1] + g.Px[(2 * y + 1) * g.W + 2 * x] + g.Px[(2 * y + 1) * g.W + 2 * x + 1]) / 4);
            return o;
        }

        // ---- a threshold per 8x8 block: the mean of the 5x5 blocks around it (flat blocks borrow their neighbours' level)
        static bool[] Binarize(byte[] px, int w, int h)
        {
            const int B = 8;
            int bw = (w + B - 1) / B, bh = (h + B - 1) / B; var avg = new int[bw * bh];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int sum = 0, n = 0, min = 255, max = 0;
                    for (int y = by * B; y < Math.Min(h, by * B + B); y++)
                        for (int x = bx * B; x < Math.Min(w, bx * B + B); x++) { int v = px[y * w + x]; sum += v; n++; if (v < min) min = v; if (v > max) max = v; }
                    int a = sum / n;
                    if (max - min <= 24)
                    {
                        a = min / 2;
                        if (by > 0 && bx > 0) { int nb = (avg[(by - 1) * bw + bx] + 2 * avg[by * bw + bx - 1] + avg[(by - 1) * bw + bx - 1]) / 4; if (min < nb) a = nb; }
                    }
                    avg[by * bw + bx] = a;
                }
            var dark = new bool[w * h];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int sum = 0, n = 0;
                    for (int yy = Math.Max(0, by - 2); yy <= Math.Min(bh - 1, by + 2); yy++)
                        for (int xx = Math.Max(0, bx - 2); xx <= Math.Min(bw - 1, bx + 2); xx++) { sum += avg[yy * bw + xx]; n++; }
                    int t = sum / n;
                    for (int y = by * B; y < Math.Min(h, by * B + B); y++)
                        for (int x = bx * B; x < Math.Min(w, bx * B + B); x++) dark[y * w + x] = px[y * w + x] <= t;
                }
            return dark;
        }

        // ---- finder patterns
        class Cand { public double X, Y, Size; public int Count; }
        static bool Ratio(int[] s)
        {
            int total = 0; for (int i = 0; i < 5; i++) { if (s[i] == 0) return false; total += s[i]; }
            if (total < 7) return false;
            double m = total / 7.0, v = m / 2.0;
            return Math.Abs(m - s[0]) < v && Math.Abs(m - s[1]) < v && Math.Abs(3 * m - s[2]) < 3 * v && Math.Abs(m - s[3]) < v && Math.Abs(m - s[4]) < v;
        }
        static List<Cand> Finders(bool[] img, int w, int h)
        {
            var c = new List<Cand>(); var s = new int[5];
            for (int y = 0; y < h; y++)
            {
                Array.Clear(s, 0, 5); int st = 0;
                for (int x = 0; x < w; x++)
                {
                    if (img[y * w + x]) { if ((st & 1) == 1) st++; s[st]++; }
                    else if ((st & 1) == 1) s[st]++;
                    else if (st == 4)
                    {
                        if (Ratio(s)) Possible(img, w, h, s, y, x, c);
                        s[0] = s[2]; s[1] = s[3]; s[2] = s[4]; s[3] = 1; s[4] = 0; st = 3;
                    }
                    else s[++st]++;
                    if (c.Count > 400) return c;
                }
                if (st == 4 && Ratio(s)) Possible(img, w, h, s, y, w, c);
            }
            return c;
        }
        static void Possible(bool[] img, int w, int h, int[] s, int y, int end, List<Cand> c)
        {
            int total = s[0] + s[1] + s[2] + s[3] + s[4];
            double cx = end - s[4] - s[3] - s[2] / 2.0;
            double cy = Cross(img, w, h, (int)cx, y, s[2], total, true); if (double.IsNaN(cy)) return;
            cx = Cross(img, w, h, (int)cy, (int)cx, s[2], total, false); if (double.IsNaN(cx)) return;
            double size = total / 7.0;
            foreach (var k in c)
                if (Math.Abs(cy - k.Y) <= Math.Max(size, 1) && Math.Abs(cx - k.X) <= Math.Max(size, 1) && Math.Abs(size - k.Size) <= Math.Max(1, k.Size * 0.5))
                {
                    k.X = (k.X * k.Count + cx) / (k.Count + 1); k.Y = (k.Y * k.Count + cy) / (k.Count + 1); k.Size = (k.Size * k.Count + size) / (k.Count + 1); k.Count++;
                    return;
                }
            c.Add(new Cand { X = cx, Y = cy, Size = size, Count = 1 });
        }
        // down (vertical: fixed = x, start = y) or across (fixed = y, start = x) through a possible centre; the centre or NaN
        static double Cross(bool[] img, int w, int h, int fix, int start, int maxCount, int origTotal, bool vertical)
        {
            int lim = vertical ? h : w; var s = new int[5];
            Func<int, bool> at = i => vertical ? img[i * w + fix] : img[fix * w + i];
            if (fix < 0 || fix >= (vertical ? w : h) || start < 0 || start >= lim) return double.NaN;
            int p = start;
            while (p >= 0 && at(p)) { s[2]++; p--; }
            if (p < 0) return double.NaN;
            while (p >= 0 && !at(p) && s[1] <= maxCount) { s[1]++; p--; }
            if (p < 0 || s[1] > maxCount) return double.NaN;
            while (p >= 0 && at(p) && s[0] <= maxCount) { s[0]++; p--; }
            if (s[0] > maxCount) return double.NaN;
            p = start + 1;
            while (p < lim && at(p)) { s[2]++; p++; }
            if (p == lim) return double.NaN;
            while (p < lim && !at(p) && s[3] <= maxCount) { s[3]++; p++; }
            if (p == lim || s[3] > maxCount) return double.NaN;
            while (p < lim && at(p) && s[4] <= maxCount) { s[4]++; p++; }
            if (s[4] > maxCount) return double.NaN;
            int total = s[0] + s[1] + s[2] + s[3] + s[4];
            if (5 * Math.Abs(total - origTotal) >= 2 * origTotal) return double.NaN;
            return Ratio(s) ? p - s[4] - s[3] - s[2] / 2.0 : double.NaN;
        }

        // ---- every plausible trio of finder patterns, best first, read as a code
        static double Dist(Cand a, Cand b) { return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)); }
        static void Attempt(bool[] img, int w, int h, List<string> found)
        {
            var all = Finders(img, w, h);
            var c = all.OrderByDescending(k => k.Count).Take(16).ToList();
            var trios = new List<Tuple<double, Cand, Cand, Cand>>();
            for (int i = 0; i < c.Count; i++) for (int j = i + 1; j < c.Count; j++) for (int k = j + 1; k < c.Count; k++)
                    {
                        Cand a = c[i], b = c[j], d = c[k];
                        double mx = Math.Max(a.Size, Math.Max(b.Size, d.Size)), mn = Math.Min(a.Size, Math.Min(b.Size, d.Size));
                        if (mx > mn * 1.6) continue;
                        double ab = Dist(a, b), ad = Dist(a, d), bd = Dist(b, d);
                        Cand tl, p, q; double l1, l2, hyp;   // tl = the corner between the two legs
                        if (bd >= ab && bd >= ad) { tl = a; p = b; q = d; l1 = ab; l2 = ad; hyp = bd; }
                        else if (ad >= ab && ad >= bd) { tl = b; p = a; q = d; l1 = ab; l2 = bd; hyp = ad; }
                        else { tl = d; p = a; q = b; l1 = ad; l2 = bd; hyp = ab; }
                        if (Math.Max(l1, l2) > 1.5 * Math.Min(l1, l2)) continue;
                        if (Math.Abs(hyp * hyp - (l1 * l1 + l2 * l2)) > 0.35 * hyp * hyp) continue;
                        double ms = (a.Size + b.Size + d.Size) / 3;
                        if (Math.Min(l1, l2) / ms < 10 || Math.Max(l1, l2) / ms > 190) continue;
                        double score = a.Count + b.Count + d.Count - 5 * Math.Abs(l1 - l2) / ms;
                        trios.Add(Tuple.Create(score, tl, p, q));
                    }
            int tries = 0;
            foreach (var t in trios.OrderByDescending(x => x.Item1))
            {
                if (++tries > 80) break;
                var txt = Trio(img, w, h, t.Item2, t.Item3, t.Item4);
                if (txt != null && !found.Contains(txt)) found.Add(txt);
            }
        }
        static string Trio(bool[] img, int w, int h, Cand tl, Cand p, Cand q)
        {
            // top-right / bottom-left by the turn direction (image y points down); a mirrored code is tried by swapping them
            double cross = (p.X - tl.X) * (q.Y - tl.Y) - (p.Y - tl.Y) * (q.X - tl.X);
            Cand tr = cross > 0 ? p : q, bl = cross > 0 ? q : p;
            double ms = (tl.Size + tr.Size + bl.Size) / 3;
            double est = (Dist(tl, tr) + Dist(tl, bl)) / 2 / ms + 7;
            int d0 = (int)Math.Round(est); int r = ((d0 - 17) % 4 + 4) % 4;   // valid sizes are 17 + 4v
            int baseDim = r == 0 ? d0 : r == 1 ? d0 - 1 : r == 2 ? d0 + 2 : d0 + 1;
            if (baseDim < 21) baseDim = 21;
            foreach (int dim in new[] { baseDim, baseDim - 4, baseDim + 4, baseDim + 8, baseDim - 8 })
            {
                if (dim < 21 || dim > 177) continue;
                var txt = AtSize(img, w, h, tl, tr, bl, ms, dim);
                if (txt != null) return txt;
            }
            return null;
        }
        static string AtSize(bool[] img, int w, int h, Cand tl, Cand tr, Cand bl, double ms, int dim)
        {
            var grid = Sample(img, w, h, tl, tr, bl, ms, dim);
            if (grid == null) return null;
            var txt = Grid(grid, dim);
            if (txt != null) return txt;
            // version 7+: the version bits may say the size is a little different
            if (dim >= 45)
            {
                int v = ReadVersion(grid, dim);
                if (v > 0 && 17 + 4 * v != dim) { var g2 = Sample(img, w, h, tl, tr, bl, ms, 17 + 4 * v); if (g2 != null) { txt = Grid(g2, 17 + 4 * v); if (txt != null) return txt; } }
            }
            return Grid(Transpose(grid, dim), dim);   // mirrored
        }
        static bool[,] Transpose(bool[,] g, int dim) { var t = new bool[dim, dim]; for (int r = 0; r < dim; r++) for (int c = 0; c < dim; c++) t[c, r] = g[r, c]; return t; }

        // the module grid through a perspective transform: the finder centres, and the alignment pattern near the bottom right (or the parallelogram's corner)
        static bool[,] Sample(bool[] img, int w, int h, Cand tl, Cand tr, Cand bl, double ms, int dim)
        {
            double brx = tr.X - tl.X + bl.X, bry = tr.Y - tl.Y + bl.Y; double su = dim - 3.5, sv = dim - 3.5;
            if (dim > 21)
            {
                double f = (dim - 10.0) / (dim - 7.0);
                double ex = tl.X + f * (brx - tl.X), ey = tl.Y + f * (bry - tl.Y);
                foreach (double rad in new[] { 4.0, 8.0, 16.0 })
                {
                    double ax, ay;
                    if (Align(img, w, h, ex, ey, ms, rad * ms, out ax, out ay)) { brx = ax; bry = ay; su = sv = dim - 6.5; break; }
                }
            }
            var H = Homography(new[] { 3.5, 3.5, dim - 3.5, 3.5, su, sv, 3.5, dim - 3.5 }, new[] { tl.X, tl.Y, tr.X, tr.Y, brx, bry, bl.X, bl.Y });
            if (H == null) return null;
            var g = new bool[dim, dim]; double o = ms >= 3 ? 0.2 : 0;
            for (int r = 0; r < dim; r++)
                for (int c = 0; c < dim; c++)
                {
                    int votes = 0, n = 0;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        {
                            if (o == 0 && (dx != 0 || dy != 0)) continue;
                            double u = c + 0.5 + dx * o, v = r + 0.5 + dy * o, den = H[6] * u + H[7] * v + 1;
                            double x = (H[0] * u + H[1] * v + H[2]) / den, y = (H[3] * u + H[4] * v + H[5]) / den;
                            if (x < -2 || y < -2 || x > w + 1 || y > h + 1 || double.IsNaN(x) || double.IsNaN(y)) return null;
                            int ix = Math.Min(w - 1, Math.Max(0, (int)x)), iy = Math.Min(h - 1, Math.Max(0, (int)y));
                            if (img[iy * w + ix]) votes++; n++;
                        }
                    g[r, c] = votes * 2 > n;
                }
            return g;
        }
        // the 8 numbers mapping (u, v) in the code to (x, y) in the picture, from 4 point pairs (Gaussian elimination)
        static double[] Homography(double[] src, double[] dst)
        {
            var a = new double[8, 9];
            for (int i = 0; i < 4; i++)
            {
                double u = src[2 * i], v = src[2 * i + 1], x = dst[2 * i], y = dst[2 * i + 1];
                double[] r1 = { u, v, 1, 0, 0, 0, -u * x, -v * x, x }, r2 = { 0, 0, 0, u, v, 1, -u * y, -v * y, y };
                for (int k = 0; k < 9; k++) { a[2 * i, k] = r1[k]; a[2 * i + 1, k] = r2[k]; }
            }
            for (int col = 0; col < 8; col++)
            {
                int piv = col; for (int r = col + 1; r < 8; r++) if (Math.Abs(a[r, col]) > Math.Abs(a[piv, col])) piv = r;
                if (Math.Abs(a[piv, col]) < 1e-12) return null;
                if (piv != col) for (int k = 0; k < 9; k++) { var t = a[col, k]; a[col, k] = a[piv, k]; a[piv, k] = t; }
                for (int r = 0; r < 8; r++)
                {
                    if (r == col) continue;
                    double f = a[r, col] / a[col, col]; if (f == 0) continue;
                    for (int k = col; k < 9; k++) a[r, k] -= f * a[col, k];
                }
            }
            var hh = new double[8]; for (int i = 0; i < 8; i++) hh[i] = a[i, 8] / a[i, i];
            return hh;
        }
        // a small dark square in a light ring in a dark ring, about one module each, nearest to the estimate
        static bool Align(bool[] img, int w, int h, double ex, double ey, double ms, double radius, out double ax, out double ay)
        {
            ax = ay = 0; double best = double.MaxValue;
            int x0 = Math.Max(1, (int)(ex - radius)), x1 = Math.Min(w - 2, (int)(ex + radius)), y0 = Math.Max(1, (int)(ey - radius)), y1 = Math.Min(h - 2, (int)(ey + radius));
            double lo = Math.Max(0.5, ms * 0.5), hi = ms * 1.8 + 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!img[y * w + x] || img[y * w + x - 1]) continue;
                    int r = x; while (r + 1 < w && img[y * w + r + 1]) r++;
                    int len = r - x + 1; int start = x; x = r;
                    if (len < lo || len > hi) continue;
                    int wl = 0, p = start - 1; while (p >= 0 && !img[y * w + p] && wl <= hi) { wl++; p--; }
                    if (p < 0 || wl < lo || wl > hi) continue;
                    int wr = 0; p = r + 1; while (p < w && !img[y * w + p] && wr <= hi) { wr++; p++; }
                    if (p >= w || wr < lo || wr > hi) continue;
                    int cx = (start + r) / 2;
                    int up = y; while (up - 1 >= 0 && img[(up - 1) * w + cx]) up--;
                    int dn = y; while (dn + 1 < h && img[(dn + 1) * w + cx]) dn++;
                    int vl = dn - up + 1; if (vl < lo || vl > hi) continue;
                    int wu = 0; p = up - 1; while (p >= 0 && !img[p * w + cx] && wu <= hi) { wu++; p--; }
                    if (p < 0 || wu < lo || wu > hi) continue;
                    int wd = 0; p = dn + 1; while (p < h && !img[p * w + cx] && wd <= hi) { wd++; p++; }
                    if (p >= h || wd < lo || wd > hi) continue;
                    double px = (start + r) / 2.0 + 0.5, py = (up + dn) / 2.0 + 0.5;
                    double d = (px - ex) * (px - ex) + (py - ey) * (py - ey);
                    if (d < best) { best = d; ax = px; ay = py; }
                }
            return best < double.MaxValue;
        }

        // ---- the code itself
        // ECC codewords per block and number of blocks, [level L M Q H][version]
        static readonly int[][] Ecc = {
            new[] { -1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
            new[] { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
            new[] { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
            new[] { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 } };
        static readonly int[][] NBlocks = {
            new[] { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
            new[] { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
            new[] { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 },
            new[] { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 } };
        public static int RawModules(int v)
        {
            int r = (16 * v + 128) * v + 64;
            if (v >= 2) { int n = v / 7 + 2; r -= (25 * n - 10) * n - 55; if (v >= 7) r -= 36; }
            return r;
        }
        public static int[] AlignmentPositions(int v)
        {
            if (v == 1) return new int[0];
            int n = v / 7 + 2, size = v * 4 + 17;
            int step = v == 32 ? 26 : (v * 4 + n * 2 + 1) / (n * 2 - 2) * 2;
            var r = new int[n]; r[0] = 6;
            for (int i = n - 1, pos = size - 7; i >= 1; i--, pos -= step) r[i] = pos;
            return r;
        }
        static int Bch(int data, int poly, int dataBits, int ecBits)
        {
            int v = data << ecBits; int top = dataBits + ecBits - 1, pd = 0; for (int p = poly; p > 1; p >>= 1) pd++;
            for (int i = top; i >= pd; i--) if (((v >> i) & 1) != 0) v ^= poly << (i - pd);
            return (data << ecBits) | v;
        }
        static int Pop(int x) { int n = 0; while (x != 0) { n += x & 1; x >>= 1; } return n; }
        // the 15 format bits, both copies: (level index L=0 M=1 Q=2 H=3, mask) or -1
        static int ReadFormat(bool[,] g, int dim)
        {
            int a = 0, b = 0;
            for (int x = 0; x <= 5; x++) a = (a << 1) | (g[8, x] ? 1 : 0);
            a = (a << 1) | (g[8, 7] ? 1 : 0); a = (a << 1) | (g[8, 8] ? 1 : 0); a = (a << 1) | (g[7, 8] ? 1 : 0);
            for (int y = 5; y >= 0; y--) a = (a << 1) | (g[y, 8] ? 1 : 0);
            for (int y = dim - 1; y >= dim - 7; y--) b = (b << 1) | (g[y, 8] ? 1 : 0);
            for (int x = dim - 8; x < dim; x++) b = (b << 1) | (g[8, x] ? 1 : 0);
            int best = -1, bestD = 99;
            for (int d = 0; d < 32; d++)
            {
                int code = Bch(d, 0x537, 5, 10) ^ 0x5412;
                int dd = Math.Min(Pop(code ^ a), Pop(code ^ b));
                if (dd < bestD) { bestD = dd; best = d; }
            }
            if (bestD > 3) return -1;
            int lv = new[] { 1, 0, 3, 2 }[best >> 3];
            return (lv << 3) | (best & 7);
        }
        static int ReadVersion(bool[,] g, int dim)
        {
            int a = 0, b = 0;
            for (int i = 17; i >= 0; i--) { a = (a << 1) | (g[i / 3, dim - 11 + i % 3] ? 1 : 0); b = (b << 1) | (g[dim - 11 + i % 3, i / 3] ? 1 : 0); }
            int best = -1, bestD = 99;
            for (int v = 7; v <= 40; v++) { int code = Bch(v, 0x1F25, 6, 12); int dd = Math.Min(Pop(code ^ a), Pop(code ^ b)); if (dd < bestD) { bestD = dd; best = v; } }
            return bestD <= 3 ? best : -1;
        }
        static bool[,] FunctionMask(int ver, int dim)
        {
            var f = new bool[dim, dim];
            Action<int, int, int, int> region = (x, y, wd, ht) => { for (int r = y; r < y + ht; r++) for (int c = x; c < x + wd; c++) if (r >= 0 && c >= 0 && r < dim && c < dim) f[r, c] = true; };
            region(0, 0, 9, 9); region(dim - 8, 0, 8, 9); region(0, dim - 8, 9, 8);
            region(6, 0, 1, dim); region(0, 6, dim, 1);
            var al = AlignmentPositions(ver);
            for (int i = 0; i < al.Length; i++) for (int j = 0; j < al.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == al.Length - 1) || (i == al.Length - 1 && j == 0)) continue;
                    region(al[i] - 2, al[j] - 2, 5, 5);
                }
            if (ver >= 7) { region(dim - 11, 0, 3, 6); region(0, dim - 11, 6, 3); }
            return f;
        }
        static bool Mask(int m, int r, int c)
        {
            switch (m)
            {
                case 0: return (r + c) % 2 == 0;
                case 1: return r % 2 == 0;
                case 2: return c % 3 == 0;
                case 3: return (r + c) % 3 == 0;
                case 4: return (r / 2 + c / 3) % 2 == 0;
                case 5: return r * c % 2 + r * c % 3 == 0;
                case 6: return (r * c % 2 + r * c % 3) % 2 == 0;
                default: return ((r + c) % 2 + r * c % 3) % 2 == 0;
            }
        }
        // a sampled grid [row, column] -> its text, or null
        public static string Grid(bool[,] g, int dim)
        {
            if (dim < 21 || dim > 177 || (dim - 17) % 4 != 0) return null;
            int ver = (dim - 17) / 4;
            int fmt = ReadFormat(g, dim); if (fmt < 0) return null;
            int lv = fmt >> 3, mask = fmt & 7;
            var fn = FunctionMask(ver, dim);
            int raw = RawModules(ver) / 8; var cw = new byte[raw]; int bit = 0;
            for (int right = dim - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < dim; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int c = right - j; bool up = ((right + 1) & 2) == 0; int r = up ? dim - 1 - vert : vert;
                        if (fn[r, c]) continue;
                        if (bit < raw * 8) { if (g[r, c] ^ Mask(mask, r, c)) cw[bit >> 3] |= (byte)(0x80 >> (bit & 7)); bit++; }
                    }
            }
            int nb = NBlocks[lv][ver], ec = Ecc[lv][ver], shortLen = raw / nb, numShort = nb - raw % nb;
            if (shortLen - ec <= 0) return null;
            var blocks = new byte[nb][]; for (int i = 0; i < nb; i++) blocks[i] = new byte[shortLen + (i < numShort ? 0 : 1)];
            int k = 0;
            for (int i = 0; i < shortLen - ec + 1; i++) for (int b = 0; b < nb; b++) { int dl = blocks[b].Length - ec; if (i < dl) blocks[b][i] = cw[k++]; }
            for (int i = 0; i < ec; i++) for (int b = 0; b < nb; b++) blocks[b][blocks[b].Length - ec + i] = cw[k++];
            var data = new List<byte>();
            foreach (var blk in blocks)
            {
                if (!Rs.Correct(blk, ec)) return null;
                for (int i = 0; i < blk.Length - ec; i++) data.Add(blk[i]);
            }
            return Segments(data.ToArray(), ver);
        }
        static string Segments(byte[] d, int ver)
        {
            int pos = 0; int total = d.Length * 8;
            Func<int, int> read = n => { if (n > total - pos) throw new InvalidDataException(); int v = 0; for (int i = 0; i < n; i++, pos++) v = (v << 1) | ((d[pos >> 3] >> (7 - (pos & 7))) & 1); return v; };
            int[] cc = ver <= 9 ? new[] { 10, 9, 8, 8 } : ver <= 26 ? new[] { 12, 11, 16, 10 } : new[] { 14, 13, 16, 12 };
            const string alnum = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
            var sb = new StringBuilder(); var bytes = new List<byte>(); Encoding cs = null;
            Action flush = () =>
            {
                if (bytes.Count == 0) return;
                var arr = bytes.ToArray(); bytes.Clear();
                if (cs != null) { sb.Append(cs.GetString(arr)); return; }
                try { sb.Append(new UTF8Encoding(false, true).GetString(arr)); } catch { sb.Append(Encoding.GetEncoding(28591).GetString(arr)); }
            };
            try
            {
                while (total - pos >= 4)
                {
                    int mode = read(4);
                    if (mode == 0) break;
                    if (mode == 1)
                    {
                        flush(); int n = read(cc[0]);
                        while (n >= 3) { int v = read(10); if (v > 999) return null; sb.Append(v.ToString("000")); n -= 3; }
                        if (n == 2) { int v = read(7); if (v > 99) return null; sb.Append(v.ToString("00")); } else if (n == 1) { int v = read(4); if (v > 9) return null; sb.Append(v); }
                    }
                    else if (mode == 2)
                    {
                        flush(); int n = read(cc[1]);
                        while (n >= 2) { int v = read(11); if (v >= 45 * 45) return null; sb.Append(alnum[v / 45]).Append(alnum[v % 45]); n -= 2; }
                        if (n == 1) { int v = read(6); if (v >= 45) return null; sb.Append(alnum[v]); }
                    }
                    else if (mode == 4) { int n = read(cc[2]); for (int i = 0; i < n; i++) bytes.Add((byte)read(8)); }
                    else if (mode == 8)
                    {
                        flush(); int n = read(cc[3]); var sj = new List<byte>();
                        for (int i = 0; i < n; i++) { int v = read(13); int a = ((v / 0xC0) << 8) | (v % 0xC0); a += a < 0x1F00 ? 0x8140 : 0xC140; sj.Add((byte)(a >> 8)); sj.Add((byte)a); }
                        try { sb.Append(Encoding.GetEncoding(932).GetString(sj.ToArray())); } catch { return null; }
                    }
                    else if (mode == 7)
                    {
                        flush(); int b = read(8), val;
                        if ((b & 0x80) == 0) val = b; else if ((b & 0xC0) == 0x80) val = ((b & 0x3F) << 8) | read(8); else if ((b & 0xE0) == 0xC0) val = ((b & 0x1F) << 16) | read(16); else return null;
                        cs = val == 26 ? new UTF8Encoding(false) : (val == 1 || val == 3) ? Encoding.GetEncoding(28591) : val == 20 ? Encoding.GetEncoding(932) : null;
                    }
                    else if (mode == 3) read(16);
                    else if (mode == 5) { }
                    else if (mode == 9) read(8);
                    else return null;
                }
                flush();
            }
            catch (InvalidDataException) { return null; }
            return sb.ToString();
        }

        // Reed-Solomon over GF(256), x^8 + x^4 + x^3 + x^2 + 1, the code's roots a^0 .. a^(ec-1)
        public static class Rs
        {
            static readonly int[] Exp = new int[512], Log = new int[256];
            static Rs() { int x = 1; for (int i = 0; i < 255; i++) { Exp[i] = x; Log[x] = i; x <<= 1; if (x >= 256) x ^= 0x11D; } for (int i = 255; i < 512; i++) Exp[i] = Exp[i - 255]; }
            static int Mul(int a, int b) { return a == 0 || b == 0 ? 0 : Exp[Log[a] + Log[b]]; }
            static int Div(int a, int b) { return a == 0 ? 0 : Exp[(Log[a] + 255 - Log[b]) % 255]; }
            static int Pow(int e) { e %= 255; if (e < 0) e += 255; return Exp[e]; }
            // a polynomial (lowest power first) at x
            static int Eval(int[] p, int x) { int r = 0; for (int i = p.Length - 1; i >= 0; i--) r = Mul(r, x) ^ p[i]; return r; }
            // fixes the block in place; false = too many errors
            public static bool Correct(byte[] blk, int ec)
            {
                int n = blk.Length; var syn = new int[ec]; bool any = false;
                for (int j = 0; j < ec; j++)
                {
                    int s = 0, a = Pow(j); for (int i = 0; i < n; i++) s = Mul(s, a) ^ blk[i];
                    syn[j] = s; if (s != 0) any = true;
                }
                if (!any) return true;
                // Berlekamp-Massey: the error locator (lowest power first)
                var C = new int[ec + 1]; var B = new int[ec + 1]; C[0] = B[0] = 1; int L = 0, m = 1, b = 1;
                for (int i = 0; i < ec; i++)
                {
                    int dlt = syn[i]; for (int j = 1; j <= L; j++) dlt ^= Mul(C[j], syn[i - j]);
                    if (dlt == 0) { m++; continue; }
                    var T = (int[])C.Clone(); int coef = Div(dlt, b);
                    for (int j = 0; j + m <= ec; j++) C[j + m] ^= Mul(coef, B[j]);
                    if (2 * L <= i) { L = i + 1 - L; B = T; b = dlt; m = 1; } else m++;
                }
                if (L == 0 || 2 * L > ec) return false;
                var lam = new int[L + 1]; Array.Copy(C, lam, L + 1);
                // Chien search: position i (power e = n-1-i) is wrong when lam(a^-e) = 0
                var pos = new List<int>();
                for (int i = 0; i < n; i++) if (Eval(lam, Pow(-(n - 1 - i))) == 0) pos.Add(i);
                if (pos.Count != L) return false;
                // Forney (first root a^0): e = X * omega(X^-1) / lam'(X^-1), omega = S(x) lam(x) mod x^ec
                var om = new int[ec];
                for (int i = 0; i < ec; i++) for (int j = 0; j <= L && j <= i; j++) om[i] ^= Mul(syn[i - j], lam[j]);
                var dl = new int[L]; for (int i = 1; i <= L; i += 2) dl[i - 1] = lam[i];
                foreach (int i in pos)
                {
                    int X = Pow(n - 1 - i), Xi = Pow(-(n - 1 - i));
                    int den = Eval(dl, Xi); if (den == 0) return false;
                    blk[i] ^= (byte)Mul(X, Div(Eval(om, Xi), den));
                }
                for (int j = 0; j < ec; j++) { int s = 0, a = Pow(j); for (int i = 0; i < n; i++) s = Mul(s, a) ^ blk[i]; if (s != 0) return false; }
                return true;
            }
        }
    }
}
