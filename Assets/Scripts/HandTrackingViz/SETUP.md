# Hand Landmark + Passthrough Visualization — Setup Guide

This adds hand-tracking visualization on top of Quest 3 passthrough:

- **Passthrough** background (camera feed).
- **21 MediaPipe landmarks** per hand — spheres (joints) + lines (bones), colored per hand
  (right = cyan, left = magenta).
- **Palm middle pose** drawn as a coordinate frame (X = red, Y = green, Z = blue, 5 cm axes).

All poses are computed in **unity_world** (left-handed, Y-up, quaternion order x,y,z,w).

> Scope: this task is **visualization only**. No ZMQ / networking. The calculation code
> (`HandLandmarkProvider`) is deliberately separated from rendering so it can be reused by the
> future publish stage.

---

## 1. Files added

```
Assets/Scripts/HandTrackingViz/
  HandTrackingViz.asmdef      # assembly def; references Unity.XR.Hands
  HandLandmarkData.cs         # data types + MediaPipe<->OpenXR mapping + bone list
  HandLandmarkProvider.cs     # REUSABLE calc: OpenXR joints -> unity_world landmarks + palm pose
  HandVisual.cs               # rendering of one hand (spheres, bones, palm axes)
  HandVisualizer.cs           # MonoBehaviour that ties calc + rendering together
  PassthroughSetup.cs         # makes the camera transparent for passthrough
```

`Packages/manifest.json` was updated with the XR packages listed below.

---

## 2. Install / verify packages

Open **Window ▸ Package Manager** and confirm these resolve (versions may auto-adjust to what is
compatible with Unity 6000.2.12f1 — that is expected, let Package Manager pick):

- `com.unity.xr.openxr` (OpenXR Plugin)
- `com.unity.xr.hands` (XR Hands — OpenXR hand tracking, provides `XRHandJointID.Palm`)
- `com.unity.xr.arfoundation` (AR Foundation)
- `com.unity.xr.meta-openxr` (Unity Meta OpenXR — Quest passthrough support)
- `com.unity.xr.management`

If a version in `manifest.json` fails to resolve, delete just that version string and install the
package from Package Manager; it will write the correct version back.

---

## 3. XR Plug-in Management (Project Settings)

**Edit ▸ Project Settings ▸ XR Plug-in Management**

1. Install XR Plug-in Management if prompted.
2. Under the **Android** tab, enable **OpenXR**.
3. Open **XR Plug-in Management ▸ OpenXR** (Android tab):
   - **Interaction Profiles**: add *Oculus Touch Controller Profile* (or your preferred profile).
   - **OpenXR Feature Groups**: enable **Meta Quest** (from `com.unity.xr.meta-openxr`).
   - **Enabled features** — turn ON:
     - **Hand Tracking Subsystem** (Unity XR Hands / `XR_EXT_hand_tracking`).
     - **Meta Hand Tracking Aim** (optional).
     - **Meta Quest: Passthrough** (or "Passthrough" feature under the Meta group).
4. Resolve any yellow/red validation issues via the **Fix All** button in the OpenXR settings.

---

## 4–6. Automated setup (one click)

Editor automation was added under `Assets/Editor/HandTrackingViz/`. After the packages import
(section 2), use the menu:

- **Tools ▸ Hand Tracking Viz ▸ Setup Everything (Scene + Android)** — does both steps below, or run
  them individually:
  - **1. Setup Scene** — creates the XR Origin rig (HMD-tracked camera), makes the camera transparent
    for passthrough (adds `PassthroughSetup`), removes the stray default Main Camera, and creates a
    `HandVisualizer` with **Tracking Origin** already wired to the XR Origin.
  - **2. Configure Android Player Settings** — switches platform to Android, sets IL2CPP + ARM64,
    min SDK 32, and Linear color space.

The hand-tracking Android permission (`com.oculus.permission.HAND_TRACKING`) and the
`oculus.software.handtracking` feature are injected automatically at build time by
`HandTrackingHandPermissionPostprocessor` — no manual AndroidManifest editing needed.

`HandVisualizer` defaults: right = cyan, left = magenta, **Axis Length** = 0.05 (5 cm),
**Palm Pose Source** = `OpenXRPalmJoint` (uses `XR_HAND_JOINT_PALM_EXT`; switch to `WristAndMiddleMcp`
for the wrist+middle-MCP definition). Spheres, bone lines and palm axes are created procedurally, so
nothing else needs wiring.

