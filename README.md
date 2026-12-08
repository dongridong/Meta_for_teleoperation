[한국어](README_KOR.md) | **English**

# Meta_for_teleoperation

Unity app for **Meta Quest**. Streams the HMD, both hands (21 landmarks), both
controllers and the upper body (18 joints) to a PC over TCP, every frame.

```
Meta Quest (APK)  ──TCP :5555 (NDJSON)──▶  PC (subscriber / robot control)
```

## Quick start

| Requirement | Notes |
| --- | --- |
| Unity `6000.2.12f1` + Android Build Support | Install via Unity Hub (bundles JDK/SDK/NDK) |
| `adb` | `sudo apt install adb` |
| Vosk files *(optional, for voice)* | Not in the repo — [how to get them](Assets/Scripts/HandTrackingViz/SETUP.md#8-voice-commands-vosk-offline). Without them only voice commands are off |

```bash
# 1. Build both APKs
UNITY=~/Unity/Hub/Editor/6000.2.12f1/Editor/Unity ./Tools/build_all.sh

# 2. Install (Developer Mode on, USB connected) — either or both
adb install -r Build/Meta_with_hands.apk         # "Meta with hands"
adb install -r Build/Meta_with_controllers.apk   # "Meta with controller"

# 3. Receive on the PC (same Wi-Fi)
python Tools/subscriber.py --host <headset-ip> --port 5555
```

<sub>\*\* Allow the hand / body tracking permissions on first launch.</sub>

## Data schema

One line = one JSON frame:
`timestamp` · `frame` · `hmd` · `hands` · `controllers` · `body` · `mode`

![HMD / controller key mapping](docs/images/meta_keymap.jpg)

![Hand landmark mapping](docs/images/hands_keymap.jpg)

![Body joint mapping](docs/images/body_keymap.png)

**→ Transport, coordinates and every field: [SCHEMA.md](SCHEMA.md)** — a superset of
Galaxy_with_hands, so the same receiver works for both headsets.

## More

- [Control panel & 3D view](docs/CONTROL_PANEL.md)
- [Voice commands](docs/VOICE.md)
- [Verifying the stream](docs/VERIFY.md)
- [Build details](docs/BUILD.md) · [Unity setup](Assets/Scripts/HandTrackingViz/SETUP.md)
- Sister repo: [Galaxy_with_hands](https://github.com/dongridong/Galaxy_with_hands) (Samsung Galaxy XR, same schema)
