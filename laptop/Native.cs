// Doors into Windows and into our engine.
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Sofa {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  public struct CaptureInfo {
    public int Width, Height, ScreenX, ScreenY, ScreenWidth, ScreenHeight, Hardware;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Encoder;
  }

  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  public struct ElementInfo {
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string AutomationId;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string ClassName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string ParentName;
    public int Kind, IsPassword, Left, Top, Right, Bottom, Matches;
    public long Window;
    public int CenterX { get { return (Left + Right) / 2; } }
    public int CenterY { get { return (Top + Bottom) / 2; } }
  }

  [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void VideoCallback(IntPtr user, IntPtr data, int size, long timeUs, int key);
  [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void PictureCallback(IntPtr user, IntPtr bgra, int width, int height, int stride);

  [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void SoundCallback(IntPtr user, IntPtr data, int size);

  public static class Engine {
    const string Dll = "SofaEngine.dll";
    [DllImport(Dll)] public static extern IntPtr SofaCaptureStart(int monitor, int maxWidth, int fps, int bitrate, VideoCallback callback, IntPtr user, out CaptureInfo info);
    [DllImport(Dll)] public static extern void SofaCaptureFeed(IntPtr capture, byte[] bgra);
    [DllImport(Dll)] public static extern void SofaCaptureKeyframe(IntPtr capture);
    [DllImport(Dll)] public static extern void SofaCaptureBitrate(IntPtr capture, int bitrate);
    [DllImport(Dll)] public static extern void SofaCaptureStop(IntPtr capture);
    [DllImport(Dll)] public static extern IntPtr SofaDecoderStart(PictureCallback callback, IntPtr user);
    [DllImport(Dll)] public static extern int SofaDecoderPush(IntPtr decoder, byte[] data, int size, long timeUs);
    [DllImport(Dll)] public static extern void SofaDecoderStop(IntPtr decoder);
    [DllImport(Dll)] public static extern IntPtr SofaSoundStart(SoundCallback callback, IntPtr user);
    [DllImport(Dll)] public static extern void SofaSoundStop(IntPtr sound);
    [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern int SofaElementAt(int x, int y, out ElementInfo info);
    [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern int SofaFocusedElement(out ElementInfo info);
    [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern int SofaFindElement(long window, ref ElementInfo wanted, double relX, double relY, out ElementInfo found);
    [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern int SofaElementValue(long window, string name, int kind, StringBuilder value, int capacity);
  }

  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int Width { get { return Right - Left; } } public int Height { get { return Bottom - Top; } } }
  [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT Point; public int MouseData, Flags, Time; public IntPtr Extra; }
  [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public int Key, Scan, Flags, Time; public IntPtr Extra; }
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int X, Y, Data, Flags, Time; public IntPtr Extra; }
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public short Key, Scan; public int Flags, Time; public IntPtr Extra; }
  [StructLayout(LayoutKind.Explicit)] public struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT Mouse; [FieldOffset(0)] public KEYBDINPUT Keyboard; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public int Type; public INPUTUNION Data; }

  public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
  public delegate void WinEventProc(IntPtr hook, int ev, IntPtr hwnd, int idObject, int idChild, int thread, int time);
  public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr l);

  public static class Win {
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, int thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(int min, int max, IntPtr module, WinEventProc proc, int process, int thread, int flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll", SetLastError = true)] public static extern int SendInput(int count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int how);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT r, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr hwnd, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc proc, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc proc, IntPtr l);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT info);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public int Size, Time; }
    public static int IdleTime() { var i = new LASTINPUT { Size = 8 }; return GetLastInputInfo(ref i) ? unchecked(Environment.TickCount - i.Time) : 0; }
    [DllImport("user32.dll")] public static extern int GetDoubleClickTime();
    [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(int thread);
    [DllImport("user32.dll")] public static extern short GetKeyState(int key);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ToUnicodeEx(int key, int scan, byte[] state, StringBuilder text, int max, int flags, IntPtr layout);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr OpenInputDesktop(int flags, bool inherit, int access);
    [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr desk);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetUserObjectInformation(IntPtr obj, int index, StringBuilder value, int size, out int needed);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, int affinity);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
    [DllImport("kernel32.dll")] public static extern int SetThreadExecutionState(int flags);

    public static string Text(IntPtr hwnd) { var s = new StringBuilder(300); GetWindowText(hwnd, s, 300); return s.ToString(); }
    public static string Class(IntPtr hwnd) { var s = new StringBuilder(200); GetClassName(hwnd, s, 200); return s.ToString(); }
    public static int ProcessOf(IntPtr hwnd) { int id; GetWindowThreadProcessId(hwnd, out id); return id; }

    public static string Exe(int process) {
      var h = OpenProcess(0x1000, false, process);
      if (h == IntPtr.Zero) return "";
      try { var s = new StringBuilder(600); int n = 600; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : ""; } finally { CloseHandle(h); }
    }

    // Store apps live inside a shared frame. This finds the app itself.
    public static int AppProcess(IntPtr hwnd) {
      int frame = ProcessOf(hwnd), inner = frame;
      if (Class(hwnd) == "ApplicationFrameWindow") EnumChildWindows(hwnd, (child, l) => { int p = ProcessOf(child); if (p != frame) { inner = p; return false; } return true; }, IntPtr.Zero);
      return inner;
    }

    public static string StoreId(int process) {
      var h = OpenProcess(0x1000, false, process);
      if (h == IntPtr.Zero) return "";
      try { var s = new StringBuilder(300); int n = 300; return GetApplicationUserModelId(h, ref n, s) == 0 ? s.ToString() : ""; } finally { CloseHandle(h); }
    }

    // The part of a window people can see, without its invisible border.
    public static RECT Frame(IntPtr hwnd) { RECT r; if (DwmGetWindowAttribute(hwnd, 9, out r, 16) != 0 || r.Width <= 0) GetWindowRect(hwnd, out r); return r; }
    public static IntPtr RootAt(int x, int y) { return GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2); }
    // Menus and pop-ups count as part of the window they came from.
    public static bool Belongs(IntPtr root, IntPtr window) { return root == window || GetAncestor(root, 3) == GetAncestor(window, 3); }
    public static bool Cloaked(IntPtr hwnd) { int v; return DwmGetWindowAttribute(hwnd, 14, out v, 4) == 0 && v != 0; }

    // Windows keeps phones out on a Wi-Fi it calls "Public", which is how new laptops start.
    public static bool PublicWifi() {
      try {
        var t = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")); var call = System.Reflection.BindingFlags.InvokeMethod; var list = Activator.CreateInstance(t); bool any = false;
        foreach (var n in (System.Collections.IEnumerable)t.InvokeMember("GetNetworks", call, null, list, new object[] { 1 })) { any = true; if (Convert.ToInt32(n.GetType().InvokeMember("GetCategory", call, null, n, null)) != 0) return false; }
        return any;
      } catch (Exception) { return false; }
    }

    // Windows with more rights than Sofa, such as Task Manager. While one of them is in front, Windows quietly ignores every movement, click and key from Sofa.
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int what, IntPtr buffer, int size, out int needed);
    [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthority(IntPtr sid, int index);
    [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    static int Rights(IntPtr process) { // -1: it does not even let us ask
      IntPtr token; if (!OpenProcessToken(process, 8, out token)) return -1;
      int size; GetTokenInformation(token, 25, IntPtr.Zero, 0, out size); var b = Marshal.AllocHGlobal(Math.Max(size, 64));
      try { if (!GetTokenInformation(token, 25, b, size, out size)) return -1; var sid = Marshal.ReadIntPtr(b); return Marshal.ReadInt32(GetSidSubAuthority(sid, Marshal.ReadByte(GetSidSubAuthorityCount(sid)) - 1)); } finally { Marshal.FreeHGlobal(b); CloseHandle(token); }
    }
    static readonly int Mine = Rights(new IntPtr(-1));
    sealed class Asked { public IntPtr Window; public int Process; public bool Yes; }
    static volatile Asked asked = new Asked(); // the mouse pad asks many times a second
    public static bool Guarded(IntPtr hwnd) {
      int id = hwnd == IntPtr.Zero ? 0 : ProcessOf(hwnd); if (id == 0) return false;
      var a = asked; if (a.Window == hwnd && a.Process == id) return a.Yes;
      var h = OpenProcess(0x1000, false, id); int r = -1; if (h != IntPtr.Zero) try { r = Rights(h); } finally { CloseHandle(h); }
      a = new Asked { Window = hwnd, Process = id, Yes = r < 0 || r > Mine }; asked = a; return a.Yes;
    }
    // Hands the focus to the taskbar, which frees the mouse. The guarded window stays open where it is. False when even that is not allowed.
    public static bool StepAside() {
      if (!Guarded(GetForegroundWindow())) return true;
      foreach (var name in new[] { "Shell_TrayWnd", "Progman" }) {
        var h = FindWindow(name, null); if (h == IntPtr.Zero) continue;
        SetForegroundWindow(h);
        for (int i = 0; i < 12; i++) { if (!Guarded(GetForegroundWindow())) return true; System.Threading.Thread.Sleep(5); }
      }
      return false;
    }

    // False on the lock screen and on Windows permission prompts, where nobody can click for you.
    public static bool Unlocked() {
      var desk = OpenInputDesktop(0, false, 0x0001);
      if (desk == IntPtr.Zero) return false;
      try { var s = new StringBuilder(100); int n; return GetUserObjectInformation(desk, 2, s, 200, out n) && s.ToString().Equals("Default", StringComparison.OrdinalIgnoreCase); } finally { CloseDesktop(desk); }
    }
  }
}
