@echo off
rem Builds the Windows side. Everything stays inside this folder.
setlocal
cd /d "%~dp0"
set "TMP=%~dp0build\tmp" & set "TEMP=%~dp0build\tmp"
if not exist build\tmp mkdir build\tmp
if not exist build\obj mkdir build\obj
if "%VSROOT%"=="" set "VSROOT=D:\VS2022\Product"
if not defined VSCMD_VER call "%VSROOT%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul || exit /b 1
if "%1"=="app" goto app
cl /nologo /std:c++17 /O2 /EHsc /MT /W3 /DUNICODE /D_UNICODE /DNOMINMAX_OFF /Fobuild\obj\ /LD engine\capture.cpp engine\elements.cpp engine\sound.cpp /Fe:build\LanoraEngine.dll /link /IMPLIB:build\obj\LanoraEngine.lib d3d11.lib dxgi.lib mfplat.lib mf.lib mfuuid.lib wmcodecdspuuid.lib strmiids.lib ole32.lib oleaut32.lib user32.lib uiautomationcore.lib || exit /b 1
if "%1"=="test" cl /nologo /std:c++17 /O2 /EHsc /MT /DUNICODE /Fobuild\obj\ engine\test.cpp build\obj\LanoraEngine.lib user32.lib gdi32.lib /Fe:build\engine-test.exe || exit /b 1
if "%1"=="engine" exit /b 0
if "%1"=="test" exit /b 0
:app
echo engine ready
