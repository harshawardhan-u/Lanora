// Brings everything together: commands, recording, playing, and who is connected.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace Lanora {
  // Someone who wants to be added. Both people have to say the numbers match.
  public sealed class Pairing { public string Id, Name, Kind, Number = ""; public Conn Conn; public byte[] Mine, Theirs; public bool HereYes, ThereYes; }

  public sealed class Hub : IDisposable {
    public readonly Store Store; public readonly Recorder Recorder = new Recorder(); public readonly Runner Runner = new Runner(); public readonly Share Share = new Share(); public readonly Server Server;
    public event Action Changed = delegate { };          // commands or devices changed
    public event Action<Pairing> PairChanged = delegate { }; // null when pairing ended
    public event Action<Device> Added = delegate { };
    public event Action HandsChanged = delegate { };     // a phone started or stopped moving the mouse here
    public event Action<Device, J> FromPhone = delegate { }; // news from a phone we are controlling
    public event Action<Device, byte[], bool, long> Picture = delegate { };
    readonly List<Conn> lines = new List<Conn>(); readonly object gate = new object();
    Pairing pairing; bool open;

    public Hub(string folder, IPAddress bind, int port) {
      Store = new Store(folder);
      Server = new Server(Identity.Load(folder), bind, port, () => new J("sofa").With("name", Name).With("id", Store.Id).With("port", Server.ActualPort).With("fp", Util.Hex(Server.Fingerprint)).With("adding", open));
      Server.Arrived += c => { c.Got += Got; c.Closed += Gone; };
      Runner.Changed += r => { Tell(r.ToJson()); };
      Runner.Clicked += (x, y) => { var i = Share.Info; if (i.ScreenWidth > 0) foreach (var v in Share.Viewers) v.Send(new J("tap").With("x", (x - i.ScreenX) / (double)i.ScreenWidth).With("y", (y - i.ScreenY) / (double)i.ScreenHeight)); };
    }
    public string Name { get { return Store.Settings.S("name", Environment.MachineName); } set { Store.Settings["name"] = Util.Clip(value, 40); Save(); } }
    // The owner can keep commands but switch off free control of the whole laptop.
    public bool FullControl { get { return !Store.Settings.B("noControl"); } set { Store.Settings["noControl"] = !value; if (!value) HandsOff("Free control is switched off on the laptop.", false); Save(); Tell(Welcome()); } }

    public void Start() {
      Server.Start();
      // Wakes the video chip once, without filming anything, so the first picture on the phone opens quickly.
      ThreadPool.QueueUserWorkItem(x => { CaptureInfo i; VideoCallback nothing = (u, d, n, t, k) => { }; var c = Engine.LanoraCaptureStart(-1, 1280, 30, 2000000, nothing, IntPtr.Zero, out i); if (c != IntPtr.Zero) { Engine.LanoraCaptureFeed(c, new byte[1280 * 720 * 4]); Thread.Sleep(250); Engine.LanoraCaptureStop(c); } GC.KeepAlive(nothing); });
    }
    public void Save() { Store.Save(); Changed(); }
    public void Tell(J message, Func<Conn, bool> which = null) { Conn[] now; lock (gate) now = lines.ToArray(); foreach (var c in now) if (which == null || which(c)) c.Send(message); }
    public bool Busy { get { lock (gate) if (lines.Count > 0) return true; return Runner.Busy; } } // a phone is using this laptop
    public bool Online(string id) { lock (gate) return lines.Any(c => c.Device.Id == id); }
    public bool Send(string id, J message) { bool any = false; Tell(message, c => c.Device.Id == id && (any = true)); return any; }

    List<J> CommandList() { lock (Store) return Store.Commands.Select(c => c.ForPhone()).ToList(); }
    J Welcome() { List<J> devices; lock (Store) devices = Store.Devices.Select(d => new J().With("id", d.Id).With("name", d.Name).With("kind", d.Kind).With("online", Online(d.Id))).ToList(); return new J("welcome").With("name", Name).With("id", Store.Id).With("control", FullControl).With("commands", CommandList()).With("devices", devices); }
    public void CommandsChanged() { Save(); Tell(new J("commands").With("commands", CommandList())); }

    public Command Keep(string name, string color, string icon, List<Step> steps, string link) {
      var c = new Command { Name = Util.Clip(name, 60), Color = color, Icon = icon, Steps = steps, Link = link };
      lock (Store) Store.Commands.Add(c);
      CommandsChanged();
      return c;
    }
    public void Forget(Command c) { lock (Store) Store.Commands.Remove(c); CommandsChanged(); }
    public void Forget(Device d) {
      lock (Store) Store.Devices.Remove(d);
      Conn[] now; lock (gate) now = lines.Where(c => c.Device == d).ToArray();
      foreach (var c in now) c.Finish(new J("removed"));
      foreach (var c in Share.Viewers.Where(v => v.Device == d)) c.Dispose();
      Save();
    }
    // The Stop button on the laptop: ends whatever phones are doing here, at once.
    public List<Device> Holding { get { lock (gate) return lines.Where(c => c.Hands).Select(c => c.Device).Distinct().ToList(); } }
    void HandsOff(string why, bool stop) { Conn[] now; lock (gate) now = lines.Where(c => c.Hands).ToArray(); foreach (var c in now) { c.Hands = false; c.Send(new J("off").With("why", why).With("stop", stop)); } if (now.Length > 0) { Input.ReleaseAll(); HandsChanged(); } }
    public void StopAll() { Runner.Stop(); Input.ReleaseAll(); HandsOff("Stopped on the laptop.", true); foreach (var v in Share.Viewers) v.Finish(new J("bye").With("why", "Stopped on the laptop.")); }

    // ---- Adding a phone or TV. Possible only while the "Add" window is open on the laptop.
    public void OpenPairing() { open = true; }
    public void ClosePairing() { open = false; Pairing p; lock (gate) { p = pairing; pairing = null; } if (p != null) p.Conn.Finish(new J("no").With("why", "Cancelled on the laptop.")); PairChanged(null); }
    public void SayMatch() { var p = pairing; if (p == null || p.Number == "") return; p.HereYes = true; FinishPairing(p); }

    void Pair(Conn c, J m) {
      var type = m.S("t");
      if (type == "pair") {
        string id = Util.Clip(m.S("id"), 40), name = Util.Clip(m.S("name"), 40);
        if (id.Length < 8 || name.Length == 0) { c.Dispose(); return; }
        if (!open) { c.Finish(new J("no").With("why", "closed")); return; }
        Pairing p;
        lock (gate) { if (pairing != null) { c.Finish(new J("no").With("why", "busy")); return; } p = pairing = new Pairing { Id = id, Name = name, Kind = m.S("kind") == "tv" ? "tv" : "phone", Conn = c, Mine = Util.Random(32) }; }
        c.Role = "pair";
        c.Send(new J("commit").With("c", Util.Hex(PairCode.Commit(p.Mine, Server.Fingerprint, id))));
        new Timer(x => { bool mine; lock (gate) { mine = pairing == p; if (mine) pairing = null; } if (mine) { c.Dispose(); PairChanged(null); } }).Change(120000, Timeout.Infinite);
        return;
      }
      var now = pairing;
      if (now == null || now.Conn != c) { c.Dispose(); return; }
      if (type == "nonce" && now.Theirs == null) {
        var n = Bytes(m.S("n"));
        if (n == null || n.Length != 32) { c.Dispose(); return; }
        now.Theirs = n;
        now.Number = PairCode.Number(Server.Fingerprint, now.Id, now.Mine, n);
        c.Send(new J("reveal").With("n", Util.Hex(now.Mine)));
        PairChanged(now);
      } else if (type == "match" && now.Number != "") { now.ThereYes = true; PairChanged(now); FinishPairing(now); }
    }
    static byte[] Bytes(string hex) { if (hex.Length % 2 != 0 || hex.Length > 128 || hex.Any(ch => !Uri.IsHexDigit(ch))) return null; return Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray(); }

    void FinishPairing(Pairing p) {
      lock (gate) { if (pairing != p || !p.HereYes || !p.ThereYes) return; pairing = null; }
      var token = Util.Hex(Util.Random(32));
      var d = new Device { Id = p.Id, Name = p.Name, Kind = p.Kind, TokenHash = Util.Hex(Util.Sha(Encoding.ASCII.GetBytes(token))), Added = Util.Now() };
      lock (Store) { Store.Devices.RemoveAll(x => x.Id == d.Id); Store.Devices.Add(d); }
      open = false;
      Save();
      p.Conn.Finish(new J("paired").With("token", token).With("name", Name).With("id", Store.Id));
      PairChanged(null); Added(d);
    }

    // ---- Messages
    void Gone(Conn c) {
      bool was; lock (gate) was = lines.Remove(c);
      Pairing p = null; lock (gate) if (pairing != null && pairing.Conn == c) { p = pairing; pairing = null; }
      if (p != null) PairChanged(null);
      if (c.Role == "mirror") FromPhone(c.Device, new J("mirror").With("on", false));
      if (was) { if (c.Hands || !Online(c.Device.Id)) Input.ReleaseAll(); if (c.Hands) { c.Hands = false; HandsChanged(); } Changed(); Tell(Welcome()); }
    }

    void Got(Conn c, byte type, byte[] data) {
      if (type == Conn.Video && c.Role == "mirror" && data.Length > 9) {
        long t = 0; for (int i = 0; i < 8; i++) t = t << 8 | data[1 + i];
        var video = new byte[data.Length - 9]; Buffer.BlockCopy(data, 9, video, 0, video.Length);
        Picture(c.Device, video, data[0] != 0, t);
        return;
      }
      if (type != Conn.Text) return;
      var m = J.Parse(Encoding.UTF8.GetString(data));
      if (!c.Known) { if (m.S("t") == "hello") Hello(c, m); else Pair(c, m); return; }
      Handle(c, m);
    }

    void Hello(Conn c, J m) {
      Device d; var hash = Util.Hex(Util.Sha(Encoding.ASCII.GetBytes(m.S("token"))));
      lock (Store) d = Store.Devices.FirstOrDefault(x => x.Id == m.S("id"));
      if (d == null || !Util.Same(d.TokenHash, hash)) { c.Finish(new J("no").With("why", "unknown")); return; }
      var role = m.S("role");
      c.Role = role == "view" || role == "mirror" ? role : ""; c.Limit = role == "mirror" ? 8 << 20 : 256 << 10; c.Device = d;
      if (c.Role == "view") { Share.Add(c); return; }
      if (c.Role == "mirror") { FromPhone(d, m.With("t", "mirror").With("on", true)); return; }
      Conn[] old; lock (gate) { old = lines.Where(x => x.Device == d).ToArray(); lines.Add(c); }
      foreach (var x in old) x.Dispose(); // the same phone on a new line: the old one is dead, even if it does not know yet
      Changed();
      Tell(Welcome());
      if (Runner.Busy) c.Send(Runner.Current.ToJson());
    }

    void Handle(Conn c, J m) {
      var i = Share.Info;
      switch (m.S("t")) {
        case "run": Play(m.S("id"), m.S("on"), c); break;
        case "stop": Runner.Stop(); break;
        case "answer": Runner.Answer(m.S("q"), m); break;
        case "sound": Share.Listen(c, m.B("on")); break;
        case "ping": c.Send(new J("pong")); break; // so the phone notices at once when the line is dead
        case "again": if (m.S("why").Length > 0) Note(c.Device.Name + " could not show the picture: " + m.S("why")); c.StartOver(true); Share.Refresh(); break;
        case "seen": c.Shown(m.L("p")); if (c.NeedsKey) Share.Refresh(); break;
        case "show": { // put the live screen on a TV, or take it off again
          if (!Send(m.S("on"), new J("show").With("off", m.B("off")))) c.Send(new J("oops").With("why", "That TV is not connected. Open Lanora on it first."));
          break; }
        case "open": { // let the TV open a page or film in its own app
          Uri uri;
          if (!Uri.TryCreate(m.S("url"), UriKind.Absolute, out uri) || uri.Scheme != "https") break;
          if (!Send(m.S("on"), new J("open").With("url", uri.AbsoluteUri))) c.Send(new J("oops").With("why", "That TV is not connected. Open Lanora on it first."));
          break; }
        case "edit": {
          Command cmd; lock (Store) cmd = Store.Commands.FirstOrDefault(x => x.Id == m.S("id"));
          if (cmd == null) break;
          if (m.S("name").Trim().Length > 0) cmd.Name = Util.Clip(m.S("name"), 60);
          if (m.S("color").Length > 0) cmd.Color = Util.Clip(m.S("color"), 12);
          if (m.S("icon").Length > 0) cmd.Icon = Util.Clip(m.S("icon"), 12);
          CommandsChanged();
          break; }
        case "delete": { Command cmd; lock (Store) cmd = Store.Commands.FirstOrDefault(x => x.Id == m.S("id")); if (cmd != null) Forget(cmd); break; }
        case "order": { var ids = m.Strings("ids"); lock (Store) { var sorted = Store.Commands.OrderBy(x => { int at = ids.IndexOf(x.Id); return at < 0 ? int.MaxValue : at; }).ToList(); Store.Commands.Clear(); Store.Commands.AddRange(sorted); } CommandsChanged(); break; }
        case "hands": { // the mouse pad was opened or closed on a phone
          bool on = m.B("on") && c.Role == "" && FullControl;
          if (m.B("on") && !FullControl) { c.Send(new J("off").With("why", "Free control is switched off on the laptop.")); break; }
          if (on == c.Hands) break;
          c.Hands = on; if (!on) Input.ReleaseAll(); HandsChanged();
          break; }
        case "m": case "text": case "key":
          // Hands on: only when allowed, only from a phone that says so or is watching (the pill on the laptop shows it), and never against a running command.
          if (!c.Hands && (i.ScreenWidth <= 0 || !Share.Viewers.Any(v => v.Device == c.Device))) break;
          if (!FullControl && !(Runner.Current != null && Runner.Current.State == "asking")) { c.Send(new J("oops").With("why", "Free control is switched off on the laptop.")); break; }
          if (Runner.Current != null && Runner.Current.State == "running") break;
          Hands(c, m, i, Share.On && i.ScreenWidth > 0);
          break;
        case "phone": FromPhone(c.Device, m); break; // what the phone we are controlling says about itself
      }
    }

    // Tells the phone why nothing happens, but not again and again.
    long explained;
    void Explain(Conn c, IntPtr window) {
      if (Util.Now() - explained < 5000) return; explained = Util.Now();
      if (!Win.Unlocked()) { c.Send(new J("note").With("why", "The laptop is locked or asks for a permission. Please answer on the laptop itself.")); return; }
      var name = Util.Clip(Win.Text(window), 40); c.Send(new J("note").With("why", (name.Length > 0 ? "“" + name + "”" : "This window") + " runs as administrator. Windows lets nobody click or type in it from a phone."));
    }

    void Hands(Conn c, J m, CaptureInfo i, bool filming) {
      // A window that runs as administrator, such as Task Manager, holds the mouse while it is in front. The mouse pad and the keys that leave a window get past it.
      var front = Share.Stage != null ? IntPtr.Zero : Win.GetForegroundWindow(); bool guarded = Win.Guarded(front); var what = m.S("v");
      bool leaves = m.S("t") == "m" || m.S("t") == "key" && (what.StartsWith("Win") || what == "Alt+Tab" || what.StartsWith("Volume") || what == "Play" || what == "Next" || what == "Previous");
      if (guarded && (!leaves || !Win.StepAside())) { Explain(c, front); if (!leaves) return; }
      if (m.S("t") == "text") { Input.Type(Clip(what, 4000), 0); return; }
      if (m.S("t") == "key") { Input.Press(what); return; }
      var within = filming ? new RECT { Left = i.ScreenX, Top = i.ScreenY, Right = i.ScreenX + i.ScreenWidth, Bottom = i.ScreenY + i.ScreenHeight } : Input.Everywhere();
      // From the mouse pad: how far to go, as a part of one screen.
      if (m.ContainsKey("dx") && m.S("a") != "wheel") { if (!Input.MoveBy(Math.Max(-1, Math.Min(1, m.N("dx"))) * (filming ? i.ScreenWidth : Win.GetSystemMetrics(0)), Math.Max(-1, Math.Min(1, m.N("dy"))) * (filming ? i.ScreenHeight : Win.GetSystemMetrics(1)), within) && Share.Stage == null && !Win.Unlocked()) Explain(c, front); }
      else if (m.ContainsKey("x") && filming) Input.MoveTo(i.ScreenX + Math.Max(0, Math.Min(1, m.N("x"))) * (i.ScreenWidth - 1), i.ScreenY + Math.Max(0, Math.Min(1, m.N("y"))) * (i.ScreenHeight - 1));
      var b = m.S("b"); if (b != "right" && b != "middle") b = "left";
      if (Share.Stage == null && (m.S("a") == "down" || m.S("a") == "click" || m.S("a") == "dbl" || m.S("a") == "right" || m.S("a") == "wheel")) { POINT p; Win.GetCursorPos(out p); var under = Win.RootAt(p.X, p.Y); if (Win.Guarded(under)) { Explain(c, under); return; } }
      switch (m.S("a")) {
        case "down": if (b == "left" && m.ContainsKey("way")) Input.Grab(m.S("way"), within); else Input.Button(b, true); break; // with a "way": from the pad, to drag
        case "up": Input.Button(b, false); break;
        case "click": Input.Click(b); break;
        case "dbl": Input.Double(); break;
        case "right": Input.Click("right"); break;
        case "wheel": { int dy = Math.Max(-2400, Math.Min(2400, m.I("dy"))), dx = Math.Max(-2400, Math.Min(2400, m.I("dx"))); if (dy != 0) Input.Wheel(dy); if (dx != 0) Input.WheelSideways(dx); break; }
      }
    }
    // What went wrong on a phone, for whoever has to find out why. A phone may not fill the disk with it.
    int notes;
    void Note(string what) { if (Interlocked.Increment(ref notes) > 20) return; try { File.AppendAllText(Path.Combine(Store.Folder, "problems.log"), DateTime.Now + "\r\n" + Util.Clip(new string(what.Where(x => !char.IsControl(x)).ToArray()), 300) + "\r\n\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    static string Clip(string s, int max) { return s.Length > max ? s.Substring(0, max) : s; }

    public string Play(string id, string on, Conn from) {
      Command cmd; lock (Store) cmd = Store.Commands.FirstOrDefault(x => x.Id == id);
      var viewer = !string.IsNullOrEmpty(on) ? on : from != null ? from.Device.Id : null;
      Func<bool> seen = viewer == null ? (Func<bool>)null : () => Share.Viewers.Any(v => v.Device.Id == viewer && v.Seen > 0);
      string why = cmd == null ? "That command is gone." : !string.IsNullOrEmpty(on) && !Online(on) ? "That TV is not connected. Open Lanora on it first." : Recorder.On ? "The laptop is recording right now." : Runner.Start(cmd, seen) == null ? "The laptop is still busy with another command." : "";
      if (why.Length > 0) { if (from != null) from.Send(new J("oops").With("why", why)); return why; }
      if (!string.IsNullOrEmpty(on)) Send(on, new J("show"));
      return "";
    }
    public void Dispose() { Runner.Stop(); if (Recorder.On) Recorder.Stop(); Server.Dispose(); Share.Dispose(); }
  }
}
