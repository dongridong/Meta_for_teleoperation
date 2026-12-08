**한국어** | [English](VOICE.md) · [← README](../README_KOR.md)

# 음성 명령 (모드 전환)

상태 표시 점 바로 아래에 현재 운용 모드가 항상 표시된다.

| 말하기 | 모드 | 화면 표시 | 스트림 `mode.state` |
| --- | --- | --- | --- |
| "hey why"(헤이 와이) → "normal" | 평시 상태 | `state: Normal` | `"normal"` |
| "hey why"(헤이 와이) → "box" | 박스 핸들링 | `state: BOX handling` | `"box"` |

"hey why"를 들으면 표시 줄 옆에 `listening...`이 뜨고, 5초 안에 명령어를 말하면 된다.
"hey why box"처럼 한 번에 말해도 된다. 웨이크 문구 없이 명령어만 말하면 무시한다.
모드는 모든 프레임의 `"mode": {"state", "seq"}`로 제어 프로그램에 전달된다
([SCHEMA_KOR.md](../SCHEMA_KOR.md#mode--운용-모드-음성-명령)). `Tools/subscriber.py`는 명령이
들어올 때마다 `MODE -> box (seq n)`을 출력한다.

음성 인식은 헤드셋 안에서 오프라인으로 동작한다(Vosk). 빌드 전에 `libvosk.so`와 모델
zip을 받아 넣어야 한다. 용량이 커서 저장소에는 없다. 받는 방법은
[SETUP.md §8](../Assets/Scripts/HandTrackingViz/SETUP.md)에 있다. 첫 실행 때 마이크 권한을
묻는다. `PosePublisher`의 `enableVoiceCommands`로 끌 수 있다.
