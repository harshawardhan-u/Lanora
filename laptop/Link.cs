// The private line between this laptop and the phones and TVs its owner has added.
//  - Only devices in the same home network can even knock.
//  - Everything is encrypted, and a phone remembers exactly which laptop it was paired with.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace Lanora {
  public static class Identity {
    // This laptop's own key. It is locked with the Windows account, so copying the file elsewhere is useless.
    public static X509Certificate2 Load(string folder) {
      var file = Path.Combine(folder, "identity");
      try { if (File.Exists(file)) return Open(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)); } catch (CryptographicException) { File.Copy(file, file + ".unreadable-" + Util.Now(), true); }
      using (var key = RSA.Create(2048)) {
        var request = new CertificateRequest("CN=Lanora", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using (var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddYears(30))) {
          var pfx = made.Export(X509ContentType.Pfx);
          File.WriteAllBytes(file, ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser));
          return Open(pfx);
        }
      }
    }
    static X509Certificate2 Open(byte[] pfx) { return new X509Certificate2(pfx, "", X509KeyStorageFlags.UserKeySet); }
    public static byte[] Fingerprint(X509Certificate cert) { return Util.Sha(cert.GetRawCertData()); }
  }

  // The number both screens show. If somebody sat in between, the two numbers would differ.
  public static class PairCode {
    public static byte[] Commit(byte[] secret, byte[] fingerprint, string client) { return Util.Sha(secret, fingerprint, Encoding.UTF8.GetBytes(client)); }
    public static string Number(byte[] fingerprint, string client, byte[] laptop, byte[] phone) {
      var h = Util.Sha(Encoding.ASCII.GetBytes("sofa-pair"), fingerprint, Encoding.UTF8.GetBytes(client), laptop, phone);
      uint n = ((uint)h[0] << 24 | (uint)h[1] << 16 | (uint)h[2] << 8 | h[3]) % 1000000;
      return n.ToString("000 000");
    }
  }

  // One connection. Small messages always go through. Video is dropped when the Wi-Fi cannot keep up, so it never falls behind.
  public sealed class Conn : IDisposable {
    public const byte Text = 1, Video = 2, Sound = 3;
    public readonly string From; public readonly long Since = Util.Now();
    public Device Device; public string Role = ""; public volatile bool Hands; // moves the mouse here without watching the screen
    public event Action<Conn, byte, byte[]> Got = delegate { };
    public event Action<Conn> Closed = delegate { };
    readonly TcpClient tcp; readonly SslStream ssl;
    readonly LinkedList<byte[]> texts = new LinkedList<byte[]>(), media = new LinkedList<byte[]>();
    int mediaBytes, videoFrames; bool waitKey = true, closed, writing; long lastSent, waitSince, shownAt;
    struct Picture { public long Time, At; }
    readonly List<Picture> flying = new List<Picture>(); // sent, but not yet shown on the phone
    // Many phones keep the newest few pictures back until more arrive. That is normal and must not look like a slow connection:
    // waiting for those last pictures would freeze the screen for good, because without new pictures they never come.
    int keeps = 4;
    static long Clock() { return System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000); }
    public long Seen { get; private set; } // the newest picture the phone says it has shown
    public void Shown(long time) { lock (texts) { if (time > Seen) { Seen = time; shownAt = Clock(); } flying.RemoveAll(p => p.Time <= time); } }
    // After leaving pictures out, the next one has to be a full one. This says when the phone is ready for it.
    public bool NeedsKey { get { lock (texts) return !closed && waitKey && CaughtUp(Clock()); } }
    // Either it has shown everything it is going to show, or nothing at all has moved for half a second. Never wait longer than that.
    bool CaughtUp(long now) { return flying.Count <= keeps || media.Count == 0 && !writing && now - Math.Max(shownAt, waitSince) > 500; }
    // The phone starts over with a new player, or a picture got lost on the way out: only a full picture helps now.
    public void StartOver(bool newPlayer) { lock (texts) { if (newPlayer) flying.Clear(); waitKey = true; waitSince = Clock(); } }
    bool Behind(long now) { return flying.Count > keeps + 10 || flying.Count > keeps && now - flying[keeps].At > 350; }
    public int Limit = 4096; // grows once the other side has proven who it is
    public bool Known { get { return Device != null; } }
    public bool Over { get { lock (texts) return closed; } }

    public Conn(TcpClient tcp, SslStream ssl) { this.tcp = tcp; this.ssl = ssl; From = ((IPEndPoint)tcp.Client.RemoteEndPoint).Address.ToString(); }
    public void Begin() {
      new Thread(Write) { IsBackground = true, Name = "Lanora send" }.Start();
      new Thread(Read) { IsBackground = true, Name = "Lanora receive" }.Start();
    }

    public void Send(J message) { Put(texts, Pack(Text, Encoding.UTF8.GetBytes(message.ToString()))); }
    void Put(LinkedList<byte[]> list, byte[] packet) {
      lock (texts) { if (closed) return; if (texts.Count > 3000) { ThreadPool.QueueUserWorkItem(x => Dispose()); return; } list.AddLast(packet); Monitor.Pulse(texts); }
    }
    // Answers false when this picture had to be left out.
    public bool SendVideo(byte[] data, bool key, long time, int budget) {
      lock (texts) {
        if (closed) return true;
        long now = Clock();
        if (waitKey) { if (!key || !CaughtUp(now)) return true; if (flying.Count > keeps) flying.Clear(); }
        else if (Seen > 0 && now - lastSent > 300 && now - shownAt > 150 && media.Count == 0 && !writing) keeps = Math.Min(8, flying.Count); // after a pause, what is still missing is what this phone keeps back
        if (!waitKey && Seen > 0 && Behind(now)) { Drop(); waitKey = true; waitSince = now; return false; }
        if (videoFrames > 20 || mediaBytes > budget && videoFrames > 2) { Drop(); if (!key) { waitKey = true; waitSince = now; return false; } }
        waitKey = false; lastSent = now; if (flying.Count < 400) flying.Add(new Picture { Time = time, At = now });
        var packet = new byte[14 + data.Length];
        Head(packet, Video, 9 + data.Length); packet[5] = (byte)(key ? 1 : 0);
        for (int i = 0; i < 8; i++) packet[6 + i] = (byte)(time >> (56 - 8 * i));
        Buffer.BlockCopy(data, 0, packet, 14, data.Length);
        media.AddLast(packet); mediaBytes += packet.Length; videoFrames++;
        Monitor.Pulse(texts);
        return true;
      }
    }
    public void SendSound(byte[] data) { lock (texts) { if (closed || media.Count > 40) return; var p = Pack(Sound, data); media.AddLast(p); mediaBytes += p.Length; Monitor.Pulse(texts); } }
    readonly HashSet<long> dropped = new HashSet<long>();
    void Drop() { foreach (var p in media) if (p[4] == Video) { long t = 0; for (int i = 0; i < 8; i++) t = t << 8 | p[6 + i]; dropped.Add(t); } if (dropped.Count > 0) { flying.RemoveAll(p => dropped.Contains(p.Time)); dropped.Clear(); } media.Clear(); mediaBytes = 0; videoFrames = 0; }

    static void Head(byte[] p, byte type, int length) { p[0] = (byte)(length >> 24); p[1] = (byte)(length >> 16); p[2] = (byte)(length >> 8); p[3] = (byte)length; p[4] = type; }
    static byte[] Pack(byte type, byte[] data) { var p = new byte[5 + data.Length]; Head(p, type, data.Length); Buffer.BlockCopy(data, 0, p, 5, data.Length); return p; }

    void Write() {
      try {
        while (true) {
          byte[] next;
          lock (texts) {
            writing = false;
            while (texts.Count == 0 && media.Count == 0 && !closed) Monitor.Wait(texts);
            if (closed) return;
            writing = true;
            if (texts.Count > 0) { next = texts.First.Value; texts.RemoveFirst(); } else { next = media.First.Value; media.RemoveFirst(); mediaBytes -= next.Length; if (next[4] == Video) videoFrames--; }
          }
          ssl.Write(next, 0, next.Length);
        }
      } catch (Exception) { Dispose(); }
    }
    void Read() {
      try {
        var head = new byte[5];
        while (true) {
          if (!Fill(head)) break;
          long length = (long)head[0] << 24 | (long)head[1] << 16 | (long)head[2] << 8 | head[3];
          if (length > Limit) break; // never trust a size from a stranger
          var data = new byte[length];
          if (!Fill(data)) break;
          Got(this, head[4], data);
        }
      } catch (Exception e) { if (!(e is IOException || e is ObjectDisposedException)) System.Diagnostics.Trace.WriteLine(e); }
      Dispose();
    }
    bool Fill(byte[] b) { int at = 0; while (at < b.Length) { int n = ssl.Read(b, at, b.Length - at); if (n <= 0) return false; at += n; } return true; }
    // Says goodbye properly: lets the last words out first.
    public void Finish(J last) { Send(last); ThreadPool.QueueUserWorkItem(x => { Thread.Sleep(400); Dispose(); }); }
    public void Dispose() {
      lock (texts) { if (closed) return; closed = true; Monitor.PulseAll(texts); }
      try { tcp.Close(); } catch (Exception) { }
      Closed(this);
    }
  }

  public sealed class Server : IDisposable {
    public const int Port = 47470, FindPort = 47471;
    public readonly X509Certificate2 Cert; public readonly byte[] Fingerprint;
    public event Action<Conn> Arrived = delegate { };
    readonly IPAddress bind; readonly int port; readonly Func<J> about;
    TcpListener listener; UdpClient finder; volatile bool stop;
    readonly List<Conn> all = new List<Conn>(); int greeting;
    public string Problem = "";
    public int ActualPort { get { return ((IPEndPoint)listener.LocalEndpoint).Port; } }

    public Server(X509Certificate2 cert, IPAddress bind, int port, Func<J> about) { Cert = cert; Fingerprint = Identity.Fingerprint(cert); this.bind = bind; this.port = port; this.about = about; }

    public void Start() {
      listener = new TcpListener(bind, port);
      listener.Start(16);
      new Thread(Accept) { IsBackground = true, Name = "Lanora door" }.Start();
      if (port != Port) return; // tests on another port must not answer for the real Lanora
      try {
        finder = new UdpClient(AddressFamily.InterNetwork);
        finder.Client.Bind(new IPEndPoint(bind, FindPort));
        new Thread(Answer) { IsBackground = true, Name = "Lanora finder" }.Start();
      } catch (SocketException) { Problem = "Phones cannot find this laptop on their own right now. You can still type its address."; }
    }

    // Home addresses only. The internet cannot come in, even if the laptop is on a public network.
    public static bool Home(IPAddress a) {
      if (IPAddress.IsLoopback(a)) return true;
      if (a.AddressFamily != AddressFamily.InterNetwork) return false;
      var b = a.GetAddressBytes();
      return b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 169 && b[1] == 254;
    }

    void Accept() {
      while (!stop) {
        TcpClient tcp;
        try { tcp = listener.AcceptTcpClient(); } catch (Exception) { if (stop) return; Thread.Sleep(100); continue; }
        bool full; lock (all) full = greeting >= 6 || all.Count >= 24;
        if (full || !Home(((IPEndPoint)tcp.Client.RemoteEndPoint).Address)) { tcp.Close(); continue; }
        lock (all) greeting++;
        ThreadPool.QueueUserWorkItem(x => Greet(tcp));
      }
    }
    void Greet(TcpClient tcp) {
      Conn conn = null;
      using (var late = new Timer(x => { if (conn == null || !conn.Known && conn.Role != "pair") tcp.Close(); }, null, 10000, Timeout.Infinite))
      try {
        tcp.NoDelay = true; tcp.SendBufferSize = 64 * 1024; // small, so old pictures cannot pile up inside Windows
        var ssl = new SslStream(tcp.GetStream(), false);
        ssl.AuthenticateAsServer(Cert, false, SslProtocols.Tls12, false);
        conn = new Conn(tcp, ssl);
        lock (all) all.Add(conn);
        conn.Closed += c => { lock (all) all.Remove(c); };
        Arrived(conn);
        conn.Begin();
        for (int i = 0; i < 500 && !conn.Known && conn.Role != "pair" && !conn.Over; i++) Thread.Sleep(20);
        if (!conn.Known && conn.Role != "pair") conn.Dispose();
      } catch (Exception) { tcp.Close(); } finally { lock (all) greeting--; }
    }

    void Answer() {
      while (!stop) try {
        var from = new IPEndPoint(IPAddress.Any, 0);
        var data = finder.Receive(ref from);
        if (data.Length > 64 || Encoding.ASCII.GetString(data) != "SOFA1?" || !Home(from.Address)) continue;
        var reply = Encoding.UTF8.GetBytes(about().ToString());
        finder.Send(reply, reply.Length, from);
      } catch (Exception) { if (stop) return; Thread.Sleep(50); }
    }

    public static List<string> Addresses() {
      return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
        .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && Home(a.Address)).Select(a => a.Address.ToString()).Distinct().ToList();
    }
    public void Dispose() { stop = true; try { listener.Stop(); } catch (Exception) { } if (finder != null) finder.Close(); Conn[] now; lock (all) now = all.ToArray(); foreach (var c in now) c.Dispose(); }
  }
}
