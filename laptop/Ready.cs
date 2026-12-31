// Being there when the phone calls: staying awake, and starting together with Windows.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Lanora {
  // A sleeping laptop cannot hear a phone. This asks Windows to stay awake, the same way a film player does, and changes no settings of Windows.
  public sealed class Awake : IDisposable {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct REASON { public int Version, Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Why; public IntPtr A, B, C; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr PowerCreateRequest(ref REASON why);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerSetRequest(IntPtr request, int what);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerClearRequest(IntPtr request, int what);
    readonly Hub hub; readonly IntPtr request; readonly object gate = new object(); bool lit, up, over;
    public event Action Changed = delegate { };

    public Awake(Hub hub) {
      this.hub = hub; var why = new REASON { Flags = 1, Why = "Lanora stays ready for your phone" }; request = PowerCreateRequest(ref why);
      hub.Changed += Look; SystemEvents.PowerModeChanged += Power; Look();
    }
    void Power(object s, PowerModeChangedEventArgs e) { Look(); Changed(); }
    // "" is off, "plugged" is while the charger is in, "always" is on battery too
    public string When { get { var w = hub.Store.Settings.S("awake"); return w == "plugged" || w == "always" ? w : ""; } set { hub.Store.Settings["awake"] = value; hub.Save(); Look(); Changed(); } }
    // The screen may go dark. Off at first: when the screen goes dark Windows may lock itself, and a locked laptop can only be opened by hand.
    public bool Dark { get { return hub.Store.Settings.B("dark"); } set { hub.Store.Settings["dark"] = value; hub.Save(); Look(); } }
    public static bool Plugged { get { return Forms.SystemInformation.PowerStatus.PowerLineStatus != Forms.PowerLineStatus.Offline; } }
    public bool On { get { lock (gate) return up; } }

    void Look() {
      bool want = When == "always" || When == "plugged" && Plugged || hub.Busy; // nobody wants it to fall asleep while the phone is using it
      lock (gate) { if (over || request == new IntPtr(-1)) return; Put(1, want, ref up); Put(0, want && !Dark, ref lit); }
    }
    void Put(int what, bool on, ref bool now) { if (on == now) return; if (on ? PowerSetRequest(request, what) : PowerClearRequest(request, what)) now = on; }
    public void Dispose() { hub.Changed -= Look; SystemEvents.PowerModeChanged -= Power; lock (gate) { if (over) return; over = true; if (request != new IntPtr(-1)) Win.CloseHandle(request); } }
  }

  // The list people see in Task Manager under "Startup apps".
  public static class Startup {
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    static readonly string Name = Program.Alone ? "Lanora test" : "Lanora", Mine = "\"" + Assembly.GetExecutingAssembly().Location + "\" --quiet";
    static object Get(string key, string name) { using (var k = Registry.CurrentUser.OpenSubKey(key)) return k == null ? null : k.GetValue(name); }
    static void Drop(string key, string name) { using (var k = Registry.CurrentUser.OpenSubKey(key, true)) if (k != null) k.DeleteValue(name, false); }
    public static bool? Pretend; // only for pictures of the windows
    public static bool On {
      // Switched off in Task Manager counts as off: Windows marks that with an odd first number.
      get { if (Pretend.HasValue) return Pretend.Value; var mark = Get(Approved, Name) as byte[]; return Get(Run, Name) != null && (mark == null || mark.Length == 0 || mark[0] % 2 == 0); }
      set { Drop(Approved, Name); if (value) using (var k = Registry.CurrentUser.CreateSubKey(Run)) k.SetValue(Name, Mine); else Drop(Run, Name); }
    }
    // Up to version 0.6 the app was called Sofa. And a folder that was moved must not leave a dead entry behind.
    public static void Tidy() {
      if (Program.Alone) return;
      var old = Get(Run, "Sofa") as string; if (old != null && old.IndexOf("Sofa.exe", StringComparison.OrdinalIgnoreCase) >= 0) { Drop(Run, "Sofa"); On = true; }
      var now = Get(Run, Name) as string; if (now != null && now != Mine && !File.Exists(now.Split('"').FirstOrDefault(p => p.Length > 0) ?? "")) using (var k = Registry.CurrentUser.CreateSubKey(Run)) k.SetValue(Name, Mine);
    }
  }
}
