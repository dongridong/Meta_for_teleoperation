[한국어](BUILD_KOR.md) | **English** · [← README](../README.md)

# Building the APK

## Required installs (on your machine)

| Requirement | Notes |
| --- | --- |
| **Unity Editor `6000.2.12f1`** | This project's pinned version (install via Unity Hub) |
| **Android Build Support module** | Add to the editor above via the Hub. Bundles OpenJDK + Android SDK/NDK, so nothing else is needed |
| **`adb`** (Android platform-tools) | Needed to install the APK on the device and view logs (not needed for the build itself). On Ubuntu/Debian: `sudo apt install adb`. Alternatively add the copy bundled with Android Build Support (`<Editor>/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb`) to your PATH |

All other project configuration (packages, scenes, XR settings, permissions)
is **included in the repo** and restores automatically when you open the
project in Unity after cloning. After the first package import, check once:
**Project Settings ▸ XR Plug-in Management ▸ Android** — the `OpenXR` loader
plus the `Hand Tracking Subsystem` + `Meta Quest Support` +
`AR Session`/`AR Camera` (Meta) +
`Meta Inside-Out Body Tracking (publisher)` features must be enabled.
(`Tools ▸ Hand Tracking Viz ▸ 3. Full Setup` enables all of them idempotently.)

## How to build

- **Editor menu**: `Build ▸ Android APK` → `Build/<productName>.apk`
- **Batch mode** (no editor UI):
  ```bash
  Unity -quit -batchmode -nographics -projectPath . \
        -buildTarget Android -executeMethod BuildAndroid.Build \
        -output Build/Meta_with_hands.apk
  ```
- **Both APKs at once** (recommended):
  ```bash
  UNITY=~/Unity/Hub/Editor/6000.2.12f1/Editor/Unity ./Tools/build_all.sh
  # → Build/Meta_with_hands.apk        (com.dongridong.metahand,       "Meta with hands")
  # → Build/Meta_with_controllers.apk  (com.dongridong.metacontroller, "Meta with controller")
  ```
  The two APKs have different package names, so they install **side by side**
  on the headset, where they appear as **Meta with hands** and
  **Meta with controller** (the `productName`; the APK file names stay
  underscored). Product identity is injected via build arguments
  (`-productName` / `-applicationIdentifier`) and restored after the build,
  so `ProjectSettings.asset` never gets dirty.

  The one **behavioural** difference is `-handVisualization off`, passed only to
  the controller build: it compiles the on-device hand skeleton/landmark
  rendering out of that APK. Hand tracking itself stays enabled, so the Quest
  runtime still switches to hands whenever a controller is put down or loses
  tracking — without this, a hand skeleton would pop up over passthrough
  mid-session in the controller app.

  **The published data is identical in both APKs.** `hands`, `controllers` and
  `body` are streamed the same way regardless of the variant (see
  [SCHEMA.md](../SCHEMA.md)); `-handVisualization` only affects what is drawn on
  the headset.

## Installing on the device

1. Enable **Developer Mode** on the Quest (via the Meta Horizon mobile app),
   have `adb` ready on the PC, and connect over USB (or wireless adb).
2. With no signing key configured, a **debug signature is applied
   automatically** → no extra key is needed for sideloading.
   ```bash
   adb install -r Build/Meta_with_hands.apk
   ```
3. On first launch, allow the **hand tracking** and **body tracking** permission
   dialogs. Body tracking stays `tracked: false` until its dialog is accepted,
   then starts publishing on its own — no restart needed.
