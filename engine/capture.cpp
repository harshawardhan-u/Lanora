#include "engine.h"
#include <algorithm>
#include <atomic>
#include <codecapi.h>
#include <condition_variable>
#include <d3d11_1.h>
#include <d3d10.h>
#include <dxgi1_2.h>
#include <mfapi.h>
#include <mferror.h>
#include <mfidl.h>
#include <mftransform.h>
#include <wmcodecdsp.h>
#include <mutex>
#include <stdio.h>
#include <thread>
#include <vector>
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;

static int64_t nowUs() {
  static LARGE_INTEGER f = [] { LARGE_INTEGER v; QueryPerformanceFrequency(&v); return v; }();
  LARGE_INTEGER t; QueryPerformanceCounter(&t);
  return t.QuadPart / f.QuadPart * 1000000 + t.QuadPart % f.QuadPart * 1000000 / f.QuadPart;
}

static bool setCodec(ICodecAPI* api, const GUID& key, ULONG value) {
  VARIANT v; VariantInit(&v); v.vt = VT_UI4; v.ulVal = value; return api->SetValue(&key, &v) == S_OK;
}
static void setCodecFlag(ICodecAPI* api, const GUID& key, bool value) {
  VARIANT v; VariantInit(&v); v.vt = VT_BOOL; v.boolVal = value ? VARIANT_TRUE : VARIANT_FALSE; api->SetValue(&key, &v);
}

// ---- H.264 encoder ----------------------------------------------------------
// Prefers the encoder inside the graphics chip. Falls back to the one in Windows.
class Encoder {
 public:
  bool start(ID3D11Device* device, int w, int h, int fps, int bitrate, VideoCallback cb, void* user, wchar_t* name, int capacity) {
    dev_ = device; device->GetImmediateContext(&ctx_); w_ = w; h_ = h; fps_ = fps; bitrate_ = bitrate; cb_ = cb; user_ = user;
    return startHardware(name, capacity) || startSoftware(name, capacity);
  }
  ~Encoder() { stop(); }
  bool hardware() const { return hardware_; }
  // True when a new picture can go in right now. Otherwise the picture is skipped, so delay never builds up.
  bool ready() { return !hardware_ || credits_ > 0; }
  void keyframe() { wantKey_ = true; }
  void bitrate(int value) { if (api_ && value != bitrate_) { bitrate_ = value; rate(); } }

  bool encode(ID3D11Texture2D* nv12, int64_t timeUs) {
    ComPtr<IMFSample> sample;
    ComPtr<IMFMediaBuffer> buffer;
    if (FAILED(MFCreateSample(&sample))) return false;
    if (hardware_) {
      if (FAILED(MFCreateDXGISurfaceBuffer(__uuidof(ID3D11Texture2D), nv12, 0, FALSE, &buffer))) return false;
      ComPtr<IMF2DBuffer> flat; DWORD length = 0;
      if (SUCCEEDED(buffer.As(&flat))) flat->GetContiguousLength(&length);
      buffer->SetCurrentLength(length);
    } else if (!copyToMemory(nv12, &buffer)) return false;
    sample->AddBuffer(buffer.Get());
    sample->SetSampleTime(timeUs * 10);
    sample->SetSampleDuration(10000000 / fps_);
    if (wantKey_.exchange(false) && api_) setCodec(api_.Get(), CODECAPI_AVEncVideoForceKeyFrame, 1);
    if (hardware_) { credits_--; if (FAILED(mft_->ProcessInput(in_, sample.Get(), 0))) { credits_++; wantKey_ = true; return false; } return true; }
    if (FAILED(mft_->ProcessInput(in_, sample.Get(), 0))) return false;
    while (output()) {}
    return true;
  }

  void stop() {
    if (!mft_) return;
    stopping_ = true;
    mft_->ProcessMessage(MFT_MESSAGE_NOTIFY_END_OF_STREAM, 0);
    mft_->ProcessMessage(MFT_MESSAGE_COMMAND_FLUSH, 0);
    ComPtr<IMFShutdown> down;
    if (SUCCEEDED(mft_.As(&down))) down->Shutdown();
    if (events_.joinable()) events_.join();
    api_.Reset(); generator_.Reset(); mft_.Reset(); manager_.Reset(); staging_.Reset();
  }

