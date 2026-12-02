// Hallow Keys 2.29 - the Wallet's barcodes, written by hand (no library): QR (the 2.11 encoder, Qr211.cs), Code 128, EAN-13, UPC-A,
// Code 39, PDF417, Aztec and Data Matrix. Each makes a grid of modules (true = dark) that the Wallet draws large on a white card with
// its quiet zone, so a till's scanner reads it off the screen. The cross test (Hallow Keys for Android's tools\pc-compat\wallet-cross.ps1)
// decodes every one with ZXing and compares EAN-13 / UPC-A / Code 128 / QR bit for bit with ZXing's own writers.
//  - Code 128: code set B for text (A for control characters), C for runs of 4+ digits (all digits, even length: C throughout)
//  - EAN-13 / UPC-A: 12 or 13 (11 or 12) digits - the check digit is added, or must be right
//  - Code 39: 0-9 A-Z - . space $ / + % (lower case is made upper case), no check character
//  - PDF417: byte compaction, error correction level 2-5 by size, columns chosen for a wide symbol; the patterns are src\Pdf417.g.cs
//  - Aztec: compact (1-4 layers) or full, binary shift from upper mode, 33% + 3 words of error correction (as ZXing's default)
//  - Data Matrix (ECC 200): ASCII encodation (digit pairs, extended characters), square symbols 10x10 to 64x64
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace HallowKeys
{
    public class BarcodeSymbol
    {
        public string Format = "";
        public bool[,] M;            // [row, column]; a linear barcode has one row
        public bool Linear;
        public int QuietModules;     // the quiet zone each side (in modules)
        public string Human = "";    // the text printed under a linear barcode
        public int Rows { get { return M.GetLength(0); } }
        public int Cols { get { return M.GetLength(1); } }
        public string RowBits(int r) { var sb = new StringBuilder(); for (int c = 0; c < Cols; c++) sb.Append(M[r, c] ? '1' : '0'); return sb.ToString(); }
    }

    public static partial class Barcodes
    {
        public static readonly string[] Formats = { "qr", "code128", "ean13", "upca", "code39", "pdf417", "aztec", "datamatrix" };
        public static readonly Dictionary<string, string> Names = new Dictionary<string, string> {
            { "qr", "QR code" }, { "code128", "Code 128" }, { "ean13", "EAN-13" }, { "upca", "UPC-A" }, { "code39", "Code 39" }, { "pdf417", "PDF417" }, { "aztec", "Aztec" }, { "datamatrix", "Data Matrix" } };
        public static bool IsLinear(string f) { return f == "code128" || f == "ean13" || f == "upca" || f == "code39"; }
        public static string Name(string f) { string n; return f != null && Names.TryGetValue(f, out n) ? n : "Barcode"; }
        public static string Normal(string f) { f = (f ?? "").Trim().ToLowerInvariant().Replace("-", "").Replace(" ", "").Replace("_", ""); return f == "qrcode" ? "qr" : f == "ean" ? "ean13" : f == "upc" ? "upca" : f; }

        // why a value can't be this kind of barcode (null = fine)
        public static string Problem(string format, string text)
        {
            format = Normal(format); text = text ?? "";
            if (text.Length == 0) return "There's no barcode value.";
            if (!Formats.Contains(format)) return "Hallow Keys doesn't know that kind of barcode.";
            if (text.Length > 1000) return "That's too long for a barcode here.";
            switch (format)
            {
                case "ean13": return Digits(text, 12, 13, "An EAN-13 barcode needs 12 or 13 digits.") ?? (text.Length == 13 && Check(text.Substring(0, 12)) != text[12] - '0' ? "The last digit (the check digit) isn't right for an EAN-13 barcode." : null);
                case "upca": return Digits(text, 11, 12, "A UPC-A barcode needs 11 or 12 digits.") ?? (text.Length == 12 && Check("0" + text.Substring(0, 11)) != text[11] - '0' ? "The last digit (the check digit) isn't right for a UPC-A barcode." : null);
                case "code39": return text.ToUpperInvariant().All(c => C39Chars.IndexOf(c) >= 0) && text.Length <= 80 ? null : "Code 39 takes only 0-9, A-Z, space and - . $ / + % (80 at most).";
                case "code128": return text.All(c => c < 128) && text.Length <= 80 ? null : "Code 128 takes plain characters only (80 at most).";
                case "qr": return Encoding.UTF8.GetByteCount(text) <= 132 ? null : "That's too long for a QR code here (about 130 characters).";
                case "datamatrix": return Encoding.UTF8.GetByteCount(text) <= 270 ? null : "That's too long for a Data Matrix code here.";
                case "aztec": return Encoding.UTF8.GetByteCount(text) <= 1000 ? null : "That's too long for an Aztec code here.";
            }
            return null;
        }
        static string Digits(string t, int a, int b, string msg) { return (t.Length == a || t.Length == b) && t.All(c => c >= '0' && c <= '9') ? null : msg; }
        // the EAN / UPC check digit of 12 digits
        public static int Check(string twelve) { int s = 0; for (int i = 0; i < 12; i++) s += (twelve[i] - '0') * (i % 2 == 0 ? 1 : 3); return (10 - s % 10) % 10; }

        public static BarcodeSymbol Make(string format, string text)
        {
            format = Normal(format); var p = Problem(format, text); if (p != null) throw new ArgumentException(p);
            switch (format)
            {
                case "qr": return new BarcodeSymbol { Format = format, M = Qr.Encode(text), QuietModules = 4 };
                case "code128": return Linear(format, Code128(text), 10, text);
                case "ean13": { var t = text.Length == 12 ? text + Check(text) : text; return Linear(format, Ean13(t), 9, t); }
                case "upca": { var t = text.Length == 11 ? text + Check("0" + text) : text; return Linear(format, Ean13("0" + t), 9, t); }
                case "code39": { var t = text.ToUpperInvariant(); return Linear(format, Code39(t), 10, t); }
                case "pdf417": return new BarcodeSymbol { Format = format, M = Pdf417(Encoding.UTF8.GetBytes(text)), QuietModules = 2 };
                case "aztec": return new BarcodeSymbol { Format = format, M = Aztec(Encoding.UTF8.GetBytes(text)), QuietModules = 2 };
                case "datamatrix": return new BarcodeSymbol { Format = format, M = DataMatrix(Encoding.UTF8.GetBytes(text)), QuietModules = 2 };
            }
            throw new ArgumentException("Unknown barcode");
        }
        static BarcodeSymbol Linear(string f, List<bool> bars, int quiet, string human)
        {
            var m = new bool[1, bars.Count]; for (int i = 0; i < bars.Count; i++) m[0, i] = bars[i];
            return new BarcodeSymbol { Format = f, M = m, Linear = true, QuietModules = quiet, Human = human };
        }
        static void Widths(List<bool> o, string widths) { bool dark = true; foreach (var w in widths) { for (int i = 0; i < w - '0'; i++) o.Add(dark); dark = !dark; } }

        // ---------------------------------------------------------------- Code 128
        static readonly string[] C128 = {
            "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213", "221312", "231212", "112232", "122132", "122231", "113222",
            "123122", "123221", "223211", "221132", "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211", "212123", "212321",
            "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313", "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121",
            "313121", "211331", "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111", "314111", "221411", "431111", "111224",
            "111422", "121124", "121421", "141122", "141221", "112214", "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
            "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141", "214121", "412121", "111143", "111341", "131141", "114113",
            "114311", "411113", "411311", "113141", "114131", "311141", "411131", "211412", "211214", "211232", "2331112" };
        public static int C128PatternCount { get { return C128.Length; } }
        public static string C128Pattern(int i) { return C128[i]; }
        static List<bool> Code128(string s)
        {
            var codes = new List<int>(); int set = 0;   // 1 = A, 2 = B, 3 = C
            Func<int, int> digitsAt = i => { int n = 0; while (i + n < s.Length && s[i + n] >= '0' && s[i + n] <= '9') n++; return n; };
            int pos = 0;
            while (pos < s.Length)
            {
                int run = digitsAt(pos);
                if (set == 3)
                {
                    if (run >= 2) { codes.Add((s[pos] - '0') * 10 + (s[pos + 1] - '0')); pos += 2; } else { Emit(codes, ref set, s[pos]); pos++; }
                    continue;
                }
                if (run >= 4 || (pos == 0 && run == s.Length && run >= 2))
                {
                    if (run % 2 == 1) { Emit(codes, ref set, s[pos]); pos++; continue; }   // one digit in B first, then the pairs in C
                    codes.Add(set == 0 ? 105 : 99); set = 3; continue;
                }
                Emit(codes, ref set, s[pos]); pos++;
            }
            int sum = codes[0]; for (int i = 1; i < codes.Count; i++) sum += codes[i] * i;
            codes.Add(sum % 103); codes.Add(106);
            var o = new List<bool>(); foreach (var c in codes) Widths(o, C128[c]); return o;
        }
        static void Emit(List<int> codes, ref int set, char ch)
        {
            bool ctrl = ch < 32;
            int want = ctrl ? 1 : (set == 1 && ch < 96) ? 1 : 2;
            if (set != want) { codes.Add(set == 0 ? (want == 1 ? 103 : 104) : (want == 1 ? 101 : 100)); set = want; }
            codes.Add(set == 1 ? (ch < 32 ? ch + 64 : ch - 32) : ch - 32);
        }

        // ---------------------------------------------------------------- EAN-13 (UPC-A is EAN-13 with a leading 0)
        static readonly string[] EanL = { "3211", "2221", "2122", "1411", "1132", "1231", "1114", "1312", "1213", "3112" };
        static readonly string[] EanParity = { "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL" };
        static List<bool> Ean13(string t)
        {
            var o = new List<bool>(); Widths(o, "111");
            var par = EanParity[t[0] - '0'];
            for (int i = 1; i <= 6; i++)   // left half: L or G codes (the first digit picks which), each starts with a space
            {
                var w = EanL[t[i] - '0']; if (par[i - 1] == 'G') w = new string(w.Reverse().ToArray());
                bool dark = false; foreach (var c in w) { for (int k = 0; k < c - '0'; k++) o.Add(dark); dark = !dark; }
            }
            o.AddRange(new[] { false, true, false, true, false });   // centre guard
            for (int i = 7; i <= 12; i++) Widths(o, EanL[t[i] - '0']);   // right half: R codes start with a bar
            Widths(o, "111");
            return o;
        }

        // ---------------------------------------------------------------- Code 39
        const string C39Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%*";
        static readonly int[] C39 = {
            0x034, 0x121, 0x061, 0x160, 0x031, 0x130, 0x070, 0x025, 0x124, 0x064, 0x109, 0x049, 0x148, 0x019, 0x118, 0x058, 0x00D, 0x10C, 0x04C, 0x01C,
            0x103, 0x043, 0x142, 0x013, 0x112, 0x052, 0x007, 0x106, 0x046, 0x016, 0x181, 0x0C1, 0x1C0, 0x091, 0x190, 0x0D0, 0x085, 0x184, 0x0C4, 0x0A8,
            0x0A2, 0x08A, 0x02A, 0x094 };
        static List<bool> Code39(string t)
        {
            var o = new List<bool>();
            foreach (var ch in "*" + t + "*")
            {
                int p = C39[C39Chars.IndexOf(ch)];
                for (int i = 8; i >= 0; i--) { bool dark = (8 - i) % 2 == 0; int w = ((p >> i) & 1) != 0 ? 3 : 1; for (int k = 0; k < w; k++) o.Add(dark); }
                o.Add(false);   // the gap between characters
            }
            o.RemoveAt(o.Count - 1); return o;
        }

        // ---------------------------------------------------------------- Reed-Solomon over GF(2^n) (Data Matrix, Aztec)
        class Gf
        {
            public readonly int Size; readonly int[] exp, log;
            public Gf(int poly, int size)
            {
                Size = size; exp = new int[size * 2]; log = new int[size];
                int x = 1; for (int i = 0; i < size - 1; i++) { exp[i] = x; log[x] = i; x <<= 1; if (x >= size) x ^= poly; }
                for (int i = size - 1; i < size * 2; i++) exp[i] = exp[i - (size - 1)];
            }
            public int Mul(int a, int b) { return a == 0 || b == 0 ? 0 : exp[log[a] + log[b]]; }
            public int Exp(int i) { return exp[i % (Size - 1)]; }
            // the check words of data (generator roots a^1 .. a^n), highest degree first
            public int[] Check(int[] data, int n)
            {
                var g = new int[] { 1 };
                for (int i = 1; i <= n; i++)
                {
                    var ng = new int[g.Length + 1]; int r = Exp(i);
                    for (int j = 0; j < g.Length; j++) { ng[j] ^= g[j]; ng[j + 1] ^= Mul(g[j], r); }
                    g = ng;
                }
                var e = new int[n];
                foreach (var d in data)
                {
                    int f = d ^ e[0]; Array.Copy(e, 1, e, 0, n - 1); e[n - 1] = 0;
                    for (int j = 0; j < n; j++) e[j] ^= Mul(g[j + 1], f);
                }
                return e;
            }
        }

        // ---------------------------------------------------------------- Data Matrix (ECC 200, square)
        // size, region size, regions per side, data words, check words, blocks
        static readonly int[][] DmSizes = {
            new[] { 10, 8, 1, 3, 5, 1 }, new[] { 12, 10, 1, 5, 7, 1 }, new[] { 14, 12, 1, 8, 10, 1 }, new[] { 16, 14, 1, 12, 12, 1 }, new[] { 18, 16, 1, 18, 14, 1 },
            new[] { 20, 18, 1, 22, 18, 1 }, new[] { 22, 20, 1, 30, 20, 1 }, new[] { 24, 22, 1, 36, 24, 1 }, new[] { 26, 24, 1, 44, 28, 1 }, new[] { 32, 14, 2, 62, 36, 1 },
            new[] { 36, 16, 2, 86, 42, 1 }, new[] { 40, 18, 2, 114, 48, 1 }, new[] { 44, 20, 2, 144, 56, 1 }, new[] { 48, 22, 2, 174, 68, 1 }, new[] { 52, 24, 2, 204, 84, 2 },
            new[] { 64, 14, 4, 280, 112, 2 } };
        static readonly Gf Gf256 = new Gf(0x12D, 256);
        static bool[,] DataMatrix(byte[] b)
        {
            var cw = new List<int>();
            for (int i = 0; i < b.Length; i++)
            {
                if (i + 1 < b.Length && b[i] >= '0' && b[i] <= '9' && b[i + 1] >= '0' && b[i + 1] <= '9') { cw.Add(130 + (b[i] - '0') * 10 + (b[i + 1] - '0')); i++; }
                else if (b[i] < 128) cw.Add(b[i] + 1);
                else { cw.Add(235); cw.Add(b[i] - 127); }
            }
            var sz = DmSizes.FirstOrDefault(s => s[3] >= cw.Count); if (sz == null) throw new ArgumentException("That's too long for a Data Matrix code here.");
            int dataN = sz[3], eccN = sz[4], blocks = sz[5];
            if (cw.Count < dataN) { cw.Add(129); while (cw.Count < dataN) { int r = 129 + (149 * (cw.Count + 1)) % 253 + 1; if (r > 254) r -= 254; cw.Add(r); } }
            var all = new int[dataN + eccN]; for (int i = 0; i < dataN; i++) all[i] = cw[i];
            for (int bl = 0; bl < blocks; bl++)
            {
                var d = new List<int>(); for (int i = bl; i < dataN; i += blocks) d.Add(cw[i]);
                var e = Gf256.Check(d.ToArray(), eccN / blocks);
                for (int i = 0; i < e.Length; i++) all[dataN + bl + i * blocks] = e[i];
            }
            int region = sz[1], per = sz[2], n = region * per;   // the mapping matrix is n x n
            var bits = new int[n, n]; for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) bits[r, c] = -1;
            DmPlace(bits, n, n, all);
            int size = sz[0]; var m = new bool[size, size];
            for (int y = 0, my = 0; y < n; y++)
            {
                if (y % region == 0) { for (int x = 0; x < size; x++) m[my, x] = x % 2 == 0; my++; }
                for (int x = 0, mx = 0; x < n; x++)
                {
                    if (x % region == 0) m[my, mx++] = true;
                    m[my, mx++] = bits[y, x] == 1;
                    if (x % region == region - 1) m[my, mx++] = y % 2 == 0;
                }
                my++;
                if (y % region == region - 1) { for (int x = 0; x < size; x++) m[my, x] = true; my++; }
            }
            return m;
        }
        static void DmPlace(int[,] bits, int rows, int cols, int[] cw)
        {
            int pos = 0, row = 4, col = 0;
            Action<int, int, int, int> module = (r, c, p, bit) =>
            {
                if (r < 0) { r += rows; c += 4 - ((rows + 4) % 8); }
                if (c < 0) { c += cols; r += 4 - ((cols + 4) % 8); }
                bits[r, c] = (cw[p] & (1 << (8 - bit))) != 0 ? 1 : 0;
            };
            Action<int, int, int> utah = (r, c, p) => { module(r - 2, c - 2, p, 1); module(r - 2, c - 1, p, 2); module(r - 1, c - 2, p, 3); module(r - 1, c - 1, p, 4); module(r - 1, c, p, 5); module(r, c - 2, p, 6); module(r, c - 1, p, 7); module(r, c, p, 8); };
            Action<int> corner1 = p => { module(rows - 1, 0, p, 1); module(rows - 1, 1, p, 2); module(rows - 1, 2, p, 3); module(0, cols - 2, p, 4); module(0, cols - 1, p, 5); module(1, cols - 1, p, 6); module(2, cols - 1, p, 7); module(3, cols - 1, p, 8); };
            Action<int> corner2 = p => { module(rows - 3, 0, p, 1); module(rows - 2, 0, p, 2); module(rows - 1, 0, p, 3); module(0, cols - 4, p, 4); module(0, cols - 3, p, 5); module(0, cols - 2, p, 6); module(0, cols - 1, p, 7); module(1, cols - 1, p, 8); };
            Action<int> corner3 = p => { module(rows - 3, 0, p, 1); module(rows - 2, 0, p, 2); module(rows - 1, 0, p, 3); module(0, cols - 2, p, 4); module(0, cols - 1, p, 5); module(1, cols - 1, p, 6); module(2, cols - 1, p, 7); module(3, cols - 1, p, 8); };
            Action<int> corner4 = p => { module(rows - 1, 0, p, 1); module(rows - 1, cols - 1, p, 2); module(0, cols - 3, p, 3); module(0, cols - 2, p, 4); module(0, cols - 1, p, 5); module(1, cols - 3, p, 6); module(1, cols - 2, p, 7); module(1, cols - 1, p, 8); };
            do
            {
                if (row == rows && col == 0) corner1(pos++);
                if (row == rows - 2 && col == 0 && cols % 4 != 0) corner2(pos++);
                if (row == rows - 2 && col == 0 && cols % 8 == 4) corner3(pos++);
                if (row == rows + 4 && col == 2 && cols % 8 == 0) corner4(pos++);
                do { if (row < rows && col >= 0 && bits[row, col] < 0) utah(row, col, pos++); row -= 2; col += 2; } while (row >= 0 && col < cols);
                row++; col += 3;
                do { if (row >= 0 && col < cols && bits[row, col] < 0) utah(row, col, pos++); row += 2; col -= 2; } while (row < rows && col >= 0);
                row += 3; col++;
            } while (row < rows || col < cols);
            if (bits[rows - 1, cols - 1] < 0) { bits[rows - 1, cols - 1] = 1; bits[rows - 2, cols - 2] = 1; }
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) if (bits[r, c] < 0) bits[r, c] = 0;
        }

        // ---------------------------------------------------------------- Aztec
        static readonly int[] AzWordSize = { 4, 6, 6, 8, 8, 8, 8, 8, 8, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12 };
        static Gf AzGf(int w) { return w == 4 ? new Gf(0x13, 16) : w == 6 ? new Gf(0x43, 64) : w == 8 ? new Gf(0x12D, 256) : w == 10 ? new Gf(0x409, 1024) : new Gf(0x1069, 4096); }
        static int AzLayerBits(int layers, bool compact) { return ((compact ? 88 : 112) + 16 * layers) * layers; }
        static void Put(List<bool> o, int v, int n) { for (int i = n - 1; i >= 0; i--) o.Add(((v >> i) & 1) != 0); }
        static bool[,] Aztec(byte[] b)
        {
            // binary shift from upper mode (ZXing's BinaryShiftToken)
            var bits = new List<bool>(); int n = b.Length;
            for (int i = 0; i < n; i++)
            {
                if (i == 0 || (i == 31 && n <= 62))
                {
                    Put(bits, 31, 5);
                    if (n > 62) Put(bits, n - 31, 16); else if (i == 0) Put(bits, Math.Min(n, 31), 5); else Put(bits, n - 31, 5);
                }
                Put(bits, b[i], 8);
            }
            int eccBits = bits.Count * 33 / 100 + 11, totalSize = bits.Count + eccBits;
            bool compact = false; int layers = 0, wordSize = 0, totalLayerBits = 0; List<bool> stuffed = null;
            for (int i = 0; ; i++)
            {
                if (i > 32) throw new ArgumentException("That's too long for an Aztec code here.");
                compact = i <= 3; layers = compact ? i + 1 : i;
                totalLayerBits = AzLayerBits(layers, compact);
                if (totalSize > totalLayerBits) continue;
                if (stuffed == null || wordSize != AzWordSize[layers]) { wordSize = AzWordSize[layers]; stuffed = Stuff(bits, wordSize); }
                int usable = totalLayerBits - totalLayerBits % wordSize;
                if (compact && stuffed.Count > wordSize * 64) continue;
                if (stuffed.Count + eccBits <= usable) break;
            }
            var msg = CheckWords(stuffed, totalLayerBits, wordSize);
            int msgWords = stuffed.Count / wordSize;
            var mode = new List<bool>();
            if (compact) { Put(mode, layers - 1, 2); Put(mode, msgWords - 1, 6); mode = CheckWords(mode, 28, 4); }
            else { Put(mode, layers - 1, 5); Put(mode, msgWords - 1, 11); mode = CheckWords(mode, 40, 4); }
            int baseSize = (compact ? 11 : 14) + layers * 4; var map = new int[baseSize]; int size;
            if (compact) { for (int i = 0; i < baseSize; i++) map[i] = i; size = baseSize; }
            else
            {
                size = baseSize + 1 + 2 * ((baseSize / 2 - 1) / 15); int oc = baseSize / 2, c = size / 2;
                for (int i = 0; i < oc; i++) { int off = i + i / 15; map[oc - i - 1] = c - off - 1; map[oc + i] = c + off + 1; }
            }
            var m = new bool[size, size]; Action<int, int> set = (x, y) => m[y, x] = true;
            for (int i = 0, ro = 0; i < layers; i++)
            {
                int rs = (layers - i) * 4 + (compact ? 9 : 12);
                for (int j = 0; j < rs; j++)
                {
                    int co = j * 2;
                    for (int k = 0; k < 2; k++)
                    {
                        if (msg[ro + co + k]) set(map[i * 2 + k], map[i * 2 + j]);
                        if (msg[ro + rs * 2 + co + k]) set(map[i * 2 + j], map[baseSize - 1 - i * 2 - k]);
                        if (msg[ro + rs * 4 + co + k]) set(map[baseSize - 1 - i * 2 - k], map[baseSize - 1 - i * 2 - j]);
                        if (msg[ro + rs * 6 + co + k]) set(map[baseSize - 1 - i * 2 - j], map[i * 2 + k]);
                    }
                }
                ro += rs * 8;
            }
            int ctr = size / 2;
            if (compact)
                for (int i = 0; i < 7; i++)
                {
                    int off = ctr - 3 + i;
                    if (mode[i]) set(off, ctr - 5); if (mode[i + 7]) set(ctr + 5, off); if (mode[20 - i]) set(off, ctr + 5); if (mode[27 - i]) set(ctr - 5, off);
                }
            else
                for (int i = 0; i < 10; i++)
                {
                    int off = ctr - 5 + i + i / 5;
                    if (mode[i]) set(off, ctr - 7); if (mode[i + 10]) set(ctr + 7, off); if (mode[29 - i]) set(off, ctr + 7); if (mode[39 - i]) set(ctr - 7, off);
                }
            int eye = compact ? 5 : 7;
            for (int i = 0; i < eye; i += 2) for (int j = ctr - i; j <= ctr + i; j++) { set(j, ctr - i); set(j, ctr + i); set(ctr - i, j); set(ctr + i, j); }
            set(ctr - eye, ctr - eye); set(ctr - eye + 1, ctr - eye); set(ctr - eye, ctr - eye + 1); set(ctr + eye, ctr - eye); set(ctr + eye, ctr - eye + 1); set(ctr + eye, ctr + eye - 1);
            if (!compact)
                for (int i = 0, j = 0; i < baseSize / 2 - 1; i += 15, j += 16)
                    for (int k = (size / 2) & 1; k < size; k += 2) { set(size / 2 - j, k); set(size / 2 + j, k); set(k, size / 2 - j); set(k, size / 2 + j); }
            return m;
        }
        static List<bool> Stuff(List<bool> bits, int w)
        {
            var o = new List<bool>(); int n = bits.Count, mask = (1 << w) - 2;
            for (int i = 0; i < n; i += w)
            {
                int word = 0; for (int j = 0; j < w; j++) if (i + j >= n || bits[i + j]) word |= 1 << (w - 1 - j);
                if ((word & mask) == mask) { Put(o, word & mask, w); i--; }
                else if ((word & mask) == 0) { Put(o, word | 1, w); i--; }
                else Put(o, word, w);
            }
            return o;
        }
        static List<bool> CheckWords(List<bool> bits, int totalBits, int w)
        {
            int msgWords = bits.Count / w, totalWords = totalBits / w;
            var words = new int[msgWords]; for (int i = 0; i < msgWords; i++) { int v = 0; for (int j = 0; j < w; j++) v |= bits[i * w + j] ? 1 << (w - j - 1) : 0; words[i] = v; }
            var e = AzGf(w).Check(words, totalWords - msgWords);
            var o = new List<bool>(); Put(o, 0, totalBits % w);
            foreach (var x in words) Put(o, x, w); foreach (var x in e) Put(o, x, w);
            return o;
        }

        // ---------------------------------------------------------------- PDF417 (byte compaction)
        static int[][] pdfTable;
        static int Pdf(int cluster, int cw)
        {
            if (pdfTable == null) pdfTable = Pdf417Clusters.Select(s => s.Split(' ').Select(h => Convert.ToInt32(h, 16)).ToArray()).ToArray();
            return pdfTable[cluster][cw];
        }
        public static int Pdf417Pattern(int cluster, int cw) { return Pdf(cluster, cw); }
        static bool[,] Pdf417(byte[] b)
        {
            var d = new List<int> { 0, b.Length % 6 == 0 ? 924 : 901 };
            int i = 0;
            for (; i + 6 <= b.Length; i += 6)
            {
                long v = 0; for (int k = 0; k < 6; k++) v = v * 256 + b[i + k];
                var five = new int[5]; for (int k = 4; k >= 0; k--) { five[k] = (int)(v % 900); v /= 900; }
                d.AddRange(five);
            }
            for (; i < b.Length; i++) d.Add(b[i]);
            int ecl = d.Count <= 40 ? 2 : d.Count <= 160 ? 3 : d.Count <= 320 ? 4 : 5, k2 = 1 << (ecl + 1);
            int cols = 0, rows = 0; double best = double.MaxValue;
            for (int c = 2; c <= 30; c++)
            {
                int r = (d.Count + k2 + c - 1) / c; if (r < 3) r = 3; if (r > 90) continue;
                double ratio = (17.0 * (c + 4) + 1) / (r * 3.0);   // rows three modules high
                double score = Math.Abs(ratio - 3.0); if (score < best) { best = score; cols = c; rows = r; }
            }
            if (cols == 0) throw new ArgumentException("That's too long for a PDF417 code here.");
            while (d.Count < cols * rows - k2) d.Add(900);
            d[0] = d.Count;
            var e = Pdf417Check(d, ecl); d.AddRange(e);
            int width = 17 * (cols + 4) + 1, rh = 3; var m = new bool[rows * rh, width];
            for (int y = 0, idx = 0; y < rows; y++)
            {
                int cl = y % 3, left, right;
                if (cl == 0) { left = 30 * (y / 3) + (rows - 1) / 3; right = 30 * (y / 3) + cols - 1; }
                else if (cl == 1) { left = 30 * (y / 3) + ecl * 3 + (rows - 1) % 3; right = 30 * (y / 3) + (rows - 1) / 3; }
                else { left = 30 * (y / 3) + cols - 1; right = 30 * (y / 3) + ecl * 3 + (rows - 1) % 3; }
                var line = new List<bool>();
                Action<int, int> put = (p, len) => { for (int bit = len - 1; bit >= 0; bit--) line.Add(((p >> bit) & 1) != 0); };
                put(0x1fea8, 17); put(Pdf(cl, left), 17);
                for (int x = 0; x < cols; x++) put(Pdf(cl, d[idx++]), 17);
                put(Pdf(cl, right), 17); put(0x3fa29, 18);
                for (int r = 0; r < rh; r++) for (int x = 0; x < width; x++) m[y * rh + r, x] = line[x];
            }
            return m;
        }
        static List<int> Pdf417Check(List<int> data, int ecl)
        {
            int k = 1 << (ecl + 1);
            // g(x) = (x - 3)(x - 3^2)...(x - 3^k) mod 929; a[j] = the coefficient of x^j (a[k] = 1)
            var a = new long[k + 1]; a[0] = 1; long root = 1;
            for (int i = 1; i <= k; i++)
            {
                root = root * 3 % 929; var na = new long[k + 1];
                for (int j = 0; j <= k; j++) { if (j > 0) na[j] = (na[j] + a[j - 1]) % 929; na[j] = (na[j] + (929 - root) * a[j]) % 929; }
                a = na;
            }
            var e = new long[k];
            foreach (var dv in data)
            {
                long t1 = (dv + e[k - 1]) % 929;
                for (int j = k - 1; j >= 1; j--) e[j] = (e[j - 1] + 929 - t1 * a[j] % 929) % 929;
                e[0] = (929 - t1 * a[0] % 929) % 929;
            }
            var o = new List<int>(); for (int j = k - 1; j >= 0; j--) o.Add(e[j] != 0 ? (int)(929 - e[j]) : 0);
            return o;
        }
    }
}
