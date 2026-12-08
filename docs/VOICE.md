[한국어](VOICE_KOR.md) | **English** · [← README](../README.md)

# Voice commands (mode switch)

The current operator mode is always shown right under the status dots.

| Say | Mode | Shown | Stream `mode.state` |
| --- | --- | --- | --- |
| "hey why" (헤이 와이) → "normal" | default (평시) | `state: Normal` | `"normal"` |
| "hey why" (헤이 와이) → "box" | box handling | `state: BOX handling` | `"box"` |

After "hey why", `listening...` appears next to the line; say the command within 5 s. "hey why box"
in one breath works too. A command word without the wake phrase is ignored. The mode reaches the
control program as `"mode": {"state", "seq"}` in every frame ([SCHEMA.md](../SCHEMA.md#mode--operator-mode-voice-command));
`Tools/subscriber.py` prints `MODE -> box (seq n)` for each command.

Recognition runs offline on the headset (Vosk). `libvosk.so` and the model zip must be fetched
before building — they are large and not in the repo; see
[SETUP.md §8](../Assets/Scripts/HandTrackingViz/SETUP.md). The microphone permission is asked at first
launch. Turn it off with `enableVoiceCommands` on `PosePublisher`.