  // Graphics chips sometimes stop answering, for example after a driver hiccup. Then a new encoder takes over.
  bool restart() {
    ComPtr<ID3D11Device> device = dev_; stop();
    credits_ = 0; stopping_ = false; wantKey_ = true; hardware_ = false; ctx_.Reset();
    return start(device.Get(), w_, h_, fps_, bitrate_, cb_, user_, nullptr, 0);
  }

 private:
  // How much may be sent. No picture may take more than an eighth of a second of it. Otherwise opening another window makes one huge picture that arrives late,
  // and everything after it waits. Now that picture is a little softer, on time, and sharp again a moment later.
  void rate() {
    setCodec(api_.Get(), CODECAPI_AVEncCommonMaxBitRate, bitrate_);
    setCodec(api_.Get(), CODECAPI_AVEncCommonBufferSize, (std::max)(bitrate_ / 8 / 8, 100000));
    setCodec(api_.Get(), CODECAPI_AVEncCommonMeanBitRate, bitrate_);
  }

  bool types() {
    ComPtr<IMFMediaType> out, in;
    MFCreateMediaType(&out);
    out->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
    out->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264);
    out->SetUINT32(MF_MT_AVG_BITRATE, bitrate_);
    out->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
    out->SetUINT32(MF_MT_MPEG2_PROFILE, eAVEncH264VProfile_Main);
    MFSetAttributeSize(out.Get(), MF_MT_FRAME_SIZE, w_, h_);
    MFSetAttributeRatio(out.Get(), MF_MT_FRAME_RATE, fps_, 1);
    MFSetAttributeRatio(out.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
    out->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235);
    out->SetUINT32(MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT709);
    if (FAILED(mft_->SetOutputType(out_, out.Get(), 0))) return false;
    MFCreateMediaType(&in);
    in->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
    in->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12);
    in->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
    MFSetAttributeSize(in.Get(), MF_MT_FRAME_SIZE, w_, h_);
    MFSetAttributeRatio(in.Get(), MF_MT_FRAME_RATE, fps_, 1);
    MFSetAttributeRatio(in.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
    return SUCCEEDED(mft_->SetInputType(in_, in.Get(), 0));
  }

  bool configure(bool peak) {
    DWORD i = 0, o = 0;
    if (mft_->GetStreamIDs(1, &i, 1, &o) == S_OK) { in_ = i; out_ = o; }
    if (SUCCEEDED(mft_.As(&api_))) {
      // Each brand listens to a later wish for less in one way only. Intel's chips: with a peak, not with a constant rate. NVIDIA's: just the other way round.
      if (!peak || !setCodec(api_.Get(), CODECAPI_AVEncCommonRateControlMode, eAVEncCommonRateControlMode_PeakConstrainedVBR)) setCodec(api_.Get(), CODECAPI_AVEncCommonRateControlMode, eAVEncCommonRateControlMode_CBR);
      rate();
      setCodec(api_.Get(), CODECAPI_AVEncMPVGOPSize, fps_ * 20); // a full picture is sent when a viewer asks for one
      setCodec(api_.Get(), CODECAPI_AVEncMPVDefaultBPictureCount, 0);
      setCodecFlag(api_.Get(), CODECAPI_AVLowLatencyMode, true);
    }
    if (!types()) return false;
    MFT_OUTPUT_STREAM_INFO info = {};
    mft_->GetOutputStreamInfo(out_, &info);
    ownSamples_ = info.dwFlags & (MFT_OUTPUT_STREAM_PROVIDES_SAMPLES | MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES);
    outSize_ = info.cbSize ? info.cbSize : w_ * h_ * 2;
    return true;
  }

  bool startHardware(wchar_t* name, int capacity) {
    MFT_REGISTER_TYPE_INFO in = {MFMediaType_Video, MFVideoFormat_NV12}, out = {MFMediaType_Video, MFVideoFormat_H264};
    IMFActivate** list = nullptr; UINT32 count = 0;
    // Ask only for encoders on the chip that drives the screen, so a second graphics chip is not woken up for nothing.
    ComPtr<IDXGIDevice> dxgi; ComPtr<IDXGIAdapter> adapter; DXGI_ADAPTER_DESC desc = {}; ComPtr<IMFAttributes> only;
    if (SUCCEEDED(dev_.As(&dxgi)) && SUCCEEDED(dxgi->GetAdapter(&adapter)) && SUCCEEDED(adapter->GetDesc(&desc)) && SUCCEEDED(MFCreateAttributes(&only, 1))) only->SetBlob(MFT_ENUM_ADAPTER_LUID, (const UINT8*)&desc.AdapterLuid, sizeof(LUID));
    const DWORD flags = MFT_ENUM_FLAG_HARDWARE | MFT_ENUM_FLAG_SORTANDFILTER;
    if (FAILED(MFTEnum2(MFT_CATEGORY_VIDEO_ENCODER, flags, &in, &out, only.Get(), &list, &count)) || !count) {
      if (list) CoTaskMemFree(list);
      if (FAILED(MFTEnumEx(MFT_CATEGORY_VIDEO_ENCODER, flags, &in, &out, &list, &count))) return false;
    }
    bool ok = false;
    for (UINT32 i = 0; i < count; i++) {
      if (!ok) {
        ok = tryHardware(list[i], desc.VendorId == 0x8086);
        if (ok && name) list[i]->GetString(MFT_FRIENDLY_NAME_Attribute, name, capacity, nullptr);
        if (!ok) { api_.Reset(); mft_.Reset(); manager_.Reset(); }
      }
      list[i]->Release();
    }
    CoTaskMemFree(list);
    if (!ok) return false;
    hardware_ = true;
    events_ = std::thread([this] { pump(); });
    return true;
  }

  // On laptops with two graphics chips only the one driving the screen accepts our pictures, so each is tried.
  bool tryHardware(IMFActivate* activate, bool intel) {
    if (FAILED(activate->ActivateObject(IID_PPV_ARGS(&mft_)))) return false;
    ComPtr<IMFAttributes> attributes;
    if (FAILED(mft_->GetAttributes(&attributes))) return false;
    attributes->SetUINT32(MF_TRANSFORM_ASYNC_UNLOCK, TRUE);
    attributes->SetUINT32(MF_LOW_LATENCY, TRUE);
    UINT token = 0;
    if (FAILED(MFCreateDXGIDeviceManager(&token, &manager_)) || FAILED(manager_->ResetDevice(dev_.Get(), token))) return false;
    if (FAILED(mft_->ProcessMessage(MFT_MESSAGE_SET_D3D_MANAGER, (ULONG_PTR)manager_.Get()))) return false;
    if (!(intel && configure(true) || configure(false)) || FAILED(mft_.As(&generator_))) return false;
    return SUCCEEDED(mft_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0)) && SUCCEEDED(mft_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0));
  }

  bool startSoftware(wchar_t* name, int capacity) {
    if (FAILED(CoCreateInstance(CLSID_CMSH264EncoderMFT, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&mft_)))) return false;
    if (!configure(false)) { mft_.Reset(); return false; }
    if (name) wcscpy_s(name, capacity, L"Windows (software)");
    mft_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0);
    mft_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
    return true;
  }

  void pump() {
    while (!stopping_) {
      ComPtr<IMFMediaEvent> event;
      if (FAILED(generator_->GetEvent(0, &event))) break;
      MediaEventType type = MEUnknown;
      event->GetType(&type);
      if (type == METransformNeedInput) credits_++;
      if (type == METransformHaveOutput) output();
    }
  }

  bool output() {
    MFT_OUTPUT_DATA_BUFFER out = {}; out.dwStreamID = out_;
    ComPtr<IMFSample> mine;
    if (!ownSamples_) {
      ComPtr<IMFMediaBuffer> buffer;
      MFCreateSample(&mine); MFCreateMemoryBuffer(outSize_, &buffer); mine->AddBuffer(buffer.Get());
      out.pSample = mine.Get();
    }
    DWORD status = 0;
    HRESULT hr = mft_->ProcessOutput(0, 1, &out, &status);
    if (out.pEvents) out.pEvents->Release();
    if (hr == MF_E_TRANSFORM_STREAM_CHANGE) { ComPtr<IMFMediaType> type; if (SUCCEEDED(mft_->GetOutputAvailableType(out_, 0, &type))) mft_->SetOutputType(out_, type.Get(), 0); return true; }
    if (FAILED(hr) || !out.pSample) return false;
    ComPtr<IMFSample> sample; if (ownSamples_) sample.Attach(out.pSample); else sample = mine;
    ComPtr<IMFMediaBuffer> buffer;
    BYTE* data = nullptr; DWORD size = 0;
    if (FAILED(sample->ConvertToContiguousBuffer(&buffer)) || FAILED(buffer->Lock(&data, nullptr, &size))) return true;
    UINT32 key = 0; sample->GetUINT32(MFSampleExtension_CleanPoint, &key);
    LONGLONG time = 0; sample->GetSampleTime(&time);
    if (key && !hasHeader(data, size)) {
      // Some chips keep the header separate. A phone that joins now needs it with the picture.
      ComPtr<IMFMediaType> type; UINT32 length = 0;
      if (SUCCEEDED(mft_->GetOutputCurrentType(out_, &type)) && SUCCEEDED(type->GetBlobSize(MF_MT_MPEG_SEQUENCE_HEADER, &length)) && length) {
        std::vector<uint8_t> whole(length + size);
        type->GetBlob(MF_MT_MPEG_SEQUENCE_HEADER, whole.data(), length, nullptr);
        memcpy(whole.data() + length, data, size);
        cb_(user_, whole.data(), (int)whole.size(), time / 10, 1);
        buffer->Unlock();
        return true;
      }
    }
    cb_(user_, data, (int)size, time / 10, key ? 1 : 0);
    buffer->Unlock();
    return true;
  }

  static bool hasHeader(const uint8_t* d, DWORD n) {
    for (DWORD i = 0; i + 4 < n && i < 256; i++) if (!d[i] && !d[i + 1] && d[i + 2] == 1 && (d[i + 3] & 31) == 7) return true;
    return false;
  }

  bool copyToMemory(ID3D11Texture2D* nv12, IMFMediaBuffer** result) {
    if (!staging_) {
      D3D11_TEXTURE2D_DESC d; nv12->GetDesc(&d);
      d.Usage = D3D11_USAGE_STAGING; d.BindFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ; d.MiscFlags = 0;
      if (FAILED(dev_->CreateTexture2D(&d, nullptr, &staging_))) return false;
    }
    ctx_->CopyResource(staging_.Get(), nv12);
    D3D11_MAPPED_SUBRESOURCE m;
    if (FAILED(ctx_->Map(staging_.Get(), 0, D3D11_MAP_READ, 0, &m))) return false;
    ComPtr<IMFMediaBuffer> buffer; BYTE* to = nullptr;
    MFCreateMemoryBuffer(w_ * h_ * 3 / 2, &buffer);
    buffer->Lock(&to, nullptr, nullptr);
    for (int y = 0; y < h_ * 3 / 2; y++) memcpy(to + y * w_, (BYTE*)m.pData + y * m.RowPitch, w_);
    buffer->Unlock(); buffer->SetCurrentLength(w_ * h_ * 3 / 2);
    ctx_->Unmap(staging_.Get(), 0);
    *result = buffer.Detach();
    return true;
  }

  ComPtr<ID3D11Device> dev_; ComPtr<ID3D11DeviceContext> ctx_; ComPtr<ID3D11Texture2D> staging_;
  ComPtr<IMFTransform> mft_; ComPtr<ICodecAPI> api_; ComPtr<IMFDXGIDeviceManager> manager_; ComPtr<IMFMediaEventGenerator> generator_;
  std::thread events_; std::atomic<int> credits_{0}; std::atomic<bool> wantKey_{true}, stopping_{false};
  bool hardware_ = false, ownSamples_ = false; DWORD in_ = 0, out_ = 0, outSize_ = 0;
  int w_ = 0, h_ = 0, fps_ = 60, bitrate_ = 0; VideoCallback cb_ = nullptr; void* user_ = nullptr;
};

