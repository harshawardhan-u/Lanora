// Moves the mouse and types, the way a person would.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Lanora {
  public static class Input {
    // Marks our own clicks and keys, so the recorder never records Lanora itself.
    public static readonly IntPtr Mark = new IntPtr(0x50FA);

    public static Action<INPUT[]> Divert; // for tests: nothing reaches the real mouse or keyboard
    static void Send(params INPUT[] list) { if (Divert != null) { Divert(list); return; } Win.SendInput(list.Length, list, Marshal.SizeOf(typeof(INPUT))); }
    static INPUT Mouse(int flags, int x = 0, int y = 0, int data = 0) { return new INPUT { Type = 0, Data = new INPUTUNION { Mouse = new MOUSEINPUT { X = x, Y = y, Data = data, Flags = flags, Extra = Mark } } }; }
    static INPUT Key(int vk, bool up) {
      bool extended = vk >= 0x21 && vk <= 0x2E || vk == 0x5B || vk == 0x5C || vk == 0xA3 || vk == 0xA5;
      return new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { Key = (short)vk, Flags = (up ? 2 : 0) | (extended ? 1 : 0), Extra = Mark } } };
    }

    public static void MoveTo(double x, double y) {
      int left = Win.GetSystemMetrics(76), top = Win.GetSystemMetrics(77), w = Win.GetSystemMetrics(78), h = Win.GetSystemMetrics(79);
      Send(Mouse(0x0001 | 0x8000 | 0x4000, (int)Math.Round((x - left) * 65535 / Math.Max(1, w - 1)), (int)Math.Round((y - top) * 65535 / Math.Max(1, h - 1))));
    }

    // Moves the pointer by a little, like a mouse pad does. Remembers the bits smaller than a dot, so slow movements stay smooth.
    // Answers false when the pointer does not follow, because Windows keeps it to itself.
    static double restX, restY; static POINT put = new POINT { X = int.MinValue }, held; static long heldSince;
    static readonly Queue<KeyValuePair<long, POINT>> trail = new Queue<KeyValuePair<long, POINT>>(); // where we put it in the last moments
    static bool Near(POINT a, POINT b) { return Math.Abs(a.X - b.X) <= 2 && Math.Abs(a.Y - b.Y) <= 2; }
    public static bool MoveBy(double dx, double dy, RECT within) {
      POINT p; if (Share.Stage != null) p = Share.Stage.Cursor; else Win.GetCursorPos(out p);
      long now = Util.Now(); bool follows = true; while (trail.Count > 0 && now - trail.Peek().Key > 250) trail.Dequeue();
      if (Near(p, put)) heldSince = 0;
      else if (trail.Any(t => Near(p, t.Value))) { // still on its way: a busy laptop carries out our movements a little late. Keep counting from where it will be, or they would get lost
        if (heldSince == 0 || !Near(p, held)) { held = p; heldSince = now; }
        else if (now - heldSince > 120) { follows = false; heldSince = 0; trail.Clear(); restX = p.X; restY = p.Y; }
      } else { heldSince = 0; trail.Clear(); restX = p.X; restY = p.Y; } // somebody else moved it meanwhile
      if (trail.Count == 0) trail.Enqueue(new KeyValuePair<long, POINT>(now, p));
      restX = Math.Max(within.Left, Math.Min(within.Right - 1, restX + dx)); restY = Math.Max(within.Top, Math.Min(within.Bottom - 1, restY + dy));
      put = new POINT { X = (int)Math.Round(restX), Y = (int)Math.Round(restY) };
      trail.Enqueue(new KeyValuePair<long, POINT>(now, put));
      MoveTo(put.X, put.Y);
      return follows;
    }
    // All screens together, for when nobody is watching just one of them.
    public static RECT Everywhere() { int x = Win.GetSystemMetrics(76), y = Win.GetSystemMetrics(77); return new RECT { Left = x, Top = y, Right = x + Win.GetSystemMetrics(78), Bottom = y + Win.GetSystemMetrics(79) }; }

    // A visible, gentle movement, so whoever is watching can follow what happens.
    public static void Glide(int x, int y, Func<bool> stopped) {
      POINT from; Win.GetCursorPos(out from);
      double distance = Math.Sqrt(Math.Pow(x - from.X, 2) + Math.Pow(y - from.Y, 2)), length = Math.Min(480, 160 + distance * .32);
      var clock = System.Diagnostics.Stopwatch.StartNew();
      while (clock.ElapsedMilliseconds < length && !stopped()) {
        double t = clock.ElapsedMilliseconds / length, e = t < .5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
        MoveTo(from.X + (x - from.X) * e, from.Y + (y - from.Y) * e);
        Thread.Sleep(7);
      }
      MoveTo(x, y);
      Thread.Sleep(40);
    }

    static long pressedAt = long.MinValue / 2; static POINT pressed;
    static POINT Here() { if (Share.Stage != null) return Share.Stage.Cursor; POINT p; Win.GetCursorPos(out p); return p; }
    public static void Button(string which, bool down) { if (down && which == "left") { pressedAt = Util.Now(); pressed = Here(); } Send(Mouse(which == "right" ? (down ? 0x0008 : 0x0010) : which == "middle" ? (down ? 0x0020 : 0x0040) : down ? 0x0002 : 0x0004)); }
    public static void Click(string which = "left") { Button(which, true); Thread.Sleep(35); Button(which, false); }
    // Takes hold of something to drag it. Right after a click, Windows would take this press for the second half of a double click, and a window would fill the screen instead of moving.
    // So the pointer steps a few dots aside first, across the way it is about to go ("x" or "y"): along an edge, never off it. When the way is not known yet, waiting a moment does it too.
    public static void Grab(string way, RECT within) {
      var p = Here(); long early = pressedAt + Win.GetDoubleClickTime() - Util.Now(); int wide = Win.GetSystemMetrics(36), tall = Win.GetSystemMetrics(37);
      if (early >= 0 && Math.Abs(p.X - pressed.X) <= wide && Math.Abs(p.Y - pressed.Y) <= tall) {
        if (way != "x" && way != "y" && early <= 250) Thread.Sleep((int)early + 15);
        else if (way == "y") { int step = wide / 2 + 2; MoveBy(p.X + step < within.Right ? step : -step, 0, within); }
        else { int step = tall / 2 + 2; MoveBy(0, p.Y + step < within.Bottom ? step : -step, within); }
      }
      Button("left", true);
    }
    public static void Double() { Click(); Thread.Sleep(60); Click(); }
    public static void Wheel(int amount) { Send(Mouse(0x0800, 0, 0, amount)); }
    public static void WheelSideways(int amount) { Send(Mouse(0x01000, 0, 0, amount)); }

    public static void Type(string text, int pause = 9) {
      foreach (char c in text ?? "") {
        if (c == '\n') { Press("Enter"); continue; }
        if (c == '\r') continue;
        Send(new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { Scan = (short)c, Flags = 4, Extra = Mark } } }, new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { Scan = (short)c, Flags = 6, Extra = Mark } } });
        if (pause > 0) Thread.Sleep(pause);
      }
    }

    static readonly Dictionary<string, int> Names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) {
      { "Ctrl", 0x11 }, { "Alt", 0x12 }, { "Shift", 0x10 }, { "Win", 0x5B }, { "Enter", 0x0D }, { "Tab", 9 }, { "Esc", 0x1B }, { "Backspace", 8 }, { "Delete", 0x2E }, { "Insert", 0x2D }, { "Space", 0x20 },
      { "Home", 0x24 }, { "End", 0x23 }, { "Page Up", 0x21 }, { "Page Down", 0x22 }, { "Left", 0x25 }, { "Up", 0x26 }, { "Right", 0x27 }, { "Down", 0x28 }, { "Print Screen", 0x2C }, { "Menu", 0x5D },
      { "Volume Mute", 0xAD }, { "Volume Down", 0xAE }, { "Volume Up", 0xAF }, { "Next", 0xB0 }, { "Previous", 0xB1 }, { "Play", 0xB3 } };
    public static string NameOf(int vk) {
      if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
      if (vk >= 0x30 && vk <= 0x39 || vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
      return Names.Where(p => p.Value == vk).Select(p => p.Key).FirstOrDefault();
    }
    static int CodeOf(string name) {
      int code, f;
      if (Names.TryGetValue(name, out code)) return code;
      if (name.Length > 1 && (name[0] == 'F' || name[0] == 'f') && int.TryParse(name.Substring(1), out f) && f > 0 && f < 25) return 0x6F + f;
      return name.Length == 1 && char.IsLetterOrDigit(name[0]) && name[0] < 128 ? char.ToUpperInvariant(name[0]) : 0;
    }

    // "Ctrl+L", "Alt+F4", "Enter"
    public static bool Press(string combination) {
      var codes = (combination ?? "").Split('+').Select(p => CodeOf(p.Trim())).ToList();
      if (codes.Count == 0 || codes.Count > 5 || codes.Contains(0)) return false;
      foreach (var c in codes) { Send(Key(c, false)); Thread.Sleep(8); }
      Thread.Sleep(20);
      codes.Reverse();
      foreach (var c in codes) Send(Key(c, true));
      return true;
    }
    // Lets go of everything, in case a phone disappears while a button is held.
    public static void ReleaseAll() { foreach (var b in new[] { "left", "right", "middle" }) if (Win.GetKeyState(b == "left" ? 1 : b == "right" ? 2 : 4) < 0) Button(b, false); }
  }
}
