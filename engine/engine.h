// The engine: everything that has to be fast or talk to Windows directly.
//  capture  - films the screen and turns it into H.264 with the graphics chip
//  decoder  - turns H.264 from a phone back into pictures
//  elements - knows what is under the mouse ("Downloads"), and finds it again later
#pragma once
#include <windows.h>
#include <stdint.h>

#define SOFA extern "C" __declspec(dllexport)

// size 0 means the screen cannot be seen right now (lock screen or a Windows permission prompt).
// size -1 means the screen changed its size or its graphics chip: stop this capture and start a new one.
typedef void(__stdcall* VideoCallback)(void* user, const uint8_t* data, int size, int64_t timeUs, int key);
typedef void(__stdcall* PictureCallback)(void* user, const uint8_t* bgra, int width, int height, int stride);

struct CaptureInfo { int width, height, screenX, screenY, screenWidth, screenHeight, hardware; wchar_t encoder[128]; };

SOFA void* __stdcall SofaCaptureStart(int monitor, int maxWidth, int fps, int bitrate, VideoCallback callback, void* user, CaptureInfo* info);
// For tests: started with monitor -1, it films nothing and sends the pictures it is given (maxWidth wide, 16:9).
SOFA void __stdcall SofaCaptureFeed(void* capture, const uint8_t* bgra);
SOFA void __stdcall SofaCaptureKeyframe(void* capture);
SOFA void __stdcall SofaCaptureBitrate(void* capture, int bitrate);
SOFA void __stdcall SofaCaptureStop(void* capture);

SOFA void* __stdcall SofaDecoderStart(PictureCallback callback, void* user);
SOFA int __stdcall SofaDecoderPush(void* decoder, const uint8_t* data, int size, int64_t timeUs);
SOFA void __stdcall SofaDecoderStop(void* decoder);

struct ElementInfo {
  wchar_t name[260], automationId[128], className[128], parentName[128];
  int controlType, isPassword, left, top, right, bottom, matches;
  int64_t window;
};
SOFA int __stdcall SofaElementAt(int x, int y, ElementInfo* info);
SOFA int __stdcall SofaFocusedElement(ElementInfo* info);
SOFA int __stdcall SofaFindElement(int64_t window, const ElementInfo* wanted, double relX, double relY, ElementInfo* found);
SOFA int __stdcall SofaElementValue(int64_t window, const wchar_t* name, int controlType, wchar_t* value, int capacity);

// 48000 Hz, two channels, 16 bit.
typedef void(__stdcall* SoundCallback)(void* user, const uint8_t* data, int size);
SOFA void* __stdcall SofaSoundStart(SoundCallback callback, void* user);
SOFA void __stdcall SofaSoundStop(void* sound);
