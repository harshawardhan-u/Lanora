// Listens to what the laptop is playing, so a phone or TV can play it too. It never uses the microphone.
#include "engine.h"
#include <atomic>
#include <audioclient.h>
#include <mmdeviceapi.h>
#include <thread>
#include <vector>
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;

class Sound {
 public:
  Sound(SoundCallback cb, void* user) : cb_(cb), user_(user) { thread_ = std::thread([this] { while (!stop_) { listen(); for (int i = 0; i < 20 && !stop_; i++) Sleep(50); } }); }
  ~Sound() { stop_ = true; thread_.join(); }
 private:
  // Returns when the speakers change, for example when headphones are plugged in. Then it starts again.
  void listen() {
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    ComPtr<IMMDeviceEnumerator> all; ComPtr<IMMDevice> speakers; ComPtr<IAudioClient> client; ComPtr<IAudioCaptureClient> capture;
    WAVEFORMATEX f = {WAVE_FORMAT_PCM, 2, 48000, 48000 * 4, 4, 16, 0};
    if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&all))) || FAILED(all->GetDefaultAudioEndpoint(eRender, eConsole, &speakers))) return;
    LPWSTR id = nullptr; speakers->GetId(&id);
    if (SUCCEEDED(speakers->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, &client)) &&
        SUCCEEDED(client->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY, 1000000, 0, &f, nullptr)) &&
        SUCCEEDED(client->GetService(IID_PPV_ARGS(&capture))) && SUCCEEDED(client->Start())) {
      int checks = 0; std::vector<uint8_t> silence;
      while (!stop_) {
        UINT32 waiting = 0; HRESULT hr = capture->GetNextPacketSize(&waiting);
        if (FAILED(hr)) break;
        if (!waiting) {
          Sleep(6);
          if (++checks % 300 == 0) { ComPtr<IMMDevice> now; LPWSTR other = nullptr; bool same = SUCCEEDED(all->GetDefaultAudioEndpoint(eRender, eConsole, &now)) && SUCCEEDED(now->GetId(&other)) && id && !wcscmp(id, other); CoTaskMemFree(other); if (!same) break; }
          continue;
        }
        BYTE* data; UINT32 frames; DWORD flags;
        if (FAILED(capture->GetBuffer(&data, &frames, &flags, nullptr, nullptr))) break;
        if (flags & AUDCLNT_BUFFERFLAGS_SILENT) { silence.assign(frames * 4, 0); cb_(user_, silence.data(), (int)silence.size()); } else cb_(user_, data, (int)frames * 4);
        capture->ReleaseBuffer(frames);
      }
      client->Stop();
    }
    CoTaskMemFree(id);
  }
  SoundCallback cb_; void* user_; std::atomic<bool> stop_{false}; std::thread thread_;
};
LANORA void* __stdcall LanoraSoundStart(SoundCallback callback, void* user) { return new Sound(callback, user); }
LANORA void __stdcall LanoraSoundStop(void* sound) { delete (Sound*)sound; }
