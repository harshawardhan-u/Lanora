// Shows this laptop's screen on the phones and TVs that are watching. Films nothing when nobody watches.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Lanora {
  // For tests: a made-up desktop in place of the real one.
  public sealed class Stage { public POINT Cursor; public RECT Front; public string Title = ""; }

  public sealed class Share : IDisposable {
    public static Stage Stage;
    public void Feed(byte[] bgra) { lock (gate) if (capture != IntPtr.Zero) Engine.LanoraCaptureFeed(capture, bgra); }
    public event Action Changed = delegate { };
    readonly List<Conn> viewers = new List<Conn>(); readonly HashSet<Conn> listeners = new HashSet<Conn>();
    readonly object gate = new object();
    IntPtr capture, sound; VideoCallback onVideo; SoundCallback onSound;
    public CaptureInfo Info; public string Problem = "";
    int bitrate = Top; long calmSince, lastKeyAsk; Thread eyes; volatile bool hidden, tellAll, restarting, missed;
    const int Top = 14000000, Low = 2000000;

    public List<Conn> Viewers { get { lock (gate) return viewers.ToList(); } }
    public bool On { get { lock (gate) return viewers.Count > 0; } }

    public void Add(Conn c) {
      lock (gate) {
        if (viewers.Contains(c)) return;
        viewers.Add(c);
        if (capture == IntPtr.Zero && !restarting) {
          onVideo = OnVideo; bitrate = Top; calmSince = Util.Now(); hidden = false;
          capture = Engine.LanoraCaptureStart(Stage != null ? -1 : 0, 1920, 60, bitrate, onVideo, IntPtr.Zero, out Info);
          if (capture == IntPtr.Zero) { viewers.Remove(c); c.Finish(new J("no").With("why", "The laptop could not film its screen.")); return; }
          eyes = new Thread(Watch) { IsBackground = true, Name = "Lanora eyes" }; eyes.Start();
        } else Engine.LanoraCaptureKeyframe(capture);
        c.Send(new J("screen").With("w", Info.Width).With("h", Info.Height).With("hidden", hidden));
        tellAll = true;
      }
      c.Closed += Remove;
      Changed();
    }
    public void Remove(Conn c) {
      IntPtr old = IntPtr.Zero, oldSound = IntPtr.Zero;
      lock (gate) {
        if (!viewers.Remove(c)) return;
        listeners.Remove(c);
        if (listeners.Count == 0) { oldSound = sound; sound = IntPtr.Zero; }
        if (viewers.Count == 0 && !restarting) { old = capture; capture = IntPtr.Zero; }
      }
      // Outside the lock, because the engine may still be handing us its last picture.
      if (oldSound != IntPtr.Zero) Engine.LanoraSoundStop(oldSound);
      if (old != IntPtr.Zero) Engine.LanoraCaptureStop(old);
      Changed();
    }
    public void Listen(Conn c, bool on) {
      IntPtr old = IntPtr.Zero;
      lock (gate) {
        if (on && viewers.Contains(c)) listeners.Add(c); else listeners.Remove(c);
        if (listeners.Count > 0 && sound == IntPtr.Zero) { onSound = OnSound; sound = Engine.LanoraSoundStart(onSound, IntPtr.Zero); }
        else if (listeners.Count == 0) { old = sound; sound = IntPtr.Zero; }
      }
      if (old != IntPtr.Zero) Engine.LanoraSoundStop(old);
    }
    public void Refresh() { lock (gate) if (capture != IntPtr.Zero && Util.Now() - lastKeyAsk > 250) { lastKeyAsk = Util.Now(); Engine.LanoraCaptureKeyframe(capture); } }

    // The screen got another size, or moved to the other graphics chip. Filming starts over, and the viewers stay.
    void Again() {
      IntPtr old; lock (gate) { if (capture == IntPtr.Zero || restarting) return; restarting = true; old = capture; capture = IntPtr.Zero; }
      Engine.LanoraCaptureStop(old);
      for (int tries = 0; ; tries++) {
        lock (gate) {
          if (viewers.Count == 0) { restarting = false; return; }
          capture = Engine.LanoraCaptureStart(Stage != null ? -1 : 0, 1920, 60, bitrate, onVideo, IntPtr.Zero, out Info);
          if (capture != IntPtr.Zero) {
            restarting = false; hidden = false; tellAll = true;
            foreach (var c in viewers) c.Send(new J("screen").With("w", Info.Width).With("h", Info.Height).With("hidden", false));
            if (!eyes.IsAlive) { eyes = new Thread(Watch) { IsBackground = true, Name = "Lanora eyes" }; eyes.Start(); }
            return;
          }
        }
        if (tries == 4) { hidden = true; foreach (var c in Viewers) c.Send(new J("hidden").With("on", true)); }
        Thread.Sleep(tries < 5 ? 200 : 1000);
      }
    }

    void OnVideo(IntPtr user, IntPtr data, int size, long time, int key) {
      Conn[] now;
      if (size < 0) { ThreadPool.QueueUserWorkItem(x => Again()); return; }
      if (!Monitor.TryEnter(gate, 100)) { missed = true; return; }
      try { now = viewers.ToArray(); } finally { Monitor.Exit(gate); }
      if (size == 0) { hidden = true; foreach (var c in now) c.Send(new J("hidden").With("on", true)); return; }
      if (hidden) { hidden = false; foreach (var c in now) c.Send(new J("hidden").With("on", false)); }
      if (missed) { missed = false; foreach (var c in now) c.StartOver(false); }
      var bytes = new byte[size]; Marshal.Copy(data, bytes, 0, size);
      bool slow = false; int budget = Math.Max(150000, bitrate / 8 / 3); // about a third of a second
      foreach (var c in now) if (!c.SendVideo(bytes, key != 0, time, budget)) slow = true;
      long t = Util.Now();
      if (slow) { bitrate = Math.Max(Low, (int)(bitrate * .7)); calmSince = t; ThreadPool.QueueUserWorkItem(x => { lock (gate) if (capture != IntPtr.Zero) { Engine.LanoraCaptureBitrate(capture, bitrate); Engine.LanoraCaptureKeyframe(capture); } }); }
      else if (bitrate < Top && t - calmSince > 4000) { bitrate = Math.Min(Top, (int)(bitrate * 1.15)); calmSince = t; ThreadPool.QueueUserWorkItem(x => { lock (gate) if (capture != IntPtr.Zero) Engine.LanoraCaptureBitrate(capture, bitrate); }); }
    }
    void OnSound(IntPtr user, IntPtr data, int size) {
      Conn[] now;
      if (!Monitor.TryEnter(gate, 20)) return;
      try { now = listeners.ToArray(); } finally { Monitor.Exit(gate); }
      if (now.Length == 0) return;
      var bytes = new byte[size]; Marshal.Copy(data, bytes, 0, size);
      foreach (var c in now) c.SendSound(bytes);
    }

    // Tells viewers where the pointer is and which window matters, so a phone can zoom in on the action.
    void Watch() {
      Win.SetThreadExecutionState(unchecked((int)0x80000003)); // the screen stays on while someone watches
      POINT last = new POINT { X = int.MinValue }; string shape = "", box = "";
      for (int tick = 0; ; tick++) {
        Conn[] now; CaptureInfo info;
        lock (gate) { if (viewers.Count == 0 || capture == IntPtr.Zero && !restarting) break; now = viewers.ToArray(); info = Info; }
        if (tick % 8 == 4 && now.Any(c => c.NeedsKey)) Refresh(); // nobody is left with an old picture
        POINT p; Win.GetCursorPos(out p); var s = Shape(); if (Stage != null) { p = Stage.Cursor; s = "arrow"; } bool all = tellAll; if (all) { tellAll = false; box = ""; }
        if (p.X != last.X || p.Y != last.Y || s != shape || all || tick % 120 == 0) {
          last = p; shape = s;
          var j = new J("cursor").With("x", Part(p.X - info.ScreenX, info.ScreenWidth)).With("y", Part(p.Y - info.ScreenY, info.ScreenHeight)).With("s", s);
          foreach (var c in now) c.Send(j);
        }
        if (tick % 8 == 0 || all) {
          var h = Win.GetForegroundWindow(); var r = Win.Frame(h); var cls = Win.Class(h); if (Stage != null) { r = Stage.Front; cls = ""; }
          bool whole = r.Width < 60 || cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd";
          var j = new J("focus").With("x0", whole ? 0 : Part(r.Left - info.ScreenX, info.ScreenWidth)).With("y0", whole ? 0 : Part(r.Top - info.ScreenY, info.ScreenHeight)).With("x1", whole ? 1 : Part(r.Right - info.ScreenX, info.ScreenWidth)).With("y1", whole ? 1 : Part(r.Bottom - info.ScreenY, info.ScreenHeight));
          var text = j.ToString();
          if (text != box || tick % 480 == 0) { box = text; foreach (var c in now) c.Send(j); }
        }
        Thread.Sleep(14);
      }
      Win.SetThreadExecutionState(unchecked((int)0x80000000));
    }
    static double Part(int v, int of) { return Math.Round(Math.Max(0, Math.Min(1, v / (double)Math.Max(1, of))), 5); }

    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public POINT Point; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO info);
    [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr module, IntPtr id);
    static readonly Dictionary<IntPtr, string> Shapes = new[] { new { Id = 32512, Name = "arrow" }, new { Id = 32513, Name = "text" }, new { Id = 32514, Name = "wait" }, new { Id = 32649, Name = "hand" }, new { Id = 32644, Name = "ew" }, new { Id = 32645, Name = "ns" }, new { Id = 32650, Name = "wait" } }.GroupBy(x => LoadCursor(IntPtr.Zero, new IntPtr(x.Id))).ToDictionary(g => g.Key, g => g.First().Name);
    static string Shape() { var i = new CURSORINFO { Size = Marshal.SizeOf(typeof(CURSORINFO)) }; string name; return !GetCursorInfo(ref i) || i.Flags == 0 ? "none" : Shapes.TryGetValue(i.Cursor, out name) ? name : "arrow"; }

    public void Dispose() { foreach (var c in Viewers) Remove(c); }
  }
}
