// The way in. Windows lets phones reach a program only after somebody said yes for exactly this program and this kind of Wi-Fi.
// People close that question, or answer it for the wrong kind, and then nothing works and nothing says why.
// So Lanora looks for itself, says what it needs, and repairs it with one press.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

namespace Lanora {
  public enum Way { Open, Closed, Shut } // Closed: nobody said yes yet, or somebody said no. Shut: Windows is set to keep everything out

  public static class Door {
    static readonly string Me = Assembly.GetExecutingAssembly().Location;
    static dynamic Make(string id) { return Activator.CreateInstance(Type.GetTypeFromProgID(id, true)); }
    static bool Ours(dynamic rule, string exe) { string app = rule.ApplicationName; return !string.IsNullOrEmpty(app) && (int)rule.Direction == 1 && string.Equals(Environment.ExpandEnvironmentVariables(app), exe, StringComparison.OrdinalIgnoreCase); }

    // Only reads, so it needs no permission. It asks about the kind of Wi-Fi the laptop is on right now.
    public static Way Look(string exe = null) {
      try {
        exe = exe ?? Me; dynamic wall = Make("HNetCfg.FwPolicy2"); int now = wall.CurrentProfileTypes, guarded = 0, tcp = 0, udp = 0, no = 0;
        foreach (int kind in new[] { 1, 2, 4 }) if ((now & kind) != 0 && (bool)wall.FirewallEnabled[kind]) { guarded |= kind; if ((bool)wall.BlockAllInboundTraffic[kind]) return Way.Shut; }
        if (guarded == 0) return Way.Open; // no Windows firewall here, or another program does its job
        foreach (dynamic r in (IEnumerable)wall.Rules) {
          if (!Ours(r, exe) || !(bool)r.Enabled) continue;
          int kinds = r.Profiles, what = r.Protocol; if ((int)r.Action == 0) { no |= kinds; continue; } // a "no" is stronger than any "yes"
          if (what == 6 || what == 256) tcp |= kinds; if (what == 17 || what == 256) udp |= kinds;
        }
        return (guarded & no) == 0 && (guarded & ~tcp) == 0 && (guarded & ~udp) == 0 ? Way.Open : Way.Closed;
      } catch (Exception e) { Trace.WriteLine(e); return Way.Open; } // cannot tell: do not worry anybody
    }

    public static bool Known() { try { foreach (dynamic r in (IEnumerable)Make("HNetCfg.FwPolicy2").Rules) if (Ours(r, Me)) return true; } catch (Exception e) { Trace.WriteLine(e); } return false; }

    // Starts this program once more, as administrator, only to say yes. Windows shows its own question for that.
    public static bool Ask(string what = "--let-phones-in") {
      try { using (var p = Process.Start(new ProcessStartInfo(Me, what) { Verb = "runas", UseShellExecute = true })) { p.WaitForExit(); return p.ExitCode == 0; } } catch (System.ComponentModel.Win32Exception) { return false; } // they pressed No
    }

    // ---- From here on as administrator
    public static int Open() {
      try { dynamic wall = Make("HNetCfg.FwPolicy2"); Clear(wall); foreach (var r in Rules(Me)) wall.Rules.Add(r); return 0; } catch (Exception e) { Trace.WriteLine(e); return 2; }
    }
    public static int Close() { try { Clear(Make("HNetCfg.FwPolicy2")); return 0; } catch (Exception e) { Trace.WriteLine(e); return 2; } }
    // As little as possible: three doors, this program only, and only for devices on the same network. At home that may also be a second Wi-Fi box.
    public static List<dynamic> Rules(string exe) {
      var all = new List<dynamic>();
      foreach (bool home in new[] { true, false }) foreach (bool tcp in new[] { true, false }) {
        dynamic r = Make("HNetCfg.FWRule");
        r.Name = "Lanora (" + (home ? "home" : "public") + (tcp ? ")" : ", finding)"); r.Description = "Lets phones and TVs on the same Wi-Fi reach Lanora on this laptop.";
        r.ApplicationName = exe; r.Protocol = tcp ? 6 : 17; r.LocalPorts = tcp ? Server.Port + "," + (Server.Port + 2) : Server.FindPort.ToString();
        r.RemoteAddresses = home ? "LocalSubnet,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16" : "LocalSubnet"; r.Direction = 1; r.Action = 1; r.Profiles = home ? 3 : 4; r.Enabled = true; all.Add(r);
      }
      return all;
    }
    // Rules can only be removed by name, and another program may use the same name. So ours get a name of their own first.
    static void Clear(dynamic wall) {
      var old = new List<dynamic>(); foreach (dynamic r in (IEnumerable)wall.Rules) if (Ours(r, Me)) old.Add(r);
      foreach (var r in old) { var name = "Lanora " + Guid.NewGuid().ToString("N"); r.Name = name; wall.Rules.Remove(name); }
    }
  }
}
