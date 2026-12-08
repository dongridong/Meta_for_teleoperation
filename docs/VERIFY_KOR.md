**한국어** | [English](VERIFY.md) · [← README](../README_KOR.md)

# 실기 스트림 검증

`Tools/skeleton_viewer.py`는 발행되는 상태 전체(상체 스켈레톤·양손·HMD·컨트롤러)를
3D로 그리면서 불변식을 실시간으로 검사한다. 표준 라이브러리(tkinter)만 쓰며 numpy·
matplotlib가 필요 없다.

```bash
python Tools/skeleton_viewer.py --host <헤드셋IP> --port 5555
```

스켈레톤이 내 움직임을 따라오는 걸 보는 것만으로는 증명되는 게 적다 — 쿼터니언 기저
변환이 틀렸거나 관절 인덱스가 뒤바뀌어도 "따라 움직이는 무언가"는 그려진다. 그래서
우측 패널은 **상수여야 하는 값**들을 추적하고 각각이 얼마나 흔들렸는지(`spread`)를
보여준다:

| 검사 | 값이 나쁘면 |
| --- | --- |
| 위팔 / 아래팔 / 어깨 너비 | 스켈레톤은 강체다. 움직이는 동안 spread가 커지면 그 두 관절이 우리가 생각한 관절이 아니라는 뜻 |
| `body↔hand` (손목 비틀림 ↔ 손 랜드마크 0) | SCHEMA.md상 같은 위치여야 한다. 크거나 들쭉날쭉하면 관절 매핑 또는 접점 주장이 틀린 것 |
| `body↔hmd`, `body↔ctrl` | 0은 아니지만 **안정적**이어야 한다. 값이 떠돌면 소스들이 같은 프레임에 있지 않다는 뜻 |
| 쿼터니언 norm | 1.000이어야 한다. 아니면 회전이 와이어에서 깨지고 있다 |
| 팔 체인 A vs B | 부모 순서가 정말 `CHEST → SCAPULA → SHOULDER → ARM_UPPER`인지 실측으로 판정 — SCHEMA.md에서 유일하게 OpenXR 헤더로 확증하지 못한 부분 |

조작: 좌드래그 궤도, 휠 줌, 우드래그 팬, `a` 관절 축, `r` 리셋, `space` 일시정지, `q` 종료.

**헤드셋 없이 먼저 시험해 볼 것.** `Tools/mock_publisher.py`가 강체 애니메이션 모델로
같은 와이어 포맷을 내보내므로, 모든 검사가 ~0 cm로 나와야 한다:

```bash
python Tools/mock_publisher.py --port 5556
python Tools/skeleton_viewer.py --host 127.0.0.1 --port 5556
```

이게 기준선이다 — 목에서는 전부 "ok"인데 실기에서 흔들린다면 원인은 뷰어가 아니라
기기 데이터 쪽이다. `--fault stretch|nonunit|swap`은 한 번에 하나씩 일부러 고장을
주입하므로, 각 검사가 실제로 발동하는지 먼저 눈으로 확인하고 신뢰하면 된다.