// ---- Screen capture ------------------------------------------------------------
class Capture {
 public:
  bool start(int monitor, int maxWidth, int fps, int bitrate, VideoCallback cb, void* user, CaptureInfo* info) {
    fps_ = fps; cb_ = cb; user_ = user; stage_ = monitor < 0; if (stage_) monitor = 0;
    ComPtr<IDXGIFactory1> factory; CreateDXGIFactory1(IID_PPV_ARGS(&factory));
    ComPtr<IDXGIAdapter1> adapter; ComPtr<IDXGIOutput> output; int seen = 0;
    for (UINT a = 0; !output && factory->EnumAdapters1(a, &adapter) == S_OK; a++) {
      ComPtr<IDXGIOutput> candidate;
      for (UINT o = 0; adapter->EnumOutputs(o, &candidate) == S_OK; o++) if (seen++ == monitor) { output = candidate; break; }
      if (!output) adapter.Reset();
    }
    if (!output) return false;
    factory_ = factory;
    D3D_FEATURE_LEVEL level;
    if (FAILED(D3D11CreateDevice(adapter.Get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, &dev_, &level, &ctx_))) return false;
    ComPtr<ID3D10Multithread> safe; if (SUCCEEDED(dev_.As(&safe))) safe->SetMultithreadProtected(TRUE);
    DXGI_OUTPUT_DESC desc; output->GetDesc(&desc); output.As(&output_);
    sw_ = desc.DesktopCoordinates.right - desc.DesktopCoordinates.left; sh_ = desc.DesktopCoordinates.bottom - desc.DesktopCoordinates.top;
    if (stage_) { sw_ = maxWidth & ~1; sh_ = (sw_ * 9 / 16) & ~1; }
    w_ = min(sw_, maxWidth) & ~1; h_ = (int)((int64_t)sh_ * w_ / sw_) & ~1;
    if (!converter()) return false;
    wchar_t name[128] = L"";
    if (!encoder_.start(dev_.Get(), w_, h_, fps, bitrate, cb, user, name, 128)) return false;
    *info = {w_, h_, desc.DesktopCoordinates.left, desc.DesktopCoordinates.top, sw_, sh_, encoder_.hardware() ? 1 : 0};
    wcscpy_s(info->encoder, name);
    thread_ = std::thread([this] { run(); });
    return true;
  }
  // Many phones hold the first few pictures back until more arrive. On a quiet screen nothing more would come, and the phone would wait for ever.
  static const int REPEATS = 10, GAP = 30000; // so a picture is repeated this often, this many microseconds apart
  void keyframe() { encoder_.keyframe(); again_ = REPEATS; }
  void bitrate(int value) { encoder_.bitrate(value); }
  void feed(const uint8_t* bgra) { std::lock_guard<std::mutex> g(fedLock_); fed_.assign(bgra, bgra + (size_t)sw_ * sh_ * 4); }
  ~Capture() { stop_ = true; if (thread_.joinable()) thread_.join(); encoder_.stop(); }

