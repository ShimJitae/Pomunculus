# 🎮 Pomunculus

> 재료를 모아 포션을 만들고, 친구들과 지역 보스를 쓰러뜨려 최종 보스의 결계를 여세요.

---

## 1. 프로젝트 개요

| 항목 | 내용 |
| --- | --- |
| **게임명** | Pomunculus |
| **프로젝트** | 기업협약 프로젝트 2팀 |
| **장르** | 쿼터뷰 협동 액션 · 탐험 · 제작 |
| **한 줄 정의** | 숲, 화산, 설산, 늪을 탐험하며 포션을 제작하고, 지역 보스의 전리품으로 결계를 해제해 최종 보스에 도전하는 게임 |
| **플랫폼** | PC (키보드 & 마우스) |
| **플레이 방식** | 싱글플레이 · 온라인 협동 (방 최대 5명) |
| **링크** | [GitHub Repository](https://github.com/ShimJitae/Pomunculus) |

### 팀원별 담당 영역

| 팀원 | 주요 작업 |
| --- | --- |
| **habin** | 포션 제작 · 레시피 도감 · 제작 기록 · 인벤토리 UI · 튜토리얼 |
| **abcdcode** | 타이틀 · 로비 · 채팅 · 월드 동기화 및 저장 · 지역 스폰 |
| **HaJaeHeon** | 몬스터 및 보스 AI · 공격 패턴 · 엔딩 연출 |
| **KMS** | 플레이어 조작 · 포션 투척 및 효과 · HUD · 플레이어 동기화 |
| **SJT** | 맵 제작 · 월드맵 UI · 계절 연출 · 상태 효과 · 컬링 |

---

## 2. 실행 방법

### 개발 환경

| 항목 | 내용 |
| --- | --- |
| **Unity** | `6000.3.6f1` |
| **언어** | C# |
| **렌더 파이프라인** | URP `17.3.0` |
| **네트워크** | Photon PUN 2 `2.56` · ID 기반 월드 동기화 |
| **주요 패키지** | Input System `1.18.0`, AI Navigation `2.0.9`, Cinemachine `3.1.7`, Addressables `2.8.1` |

### Unity Editor에서 실행

1. 저장소를 클론하고 Unity Hub에서 프로젝트 루트를 `6000.3.6f1`로 엽니다.
2. 누락된 임포트 에셋이 있으면 [임포트 에셋 및 라이선스 안내](#임포트-에셋-및-라이선스-안내)를 참고해 복원합니다.
3. [TitleScene](Assets/Scenes/TitleScene.unity)을 열어 Play를 누른 뒤 새 월드를 만들거나 기존 월드 슬롯을 선택합니다.
4. 온라인 협동을 시작하려면 호스트가 월드에 입장한 뒤 `Esc` 메뉴에서 방을 엽니다. 참가자는 타이틀의 멀티플레이 메뉴에서 공개 방을 선택하거나 방 코드를 입력합니다.

### 조작 키

| 키 | 동작 |
| --- | --- |
| `마우스 우클릭` | 목표 지점으로 이동 |
| `마우스 좌클릭` | 선택한 포션을 커서 방향으로 투척 |
| `왼쪽 Shift` (누르고 있기) | 포션의 투척 궤적과 착탄 범위 미리 보기 |
| `1` · `2` · `3` | 포션 퀵슬롯 선택 |
| `Space` | 회피 |
| `G` | 주변 오브젝트와 상호작용 |
| `Tab` | 월드맵 열기 또는 닫기 |
| `Esc` | 메뉴 열기 또는 닫기 |
| `백틱` | 채팅 열기 |

---

## 3. 핵심 플레이 흐름

```text
타이틀 → 월드 생성·불러오기 또는 멀티플레이 참가 → 숲에서 시작
  → 지역 탐험 → 재료 채집 → 포션 제작·장착 → 포션을 활용한 전투
  → 화산·설산·늪의 지역 보스 처치 → 전리품으로 결계 해제
  → 최종 보스 전투 → 엔딩 → 계속 플레이 또는 타이틀 복귀
```

---

## 4. 주요 기능 목록

| 분류 | 기능 |
| --- | --- |
| **월드 · 탐험** | 숲을 중심으로 화산·설산·늪을 탐험합니다. 날짜가 지나면 계절에 따라 숲의 풍경과 등장 몬스터가 바뀝니다. |
| **채집 · 제작** | 필드와 전투에서 얻은 재료를 조합해 포션을 제작합니다. 인벤토리, 레시피 도감, 제작 기록에서 재료와 포션을 확인할 수 있습니다. |
| **플레이어 · 포션 전투** | NavMesh 기반 클릭 이동, 회피, 포션 조준 및 투척, 피해·회복·상태 효과, 사망 및 부활을 지원합니다. |
| **몬스터 · 보스** | 지역별 몬스터와 보스가 등장합니다. 지역 보스 3종의 전리품을 모아 결계를 열면 최종 보스에 도전할 수 있습니다. |
| **UI** | 체력·스태미나·상태 효과 HUD, 포션 퀵슬롯, 월드맵, 튜토리얼을 제공합니다. |
| **멀티플레이 · 저장** | 공개·비공개 방, 채팅, 월드 슬롯 저장 및 불러오기를 지원합니다. 도중에 참가한 플레이어는 호스트의 월드 스냅샷으로 현재 상태를 동기화합니다. |

---

## 5. 프로젝트 구조

```text
Pomunculus/Assets/
├── 1.habin/                   # 채집 드롭, 튜토리얼, 캐릭터 애니메이션
├── GameData/Scripts/          # 포션 제작, 인벤토리, 레시피 도감 및 제작 기록
├── abcdcode/Script/           # 로비, 월드 저장 및 동기화, 지역 스폰
├── HaJaeHeon/Scripts/         # 몬스터 및 보스, 공격 패턴, 엔딩
├── KMS/
│   ├── Input/                 # PlayerControls 입력 설정
│   └── Scripts/               # 플레이어 FSM, 포션 투척 및 효과, HUD
├── SJT/
│   ├── 02_Scripts/            # 상태 효과, 월드맵, 계절 연출, 컬링
│   ├── 03_Prefabs/            # 월드 지형·환경 및 상태 효과 프리팹
│   └── 05_Scenes/             # 맵 제작 및 지역 샘플 씬
└── Scenes/                    # 타이틀과 게임 실행 씬
```

### 주요 씬

| 씬 | 역할 |
| --- | --- |
| [`TitleScene`](Assets/Scenes/TitleScene.unity) | 월드 생성 및 선택, 멀티플레이 방 검색 및 참가 |
| [`IntegrationTestScene`](Assets/Scenes/IntegrationTestScene.unity) | 월드 탐험, 채집, 제작, 전투가 진행되는 게임 씬 |
| [`MainGameScene`](Assets/SJT/05_Scenes/MainGameScene.unity) | 맵 제작용 통합 씬 |
| [`MapMaking/`](Assets/SJT/05_Scenes/MapMaking) | Forest, Volcano, Snowy Mountain, Swamp 등 지역별 샘플 씬 |

빌드에는 `TitleScene`과 `IntegrationTestScene`이 활성화되어 있습니다. [빌드 씬 설정](ProjectSettings/EditorBuildSettings.asset)

---

## 6. 멀티 연동 가이드

[월드 인터페이스](Assets/abcdcode/Script/Interface)는 오브젝트 ID로 동기화 대상과 RPC 호출 대상을 찾는 데 사용합니다.

| 인터페이스 | 사용 기준 |
| --- | --- |
| [`IWorldObj`](Assets/abcdcode/Script/Interface/IWorldObj.cs) | 멀티플레이에서 생성·동기화할 월드 오브젝트가 구현합니다. `ID`는 저장과 네트워크에서 오브젝트를 식별하고, `PrefabId`는 생성할 프리팹을 식별합니다. |
| [`IPlayerObj`](Assets/abcdcode/Script/Interface/IPlayerObj.cs) | 플레이어 전용입니다. `Owner`에 Photon의 `ActorNumber`를 사용해 소유자를 구분합니다. |
| [`IWorldRPC`](Assets/abcdcode/Script/Interface/IWorldRPC.cs) | 월드 오브젝트에 RPC가 필요할 때 사용합니다. `SendRPC`로 전송하면 수신 측에서 같은 ID를 가진 오브젝트의 `ReceiveRPC`가 호출됩니다. |
| [`ITMPWorldObj`](Assets/abcdcode/Script/Interface/ITMPWorldObj.cs) | 포션 투사체처럼 저장할 필요가 없는 임시 오브젝트에 사용합니다. 월드 저장·복원에서 제외되며, 멀티플레이 참가 시 월드 스냅샷에는 포함됩니다. |

---

## 임포트 에셋 및 라이선스 안내

- `Assets/Imports/`는 [`.gitignore`](.gitignore)에 등록되어 있습니다. 프로젝트 실행에 필요한 임포트 에셋은 원래 폴더 구조와 `.meta` 파일을 포함해 복원하세요.
- 외부 에셋의 사용과 재배포에는 각 에셋의 라이선스가 적용됩니다.
