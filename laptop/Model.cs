using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Lanora {
  public static class Util {
    public static byte[] Random(int bytes) { var b = new byte[bytes]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
    public static string NewId(int bytes = 9) { return Convert.ToBase64String(Random(bytes)).Replace('+', '-').Replace('/', '_').TrimEnd('='); }
    public static string Hex(byte[] b) { return string.Concat(b.Select(x => x.ToString("x2"))); }
    public static byte[] Sha(params byte[][] parts) { using (var s = SHA256.Create()) { foreach (var p in parts) s.TransformBlock(p, 0, p.Length, null, 0); s.TransformFinalBlock(new byte[0], 0, 0); return s.Hash; } }
    public static string Clip(string s, int max) { s = Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length > max ? s.Substring(0, max - 1).TrimEnd() + "…" : s; }
    public static bool Same(string a, string b) { if (a == null || b == null || a.Length != b.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }
    public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
  }

  // One thing a person did, such as "click Downloads in File Explorer".
  public sealed class Step {
    public string Id = Util.NewId(6), Type = ""; // open, click, double, right, drag, text, key, scroll
    public string App = "", Exe = "", StoreId = "", WindowClass = "", WindowTitle = "";
    public string Name = "", AutomationId = "", ClassName = "", ParentName = "";
    public int Kind;
    public double InX = .5, InY = .5, WinX, WinY, ToX, ToY; // place inside the element, inside the window, and where a drag ends
    public string Text = "", Keys = "";
    public int Amount;
    public bool Secret, Confirm;
    public bool Shell; // only while recording: a click on the taskbar, Start or the desktop

    static readonly Regex Careful = new Regex(@"\b(send|pay|buy|order|purchase|delete|remove|erase|uninstall|format|post|publish|submit|transfer|shut ?down|restart)\b", RegexOptions.IgnoreCase);
    public void Judge() { Confirm = (Type == "click" || Type == "double") && Careful.IsMatch(Name); }

    string Thing(string or) { return Name.Length > 0 ? "“" + Util.Clip(Regex.Replace(Name, @" \((un)?pinned\)$", ""), 44) + "”" : or; }
    public string Say() {
      switch (Type) {
        case "open": return "Open " + (App.Length > 0 ? App : "an app");
        case "click": return "Click " + Thing("here");
        case "double": return "Open " + Thing("this");
        case "right": return "Right-click " + Thing("here");
        case "drag": return "Drag " + Thing("this");
        case "text": return Secret ? "Ask you for the password" : "Type “" + Util.Clip(Text, 40) + "”";
        case "key": return "Press " + Keys;
        case "scroll": return Amount > 0 ? "Scroll up" : "Scroll down";
      }
      return "Do a step";
    }

    public J ToJson() {
      var j = new J().With("id", Id).With("type", Type);
      Action<string, string> s = (k, v) => { if (!string.IsNullOrEmpty(v)) j[k] = v; };
      s("app", App); s("exe", Exe); s("store", StoreId); s("wclass", WindowClass); s("wtitle", WindowTitle);
      s("name", Name); s("aid", AutomationId); s("cls", ClassName); s("parent", ParentName); s("text", Secret ? "" : Text); s("keys", Keys);
      if (Type != "open" && Type != "text" && Type != "key") { j["kind"] = Kind; j["ix"] = Math.Round(InX, 4); j["iy"] = Math.Round(InY, 4); j["wx"] = Math.Round(WinX, 4); j["wy"] = Math.Round(WinY, 4); }
      if (Type == "drag") { j["tx"] = Math.Round(ToX, 4); j["ty"] = Math.Round(ToY, 4); }
      if (Amount != 0) j["amount"] = Amount;
      if (Secret) j["secret"] = true;
      if (Confirm) j["confirm"] = true;
      return j;
    }
    public static Step From(J j) {
      return new Step { Id = j.S("id", Util.NewId(6)), Type = j.S("type"), App = j.S("app"), Exe = j.S("exe"), StoreId = j.S("store"), WindowClass = j.S("wclass"), WindowTitle = j.S("wtitle"),
        Name = j.S("name"), AutomationId = j.S("aid"), ClassName = j.S("cls"), ParentName = j.S("parent"), Text = j.S("text"), Keys = j.S("keys"), Kind = j.I("kind"), InX = j.N("ix", .5), InY = j.N("iy", .5),
        WinX = j.N("wx"), WinY = j.N("wy"), ToX = j.N("tx"), ToY = j.N("ty"), Amount = j.I("amount"), Secret = j.B("secret"), Confirm = j.B("confirm") };
    }
  }

  public sealed class Command {
    public string Id = Util.NewId(), Name = "", Color = "teal", Icon = "spark", Link = "";
    public List<Step> Steps = new List<Step>();
    public J ToJson() { return new J().With("id", Id).With("name", Name).With("color", Color).With("icon", Icon).With("link", Link).With("steps", Steps.Select(s => s.ToJson()).ToList()); }
    // What a phone gets to see: the plain words, not the inner details.
    public J ForPhone() { return new J().With("id", Id).With("name", Name).With("color", Color).With("icon", Icon).With("link", Link).With("steps", Steps.Select(s => s.Say()).ToList()); }
    public static Command From(J j) { return new Command { Id = j.S("id", Util.NewId()), Name = j.S("name"), Color = j.S("color", "teal"), Icon = j.S("icon", "spark"), Link = j.S("link"), Steps = j.A("steps").Select(Step.From).ToList() }; }

    static readonly string[,] Guesses = { { "download", "download" }, { "file|folder|document|explorer", "folder" }, { "photo|picture|image|gallery", "image" }, { "hotstar|movie|film|netflix|video|cinema|prime", "film" }, { "music|song|spotify", "music" },
      { "mail|gmail|outlook", "mail" }, { "print", "print" }, { "chrome|web|site|browser|google", "globe" }, { "code|studio|terminal", "code" }, { "game|steam", "game" }, { "note|write|word", "note" } };
    public static string GuessIcon(string text) {
      for (int i = 0; i < Guesses.GetLength(0); i++) if (Regex.IsMatch(text, Guesses[i, 0], RegexOptions.IgnoreCase)) return Guesses[i, 1];
      return "spark";
    }
  }

  public sealed class Device {
    public string Id = "", Name = "", Kind = "phone", TokenHash = "";
    public long Added;
    public J ToJson() { return new J().With("id", Id).With("name", Name).With("kind", Kind).With("token", TokenHash).With("added", Added); }
    public static Device From(J j) { return new Device { Id = j.S("id"), Name = j.S("name"), Kind = j.S("kind", "phone"), TokenHash = j.S("token"), Added = j.L("added") }; }
  }

  // Everything Lanora remembers, in one small file on this laptop.
  public sealed class Store {
    public readonly string Folder;
    public readonly List<Command> Commands = new List<Command>();
    public readonly List<Device> Devices = new List<Device>();
    public J Settings = new J();
    public string Id;
    readonly object gate = new object();
    string File_ { get { var old = Path.Combine(Folder, "sofa.json"); return File.Exists(old) ? old : Path.Combine(Folder, "lanora.json"); } } // Sofa was the name up to version 0.6

    public Store(string folder) {
      Folder = folder;
      Directory.CreateDirectory(folder);
      if (File.Exists(File_)) {
        var j = J.Parse(File.ReadAllText(File_));
        if (j.Count == 0) File.Copy(File_, File_ + ".damaged-" + Util.Now(), true); // keep it, never silently overwrite
        Id = j.S("id"); Settings = j.O("settings");
        Commands.AddRange(j.A("commands").Select(Command.From)); Devices.AddRange(j.A("devices").Select(Device.From));
      }
      if (string.IsNullOrEmpty(Id)) { Id = Util.NewId(); Save(); }
    }
    public void Save() {
      lock (gate) {
        var j = new J().With("id", Id).With("settings", Settings).With("commands", Commands.Select(c => c.ToJson()).ToList()).With("devices", Devices.Select(d => d.ToJson()).ToList());
        var temp = File_ + ".tmp";
        File.WriteAllText(temp, j.ToString());
        if (File.Exists(File_)) File.Replace(temp, File_, null); else File.Move(temp, File_);
      }
    }
  }

  public static class Apps {
    // A name people recognise, such as "File Explorer" and not "explorer.exe".
    public static string Friendly(string exe, string title) {
      var file = Path.GetFileName(exe ?? "").ToLowerInvariant();
      if (file == "explorer.exe") return "File Explorer";
      if (file == "applicationframehost.exe" || exe.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0 || exe.IndexOf(@"\SystemApps\", StringComparison.OrdinalIgnoreCase) >= 0) {
        var last = (title ?? "").Split(new[] { " - ", " – " }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (!string.IsNullOrWhiteSpace(last)) return Util.Clip(last, 40);
      }
      try { var d = FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return Util.Clip(d, 40); } catch (Exception) { }
      return Path.GetFileNameWithoutExtension(exe ?? "");
    }
  }
}