`HandVisualizer` is compiled out of the controller APK (`-handVisualization off`, see
`Assets/Editor/BuildAndroid.cs`): hand tracking stays on there, so without it the skeleton would
appear whenever a controller is put down. That switch affects rendering only — `PoseFramePublisher`
publishes the hands identically in both builds.

> Still manual (Unity has no stable public API for it): enable the OpenXR features in
> **Project Settings ▸ XR Plug-in Management ▸ OpenXR (Android)** — the **Meta Quest** feature group,
> **Hand Tracking Subsystem**, and **Passthrough**. See section 3.

---

## 7. Coordinate-system notes (for future publish)

- Everything the provider outputs is in **unity_world**: left-handed, Y-up.
- Rotations are Unity `Quaternion`, memory order **(x, y, z, w)** — the same order the publisher expects.
- Landmarks follow the **MediaPipe 21** ordering (see `HandLandmark` enum). The OpenXR→MediaPipe
  joint mapping and the bone-connection list live in `HandLandmarkMapping`.
- Palm pose definition is documented inline in `HandLandmarkProvider.PalmPoseSource`.
- The palm coordinate frame is drawn in unity_world, so you can visually compare it against whatever
  pose the publish stage emits later.

To reuse for publishing later: call `HandLandmarkProvider.TryUpdate(side, trackingOrigin, frame)`
and read `frame.positions` / `frame.rotations` / `frame.palmPose` — no rendering involved.

---

## 8. Voice commands (Vosk, offline)

`VoiceCommandListener` switches the operator mode by voice: say **"hey why"** (헤이 와이), then
within 5 s **"normal"** or **"box"** ("hey why box" in one breath works too). The mode is shown under
the status dots (`state: Normal` / `state: BOX handling`) and published as `"mode"` in every frame
(SCHEMA.md). `PoseFramePublisher` adds the listener at runtime (`enableVoiceCommands`); add the
component to its GameObject yourself to change the phrases or the model in the Inspector.

Recognition runs entirely on the headset with [Vosk](https://alphacephei.com/vosk/). Two files are
needed and are **not in the repo** (`.gitignore`d — they are large binaries):

| File | Put it at | Where it comes from |
| --- | --- | --- |
| `libvosk.so` (arm64) | `Assets/Plugins/Android/libs/arm64-v8a/libvosk.so` | Maven Central `com.alphacephei:vosk-android` AAR (e.g. `vosk-android-0.3.47.aar`) — it is a zip; take `jni/arm64-v8a/libvosk.so` |
| `vosk-model-small-en-us-0.15.zip` (~40 MB) | `Assets/StreamingAssets/Vosk/` — **keep it zipped** | <https://alphacephei.com/vosk/models> |

```bash
# from the project root
mkdir -p Assets/Plugins/Android/libs/arm64-v8a Assets/StreamingAssets/Vosk
curl -LO https://repo1.maven.org/maven2/com/alphacephei/vosk-android/0.3.47/vosk-android-0.3.47.aar
unzip -j vosk-android-0.3.47.aar jni/arm64-v8a/libvosk.so -d Assets/Plugins/Android/libs/arm64-v8a/
curl -L -o Assets/StreamingAssets/Vosk/vosk-model-small-en-us-0.15.zip \
  https://alphacephei.com/vosk/models/vosk-model-small-en-us-0.15.zip
```

Then in Unity select `libvosk.so` and check the Inspector: **Android** ticked, **CPU = ARM64**.

Notes:

- The English model is used on purpose: "헤이 와이" is "hey why" to it, and "normal" / "box" are
  ordinary English words. Recognition is limited to a grammar of exactly these phrases, so ordinary
  speech does not trigger anything. For a Korean model (`vosk-model-small-ko-0.22`), set
  `modelZip` and the phrases in the Inspector; every word must be in that model's vocabulary.
- The model is unpacked to `persistentDataPath` on first launch (a few seconds, `voice: unpacking
  model` under the dots). Changing `modelZip` unpacks the new one.
- The microphone permission (`RECORD_AUDIO`) is added to the manifest by Unity and asked for at
  first launch.
- In the Editor voice is off (`voice: headset only`). When something is missing on the headset the
  line under the dots says why — e.g. `voice off: libvosk.so missing`,
  `voice off: model missing: StreamingAssets/Vosk/...` — and the stream keeps running with
  `"mode": {"state": "normal", "seq": 0}`.
