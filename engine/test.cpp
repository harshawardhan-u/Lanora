// Films the screen for a moment, plays it back, and saves one picture to look at.
#include "engine.h"
#include <atomic>
#include <mutex>
#include <stdio.h>
#include <string>
#include <vector>
static std::mutex lock; static std::vector<std::vector<uint8_t>> frames; static std::vector<int64_t> late; static std::atomic<int> keys{0}; static size_t bytes = 0;
static int64_t us() { LARGE_INTEGER f, t; QueryPerformanceFrequency(&f); QueryPerformanceCounter(&t); return t.QuadPart / f.QuadPart * 1000000 + t.QuadPart % f.QuadPart * 1000000 / f.QuadPart; }
static void __stdcall onVideo(void*, const uint8_t* d, int n, int64_t t, int key) {
  if (!n) { puts("screen hidden"); return; }
  std::lock_guard<std::mutex> g(lock); frames.emplace_back(d, d + n); late.push_back(us() - t); keys += key; bytes += n;
}
static std::vector<uint8_t> picture; static int pw, ph, pictures;
static void __stdcall onPicture(void*, const uint8_t* p, int w, int h, int stride) { picture.assign(p, p + (size_t)stride * h); pw = w; ph = h; pictures++; }
static const COLORREF card[8] = {RGB(255, 255, 255), RGB(0, 0, 0), RGB(216, 85, 58), RGB(227, 167, 47), RGB(31, 122, 120), RGB(122, 62, 98), RGB(91, 147, 199), RGB(128, 128, 128)};
static const int CARD_X = 200, CARD_Y = 200;
static LRESULT __stdcall paintCard(HWND h, UINT m, WPARAM w, LPARAM l) {
  if (m == WM_PAINT) {
    PAINTSTRUCT ps; HDC dc = BeginPaint(h, &ps);
    for (int i = 0; i < 8; i++) { RECT r = {(i % 4) * 60, (i / 4) * 60, (i % 4) * 60 + 60, (i / 4) * 60 + 60}; HBRUSH b = CreateSolidBrush(card[i]); FillRect(dc, &r, b); DeleteObject(b); }
    EndPaint(h, &ps); return 0;
  }
  return DefWindowProcW(h, m, w, l);
}
// Keeps the little test card on screen while waiting.
static void wait(int ms) { for (int64_t end = us() + ms * 1000LL; us() < end; Sleep(5)) { MSG m; while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) DispatchMessageW(&m); } }
int wmain(int argc, wchar_t** argv) {
  SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
  int seconds = argc > 2 ? _wtoi(argv[2]) : 3; CaptureInfo info = {}; int64_t t0 = us();
  WNDCLASSW wc = {}; wc.lpfnWndProc = paintCard; wc.lpszClassName = L"LanoraTestCard"; RegisterClassW(&wc);
  HWND w = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, wc.lpszClassName, L"", WS_POPUP, CARD_X, CARD_Y, 240, 120, nullptr, nullptr, nullptr, nullptr);
  ShowWindow(w, SW_SHOWNOACTIVATE); wait(100); t0 = us();
  void* c = LanoraCaptureStart(0, 1920, 60, 12000000, onVideo, nullptr, &info);
  if (!c) { puts("capture failed"); return 1; }
  printf("%dx%d of %dx%d, hardware=%d, %ls, ready in %lld ms\n", info.width, info.height, info.screenWidth, info.screenHeight, info.hardware, info.encoder, (us() - t0) / 1000);
  wait(seconds * 500); LanoraCaptureKeyframe(c); wait(seconds * 500); LanoraCaptureStop(c); DestroyWindow(w);
  double sum = 0; int64_t worst = 0; for (auto l : late) { sum += l; worst = max(worst, l); }
  printf("%zu frames in %d s, %d full pictures, %.0f KB, encode delay average %.1f ms, worst %.1f ms\n", frames.size(), seconds, keys.load(), bytes / 1024.0, late.empty() ? 0 : sum / late.size() / 1000, worst / 1000.0);
  void* d = LanoraDecoderStart(onPicture, nullptr); t0 = us();
  for (size_t i = 0; i < frames.size(); i++) LanoraDecoderPush(d, frames[i].data(), (int)frames[i].size(), i * 16667);
  printf("played back %d pictures at %dx%d, %.1f ms each\n", pictures, pw, ph, pictures ? (us() - t0) / 1000.0 / pictures : 0);
  LanoraDecoderStop(d);
  // Read the test card back out of the video.
  int bad = 0;
  if (pictures) {
    double sx = (double)pw / info.screenWidth, sy = (double)ph / info.screenHeight;
    for (int i = 0; i < 8; i++) {
      int x = (int)((CARD_X + (i % 4) * 60 + 30 - info.screenX) * sx), y = (int)((CARD_Y + (i / 4) * 60 + 30 - info.screenY) * sy); auto p = &picture[((size_t)y * pw + x) * 4];
      int off = max(max(abs(p[2] - GetRValue(card[i])), abs(p[1] - GetGValue(card[i]))), abs(p[0] - GetBValue(card[i])));
      printf("  colour %3d,%3d,%3d came back as %3d,%3d,%3d%s\n", GetRValue(card[i]), GetGValue(card[i]), GetBValue(card[i]), p[2], p[1], p[0], off > 8 ? "  WRONG" : ""); bad += off > 8;
    }
    puts(bad ? "colours are WRONG" : "colours are right");
  }
  if (argc > 1 && pictures && wcsstr(argv[1], L".bmp")) { // it is a picture of the real screen, so only when clearly asked for
    BITMAPFILEHEADER f = {0x4D42, (DWORD)(54 + picture.size()), 0, 0, 54}; BITMAPINFOHEADER h = {40, pw, -ph, 1, 32}; FILE* o = _wfopen(argv[1], L"wb");
    fwrite(&f, 14, 1, o); fwrite(&h, 40, 1, o); fwrite(picture.data(), picture.size(), 1, o); fclose(o);
  }
  return pictures && !bad ? 0 : 1;
}
