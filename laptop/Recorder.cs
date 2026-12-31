// Watches real clicks and typing in any app while recording is on, and turns them into steps.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace Lanora {
  public sealed class Recorder {
    public event Action Changed = delegate { };
    readonly object gate = new object();
    readonly List<Step> steps = new List<Step>();
    Thread hooks, worker, hover;
    Dispatcher loop;
    BlockingCollection<Action> work;
    HookProc mouseProc, keyProc; WinEventProc frontProc; // kept here so they are not cleaned up while Windows still calls them
    IntPtr mouseHook, keyHook, frontHook;
    volatile bool on;
    readonly int me = Process.GetCurrentProcess().Id;

    ElementInfo hoverInfo; POINT hoverPoint; bool hoverGood; readonly object hoverGate = new object();
    POINT downPoint; int downTime, lastClickTime; POINT lastClickPoint;
    readonly HashSet<int> held = new HashSet<int>();
    bool winAlone; long shellTime;
    IntPtr front;

    public bool On { get { return on; } }
    public List<Step> Steps { get { lock (gate) return steps.ToList(); } }
    // The address of the page that was open when recording ended, if a browser was in front.
    public string Link = "";

    public void Start() {
      if (on) return;
      lock (gate) steps.Clear();
      Link = ""; held.Clear(); shellTime = 0; lastClickTime = 0; winAlone = false; on = true;
      front = Win.GetForegroundWindow();
      work = new BlockingCollection<Action>();
      worker = new Thread(() => { foreach (var job in work.GetConsumingEnumerable()) try { job(); } catch (Exception e) { Debug.WriteLine(e); } }) { IsBackground = true, Name = "Lanora recorder" };
      worker.Start();
      hover = new Thread(WatchHover) { IsBackground = true, Name = "Lanora hover" };
      hover.Start();
      var ready = new ManualResetEvent(false);
      hooks = new Thread(() => {
        loop = Dispatcher.CurrentDispatcher;
        mouseProc = OnMouse; keyProc = OnKey; frontProc = OnFront;
        var module = Win.GetModuleHandle(null);
        mouseHook = Win.SetWindowsHookEx(14, mouseProc, module, 0);
        keyHook = Win.SetWindowsHookEx(13, keyProc, module, 0);
        frontHook = Win.SetWinEventHook(3, 3, IntPtr.Zero, frontProc, 0, 0, 0);
        // Windows often announces a new app before it is really on the screen, so look again a few times a second.
        var seen = front; var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        look.Tick += (s, e) => { var now = Win.GetForegroundWindow(); if (now == seen || now == IntPtr.Zero || !Win.IsWindowVisible(now) || Win.Text(now).Length == 0) return; seen = now; if (on) work.Add(() => Opened(Win.GetAncestor(now, 2))); };
        look.Start();
        ready.Set();
        Dispatcher.Run();
        look.Stop();
        Win.UnhookWindowsHookEx(mouseHook); Win.UnhookWindowsHookEx(keyHook); Win.UnhookWinEvent(frontHook);
      }) { IsBackground = true, Name = "Lanora hooks" };
      hooks.SetApartmentState(ApartmentState.STA);
      hooks.Start();
      ready.WaitOne(3000);
      Changed();
    }

    public List<Step> Stop() {
      if (!on) return Steps;
      on = false;
      loop.BeginInvokeShutdown(DispatcherPriority.Send);
      hooks.Join(2000);
      work.Add(FindLink);
      work.CompleteAdding();
      worker.Join(8000);
      lock (gate) {
        steps.RemoveAll(s => s.Type == "text" && s.Text.Length == 0 && !s.Secret);
        foreach (var s in steps) s.Judge();
      }
      Changed();
      return Steps;
    }

    public void RemoveLast() { lock (gate) if (steps.Count > 0) steps.RemoveAt(steps.Count - 1); Changed(); }

    void Add(Step step) { lock (gate) { if (steps.Count < 300) steps.Add(step); } Changed(); }

    // Remembers what the mouse is resting on, because a click can make it disappear at once.
    void WatchHover() {
      POINT last = new POINT(); bool asked = false;
      while (on) {
        POINT p; Win.GetCursorPos(out p);
        if (p.X != last.X || p.Y != last.Y) { last = p; asked = false; lock (hoverGate) hoverGood = false; Thread.Sleep(25); continue; }
        if (!asked && Win.ProcessOf(Win.GetAncestor(Win.WindowFromPoint(p), 2)) != me) {
          ElementInfo info;
          if (Engine.LanoraElementAt(p.X, p.Y, out info) == 1) { POINT now; Win.GetCursorPos(out now); if (now.X == p.X && now.Y == p.Y) lock (hoverGate) { hoverInfo = info; hoverPoint = p; hoverGood = true; } }
        }
        asked = true;
        Thread.Sleep(20);
      }
    }

    IntPtr OnMouse(int code, IntPtr message, IntPtr data) {
      if (code >= 0 && on) {
        var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(data, typeof(MSLLHOOKSTRUCT));
        if (m.Extra != Input.Mark) {
          int msg = (int)message; var p = m.Point; int time = m.Time;
          if (msg == 0x0201 || msg == 0x0204) {
            downPoint = p; downTime = time;
            var root = Win.GetAncestor(Win.WindowFromPoint(p), 2);
            if (Win.ProcessOf(root) != me) {
              ElementInfo? known = null;
              lock (hoverGate) if (hoverGood && Math.Abs(hoverPoint.X - p.X) < 3 && Math.Abs(hoverPoint.Y - p.Y) < 3) known = hoverInfo;
              bool again = msg == 0x0201 && time - lastClickTime < Win.GetDoubleClickTime() && Math.Abs(p.X - lastClickPoint.X) < 5 && Math.Abs(p.Y - lastClickPoint.Y) < 5;
              lastClickTime = again ? 0 : msg == 0x0201 ? time : 0; lastClickPoint = p;
              work.Add(() => Clicked(p, root, msg == 0x0204 ? "right" : "click", again, known));
            }
          } else if (msg == 0x0202 && (Math.Abs(p.X - downPoint.X) > 12 || Math.Abs(p.Y - downPoint.Y) > 12)) {
            work.Add(() => Dragged(p));
          } else if (msg == 0x020A) {
            int amount = m.MouseData >> 16;
            var root = Win.GetAncestor(Win.WindowFromPoint(p), 2);
            if (Win.ProcessOf(root) != me) work.Add(() => Scrolled(p, root, amount));
          }
        }
      }
      return Win.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    static bool IsShell(IntPtr root) {
      var c = Win.Class(root);
      if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "Progman" || c == "WorkerW" || c == "XamlExplorerHostIslandWindow" || c == "TaskListThumbnailWnd") return true;
      var exe = Path.GetFileName(Win.Exe(Win.ProcessOf(root))).ToLowerInvariant();
      return exe == "searchhost.exe" || exe == "startmenuexperiencehost.exe" || exe == "shellexperiencehost.exe" || exe == "searchapp.exe";
    }

    static void Place(Step s, IntPtr root, POINT p) {
      var r = Win.Frame(root);
      s.WindowClass = Win.Class(root); s.WindowTitle = Util.Clip(Win.Text(root), 120);
      int app = Win.AppProcess(root);
      s.Exe = Win.Exe(app); s.StoreId = Win.StoreId(app); s.App = Apps.Friendly(s.Exe, s.WindowTitle);
      s.WinX = r.Width > 0 ? (p.X - r.Left) / (double)r.Width : 0; s.WinY = r.Height > 0 ? (p.Y - r.Top) / (double)r.Height : 0;
    }
    static void Describe(Step s, ElementInfo e, POINT p) {
      s.Name = e.Name ?? ""; s.AutomationId = e.AutomationId ?? ""; s.ClassName = e.ClassName ?? ""; s.ParentName = e.ParentName ?? ""; s.Kind = e.Kind;
      if (e.Right > e.Left && e.Bottom > e.Top) { s.InX = Clamp((p.X - e.Left) / (double)(e.Right - e.Left)); s.InY = Clamp((p.Y - e.Top) / (double)(e.Bottom - e.Top)); }
      // Panes and documents carry the name of the whole page, which says nothing about this click.
      if (e.Kind == 50030 || e.Kind == 50032 || e.Kind == 50033 || e.Kind == 50026) s.Name = "";
    }
    static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }

    void Clicked(POINT p, IntPtr root, string type, bool again, ElementInfo? known) {
      if (again) {
        lock (gate) { var last = steps.LastOrDefault(); if (last != null && last.Type == "click") last.Type = "double"; }
        Changed();
        return;
      }
      var s = new Step { Type = type, Shell = IsShell(root) };
      ElementInfo e;
      if (known.HasValue) Describe(s, known.Value, p); else if (Engine.LanoraElementAt(p.X, p.Y, out e) == 1) Describe(s, e, p);
      Place(s, root, p);
      if (s.Shell) shellTime = Util.Now(); else Opened(root); // some apps come up behind, and only reach the front with this click
      Add(s);
    }

    void Dragged(POINT p) {
      lock (gate) {
        var last = steps.LastOrDefault();
        if (last == null || last.Type != "click") return;
        var root = Win.GetAncestor(Win.WindowFromPoint(p), 2); var r = Win.Frame(root);
        if (r.Width <= 0 || r.Height <= 0) return;
        last.Type = "drag"; last.ToX = (p.X - r.Left) / (double)r.Width; last.ToY = (p.Y - r.Top) / (double)r.Height;
      }
      Changed();
    }

    void Scrolled(POINT p, IntPtr root, int amount) {
      lock (gate) {
        var last = steps.LastOrDefault();
        if (last != null && last.Type == "scroll" && Math.Sign(last.Amount) == Math.Sign(amount) && last.WindowClass == Win.Class(root)) { last.Amount += amount; return; }
      }
      var s = new Step { Type = "scroll", Amount = amount };
      Place(s, root, p);
      Add(s);
    }

    IntPtr OnKey(int code, IntPtr message, IntPtr data) {
      if (code >= 0 && on) {
        var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(data, typeof(KBDLLHOOKSTRUCT));
        if (k.Extra != Input.Mark) {
          bool down = (int)message == 0x0100 || (int)message == 0x0104;
          int vk = k.Key;
          int plain = vk == 0xA0 || vk == 0xA1 ? 0x10 : vk == 0xA2 || vk == 0xA3 ? 0x11 : vk == 0xA4 || vk == 0xA5 ? 0x12 : vk == 0x5C ? 0x5B : vk;
          bool modifier = plain == 0x10 || plain == 0x11 || plain == 0x12 || plain == 0x5B;
          if (down) { if (plain == 0x5B) winAlone = true; else winAlone = false; held.Add(plain); } else held.Remove(plain);
          if (!down && plain == 0x5B && winAlone) work.Add(() => { shellTime = Util.Now(); Add(new Step { Type = "key", Keys = "Win", App = "Windows", Shell = true }); });
          if (down && !modifier && Win.ProcessOf(Win.GetForegroundWindow()) != me) {
            bool ctrl = held.Contains(0x11), alt = held.Contains(0x12), win = held.Contains(0x5B), shift = held.Contains(0x10);
            string text = "";
            // Right Alt types characters on many keyboards (AltGr), so Ctrl+Alt together may still be text.
            if (!win && ctrl == alt) text = Letters(vk, k.Scan, shift, ctrl);
            work.Add(() => Typed(vk, text, ctrl, alt, win, shift));
          }
        }
      }
      return Win.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    static string Letters(int vk, int scan, bool shift, bool altGr) {
      if (vk == 0x0D || vk == 9 || vk == 0x1B || vk == 8) return "";
      var state = new byte[256];
      if (shift) state[0x10] = 0x80;
      if (altGr) { state[0x11] = 0x80; state[0x12] = 0x80; }
      if ((Win.GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
      var s = new StringBuilder(8);
      int n = Win.ToUnicodeEx(vk, scan, state, s, 8, 4, Win.GetKeyboardLayout(ThreadOf(Win.GetForegroundWindow())));
      return n > 0 && !char.IsControl(s[0]) ? s.ToString(0, Math.Min(n, s.Length)) : "";
    }
    static int ThreadOf(IntPtr hwnd) { int p; return Win.GetWindowThreadProcessId(hwnd, out p); }

    void Typed(int vk, string text, bool ctrl, bool alt, bool win, bool shift) {
      var root = Win.GetForegroundWindow();
      bool shell = IsShell(root) || Util.Now() - shellTime < 700;
      if (shell) shellTime = Util.Now(); else Opened(root);
      lock (gate) {
        var last = steps.LastOrDefault();
        if (last != null && last.Type == "text" && last.WindowClass == Win.Class(root)) {
          if (text.Length > 0) { if (!last.Secret) last.Text += text; Monitor.Exit(gate); try { Changed(); } finally { Monitor.Enter(gate); } return; }
          if (vk == 8 && !ctrl && last.Text.Length > 0) { last.Text = last.Text.Substring(0, last.Text.Length - 1); return; }
          if (vk == 8 && last.Secret) return;
        }
      }
      if (text.Length > 0) {
        ElementInfo e; bool secret = Engine.LanoraFocusedElement(out e) == 1 && e.IsPassword != 0;
        var s = new Step { Type = "text", Text = secret ? "" : text, Secret = secret, Shell = shell }; // a password is never kept, not even for a moment
        Place(s, root, new POINT());
        Add(s);
        return;
      }
      var name = Input.NameOf(vk);
      if (name == null) return;
      var key = new Step { Type = "key", Keys = (win ? "Win+" : "") + (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + name, Shell = shell || win };
      Place(key, root, new POINT());
      Add(key);
      if (win) shellTime = Util.Now();
    }

    void OnFront(IntPtr hook, int ev, IntPtr hwnd, int a, int b, int thread, int time) {
      if (on && hwnd != IntPtr.Zero) work.Add(() => Opened(Win.GetAncestor(hwnd, 2)));
    }

    // When a click on the taskbar, Start or the desktop brings up an app, what the person meant is "open that app".
    void Opened(IntPtr root) {
      if (root == front || Win.ProcessOf(root) == me || !Win.IsWindowVisible(root) || IsShell(root)) return;
      for (int i = 0; i < 30 && Win.Text(root).Length == 0; i++) Thread.Sleep(50); // a brand new window gets its title a moment later
      if (Win.Text(root).Length == 0) return;
      front = root;
      lock (gate) {
        int from = steps.Count;
        while (from > 0 && steps[from - 1].Shell) from--;
        if (from == steps.Count || Util.Now() - shellTime > 15000) return;
        steps.RemoveRange(from, steps.Count - from);
        var s = new Step { Type = "open" };
        Place(s, root, new POINT());
        s.WinX = s.WinY = 0;
        steps.Add(s);
      }
      Changed();
    }

    void FindLink() {
      var hwnd = front; var exe = Path.GetFileName(Win.Exe(Win.ProcessOf(hwnd))).ToLowerInvariant();
      if (exe != "chrome.exe" && exe != "msedge.exe" && exe != "brave.exe") return;
      var s = new StringBuilder(2000);
      if (Engine.LanoraElementValue(hwnd.ToInt64(), "Address and search bar", 50004, s, 2000) != 1 || s.Length == 0) return;
      var text = s.ToString(); Uri uri;
      if (text.IndexOf("://", StringComparison.Ordinal) < 0) text = "https://" + text;
      if (Uri.TryCreate(text, UriKind.Absolute, out uri) && (uri.Scheme == "https" || uri.Scheme == "http") && uri.Host.Contains(".")) Link = uri.AbsoluteUri;
    }
  }
}
