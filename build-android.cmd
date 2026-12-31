@echo off
rem Builds the Android app with the tools in D:\AndroidTools. Nothing is written to drive C.
setlocal
cd /d "%~dp0android"
if "%ANDROID_TOOLS%"=="" set "ANDROID_TOOLS=D:\AndroidTools"
set "JAVA_HOME=%ANDROID_TOOLS%\jdk"
set "ANDROID_HOME=%ANDROID_TOOLS%\sdk"
set "ANDROID_USER_HOME=%~dp0build\android-home"
rem Extra downloads go to D:\SofaTools. The Android folder is only read, never changed.
if "%LANORA_TOOLS%"=="" set "LANORA_TOOLS=D:\SofaTools"
set "GRADLE_USER_HOME=%LANORA_TOOLS%\gradle"
set "GRADLE_RO_DEP_CACHE=%ANDROID_TOOLS%\gradle-home\caches"
if not exist "%~dp0build\android-home" mkdir "%~dp0build\android-home"
if not exist "%~dp0build\tmp" mkdir "%~dp0build\tmp"
set "TEMP=%~dp0build\tmp" & set "TMP=%~dp0build\tmp"
set "HOMEFIX=%~dp0build\android-home"
set "JAVA_TOOL_OPTIONS=-Duser.home=%HOMEFIX:\=/% -Djava.io.tmpdir=%TEMP:\=/%"
call "%ANDROID_TOOLS%\gradle\bin\gradle.bat" %* || exit /b 1
