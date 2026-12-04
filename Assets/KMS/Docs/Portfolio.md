# Pomunculus — 플레이어 · 포션 시스템 담당

> Unity 신입 클라이언트 개발자 포트폴리오

---

## 0. 프로젝트 개요

| 항목 | 내용 |
|---|---|
| 게임 | 3D 생존 액션, 다양한 포션을 조합해 생존해나가는 싱글기반 멀티플레이 게임 |
| 팀 | 5명, 기획 및 프로그래밍 5인 |
| 기간 | 2026-11-02 ~ 2026-12-08 |
| 담당 | 포션 효과 · 투척과 조준 · 플레이어 조작 · 동기화와 저장 · HUD/UI |
| 환경 | Unity 6 · C# · Photon PUN 2 (자세한 기술은 7장) |

---

## 1. 한눈에 보기

### 30초 소개
> 포션을 던지는 게임에서 **포션 효과 시스템**을 맡았습니다. 피해·상태이상부터 장판, 지연 폭발, 넉백, 소환, 순간이동까지 12종의 효과를 코드 수정 없이 데이터로 조합하게 만들었고, 멀티플레이에서 효과마다 누가 실행할지를 정해 모든 화면에서 착탄이 일어나도 효과는 한 번만 들어가게 했습니다. 이 구조 위에서 석화 패링까지 확장했습니다. 또 플레이어 FSM과 입력 버퍼로 선입력·후딜레이 캔슬 같은 조작감을 만들었고, 조준선과 실제 궤적이 어긋나는 문제는 원인 3가지로 나눠 보정했습니다.

### 구성
| 구분 | 장 | 보여 주는 것 |
|---|---|---|
| **메인 1** | 2. 포션 효과 시스템과 멀티플레이 판정 권한 | 설계 능력, 네트워크 이해 |
| 메인 1의 확장 사례 | 3. 석화 패링 | 구조가 실제로 확장되는지 |
| **메인 2** | 4. 플레이어 FSM과 입력 버퍼 | 클라이언트 기본 설계, 조작감 |
| 기본기 | 5. UI 구조 | 플레이어와 UI 분리 |
| 그 밖 | 6. 트러블슈팅 (조준선 궤적 보정, 병 프리팹 분리) | 문제 해결 과정 |
| 정리 | 7. 사용 기술 | 기술별로 어디에 썼는지 |

각 기능은 **왜 만들었나 → 무엇으로 만들었나 → 다른 방법은 없었나 → 결과** 순서로 요약하고, 자세한 내용은 그 아래에 둔다.

---

## 2. [메인 1] 포션 효과 시스템과 멀티플레이 판정 권한

> - **왜:** 포션 52종의 효과가 제각각이라, 코드 수정 없이 효과를 섞어 포션을 만들어야 했다
> - **기술:** 효과 클래스(`PotionEffect` 상속) + `[SerializeReference]` 리스트 + 커스텀 에디터
> - **다른 방법:** 효과마다 컴포넌트 → 조합마다 프리팹이 늘어 제외 (2-3)
> - **결과:** 효과 12종을 구현해 포션 51종을 데이터로 연결

> `[이미지 필요]` 장판 / 지연 폭발 / 넉백 / 소환 장면을 2×2로 배치 (`Images/PotionEffects.png`)
>
> 설명: 데이터로 조합해 만든 포션 효과들

### 2-1. 효과 하나 = 클래스 하나

```csharp
// PotionEffect — 모든 효과의 부모. 대상 구분은 부모가, 동작은 자식이 맡는다
[Serializable]
public abstract class PotionEffect
{
    [SerializeField] private PotionTargetFlags affectedTargets = PotionTargetFlags.Enemy;
    public bool CanAffect(PotionTargetFlags relation) => (affectedTargets & relation) != 0;
    public abstract void Apply(in PotionHitContext context);          // 범위 안 대상마다
    public virtual void OnImpact(in PotionImpactContext context) { }  // 착탄 시 한 번
}
```

```csharp
// DamagePotionEffect (발췌) — 새 효과는 상속해서 필드와 동작만 쓴다
[Serializable]
public class DamagePotionEffect : PotionEffect
{
    [SerializeField] private int amount = 5;
    public override void Apply(in PotionHitContext context)
        => context.Damageable?.TakeDamage(amount, context.ImpactPoint);
}
```

- 효과는 자기 수치(필드)와 동작(`Apply`/`OnImpact`)만 가진다. 투사체는 효과 목록을 돌며 호출만 하므로 효과 종류를 모른다.
- 대상(본인 / 아군 / 적 / 채집물)은 부모의 `affectedTargets`로 효과마다 고른다. 같은 회복 효과도 회복 포션은 "나 + 아군", 약초 포션은 "전부"로 다르게 준다.

### 2-2. `SerializeReference`로 인스펙터에서 조합