 private:
  bool converter() {
    if (FAILED(dev_.As(&vdev_)) || FAILED(ctx_.As(&vctx_))) return false;
    D3D11_VIDEO_PROCESSOR_CONTENT_DESC c = {D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE, {(UINT)fps_, 1}, (UINT)sw_, (UINT)sh_, {(UINT)fps_, 1}, (UINT)w_, (UINT)h_, D3D11_VIDEO_USAGE_OPTIMAL_SPEED};
    if (FAILED(vdev_->CreateVideoProcessorEnumerator(&c, &enumerator_)) || FAILED(vdev_->CreateVideoProcessor(enumerator_.Get(), 0, &processor_))) return false;
    D3D11_VIDEO_PROCESSOR_COLOR_SPACE rgb = {}, yuv = {};
    rgb.RGB_Range = 0; yuv.YCbCr_Matrix = 1; yuv.Nominal_Range = D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_16_235;
    vctx_->VideoProcessorSetStreamColorSpace(processor_.Get(), 0, &rgb);
    vctx_->VideoProcessorSetOutputColorSpace(processor_.Get(), &yuv);
    vctx_->VideoProcessorSetStreamAutoProcessingMode(processor_.Get(), 0, FALSE);
    D3D11_TEXTURE2D_DESC d = {(UINT)w_, (UINT)h_, 1, 1, DXGI_FORMAT_NV12, {1, 0}, D3D11_USAGE_DEFAULT, D3D11_BIND_RENDER_TARGET, 0, 0};
    for (auto& slot : pool_) {
      if (FAILED(dev_->CreateTexture2D(&d, nullptr, &slot.texture))) return false;
      D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC v = {D3D11_VPOV_DIMENSION_TEXTURE2D};
      if (FAILED(vdev_->CreateVideoProcessorOutputView(slot.texture.Get(), enumerator_.Get(), &v, &slot.view))) return false;
    }
    return true;
  }

