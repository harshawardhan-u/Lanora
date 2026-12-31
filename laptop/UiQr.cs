// A small QR code maker, just big enough for a home network address (up to 42 letters).
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lanora {
  public static class Qr {
    const int Size = 29, Data = 44, Extra = 26; // version 3, medium correction
    public static BitmapSource Picture(string text) {
      var m = Make(text); int side = Size + 4; var px = new byte[side * side];
      for (int y = 0; y < side; y++) for (int x = 0; x < side; x++) px[y * side + x] = (byte)(x > 1 && y > 1 && x < Size + 2 && y < Size + 2 && m[y - 2, x - 2] ? 28 : 255);
      var b = BitmapSource.Create(side, side, 96, 96, PixelFormats.Gray8, null, px, side); b.Freeze(); return b;
    }
    public static bool[,] Make(string text) {
      var bytes = Encoding.UTF8.GetBytes(text); if (bytes.Length > 42) throw new ArgumentException("too long");
      var bits = new List<int>(); Action<int, int> put = (v, n) => { for (int i = n - 1; i >= 0; i--) bits.Add(v >> i & 1); };
      put(4, 4); put(bytes.Length, 8); foreach (var b in bytes) put(b, 8);
      put(0, Math.Min(4, Data * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(0);
      for (int pad = 0xEC; bits.Count < Data * 8; pad ^= 0xEC ^ 0x11) put(pad, 8);
      var words = new byte[Data + Extra]; for (int i = 0; i < Data * 8; i++) words[i / 8] |= (byte)(bits[i] << 7 - i % 8);
      // Error correction
      var div = new byte[Extra]; div[Extra - 1] = 1; int root = 1;
      for (int i = 0; i < Extra; i++) { for (int j = 0; j < Extra; j++) { div[j] = Mul(div[j], root); if (j + 1 < Extra) div[j] ^= div[j + 1]; } root = Mul((byte)root, 2); }
      var rest = new byte[Extra];
      for (int i = 0; i < Data; i++) { byte f = (byte)(words[i] ^ rest[0]); Array.Copy(rest, 1, rest, 0, Extra - 1); rest[Extra - 1] = 0; for (int j = 0; j < Extra; j++) rest[j] ^= Mul(div[j], f); }
      Array.Copy(rest, 0, words, Data, Extra);

      var m = new bool[Size, Size]; var fix = new bool[Size, Size]; Action<int, int, bool> set = (x, y, v) => { if (x < 0 || y < 0 || x >= Size || y >= Size) return; m[y, x] = v; fix[y, x] = true; };
      for (int i = 0; i < Size; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
      foreach (var c in new[] { new[] { 3, 3 }, new[] { Size - 4, 3 }, new[] { 3, Size - 4 } }) for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++) { int d = Math.Max(Math.Abs(dx), Math.Abs(dy)); set(c[0] + dx, c[1] + dy, d != 2 && d != 4); }
      for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) set(22 + dx, 22 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
      Action<int> format = mask => {
        int v = 0 << 3 | mask, r = v; for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537; int f = (v << 10 | r) ^ 0x5412; Func<int, bool> bit = i => (f >> i & 1) != 0;
        for (int i = 0; i <= 5; i++) set(8, i, bit(i)); set(8, 7, bit(6)); set(8, 8, bit(7)); set(7, 8, bit(8)); for (int i = 9; i < 15; i++) set(14 - i, 8, bit(i));
        for (int i = 0; i < 8; i++) set(Size - 1 - i, 8, bit(i)); for (int i = 8; i < 15; i++) set(8, Size - 15 + i, bit(i)); set(8, Size - 8, true);
      };
      format(0);
      int at = 0;
      for (int right = Size - 1; right >= 1; right -= 2) { if (right == 6) right = 5; for (int v = 0; v < Size; v++) for (int j = 0; j < 2; j++) { int x = right - j, y = (right + 1 & 2) == 0 ? Size - 1 - v : v; if (!fix[y, x] && at < words.Length * 8) { m[y, x] = (words[at / 8] >> 7 - at % 8 & 1) != 0; at++; } } }
      // Try every mask and keep the calmest looking one.
      int best = int.MaxValue; bool[,] winner = null;
      for (int k = 0; k < 8; k++) {
        var t = (bool[,])m.Clone();
        for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++) if (!fix[y, x] && Mask(k, x, y)) t[y, x] = !t[y, x];
        var keep = m; m = t; format(k); m = keep;
        int p = Penalty(t); if (p < best) { best = p; winner = t; }
      }
      return winner;
    }
    static bool Mask(int k, int x, int y) { switch (k) { case 0: return (x + y) % 2 == 0; case 1: return y % 2 == 0; case 2: return x % 3 == 0; case 3: return (x + y) % 3 == 0; case 4: return (x / 3 + y / 2) % 2 == 0; case 5: return x * y % 2 + x * y % 3 == 0; case 6: return (x * y % 2 + x * y % 3) % 2 == 0; default: return ((x + y) % 2 + x * y % 3) % 2 == 0; } }
    static int Penalty(bool[,] m) {
      int p = 0, dark = 0;
      for (int a = 0; a < Size; a++) foreach (bool flip in new[] { false, true }) { int run = 0; bool last = false; for (int b = 0; b < Size; b++) { bool v = flip ? m[b, a] : m[a, b]; if (b > 0 && v == last) { run++; if (run == 5) p += 3; else if (run > 5) p++; } else run = 1; last = v; } }
      for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++) { if (m[y, x]) dark++; if (x + 1 < Size && y + 1 < Size && m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1]) p += 3; }
      return p + Math.Abs(dark * 20 - Size * Size * 10) / (Size * Size) * 10;
    }
    static byte Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; } return (byte)z; }
  }
}