| ① 효과 선택 | ② 대상·수치 설정 | ③ 게임에서 적용 |
|---|---|---|
| `[이미지 필요]` [효과 추가] 메뉴가 열린 화면 (`Images/Inspector_AddEffect.png`) | `[이미지 필요]` 효과를 두 개 이상 넣고 대상과 수치를 설정한 화면 (`Images/Inspector_Settings.png`) | `[이미지 필요]` 그 포션을 던져 효과가 적용된 화면 (`Images/Inspector_InGame.png`) |
| 필요한 효과를 골라 추가한다 | 대상과 수치를 포션별로 정한다 | 코드 작성 없이 바로 적용된다 |

```csharp
// PotionData — 종류가 다른 효과를 한 리스트에 저장한다
[SerializeReference] private List<PotionEffect> effects = new List<PotionEffect>();

// PotionDataEditor — PotionEffect를 상속한 클래스를 모두 찾아 [효과 추가] 메뉴에 넣는다
foreach (Type type in TypeCache.GetTypesDerivedFrom<PotionEffect>())
{
    if (type.IsAbstract) continue;
    menu.AddItem(new GUIContent(ObjectNames.NicifyVariableName(type.Name)), false, () => AddEffect(type));
}
```

- 부모 타입 리스트를 `[SerializeField]`로 저장하면 자식 클래스의 필드가 남지 않는다. `[SerializeReference]`는 실제 타입과 필드를 함께 저장한다.
- 메뉴에서 고르면 `Activator.CreateInstance`로 새 효과 객체를 만들어 넣는다. 새 효과는 **클래스만 추가하면 메뉴에 자동으로 나타난다.**
- 장판·지연 폭발은 안에 효과 리스트를 다시 가진다. 장판 안에 장판을 넣는 재귀는 `[PotionEffectPicker(allowSpawn: false)]`로 메뉴에서 막았다.

### 2-3. 효과마다 컴포넌트를 붙이는 방식과 비교

컴포넌트 방식은 효과를 `MonoBehaviour`로 만들어 포션 프리팹에 붙이는 방식이다.

| 항목 | 효과마다 컴포넌트 | `SerializeReference` (채택) |
|---|---|---|
| 효과를 두는 곳 | 포션 프리팹 | 포션 데이터(SO) |
| 새 포션 추가 | 효과 조합마다 프리팹을 만든다 | 데이터만 만들고 프리팹은 재사용한다 |
| 던질 때 | 프리팹과 함께 효과도 복제된다 | 데이터의 효과 객체를 함께 쓴다 |
| 효과 안의 효과 | 자식 오브젝트나 참조로 따로 엮는다 | 리스트를 중첩한다 |
| 인스펙터 | Add Component를 그대로 쓴다 | 커스텀 에디터가 필요하다 |
| 클래스 이름 변경 | 스크립트 GUID로 연결돼 안전하다 | `[MovedFrom]`이 필요하다 |

- 포션 52종이 투사체 프리팹 23개를 나눠 쓴다. 컴포넌트 방식이면 효과 조합마다 프리팹이 늘고, 던지기용·줍기용 프리팹 양쪽에 같은 효과를 붙여야 한다.
- 던질 때 네트워크로 보내는 것은 포션 Id뿐이다. 효과가 Id로 찾는 데이터 안에 있으므로 모든 화면이 같은 효과를 얻는다.
- 성능 차이는 이 규모(효과 122개, 약 118KB)에서 작다. 고른 이유는 성능보다 **포션을 만드는 작업량**이다.
- 대신 효과 객체를 모든 투사체가 함께 쓰므로, 효과 안에 실행 중 상태를 두지 않는다.

<details>
<summary><b>2-4. 적용 순서</b></summary>

```csharp
// PotionEffect.ApplyAll — 피해는 나머지 효과를 모두 적용한 뒤에 준다
foreach (PotionEffect effect in effects)
    if (effect != null && effect is not DamagePotionEffect && effect.CanAffect(relation))
        effect.Apply(context);

foreach (PotionEffect effect in effects)
    if (effect is DamagePotionEffect && effect.CanAffect(relation))
        effect.Apply(context);
```

- 피해를 먼저 주면 대상이 죽은 뒤라 상태이상이 걸리지 않는다. 그러면 "불에 탄 채집물은 숯을 떨어뜨린다" 같은 드롭이 동작하지 않는다.

</details>

### 2-5. 멀티플레이: 대상마다 결정권자는 하나

- **왜:** 착탄은 모든 화면에서 일어나므로, 화면마다 효과를 적용하면 피해가 인원수만큼 들어간다
- **기술:** 대상마다 결정권자를 하나로 정하고 그 화면에서만 적용 (플레이어 = 소유자, 적 = 방장)
- **다른 방법:** 네트워크 투사체 / 방장 판정 / 던진 사람 판정 → 아래 "판정 방식 비교"
- **결과:** 착탄은 모든 화면에서 보이고 효과는 한 번만 들어간다

