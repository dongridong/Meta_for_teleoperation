**한국어** | [English](README.md)

# Meta_for_teleoperation

**Meta Quest**용 Unity 앱. HMD·양손(21 landmark)·양쪽 컨트롤러·상체(18관절)를
매 프레임 TCP로 PC에 스트리밍한다.

```
Meta Quest (APK)  ──TCP :5555 (NDJSON)──▶  PC (subscriber / 로봇 제어)
```

## 빠른 시작

| 필요한 것 | 비고 |
| --- | --- |
| Unity `6000.2.12f1` + Android Build Support | Unity Hub로 설치 (JDK/SDK/NDK 포함) |
| `adb` | `sudo apt install adb` |

```bash
# 1. 두 APK 빌드
UNITY=~/Unity/Hub/Editor/6000.2.12f1/Editor/Unity ./Tools/build_all.sh

# 2. 설치 (개발자 모드, USB 연결) — 하나만 또는 둘 다
adb install -r Build/Meta_with_hands.apk         # "Meta with hands"
adb install -r Build/Meta_with_controllers.apk   # "Meta with controller"

# 3. PC에서 수신 (같은 Wi-Fi)
python Tools/subscriber.py --host <헤드셋IP> --port 5555
```

두 APK는 나란히 설치되고 **보내는 데이터도 동일**하다. 컨트롤러 빌드는 헤드셋 화면에
손 스켈레톤만 그리지 않는다. 헤드셋 IP는 헤드셋의 톱니바퀴 패널에서 **IP** 스위치를
켜면 보인다. 첫 실행 때 손·바디 트래킹 권한을 허용한다.

## 데이터 스키마

한 줄 = JSON 한 프레임:
`timestamp` · `frame` · `hmd` · `hands` · `controllers` · `body` · `mode`

![HMD / 컨트롤러 키 매핑](docs/images/meta_keymap.jpg)

![손 랜드마크 매핑](docs/images/hands_keymap.jpg)

![바디 관절 매핑](docs/images/body_keymap.png)

**→ 전송 방식, 좌표계, 전체 필드: [SCHEMA_KOR.md](SCHEMA_KOR.md)** — Galaxy_with_hands
스키마의 상위 집합이라 같은 수신 코드를 두 헤드셋에 그대로 쓸 수 있다.

## 코드 구성

| 파일 | 역할 |
| --- | --- |
| `PoseFramePublisher.cs` | TCP 서버, 프레임별 송신 루프 |
| `PoseSnapshot.cs` | 프레임 → JSON |
| `HandLandmarkProvider.cs` | 손 21 landmark |
| `BodyTrackingFeature.cs` · `BodyLandmarkProvider.cs` | 상체 18관절 (OpenXR) |
| `ControllerSampler.cs` | 컨트롤러 pose / 버튼 |
| `VoiceCommandListener.cs` · `OperatorMode.cs` | 음성 모드 전환 (Vosk) |
| `ControlPanel.cs` · `RemoteView.cs` | 톱니바퀴 패널, 3D view |
| `ZedStream/*` | WHEP 수신, 스테레오 패널 / 어안 돔 |
| `Editor/BuildAndroid.cs` | 빌드 진입점 |
| `Tools/subscriber.py` · `skeleton_viewer.py` · `mock_publisher.py` | 수신, 3D 검증, 가상 헤드셋 |

## 더 보기

- [컨트롤 패널 & 3D view](docs/CONTROL_PANEL_KOR.md)
- [음성 명령](docs/VOICE_KOR.md)
- [스트림 검증](docs/VERIFY_KOR.md)
- [빌드 상세](docs/BUILD_KOR.md) · [Unity 설정](Assets/Scripts/HandTrackingViz/SETUP.md)
- 자매 저장소: [Galaxy_with_hands](https://github.com/dongridong/Galaxy_with_hands) (Samsung Galaxy XR, 같은 스키마)