  bool open() {
    dup_.Reset();
    // Needed to follow Windows onto another desktop, such as after the lock screen.
    if (HDESK desk = OpenInputDesktop(0, FALSE, GENERIC_ALL)) { SetThreadDesktop(desk); CloseDesktop(desk); }
    return SUCCEEDED(output_->DuplicateOutput(dev_.Get(), &dup_));
  }

  // Takes the next test picture, if there is one.
  bool staged() {
    std::lock_guard<std::mutex> g(fedLock_);
    if (fed_.empty()) return false;
    D3D11_TEXTURE2D_DESC d = {(UINT)sw_, (UINT)sh_, 1, 1, DXGI_FORMAT_B8G8R8A8_UNORM, {1, 0}, D3D11_USAGE_DEFAULT, D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE, 0, 0}; D3D11_SUBRESOURCE_DATA s = {fed_.data(), (UINT)sw_ * 4, 0};
    ComPtr<ID3D11Texture2D> t; bool ok = SUCCEEDED(dev_->CreateTexture2D(&d, &s, &t)) && keep(t.Get());
    fed_.clear();
    return ok;
  }

  bool keep(ID3D11Texture2D* frame) {
    D3D11_TEXTURE2D_DESC d; frame->GetDesc(&d);
    if (!last_) {
      d.Usage = D3D11_USAGE_DEFAULT; d.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE; d.CPUAccessFlags = 0; d.MiscFlags = 0;
      if (FAILED(dev_->CreateTexture2D(&d, nullptr, &last_))) return false;
      D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC v = {0, D3D11_VPIV_DIMENSION_TEXTURE2D};
      if (FAILED(vdev_->CreateVideoProcessorInputView(last_.Get(), enumerator_.Get(), &v, &lastView_))) { last_.Reset(); return false; }
    }
    D3D11_TEXTURE2D_DESC had; last_->GetDesc(&had);
    if (had.Width != d.Width || had.Height != d.Height || had.Format != d.Format) { resized_ = true; return false; }
    ctx_->CopyResource(last_.Get(), frame);
    return true;
  }