| 대상 | 결정권자 | 다른 클라이언트가 하는 일 |
|---|---|---|
| 플레이어 HP·보호막·상태이상 | 그 플레이어의 소유자 | 피해·회복·보호막을 요청만 한다 |
| 적 | 방장 | 연출만 한다 |
| 바닥 아이템 | 방장 | 줍기를 요청만 한다 |

이 원칙을 효과에도 적용해 **착탄은 모든 화면에서, 효과는 결정권자 화면에서만** 일어난다.

> `[이미지 필요]` 같은 순간의 두 플레이어 화면을 나란히 배치 (`Images/Multiplayer_Impact.png`)
>
> 설명: 착탄은 두 화면에서 모두 보이고 피해는 한 번만 들어간다

| 효과 | 실행 주체 | 이유 |
|---|---|---|
| 피해·회복·상태이상·넉백 | 대상의 결정권자 | 효과는 한 번만 들어가야 한다 |
| 장판·지연 폭발 | 생성은 모든 화면, 틱 효과는 결정권자 | 범위 표시는 모두가 봐야 한다 |
| 소환 | 방장이 생성해 전파 | 생성·삭제 권한이 방장에게 있다 |
| 순간이동 | 던진 사람의 소유자 화면 | 위치는 소유자가 정한다 |
| 넉백된 바닥 아이템 | 방장이 시작·도착점을 전파 | 화면마다 물리 결과가 다르다 |

```csharp
// PotionTargeting (발췌) — 이 클라이언트가 대상의 결정권자인지 확인한다
public static bool HasAuthority(Entity entity)
{
    if (!PhotonNetwork.InRoom) return true;
    if (entity is PlayerFSM player) return player.IsMine;
    return PhotonNetwork.IsMasterClient;
}
```

- 대상마다 부르는 `Apply`는 부르기 전에 이 함수로 거르므로, 효과 클래스가 결정권자를 확인하지 않아도 된다.
- 착탄 시 한 번 부르는 `OnImpact`(장판 생성·소환·순간이동)는 모든 화면에서 불리고, 위 표의 실행 주체는 효과가 직접 정한다.

<details>
<summary><b>판정 방식 비교: 왜 대상의 결정권자인가</b></summary>

| 방안 | 장점 | 단점 |
|---|---|---|
| A. 투사체를 네트워크 오브젝트로 | 모든 화면에서 위치가 같다 | 전송량이 늘고 판정 주체는 따로 정해야 한다 |
| B. 방장이 모든 판정 | 결과가 하나로 정해지고 조작에 강하다 | 지연 때문에 피했는데 맞을 수 있다 |
| C. 던진 사람이 판정 | 던진 사람 화면과 결과가 일치한다 | 상대의 무적·보호막을 정확히 모른다 |
| **D. 대상의 결정권자 (채택)** | 무적·보호막이 정확하고 한 번만 적용된다 | 던진 사람 화면과 어긋날 수 있다 |

- D는 소유자가 HP를 정하므로 조작에 약하다. 협동 게임이라 이 부분은 허용했다.
- 지연 문제는 C와 D를 섞어 줄일 수 있다. 던진 사람이 맞은 대상을 정하고, 결정권자가 무적·보호막만 확인하는 방식이다.

</details>

<details>
<summary><b>동기화 세부: 던지기 전송</b></summary>

- 투사체는 네트워크 오브젝트로 만들지 않았다. 던질 때 발사 위치·초기 속도·중력·포션 Id를 한 번 보내고, 각 화면이 같은 궤적을 계산한다.
- 위치 동기화 오브젝트로 만들면 초당 10회 위치를 보내고 생성·삭제도 동기화해야 한다.

</details>

### 2-6. 생성 효과를 셋으로 나누기: 장판 · 로컬 오브젝트 · 네트워크 오브젝트

- **왜:** 착탄 지점에 무언가를 만드는 효과도 필요한 동기화가 다르다. 전부 네트워크로 만들면 전송이 늘고, 전부 로컬로 만들면 몬스터가 화면마다 따로 움직인다
- **기술:** 공통 부모 `SpawnPotionEffect` 아래 세 클래스로 나누고, 누가 만들지는 클래스가 정한다
- **다른 방법:** 효과 하나에 "동기화 여부" 옵션 → 몬스터를 로컬로 만드는 설정 실수를 막기 어려워 제외
- **결과:** 만들 대상에 맞는 효과만 고르면 되고, 잘못 넣은 프리팹은 경고를 남기고 만들지 않는다

| 종류 | 클래스 | 누가 만드나 | 동기화 |
|---|---|---|---|
| 장판 | `ZonePotionEffect`, `DelayedBurstPotionEffect` | 모든 화면이 각자 | 없음. 범위 안 효과는 결정권자 화면에서만 |
| 로컬 오브젝트 | `SpawnObjectPotionEffect` | 모든 화면이 각자 | 없음. 수명이 지나면 각자 지운다 |
| 네트워크 오브젝트 | `SummonPotionEffect` | 방장만 (`WorldManager.Spawn`) | 방장이 생성·삭제를 전파 |

