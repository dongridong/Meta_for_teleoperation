**한국어** | [English](BUILD.md) · [← README](../README_KOR.md)

# APK 빌드

## 필수 설치 (머신에 직접)

| 필요한 것 | 비고 |
| --- | --- |
| **Unity Editor `6000.2.12f1`** | 이 프로젝트의 고정 버전 (Unity Hub로 설치) |
| **Android Build Support 모듈** | 위 에디터에 Hub로 추가. OpenJDK + Android SDK/NDK가 번들되므로 별도 설치 불필요 |
| **`adb`** (Android platform-tools) | APK를 기기에 설치하고 로그를 보는 데 필요 (빌드 자체에는 불필요). Ubuntu/Debian은 `sudo apt install adb`. Android Build Support에 번들된 `<Editor>/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb`를 PATH에 추가해 써도 된다 |

그 외 프로젝트 설정(패키지, 씬, XR 설정, 권한)은 **전부 repo에 포함**돼 있어 클론 후
Unity로 열면 자동 복원된다. 첫 오픈 시 패키지 임포트가 끝나면 한 번만 확인:
**Project Settings ▸ XR Plug-in Management ▸ Android**에서 `OpenXR` 로더와
`Hand Tracking Subsystem` + `Meta Quest Support` + `AR Session`/`AR Camera`(Meta)
+ `Meta Inside-Out Body Tracking (publisher)` 기능이 켜져 있는지.
(`Tools ▸ Hand Tracking Viz ▸ 3. Full Setup`이 이들을 멱등하게 모두 켜준다.)

## 빌드 방법

- **에디터 메뉴**: `Build ▸ Android APK` → `Build/<productName>.apk`
- **배치 모드** (에디터 UI 없이):
  ```bash
  Unity -quit -batchmode -nographics -projectPath . \
        -buildTarget Android -executeMethod BuildAndroid.Build \
        -output Build/Meta_with_hands.apk
  ```
- **두 APK 한 번에** (권장):
  ```bash
  UNITY=~/Unity/Hub/Editor/6000.2.12f1/Editor/Unity ./Tools/build_all.sh
  # → Build/Meta_with_hands.apk        (com.dongridong.metahand,       "Meta with hands")
  # → Build/Meta_with_controllers.apk  (com.dongridong.metacontroller, "Meta with controller")
  ```
  두 APK는 패키지명이 달라 헤드셋에 **나란히 설치**되고, 앱 이름은 각각
  **Meta with hands** / **Meta with controller**로 표시된다(`productName` 기준.
  APK 파일명은 언더스코어 유지). 제품 정체성은 빌드 인자
  (`-productName` / `-applicationIdentifier`)로 주입되고 빌드 후 원복되므로
  `ProjectSettings.asset`은 더러워지지 않는다.

  **동작상** 유일한 차이는 컨트롤러 빌드에만 넘기는 `-handVisualization off`로,
  해당 APK에서 손 스켈레톤/랜드마크 렌더링을 컴파일 단계에서 제거한다. 손 추적
  자체는 계속 켜져 있으므로 컨트롤러를 내려놓거나 추적이 끊기면 Quest 런타임은
  여전히 손으로 전환하는데, 이 옵션이 없으면 컨트롤러 앱에서 세션 도중 패스스루
  위로 손 뼈대가 튀어나온다.

  **발행되는 데이터는 두 APK가 동일하다.** `hands` / `controllers` / `body`는
  변형과 무관하게 같은 방식으로 스트리밍되며([SCHEMA_KOR.md](../SCHEMA_KOR.md)),
  `-handVisualization`은 헤드셋에 무엇을 그리는지에만 영향을 준다.

## 기기에 설치

1. Quest **개발자 모드** 활성화(Meta Horizon 모바일 앱), PC에 `adb` 준비,
   USB(또는 무선 adb) 연결.
2. 서명은 키 미지정 시 **디버그 서명이 자동 적용** → sideload에 별도 키 불필요.
   ```bash
   adb install -r Build/Meta_with_hands.apk
   ```
3. 첫 실행 시 **손 추적**·**바디 트래킹** 권한 다이얼로그 허용. 바디는 다이얼로그를
   수락하기 전까지 `tracked: false`로 나오다가, 수락하면 재시작 없이 스스로
   발행을 시작한다.
