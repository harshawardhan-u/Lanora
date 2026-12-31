# Sofa

Do something once on your laptop. Sofa remembers it as a command. Press it on your phone, and your laptop does it again while you watch. When you want the whole laptop, your phone is its mouse pad, keyboard and screen.

"Sofa" is a working name. It is set in `laptop/About.cs` and `android/app/src/main/AndroidManifest.xml`.

## Start

1. Build the app (see **Build** below), then open `Sofa\Sofa.exe`. If Windows asks about the network, press **Allow**.
2. Press **Add your phone or TV** and point the phone's camera at the code. Install the app. Android asks once to allow installing from the browser.
3. Open Sofa on the phone and choose your laptop. If both screens show the same number, say yes on both.
4. On the laptop press **Record a command**, do something, and press **I'm done**.

Phone and laptop must be on the same Wi-Fi. If the phone cannot find the laptop, set that Wi-Fi to **Private network** in Windows. The laptop must be on and unlocked.

## What it can do

| | |
|---|---|
| Commands | Recorded once on the laptop, run from the phone with a live picture |
| Control laptop | Mouse pad, keyboard, special keys, media keys and the live screen. Can be switched off in the laptop's settings |
| Your own layout | Every panel of the control screen can be moved, resized, hidden or made see-through. Upright and sideways are remembered separately |
| Several laptops | One app for all of them. Press the laptop's name at the top, then **Add another laptop** |
| TV | Android TV and Google TV: install the same app, then choose the TV on the phone. The phone becomes the mouse pad |
| Cast to any TV | Press **This phone** next to Commands, then **Cast this phone to a TV**. It opens Android's own list of TVs |
| See the phone on the laptop | Press the phone's name on the laptop. The phone asks every time |

### Mouse pad

| On the pad | On the laptop |
|---|---|
| Slide | Moves the pointer. Slow is exact, fast goes far |
| Tap | Click |
| Two-finger tap | Right click |
| Three-finger tap | Middle click |
| Two fingers slide | Scroll |
| Hold, then slide | Drag |
| Three fingers up, down, sideways | All windows, desktop, next app |

The two buttons under the pad work like real ones: hold one and slide to drag. Touching the picture never clicks. There, two fingers zoom, one finger looks around, and a double tap goes back to following the action.

Some windows run as administrator, for example Task Manager. Windows lets no other program click or type in them, so the phone cannot either. The pointer still moves past them: Sofa gives the focus to the taskbar, and the window stays open.

To arrange the screen, press the last button of the bar. Drag a panel to move it, pull a corner to resize it. The same card has ready-made layouts, pointer speed and see-through.

### Two versions of the phone app

- **home**: the normal one, given to phones by the Add window. The laptop can see the phone, but not click on it.
- **tap**: the laptop can also click and type on the phone. This needs Android's Accessibility permission. Google Play Protect blocks apps downloaded from a browser when they contain it, so this version is installed with a USB cable (`adb install`). It replaces the normal one and keeps the pairing. Then switch on "Sofa" in Android's Accessibility settings.

Hotstar, Netflix and similar apps block their films from being sent from a laptop: the picture would be black. For such commands Sofa offers to open the film in its own app on the phone or TV.

## Safety

- Everything stays on the home Wi-Fi, encrypted. No account, no server.
- A phone can only be added while the Add window is open, with the same number on both screens and a yes on both.
- Passwords are never recorded. Sofa asks for them on the phone when needed.
- If something looks different from when it was recorded, Sofa asks instead of guessing.
- The laptop shows a small bar with a Stop button whenever a phone is watching or moving the mouse. Drag it anywhere, with the mouse or from the phone. It shrinks after 5 seconds and remembers its place. Phones that use the mouse pad can see it, phones that only watch cannot.

## Folders

| Folder | What is in it |
|---|---|
| `laptop/` | Laptop app (C#, WPF) |
| `engine/` | Screen, sound and video (C++) |
| `android/` | Phone and TV app (Kotlin, Compose) |
| `scripts/` | Make the fonts and icons |

The build puts the finished app, with the phone app inside, into `Sofa/`. It is not in this repository.

## Build

Needs Windows 11, Visual Studio 2022 with C++, a JDK, the Android SDK and Gradle. The paths are at the top of `build.cmd`, `build.ps1` and `build-android.cmd`.

The phone app is signed with `android/key/sofa.keystore`, which is private and not in this repository. Make your own once, and keep it safe: phones accept updates only from the same key.

```powershell
mkdir android\key
keytool -genkeypair -keystore android\key\sofa.keystore -alias androiddebugkey -storepass android -keypass android -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Sofa"
```

Then, in PowerShell, from this folder:

```powershell
.\build.cmd engine                                          # video engine
.\build-android.cmd :app:assembleHomeRelease                # phone app (assembleTapRelease for the other version)
copy android\app\build\outputs\apk\home\release\app-home-release.apk build\Sofa.apk
powershell -ExecutionPolicy Bypass -File build.ps1 app      # laptop app, into Sofa\
```

If Sofa is running, the new version is used the next time it starts.

## Tests

| Build | Run | Checks |
|---|---|---|
| `build.ps1 link-test` | `build\LinkTest.exe` | Pairing, strangers, mouse pad, busy laptop, live picture, slow Wi-Fi |
| same | `build\LinkTest.exe guard <report file>` | The mouse pad while a window that runs as administrator is in front. Bring one to the front after starting it |
| `build.ps1 record-test` | `build\RecordTest.exe` | Records "open Downloads" on the real desktop and plays it back |
| same | `build\RecordTest.exe app <Sofa.exe> <folder>` | The same, with the finished app's own buttons |
| same | `build\RecordTest.exe all <Sofa.exe> <folder> <adb.exe>` | Laptop and phone app together, needs an emulator on port 5584 |
| same | `build\RecordTest.exe bar <Sofa.exe> <folder> <adb.exe>` | Six windows opened one after another, and the Stop bar, seen from the phone. Needs the same emulator |

The record tests move the real mouse for a few seconds. They wait until nobody uses the laptop, and never touch a Sofa that is already open. The test copy uses its own ports (47480 and 47482), so the emulator needs `adb reverse tcp:47470 tcp:47480`.

`Sofa.exe --pictures <folder>` draws all windows of the laptop app into pictures.