- 부모는 `Apply`를 `sealed`로 막아, 생성 효과가 범위 안 대상 수만큼 반복되지 않게 한다.
- 여러 개를 만들 때는 랜덤 대신 원 위에 같은 간격으로 놓는다. 화면마다 따로 만들어도 위치가 같다.
- 로컬 효과에 네트워크 프리팹(`IWorldObj`)을 넣거나, 소환 효과에 플레이어 프리팹을 넣으면 생성을 막는다.

<details>
<summary><b>2-7. 같은 원칙을 아이템에도: 줍기 · 버리기 (<code>WorldItemPickup</code>)</b></summary>

- **왜:** 바닥 포션은 동기화되지 않았고, 동시에 주우면 둘 다 받을 수 있다
- **기술:** 재료·포션 공통 기반 클래스 `WorldItemPickup`, 요청 → 방장 확정 → 전파
- **다른 방법:** 각자 바로 줍고 알리기 → 동시 줍기에서 중복 획득이 생겨 제외

```mermaid
sequenceDiagram
    participant A as 줍는 클라이언트
    participant M as 방장
    A->>M: Pickup(actor)
    M->>M: isPickedUp 확인 (먼저 온 요청만)
    M->>A: GrantItem(itemId, amount)
    M->>M: Despawn (모든 화면에 반영)
    A->>A: 인벤토리 추가 + 획득 알림
```

| 기능 | 처리 |
|---|---|
| 동시 줍기 | 방장이 먼저 온 요청 하나만 확정한다 |
| 버리기 · 사망 드롭 | 궤적을 생성 데이터에 담아 모든 화면이 같은 포물선을 그린다 |
| 중간에 들어온 플레이어 | 스냅샷의 남은 비행 시간으로 이어서 날아간다 |
| 버리자마자 다시 줍기 | 버린 사람만 일정 시간 줍지 못하게 잠근다 |
| 바닥 뚫림 | 5m 이상 떨어지면 땅이나 NavMesh 위로 되돌린다 |

저장과 동기화도 같은 방식으로 넓혔다. HP·보호막·인벤토리·포션 장착 상태·발견한 레시피·제작 기록을 소유자가 저장하고 불러오며, 바뀔 때 다른 클라이언트에 전파한다.

</details>

### 결과
- 효과 12종(피해, 회복, 보호막, 상태이상, 채집 강화, 넉백/끌어당기기, 순간이동, 귀환, 장판, 지연 폭발, 오브젝트 생성, 소환)을 구현했다.
- 게임 포션 52종 중 **51종의 효과를 데이터로 연결**했다. 나머지 1종은 기본 피해만 주는 빈 병이고, 11/13에 연결된 포션은 1종이었다.
- 효과 12종이 모두 실제 포션에 쓰인다. 새 효과는 테스트 포션 15종으로 검증했다.
- 새 효과는 클래스 하나만 추가하면 인스펙터 메뉴에 나타나고, 포션은 코드 작성 없이 데이터로 조합한다.
- 이 구조 위에서 석화 패링(3장)을 만들었다. 효과 클래스를 고치지 않고 석화 상태이상에 플래그를 더했다.

---

## 3. [확장 사례] 석화 패링: 포션 타이밍으로 적 공격 되받아치기

> - **왜:** 회피 말고도 적 공격에 대응할 수단으로, 포션 타이밍으로 공격을 되받아친다
> - **기술:** 상태이상 플래그 `CanParry` + 적 공격을 수집 → 판정 → 적용으로 분리 + 그로기 상태이상
> - **다른 방법:** 피해를 준 뒤 되돌리기 → 이미 죽은 대상은 되돌릴 수 없어 제외
> - **결과:** 석화 0.2초 안에 닿은 공격을 통째로 취소하고, 적을 1.5초 그로기로 만듦

| ① 공격 직전 석화 | ② 공격 취소 | ③ 그로기 |
|---|---|---|
| `[이미지 필요]` 적 공격이 닿기 직전 석화된 화면 (`Images/Parry_Petrify.png`) | `[이미지 필요]` 적이 튕겨나가는 화면 (`Images/Parry_Deflect.png`) | `[이미지 필요]` 그로기 아이콘과 툴팁이 보이는 화면 (`Images/Parry_Groggy.png`) |
| 석화 0.2초 동안 패링할 수 있다 | 공격이 취소되고 적이 밀려난다 | 1.5초 동안 받는 피해가 늘어난다 |

### 기능
석화 포션을 맞으면 0.2초 동안 석화(무적) 상태가 된다. 이 순간에 적의 공격이 닿으면:
- 그 공격이 **통째로 취소**된다. 같은 공격에 맞은 다른 플레이어도 피해를 받지 않는다.
- 적이 1.5초 그로기에 빠진다. 이동·공격·회피를 못 하고 받는 피해가 50% 늘어난다.
- 적이 패링한 대상의 반대쪽으로 2m 밀려나며 튕겨나가는 모션을 재생한다.

