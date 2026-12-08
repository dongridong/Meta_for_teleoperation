[한국어](VERIFY_KOR.md) | **English** · [← README](../README.md)

# Verifying the stream on a real headset

`Tools/skeleton_viewer.py` draws the whole published state in 3D — body skeleton,
both hands, HMD and controllers — and checks it against invariants live. Standard
library only (tkinter); no numpy, no matplotlib.

```bash
python Tools/skeleton_viewer.py --host <headset-ip> --port 5555
```

Watching the skeleton follow you proves less than it looks: a wrong quaternion
basis change or a swapped joint index still produces something that moves with
you. So the side panel tracks quantities that must be **constant** and reports
how far each one drifted (`spread`):

| Check | What a bad reading means |
| --- | --- |
| Upper arm / forearm / shoulder span | A skeleton is rigid. Growing spread while you move ⇒ those joints are not the joints we think they are |
| `body↔hand` (wrist twist ↔ hand landmark 0) | These should coincide, per SCHEMA.md. A large or erratic gap ⇒ the joint mapping or the seam claim is wrong |
| `body↔hmd`, `body↔ctrl` | Not zero, but must be **stable** — a wandering value means the sources are not in one frame |
| Quaternion norm | Must be 1.000; anything else means rotations are being corrupted on the wire |
| Arm chain A vs B | Decides empirically whether the parent order really is `CHEST → SCAPULA → SHOULDER → ARM_UPPER`, the one part of SCHEMA.md not confirmed against an OpenXR header |

Controls: left-drag orbit, wheel zoom, right-drag pan, `a` per-joint axis triads,
`r` reset, `space` pause, `q` quit.

**Test it without a headset first.** `Tools/mock_publisher.py` serves the same
wire format from a rigid animated model, so every check must read ~0 cm:

```bash
python Tools/mock_publisher.py --port 5556
python Tools/skeleton_viewer.py --host 127.0.0.1 --port 5556
```

That is your known-good baseline: all "ok" on the mock but drift on the headset
points at the device data, not the viewer. `--fault stretch|nonunit|swap` breaks
one thing on purpose so you can watch each check actually fire before trusting it.