  // The screen changed so much that filming has to start over: another size, or another graphics chip.
  bool over() {
    return resized_ || FAILED(dev_->GetDeviceRemovedReason()) || !dup_ && !factory_->IsCurrent();
  }

  bool push() {
    auto& slot = pool_[next_++ % 6];
    D3D11_VIDEO_PROCESSOR_STREAM s = {TRUE}; s.pInputSurface = lastView_.Get();
    return SUCCEEDED(vctx_->VideoProcessorBlt(processor_.Get(), slot.view.Get(), 0, 1, &s)) && encoder_.encode(slot.texture.Get(), nowUs());
  }

  void run() {
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_ABOVE_NORMAL);
    bool hidden = false; int64_t gap = 1000000 / fps_, sent = 0, well = nowUs(); bool fresh = false; int failed = 0;
    while (!stop_) {
      if (stage_) {
        if (staged()) { fresh = true; again_ = REPEATS; }
        int64_t t = nowUs();
        if (last_ && encoder_.ready() && t - sent >= gap - 1500) { if (fresh) { push(); fresh = false; sent = t; } else if (again_ > 0 && t - sent > GAP) { again_--; push(); sent = t; } }
        Sleep(2);
        continue;
      }
      if (!dup_ && !open()) {
        if (over()) { cb_(user_, nullptr, -1, nowUs(), 0); break; }
        if (!hidden) { hidden = true; cb_(user_, nullptr, 0, nowUs(), 0); }
        Sleep(200);
        continue;
      }
      if (hidden) { hidden = false; encoder_.keyframe(); again_ = REPEATS; }
      DXGI_OUTDUPL_FRAME_INFO info; ComPtr<IDXGIResource> resource;
      HRESULT hr = dup_->AcquireNextFrame(fresh || again_ > 0 ? 8 : 50, &info, &resource);
      if (hr == DXGI_ERROR_ACCESS_LOST || hr == DXGI_ERROR_INVALID_CALL) { dup_.Reset(); continue; }
      if (SUCCEEDED(hr)) {
        ComPtr<ID3D11Texture2D> frame;
        if (info.LastPresentTime.QuadPart && SUCCEEDED(resource.As(&frame)) && keep(frame.Get())) { fresh = true; again_ = REPEATS; }
        dup_->ReleaseFrame();
        if (resized_) { cb_(user_, nullptr, -1, nowUs(), 0); break; }
      }
      int64_t now = nowUs();
      // A picture is waiting, but the encoder has not taken one for over a second: it is stuck.
      if (!last_ || !(fresh || again_ > 0) || encoder_.ready() && failed < 20) well = now;
      else if (now - well > 1200000) { well = now; failed = 0; if (!encoder_.restart()) { cb_(user_, nullptr, -1, nowUs(), 0); break; } again_ = REPEATS; }
      if (!last_ || now - sent < gap - 1500 || !encoder_.ready()) { if (FAILED(hr) == false) Sleep(1); continue; }
      if (fresh) { if (push()) { fresh = false; failed = 0; } else failed++; sent = now; }
      // Repeats after the picture stops moving make small text sharp. Then nothing is sent at all.
      else if (again_ > 0 && now - sent > GAP) { again_--; push(); sent = now; }
    }
    CoUninitialize();
  }

  struct Slot { ComPtr<ID3D11Texture2D> texture; ComPtr<ID3D11VideoProcessorOutputView> view; } pool_[6];
  ComPtr<ID3D11Device> dev_; ComPtr<ID3D11DeviceContext> ctx_; ComPtr<IDXGIFactory1> factory_; ComPtr<IDXGIOutput1> output_; ComPtr<IDXGIOutputDuplication> dup_;
  ComPtr<ID3D11VideoDevice> vdev_; ComPtr<ID3D11VideoContext> vctx_; ComPtr<ID3D11VideoProcessorEnumerator> enumerator_; ComPtr<ID3D11VideoProcessor> processor_;
  ComPtr<ID3D11Texture2D> last_; ComPtr<ID3D11VideoProcessorInputView> lastView_;
  bool stage_ = false, resized_ = false; std::mutex fedLock_; std::vector<uint8_t> fed_;
  Encoder encoder_; std::thread thread_; std::atomic<bool> stop_{false}; std::atomic<int> again_{REPEATS};
  int sw_ = 0, sh_ = 0, w_ = 0, h_ = 0, fps_ = 60; unsigned next_ = 0; VideoCallback cb_ = nullptr; void* user_ = nullptr;
};