> `[이미지 필요]` 한 명이 패링했을 때 옆 플레이어의 HP가 그대로인 2인 화면 (`Images/Parry_Ally.png`)
>
> 설명: 같은 공격에 맞은 다른 플레이어도 피해를 받지 않는다

### 설계 판단: 새로 만들지 않고 기존 구조에 붙이기

| 결정 | 이유 |
|---|---|
| 패링 여부를 상태이상 플래그(`CanParry`)로 둠 | 플레이어에 패링 상태를 따로 만들지 않아도 된다 |
| 그로기도 상태이상으로 만듦 | 기존 동기화와 HUD 표시를 그대로 쓴다 |
| 공격 패턴마다 `CanBeParried` | 패링되면 안 되는 공격을 기획이 데이터에서 끈다 |
| 판정·그로기·넉백은 방장에서만 | 적의 공격 판정은 방장이 결정권자다 |
| 포션 넉백 컴포넌트를 재사용 | NavMesh 밖으로 밀리지 않고 누적되지 않는다 |

- 플래그라서 다른 상태이상도 데이터 한 줄로 패링을 줄 수 있고, 플레이어가 아닌 다른 `Entity`에도 그대로 동작한다.
- 모션은 애니메이터 동기화 트리거로, 밀려난 위치는 위치 동기화로 다른 화면에 퍼진다.

### 구현 포인트: 판정과 적용을 나누기
기존 코드는 대상을 찾자마자 피해를 줬다. 한 명이라도 패링하면 공격 전체를 취소해야 하므로, 피해를 마지막 단계로 미뤘다.

```csharp
// EnemySkill — ① 맞은 대상 수집 → ② 패링 판정 → ③ 피해·파티클 적용
CollectHitTargets(hitCount, area, areaCenter, attackForward);
if (CurrentAttackPattern.CanBeParried && TryGetParryingTarget(out Entity parryingTarget))
{
    enemy.EnterParryGroggy(parryingTarget.transform.position);   // 공격 전체 취소
    return;
}

foreach (IDamageable damageTarget in hitTargets)
    damageTarget.TakeDamage(damage, AttackOrigin);
```

- 패링이 성공하면 아무에게도 피해를 주지 않고 끝난다. 판정 결과 자체는 기존과 같다.

### 팀원 코드 수정 범위
적(`Enemy`, `EnemySkill`, `EnemyPatternDataSO`)과 상태이상(`StatusModifiers`, `PetrifyBehavior`)은 팀원 담당 코드라 패링에 필요한 만큼만 고쳤다.
- 적 공격 판정 반복문을 세 단계로 분리 (판정 결과는 기존과 같음)
- 상태이상 플래그 1개(`CanParry`), 새 상태이상 동작 1개(`ParryGroggyBehavior`)와 데이터 에셋
- 적 애니메이터 컨트롤러에 `Parried` 트리거 추가

### 결과
- 별도 버튼 없이 포션을 던지는 타이밍이 곧 패링 입력이 된다.
- 몬스터 14종의 Override Controller에 튕겨나가는 모션을 연결했다.

---

## 4. [메인 2] 플레이어 FSM과 입력 버퍼: 조작감 만들기

> - **왜:** 상태가 늘면 `bool` 조합으로는 규칙이 흩어지고, 조금 이른 입력이 버려지면 조작이 답답하다
> - **기술:** 제네릭 `StateMachine<TEnum, TOwner>`, 입력 버퍼(누른 시각 기록 → 실행 때 소비), 행동 판정 `PlayerActionGate`
> - **다른 방법:** `bool` + `Update` 분기 → 조합이 늘수록 버그. 누른 프레임에 바로 처리 → 이른 입력이 버려짐
> - **결과:** 선입력 0.15초, 던지기 시작 0.3초부터 회피·재공격·이동으로 후딜레이 캔슬

### 4-1. 상태와 역할 나누기

![플레이어 상태 전이도: 대기·이동에서 던지기·회피로, 던지기는 0.3초부터 캔슬 가능, 피격·사망은 어느 상태에서든](Images/PlayerStates.png)

| 구성 | 내용 |
|---|---|
| `StateMachine<TEnum, TOwner>` | 상태 enum과 소유자 타입을 받는 제네릭 상태 머신 |
| 상태 | 대기 · 이동 · 던지기 · 회피 · 피격 · 사망 |
| 컴포넌트 분리 | 입력 · 이동 · 던지기 · 상호작용 · 스탯 · 애니메이션 |
| 행동 판정 분리 | `PlayerActionGate`가 실행 조건을 모아서 확인 |
| 데이터 분리 | 밸런스 값 / 조작감 값 / 런타임 값 |

