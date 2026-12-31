// Plays a command back: the same apps, the same clicks, in front of whoever is watching.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Lanora {
  public sealed class Run {
    public string Id = Util.NewId(6), CommandId = "", Name = "", State = "running", Doing = "", Why = "", Question = ""; // running, asking, done, failed, stopped
    public string Ask = ""; // stuck, confirm, password
    public int Step, Total;
    public J ToJson() { return new J("run").With("id", Id).With("command", CommandId).With("name", Name).With("state", State).With("doing", Doing).With("why", Why).With("ask", Ask).With("q", Question).With("step", Step).With("total", Total); }
  }

  public sealed class Runner {
    public event Action<Run> Changed = delegate { };
    public event Action<int, int> Clicked = delegate { }; // so the phone can show a ripple there
    public Action<int, int> MakeRoom = delegate { }; // lets our own little window step aside when it is in the way
    public Run Current { get; private set; }
    public int FindTime = 9000;
    readonly object gate = new object();
    volatile bool stop;
    readonly AutoResetEvent answered = new AutoResetEvent(false);
    J answer;
    readonly Dictionary<string, IntPtr> opened = new Dictionary<string, IntPtr>();

    sealed class Stopped : Exception { }
    sealed class Problem : Exception { public Problem(string why) : base(why) { } }

    public bool Busy { get { var r = Current; return r != null && (r.State == "running" || r.State == "asking"); } }

    // "seen" says whether the picture has reached the phone. The first step waits for it, so nothing is missed.
    public Run Start(Command command, Func<bool> seen = null) {
      lock (gate) {
        if (Busy) return null;
        stop = false; answer = null; opened.Clear();
        var run = Current = new Run { CommandId = command.Id, Name = command.Name, Total = command.Steps.Count };
        var steps = command.Steps.Select(s => Step.From(s.ToJson())).ToList();
        new Thread(() => Work(run, steps, seen)) { IsBackground = true, Name = "Lanora runner" }.Start();
        return run;
      }
    }
    public void Stop() { stop = true; answered.Set(); }
    public void Answer(string question, J reply) { var r = Current; if (r != null && r.State == "asking" && r.Question == question) { answer = reply; answered.Set(); } }

    void Work(Run run, List<Step> steps, Func<bool> seen) {
      Win.SetThreadExecutionState(unchecked((int)0x80000003)); // keep the laptop and its screen awake meanwhile
      try {
        if (!Win.Unlocked()) throw new Problem("Your laptop is locked. Unlock it once, and I can do the rest.");
        if (seen != null) { run.Doing = "Getting ready"; Changed(run); var wait = Stopwatch.StartNew(); while (!seen() && wait.ElapsedMilliseconds < 5000) Pause(30); Pause(350); }
        for (int i = 0; i < steps.Count; i++) {
          run.Step = i + 1; run.Doing = steps[i].Say(); Changed(run);
          Try(run, steps[i]);
        }
        run.State = "done"; run.Doing = "";
      } catch (Stopped) { run.State = "stopped"; } catch (Problem p) { run.State = "failed"; run.Why = p.Message; } catch (Exception e) { run.State = "failed"; run.Why = "Something unexpected happened on the laptop."; Trace.WriteLine(e); }
      Win.SetThreadExecutionState(unchecked((int)0x80000000));
      Changed(run);
    }

    void Try(Run run, Step step) {
      while (true) {
        try { Act(run, step); return; } catch (Problem p) {
          if (!Win.Unlocked()) throw;
          // It asks instead of guessing. The person can do this one step on the live screen and carry on.
          var reply = Wait(run, "stuck", p.Message);
          if (reply.S("choice") == "again") continue;
          return;
        }
      }
    }

    J Wait(Run run, string kind, string why) {
      run.State = "asking"; run.Ask = kind; run.Why = why; run.Question = Util.NewId(4); answer = null;
      answered.Reset(); if (stop) throw new Stopped(); // a Stop pressed earlier, while nothing ran, must not answer this question
      Changed(run);
      bool got = answered.WaitOne(10 * 60000);
      if (stop) throw new Stopped();
      run.State = "running"; run.Ask = run.Why = run.Question = "";
      if (!got || answer == null) throw new Problem("Nobody answered, so I stopped here.");
      Changed(run);
      return answer;
    }

    void Check() { if (stop) throw new Stopped(); }
    void Pause(int ms) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { Check(); Thread.Sleep(Math.Min(20, ms)); } }

    void Act(Run run, Step s) {
      Check();
      if (Share.Stage == null) Win.StepAside(); // Task Manager and the like would swallow our clicks
      if (s.Type == "open") { Open(s); return; }
      if (s.Type == "key") { Pause(150); if (!s.Keys.StartsWith("Win")) Ready(s); Input.Press(s.Keys); Pause(350); return; }
      if (s.Type == "text") {
        var text = s.Text;
        if (s.Secret) text = Wait(run, "password", s.App.Length > 0 ? s.App + " is asking for a password." : "A password is needed.").S("text");
        Pause(120); Ready(s); Input.Type(text); Pause(200);
        return;
      }

      ElementInfo at;
      var window = Find(s, out at);
      Front(window);
      int x, y;
      Aim(s, window, ref at, out x, out y);
      MakeRoom(x, y);
      if (!Clear(s, window, x, y) && !(Uncover(s, window, ref at, ref x, ref y))) throw new Problem("Another window is covering " + (s.Name.Length > 0 ? "“" + Util.Clip(s.Name, 48) + "”" : s.App) + ".");
      if (s.Confirm && Wait(run, "confirm", s.Say() + "?").S("choice") != "yes") throw new Stopped();
      Input.Glide(x, y, () => stop);
      Check();
      if (!Clear(s, window, x, y)) throw new Problem("Something moved in front of " + (s.App.Length > 0 ? s.App : "the app") + ", so I did not click."); // looked at again at the last moment
      if (s.Type != "scroll") Clicked(x, y);
      if (s.Type == "click") Input.Click();
      if (s.Type == "double") Input.Double();
      if (s.Type == "right") Input.Click("right");
      if (s.Type == "scroll") for (int left = Math.Abs(s.Amount); left > 0; left -= 120) { Check(); Input.Wheel(Math.Sign(s.Amount) * Math.Min(120, left)); Thread.Sleep(28); }
      if (s.Type == "drag") {
        var r = Win.Frame(window);
        Input.Button("left", true); Thread.Sleep(90);
        Input.Glide(r.Left + (int)(s.ToX * r.Width), r.Top + (int)(s.ToY * r.Height), () => stop);
        Thread.Sleep(90); Input.Button("left", false);
      }
      Pause(420);
    }

    static void Aim(Step s, IntPtr window, ref ElementInfo at, out int x, out int y) {
      if (at.Right > at.Left) { // the window may have moved when it came to the front
        ElementInfo again; var w = Want(s);
        if (Engine.LanoraFindElement(window.ToInt64(), ref w, s.WinX, s.WinY, out again) == 1) at = again;
      }
      if (at.Right > at.Left) {
        // Named things are clicked in the middle. In big areas, such as a drawing, the exact spot matters.
        bool big = at.Right - at.Left > 500 && at.Bottom - at.Top > 200;
        x = big ? at.Left + (int)(s.InX * (at.Right - at.Left)) : at.CenterX; y = big ? at.Top + (int)(s.InY * (at.Bottom - at.Top)) : at.CenterY;
        if (!big && at.Right - at.Left > 300) x = at.Left + (int)(Math.Min(s.InX, .5) * (at.Right - at.Left)); // long rows: stay near where the person clicked
      } else {
        var r = Win.Frame(window); x = r.Left + (int)(s.WinX * r.Width); y = r.Top + (int)(s.WinY * r.Height);
      }
    }

    // Never click blindly: is the right app really under the pointer?
    static bool Clear(Step s, IntPtr window, int x, int y) {
      var root = Win.RootAt(x, y);
      if (Win.Belongs(root, window)) return true;
      ElementInfo e; // lists and menus sometimes live in a window of their own
      return s.Name.Length > 0 && SameApp(root, s) && Engine.LanoraElementAt(x, y, out e) == 1 && e.Name == s.Name && e.Kind == s.Kind;
    }

    // Something that always stays on top, like a small video window, is in the way. Slide the app out from under it.
    static bool Uncover(Step s, IntPtr window, ref ElementInfo at, ref int x, ref int y) {
      var old = new RECT(); Win.GetWindowRect(window, out old);
      var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(x, y)).WorkingArea; var cover = Win.Frame(Win.RootAt(x, y));
      if (cover.Width <= 0) return false;
      bool maximised = Win.IsZoomed(window);
      if (maximised) { Win.ShowWindow(window, 9); Thread.Sleep(350); Win.GetWindowRect(window, out old); }
      var spots = new[] { new[] { cover.Right, screen.Top, screen.Right - cover.Right, screen.Height }, new[] { screen.Left, screen.Top, cover.Left - screen.Left, screen.Height }, new[] { screen.Left, cover.Bottom, screen.Width, screen.Bottom - cover.Bottom }, new[] { screen.Left, screen.Top, screen.Width, cover.Top - screen.Top } };
      foreach (var spot in spots.OrderByDescending(p => Math.Min(p[2], 900) * (long)Math.Min(p[3], 700))) {
        if (spot[2] < 420 || spot[3] < 320) continue;
        Win.SetWindowPos(window, IntPtr.Zero, spot[0], spot[1], Math.Min(old.Width, spot[2]), Math.Min(old.Height, spot[3]), 0x0014);
        Thread.Sleep(400);
        Aim(s, window, ref at, out x, out y);
        if (Clear(s, window, x, y)) return true;
      }
      Win.SetWindowPos(window, IntPtr.Zero, old.Left, old.Top, old.Width, old.Height, 0x0014);
      if (maximised) Win.ShowWindow(window, 3);
      return false;
    }

    // Never type blindly: waits for the app the person typed into, and brings it forward if needed.
    void Ready(Step s) {
      if (s.Exe.Length == 0) return;
      var clock = Stopwatch.StartNew(); bool tried = false;
      while (true) {
        Check();
        var front = Win.GetForegroundWindow();
        if (SameApp(front, s) && (Path.GetFileName(s.Exe).ToLowerInvariant() != "explorer.exe" || Win.Class(front) == s.WindowClass)) return;
        if (!tried && clock.ElapsedMilliseconds > 900) { tried = true; var h = Windows(w => SameApp(w, s) && Win.Class(w) == s.WindowClass).FirstOrDefault(); if (h != IntPtr.Zero) Front(h); }
        if (clock.ElapsedMilliseconds > 5000) throw new Problem((s.App.Length > 0 ? s.App : "The right app") + " is not in front, so I did not type.");
        Thread.Sleep(50);
      }
    }

    static ElementInfo Want(Step s) { return new ElementInfo { Name = s.Name, AutomationId = s.AutomationId, ClassName = s.ClassName, ParentName = s.ParentName, Kind = s.Kind }; }

    static List<IntPtr> Windows(Func<IntPtr, bool> want) {
      var list = new List<IntPtr>();
      Win.EnumWindows((h, l) => { if (Win.IsWindowVisible(h) && !Win.Cloaked(h) && want(h)) list.Add(h); return true; }, IntPtr.Zero);
      return list; // front to back
    }
    static bool SameApp(IntPtr h, Step s) { return string.Equals(Win.Exe(Win.AppProcess(h)), s.Exe, StringComparison.OrdinalIgnoreCase); }

    // Looks for the thing to click, giving slow apps time to show it.
    IntPtr Find(Step s, out ElementInfo at) {
      var clock = Stopwatch.StartNew(); IntPtr seen = IntPtr.Zero;
      while (clock.ElapsedMilliseconds < FindTime) {
        Check();
        IntPtr mine; opened.TryGetValue(s.Exe.ToLowerInvariant(), out mine);
        var front = Win.GetForegroundWindow();
        var windows = Windows(h => SameApp(h, s)).OrderByDescending(h => (h == mine ? 4 : 0) + (h == front ? 2 : 0) + (Win.Class(h) == s.WindowClass ? 8 : 0)).ToList();
        foreach (var h in windows) {
          if (Win.IsIconic(h)) continue;
          if (seen == IntPtr.Zero && Win.Class(h) == s.WindowClass) seen = h;
          if (s.Type == "scroll" || s.Name.Length == 0 && s.AutomationId.Length == 0) { if (Win.Class(h) != s.WindowClass) continue; at = new ElementInfo(); return h; }
          var want = Want(s);
          if (Engine.LanoraFindElement(h.ToInt64(), ref want, s.WinX, s.WinY, out at) == 1) return h;
        }
        Thread.Sleep(160);
      }
      at = new ElementInfo();
      if (seen == IntPtr.Zero) throw new Problem((s.App.Length > 0 ? s.App : "The app") + " is not open.");
      throw new Problem("I could not find “" + Util.Clip(s.Name, 48) + "” in " + (s.App.Length > 0 ? s.App : "the app") + ".");
    }

    static void Front(IntPtr h) {
      if (Win.IsIconic(h)) Win.ShowWindow(h, 9);
      if (Win.GetForegroundWindow() == h) return;
      for (int i = 0; i < 3 && Win.GetForegroundWindow() != h; i++) {
        Win.SetForegroundWindow(h);
        Thread.Sleep(60);
        if (Win.GetForegroundWindow() != h) { Input.Press("Alt"); Win.SetForegroundWindow(h); Thread.Sleep(80); } // Windows only allows this right after a key press
      }
    }

    void Open(Step s) {
      var before = new HashSet<IntPtr>(Windows(h => true));
      var key = s.Exe.ToLowerInvariant();
      try {
        if (s.StoreId.Length > 0) Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + s.StoreId) { UseShellExecute = false });
        else if (File.Exists(s.Exe)) Process.Start(new ProcessStartInfo(s.Exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(s.Exe) });
        else throw new Problem(s.App + " is no longer on this laptop.");
      } catch (System.ComponentModel.Win32Exception) { throw new Problem("Windows would not open " + s.App + "."); }
      var clock = Stopwatch.StartNew(); IntPtr hwnd = IntPtr.Zero;
      while (clock.ElapsedMilliseconds < 15000) {
        Check(); Thread.Sleep(60);
        // Usually a new window. Some apps only bring their old one forward.
        hwnd = Windows(h => !before.Contains(h) && SameApp(h, s) && Win.Text(h).Length > 0 && Win.Frame(h).Width > 120).FirstOrDefault();
        if (hwnd == IntPtr.Zero && clock.ElapsedMilliseconds > 1800) { var f = Win.GetForegroundWindow(); if (SameApp(f, s)) hwnd = f; }
        if (hwnd == IntPtr.Zero && clock.ElapsedMilliseconds > 4000) hwnd = Windows(h => SameApp(h, s) && Win.Class(h) == s.WindowClass).FirstOrDefault();
        if (hwnd != IntPtr.Zero) break;
      }
      if (hwnd == IntPtr.Zero) throw new Problem(s.App + " did not open.");
      opened[key] = hwnd;
      Front(hwnd);
      Pause(500);
    }
    public IntPtr Opened(string exe) { IntPtr h; return opened.TryGetValue((exe ?? "").ToLowerInvariant(), out h) ? h : IntPtr.Zero; }
  }
}