static void ready() {
  static std::once_flag once;
  std::call_once(once, [] { MFStartup(MF_VERSION, MFSTARTUP_LITE); });
}

LANORA void* __stdcall LanoraCaptureStart(int monitor, int maxWidth, int fps, int bitrate, VideoCallback callback, void* user, CaptureInfo* info) {
  CoInitializeEx(nullptr, COINIT_MULTITHREADED);
  ready();
  auto capture = new Capture();
  if (capture->start(monitor, maxWidth, fps, bitrate, callback, user, info)) return capture;
  delete capture;
  return nullptr;
}
LANORA void __stdcall LanoraCaptureFeed(void* c, const uint8_t* bgra) { if (c) ((Capture*)c)->feed(bgra); }
LANORA void __stdcall LanoraCaptureKeyframe(void* c) { if (c) ((Capture*)c)->keyframe(); }
LANORA void __stdcall LanoraCaptureBitrate(void* c, int bitrate) { if (c) ((Capture*)c)->bitrate(bitrate); }
LANORA void __stdcall LanoraCaptureStop(void* c) { delete (Capture*)c; }

// ---- Decoder, for showing a phone on the laptop ------------------------------------
class Decoder {
 public:
  bool start(PictureCallback cb, void* user) {
    cb_ = cb; user_ = user;
    if (FAILED(CoCreateInstance(CLSID_CMSH264DecoderMFT, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&mft_)))) return false;
    ComPtr<IMFAttributes> a; if (SUCCEEDED(mft_->GetAttributes(&a))) a->SetUINT32(MF_LOW_LATENCY, TRUE);
    ComPtr<ICodecAPI> api; if (SUCCEEDED(mft_.As(&api))) setCodecFlag(api.Get(), CODECAPI_AVLowLatencyMode, true);
    ComPtr<IMFMediaType> in; MFCreateMediaType(&in);
    in->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video); in->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264);
    if (FAILED(mft_->SetInputType(0, in.Get(), 0)) || !format()) return false;
    mft_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0);
    return true;
  }
  int push(const uint8_t* data, int size, int64_t timeUs) {
    ComPtr<IMFSample> sample; ComPtr<IMFMediaBuffer> buffer; BYTE* to = nullptr;
    MFCreateSample(&sample); MFCreateMemoryBuffer(size, &buffer);
    buffer->Lock(&to, nullptr, nullptr); memcpy(to, data, size); buffer->Unlock(); buffer->SetCurrentLength(size);
    sample->AddBuffer(buffer.Get()); sample->SetSampleTime(timeUs * 10);
    if (FAILED(mft_->ProcessInput(0, sample.Get(), 0))) return 0;
    int pictures = 0; while (output()) pictures++;
    return pictures;
  }
 private:
  bool format() {
    ComPtr<IMFMediaType> type;
    for (DWORD i = 0; mft_->GetOutputAvailableType(0, i, &type) == S_OK; i++, type.Reset()) {
      GUID sub; type->GetGUID(MF_MT_SUBTYPE, &sub);
      if (sub != MFVideoFormat_NV12) continue;
      UINT32 w = 0, h = 0; MFGetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, &w, &h);
      w_ = stride_ = w; h_ = rows_ = h;
      MFVideoArea area = {};
      if (SUCCEEDED(type->GetBlob(MF_MT_MINIMUM_DISPLAY_APERTURE, (UINT8*)&area, sizeof area, nullptr)) && area.Area.cx) { w_ = area.Area.cx; h_ = area.Area.cy; }
      UINT32 s = 0; if (SUCCEEDED(type->GetUINT32(MF_MT_DEFAULT_STRIDE, &s)) && s) stride_ = s;
      return SUCCEEDED(mft_->SetOutputType(0, type.Get(), 0));
    }
    return false;
  }
  bool output() {
    MFT_OUTPUT_STREAM_INFO info = {}; mft_->GetOutputStreamInfo(0, &info);
    ComPtr<IMFSample> sample; ComPtr<IMFMediaBuffer> buffer;
    MFCreateSample(&sample); MFCreateMemoryBuffer(max(info.cbSize, 1024u), &buffer); sample->AddBuffer(buffer.Get());
    MFT_OUTPUT_DATA_BUFFER out = {}; out.pSample = sample.Get(); DWORD status = 0;
    HRESULT hr = mft_->ProcessOutput(0, 1, &out, &status);
    if (out.pEvents) out.pEvents->Release();
    if (hr == MF_E_TRANSFORM_STREAM_CHANGE) return format();
    if (FAILED(hr)) return false;
    BYTE* d = nullptr; DWORD size = 0;
    if (w_ && SUCCEEDED(buffer->Lock(&d, nullptr, &size))) {
      if (size >= (DWORD)(stride_ * rows_ * 3 / 2)) paint(d);
      buffer->Unlock();
    }
    return true;
  }
  void paint(const BYTE* d) {
    bgra_.resize((size_t)w_ * h_ * 4);
    auto fit = [](int v) { return (uint8_t)(v < 0 ? 0 : v > 255 ? 255 : v); };
    for (int y = 0; y < h_; y++) {
      const BYTE *ly = d + y * stride_, *uv = d + rows_ * stride_ + (y / 2) * stride_; uint8_t* o = &bgra_[(size_t)y * w_ * 4];
      for (int x = 0; x < w_; x++, o += 4) {
        int c = 298 * (ly[x] - 16) + 128, u = uv[x & ~1] - 128, v = uv[x | 1] - 128;
        o[0] = fit((c + 541 * u) >> 8); o[1] = fit((c - 55 * u - 136 * v) >> 8); o[2] = fit((c + 459 * v) >> 8); o[3] = 255; // BT.709
      }
    }
    cb_(user_, bgra_.data(), w_, h_, w_ * 4);
  }
  ComPtr<IMFTransform> mft_; std::vector<uint8_t> bgra_; int w_ = 0, h_ = 0, stride_ = 0, rows_ = 0; PictureCallback cb_ = nullptr; void* user_ = nullptr;
};

LANORA void* __stdcall LanoraDecoderStart(PictureCallback callback, void* user) {
  CoInitializeEx(nullptr, COINIT_MULTITHREADED);
  ready();
  auto d = new Decoder();
  if (d->start(callback, user)) return d;
  delete d;
  return nullptr;
}
LANORA int __stdcall LanoraDecoderPush(void* d, const uint8_t* data, int size, int64_t timeUs) { return d ? ((Decoder*)d)->push(data, size, timeUs) : 0; }
LANORA void __stdcall LanoraDecoderStop(void* d) { delete (Decoder*)d; }