```csharp
// StateMachine (발췌) — 이전 상태 Exit → 다음 상태 Enter. 같은 상태 재진입은 허락할 때만
public bool ChangeState(TEnum next, bool allowReenter = false)
{
    if (!states.TryGetValue(next, out var nextState)) return false;   // 미등록 상태는 오류 로그
    if (nextState == CurrentState && !allowReenter) return false;
    CurrentState?.Exit(owner);
    CurrentState = nextState;
    CurrentState.Enter(owner);
    return true;
}
```

- 재진입을 막아 두어 이동 중 다시 우클릭해도 상태는 그대로 두고 목적지만 바꾼다. 연속 던지기·연속 피격만 재진입을 허락한다.
- 시작할 때 enum 값마다 상태가 등록됐는지 검사해(`ValidateAllRegistered`) 빠뜨린 상태를 바로 찾는다.

```csharp
// PlayerIdleState — 상태는 "다음에 무엇을 할지"만 정하고, 동작은 컴포넌트에 맡긴다
public override void Update(PlayerFSM player)
{
    base.Update(player);
    TryInteract(player);
    if (TryStartAction(player)) return;   // 회피 → 던지기 순으로 확인
    if (TryStartMove(player)) return;     // 남아 있는 이동 명령
    player.Animator.SetAnimSpeed(0f);
}
```

- 전이 확인을 공통 부모(`PlayerStateBase`)의 함수로 모아, 상태마다 우선순위(회피 → 던지기 → 이동)가 같다.

### 4-2. 입력 버퍼: 받는 곳과 쓰는 곳 나누기

`PlayerInputReader`는 누른 시각만 기록하고, 각 상태가 실행할 수 있는 시점에 꺼내 쓴다.

| 기능 | 구현 | 설정값 |
|---|---|---|
| 선입력 | 누른 시각과 목표를 기억해 조건이 맞으면 실행 | 0.15초 |
| 후딜레이 캔슬 | 발사 뒤 회피 → 연속 던지기 → 이동 순으로 허용 | 발사 0.2초 · 캔슬 0.3초 · 종료 0.5초 |
| 이동 명령 보존 | 공격·회피·피격 경직이 끝나는 대로 실행 | 제한 없음 |
| 쿨다운 중 입력 보존 | 쿨다운을 확인한 뒤에 입력을 소비 | 쿨다운 0.5초 |

```csharp
// PlayerInputReader — 유효 시간이 지나면 무효, 꺼내면 지워서 한 번만 쓴다
public bool ConsumeAttack(out Vector3 target)
{
    target = bufferedAttackTarget;   // 클릭한 순간의 위치
    if (Time.time - attackPressedAt > InputBufferTime) return false;
    attackPressedAt = float.NegativeInfinity;
    return true;
}
```

- 클릭한 순간의 위치를 저장해, 늦게 실행돼도 클릭한 곳으로 던진다.

```csharp
// PlayerActionGate — 조건과 쿨다운을 먼저 보고, 입력은 마지막에 꺼낸다
public bool ConsumeDodge()
{
    if (!player.CanDodge || !player.Stats.CanUseStamina) return false;
    if (Time.time - lastDodgeAt < player.Tuning.DodgeCooldown) return false;
    if (!player.Input.ConsumeDodge()) return false;
    player.Stats.SpendStamina(player.Data.DodgeStaminaCost);
    return true;
}
```

- 순서를 반대로 하면 쿨다운 중에 누른 회피가 버퍼에서 지워진다. 지금은 남아 있다가 쿨다운이 끝나는 순간 나간다.

### 4-3. 후딜레이 캔슬

> `[이미지 필요]` 던지기 타임라인 그림: 시작 0초 → 발사 0.2초 → 캔슬 가능 0.3초 → 종료 0.5초 (`Images/ThrowTimeline.png`)
>
> 설명: 발사 뒤부터 회피·재공격·이동으로 후딜레이를 끊을 수 있다

```csharp
// PlayerAttackState — 캔슬 구간. 코드 순서가 우선순위다
if (elapsed >= player.Tuning.AttackCancelTime)
{
    if (player.Actions.ConsumeDodge()) { player.SetState(PlayerStateType.Dodge); return; }
    if (player.Actions.ConsumeAttack()) { player.SetState(PlayerStateType.Attack, allowReenter: true); return; }
    if (TryStartMove(player)) return;
}
```

- 선입력과 캔슬이 이어져, 던지기를 시작한 지 0.15초 이후에 누른 클릭은 0.3초가 되는 순간 다음 던지기로 나간다.
- 속박 등으로 움직일 수 없을 때는 이동 명령을 지워서, 풀린 뒤 갑자기 걷지 않게 한다.
- 한계: 타이밍이 애니메이션과 별개의 값이라 애니메이션을 바꾸면 직접 맞춰야 한다. 발사 전에 피격되면 포션은 남지만 스태미나는 돌려받지 못한다.

---

## 5. 기본기: UI 구조 — 플레이어와 UI 분리

> - **왜:** 플레이어 프리팹이 HUD를 만들었고, 포션 슬롯 데이터가 두 곳에 생겨 매 프레임 복사했다
> - **기술:** MVP(View 인터페이스 / View / Presenter), `LocalPlayerProvider` 이벤트, 단일 Model `PotionLoadout`
> - **다른 방법:** 플레이어가 HUD를 직접 만들고 갱신(처음 구조) → UI를 고칠 때마다 플레이어 코드도 고쳐야 함
> - **결과:** 플레이어는 UI를 모르고, 장착 상태를 저장·동기화할 수 있게 됨

**플레이어는 UI를 모른다 (`LocalPlayerProvider` → `PlayerHUDBinder`)**
- `LocalPlayerProvider`가 내 플레이어를 찾아 이벤트로 알리고, `PlayerHUDBinder`가 구독해 Presenter들을 만든다.
- 플레이어가 바뀌면(부활·재접속) 이전 Presenter를 `Dispose`하고 다시 묶는다.
- HUD는 패널(체력·상태이상·포션 슬롯·부활)마다 View 인터페이스 / View / Presenter로 나눴다.

**포션 슬롯 MVP 리팩토링**
- 팀원이 포션 슬롯 프리팹을 인벤토리에 재사용하면서 장착 데이터가 두 곳에 생겼고, 둘을 맞추려고 매 프레임 비교·복사하는 코드가 생겼다.
- Model을 `PotionLoadout` 하나로 합치고(이후 MonoBehaviour → 일반 C# 클래스로 변경) 복사 코드를 삭제했다.

**그 밖의 UI**

| UI | 내용 |
|---|---|
| 팝업 관리자 | 스택으로 관리해 ESC는 맨 위 팝업만 닫는다 |
| 획득 알림 | `ObjectPool`로 재사용하고 대기열로 한 장씩 띄운다 |
| 상태이상 툴팁 | 화면 가장자리에 닿으면 반대쪽으로 뒤집는다 |
| 날짜 UI | Model이 화면용 값을 만들고 View는 그리기만 한다 |

- 팝업은 닫기 훅에서 예외가 나도 `try/finally`로 반드시 닫힌다.
- 툴팁의 남은 시간은 초가 바뀔 때만 텍스트를 갱신한다.

---

## 6. 트러블슈팅

### 6-1. 조준선과 실제 포션 궤적이 어긋남

> - **증상:** Shift로 보여 주는 조준선과 실제 포션이 조금씩, 일정하지 않게 어긋남
> - **원인:** 하나가 아니라 셋 (물리 적분 오차, 콜라이더 모양, 검사 두께)
> - **해결:** 증상으로 원인을 구분해 각각 보정 (반 스텝 중력, 구 콜라이더, `SphereCast`)
> - **결과:** 평지 10m 착탄 오차 12.7~20.9cm → 0.5cm (빈 병, 각 5회 측정)

#### 보정 전후 비교
같은 위치에서 같은 목표를 조준해 벽 쪽으로 던진 화면이다. 노란 선은 조준선, 원은 예상 착탄 범위다.

| 보정 전 | 보정 후 |
|---|---|
| ![보정 전: 노란 조준선은 벽을 넘지만 빨간 실제 경로는 벽에서 끝난다](Images/AimCorrection_Before.png) | ![보정 후: 초록 실제 경로가 조준선과 겹치고 둘 다 벽에서 끝난다](Images/AimCorrection_After.png) |
| 조준선은 벽을 넘어가는데 실제 포션(빨강)은 벽에 걸린다 | 조준선과 실제 포션(초록)이 겹치고 같은 곳에서 끝난다 |

#### 원인을 증상으로 나누기
어긋남을 한 가지 문제로 보지 않고, **증상으로 구분되는 원인**으로 나눴다.

| 원인 | 증상 | 해결 |
|---|---|---|
| 물리 적분 오차 | 항상 조금 짧고, 멀수록 심하다 | 발사 속도에서 반 스텝 중력을 뺀다 |
| 콜라이더 모양 | 같은 곳을 조준해도 매번 다르다 | 박스를 구 콜라이더로 교체 |
| 검사 두께 | 벽 모서리를 스칠 때만 다르다 | `SphereCast`로 바꾸고 충돌 중심을 맞춘다 |

- **적분 오차:** Rigidbody는 속도를 먼저 바꾸고 위치를 옮긴다(semi-implicit Euler). 공식보다 `½·g·dt·t`만큼 낮아, 10m 투척(체공 약 1.1초)이면 높이로 약 24cm(계산값)다.
- **콜라이더 모양:** 병이 랜덤으로 회전해, 박스는 회전마다 닿는 범위가 달랐다.
- **검사 두께:** 조준선은 두께 0인 선인데 실제는 반지름 0.15m 구였고, 중심도 피벗보다 13cm 위였다. 던지기용 프리팹만 중심을 피벗에 맞췄다.

> `[이미지 필요]` 적분 오차 그림: 한 스텝 비교 → 오차 누적 → 보정 후 (발표자료 2장의 그림 사용) (`Images/IntegrationError.png`)
>
> 설명: 매 스텝 빠지는 양을 처음 속도에 미리 더해 공식과 맞춘다

```csharp
// PlayerThrower — 실제 발사에만 넣는 보정
Vector3 velocity = CalculateLaunchVelocity(origin, target, out _, out Vector3 gravity);
velocity -= 0.5f * Time.fixedDeltaTime * gravity;   // 고정 스텝 적분 오차 보정
```

- 조준선은 공식 그대로라 이미 정확하므로, 물리로 움직이는 투사체에만 보정을 넣었다.

#### 다른 방법

| 방법 | 고르지 않은 이유 |
|---|---|
| 조준선을 물리로 미리 돌리기 (`PhysicsScene.Simulate`) | 충돌체를 복제한 물리 씬에서 매 프레임 수십 스텝을 돌려야 한다 |
| 투사체를 Rigidbody 없이 공식으로 이동 | 오차는 없지만 충돌 처리를 직접 만들어야 하고 기존 구조를 크게 바꾼다 |

#### 결과
- 조준선이 실제 던지기와 같은 함수(사거리 자르기 → 발사 위치 → 발사 속도)를 호출하므로, 계산식을 바꿔도 함께 바뀐다.
- 착탄 범위 원은 포션 효과의 `AreaRadius`를 그대로 쓴다. 효과를 바꾸면 조준 원도 따라 바뀐다.
- 구 콜라이더는 멀티에서도 도움이 됐다. 랜덤 회전은 화면마다 다르지만 구는 회전해도 충돌 범위가 같다.
- 포션 프리팹을 Base / Thrown / Pickup 베리언트로 나눠 둬서(6-2), 줍기용 병에 영향 없이 던지기용만 고칠 수 있었다.
- 한계: 벽을 아슬아슬하게 스치면 물리 엔진의 접촉 여유(`contactOffset`) 때문에 결과가 달라질 수 있다.


### 6-2. 병 프리팹 하나에 두 동작을 섞어 생긴 문제

> - **증상:** 바닥에 놓인 병이 무언가에 닿자마자 사라지고, 던지자마자 다시 줍고, 떨어뜨린 병이 공중에 뜸
> - **원인:** 던지기(`ThrownProjectile`)와 줍기(`PotionPickup`)를 병 프리팹 하나에 붙임
> - **해결:** 프리팹을 Base / Thrown / Pickup 베리언트로 분리
> - **결과:** 세 문제가 함께 사라지고, 병 모양은 Base 한 곳에서 고친다

| 증상 | 원인 |
|---|---|
| 바닥의 병이 닿자마자 사라짐 | 꺼 둔 `ThrownProjectile`도 `OnCollisionEnter`를 받아 착탄 후 `Destroy`된다 |
| 던지자마자 다시 주움 | 날아가는 동안에도 줍기 컴포넌트가 남아 줍기 반경(1.5m)에 걸린다 |
| 떨어뜨린 병이 공중에 뜸 | `ThrownProjectile.Awake`가 중력을 끄고, 던질 때만 켠다 |

```
PotionBottle (병 모델)
 └ Potion_Base      ← 모양 + 물리만
    ├ Potion_Thrown ← + ThrownProjectile
    └ Potion_Pickup ← + PotionPickup
```

- **다른 방법:** `isLaunched` 플래그나 레이어 전환으로 하나씩 막기 → 문제마다 상태 전환 코드가 늘어 제외

---

## 7. 사용 기술

| 분류 | 기술 | 어디에 썼나 |
|---|---|---|
| 엔진 · 언어 | Unity 6 (URP), C# | 제네릭, `[Flags]` enum, `readonly struct`, `event` |
| 네트워크 | Photon PUN 2 + 팀 월드 동기화 계층 | 결정권자 설계, RPC 패킷, 중간 합류 처리 (2장) |
| 물리 | Rigidbody, 물리 쿼리 | 커스텀 중력, 궤적 예측, 범위 판정 (2·6장) |
| 이동 | NavMeshAgent | 클릭 이동, 넉백, 소환 위치 보정 (2·4장) |
| 입력 | Input System | 입력 버퍼, 선입력, 후딜레이 캔슬 (4장) |
| 에디터 확장 | `SerializeReference`, `TypeCache` | 포션 효과 선택 메뉴, 재귀 차단 (2장) |
| 데이터 | ScriptableObject, 저장/불러오기 | 포션·플레이어 데이터, 인벤토리·장착·레시피 저장 |
| UI | uGUI, MVP, `ObjectPool` | HUD, 팝업 스택, 획득 알림, 툴팁 (5장) |
| 애니메이션 · 연출 | Animator, LineRenderer | 패링 트리거, 조준 궤적 (3·6장) |
| 설계 패턴 | FSM, MVP, 전략, 옵저버 | 플레이어 상태 (4장), UI (5장), 포션 효과 (2장) |
| 협업 도구 | Git, GitHub PR | 기능 브랜치 → PR, 커밋 접두사 규칙 |
