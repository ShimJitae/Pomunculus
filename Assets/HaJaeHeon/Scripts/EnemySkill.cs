using Photon.Pun;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(Enemy))]
public class EnemySkill : MonoBehaviour
{
    // 패턴 선택 순간에 고정한 공격 기준값 (범위 표시와 판정이 함께 사용)
    public EnemyPatternDataSO CurrentAttackPattern { get; private set; }
    public Vector3 AttackOrigin { get; private set; }
    public Quaternion AttackRotation { get; private set; }
    public bool IsAttackActive => isAttackActive;


    [SerializeField] private LayerMask hitLayers;      // Player 레이어만 체크
    [SerializeField] private float hitHeight = 2f;     // Rectangle 판정 높이 (공통)
    [SerializeField] private Transform throwOrigin;    // 투척형 출발 위치 (손에 든 눈덩이·입 등). 비우면 몬스터 위치 + 패턴 Offset
    [SerializeField] private GameObject heldThrowVisual;  // 예고 동안 손에 들고 있는 모습 (손 뼈 자식, 처음엔 꺼 둠). 없으면 비움
    [SerializeField] private EnemySkillPattern skillPattern = new();   // Enemy에서 이동

    
    private readonly Collider[] hitColliders = new Collider[16]; // 범위 검색 결과를 재사용하는 버퍼이며 한 번에 최대 16개의 콜라이더를 받는다. 추후 변경 할 수 도 있음
    private readonly HashSet<IDamageable> alreadyHitTargets = new(); // 하나의 대상에 여러 콜라이더가 있어도 한 번의 판정에서는 피해를 한 번만 적용한다.
    private readonly List<IDamageable> hitTargets = new(); // 이번 타격에 맞은 대상. 패링 판정 뒤 피해를 준다
    private readonly List<Vector3> hitParticlePositions = new(); // 이번 타격에서 피격 파티클을 띄운 위치. 다른 플레이어에게 RPC로 보낸다.
    private bool isAttackActive;
    private float hitAcceptStartTime; // 이 시각 전의 판정 이벤트는 이전 공격 모션의 잔여 이벤트로 보고 무시
    private readonly Dictionary<GameObject, List<GameObject>> spawnPools = new();   // 프리팹별 소환 인스턴스 (꺼진 것을 재사용)
    private AudioManager.SoundHandle telegraphSoundHandle; // 재생중인 예고음 (공격 취소 시 정지용)
    private bool isWaitingThrowLanding; // 투척형이 날아가는 중 (착지할 때 예고 표시를 끈다)
    private bool hasPendingThrow;                     // 뼈 위치가 반영된 뒤(LateUpdate)에 던질 투척형이 있음
    private EnemyPatternDataSO pendingThrowPattern;   // 던질 패턴 (그 사이 공격이 취소되면 던지지 않는다)
    private float pendingThrowDamagePercent;          // 던질 때 쓸 피해 배율
    private GameObject followingSkillParticle;      // 몬스터를 따라다니는 중인 스킬 파티클(오라)
    private Vector3 followOffset; // 소환 순간 몬스터 위치와의 거리(따라가는동안 유지)

    private Enemy enemy;
    private NavMeshAgent agent;
    private EnemyAttackIndicator attackIndicator;

    private Collider bodyCollider; // Navigate To Target 정지 거리이ㅔ 더하는 몸 콜라이더(노드와 같은 방식으로 찾음)


    private void Awake()
    {
        CacheComponents();
    }

    // 애니메이션이 뼈 위치를 반영한 뒤라 손 위치가 정확하다
    private void LateUpdate()
    {
        UpdateFollowingSkillParticle();

        if (!hasPendingThrow)
            return;

        hasPendingThrow = false;

        // 이벤트와 LateUpdate 사이에 공격이 취소(그로기·사망)되었으면 던지지 않는다
        if (CurrentAttackPattern == null || CurrentAttackPattern != pendingThrowPattern)
            return;

        SpawnSkillParticle(pendingThrowDamagePercent, GetProjectilePrefab(pendingThrowPattern));
    }


    // Enemy.OnEnable 마지막에 호출 (방장만). BG 그래프 지정 후라 사거리 설정이 가능
    public void Initialize()
    {
        CacheComponents();

        IReadOnlyList<EnemyPatternDataSO> enemyPatterns = DataDBManager.Instance.PatternDatabase
            .GetPatternsByEnemyId(enemy.Data.GetEnemyId());

        skillPattern.LoadPatternList(enemyPatterns, enemy.Data.GetNormalAttackPattern());
        CurrentAttackPattern = null;

        SetAttackActive(false);

        ApplyNextPatternRange();

        if (bodyCollider == null)
            bodyCollider = GetComponentInChildren<Collider>();
    }

    private void CacheComponents()
    {
        if (enemy == null)
            enemy = GetComponent<Enemy>();

        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        if (attackIndicator == null)
            attackIndicator = GetComponentInChildren<EnemyAttackIndicator>();
    }

    // BG SelectAttackPattern 노드에서 호출 (방장만). 실패하면 null
    public EnemyPatternDataSO BeginAttack()
    {
        if (!enemy.CanDoAttack)
            return null;

        EnemyPatternDataSO currentPattern = skillPattern.UseSkill();

        if (currentPattern == null)
            return null;
        
        ApplyNextPatternRange();   // 미리 뽑힌 다음 패턴 기준으로 사거리 갱신

        // 표시와 판정이 함께 쓸 기준값 고정 (회전 노드 직후라 방향이 확정된 상태)
        GameObject attackTarget = enemy.Target;
        bool isTargetAnchor = currentPattern.AttackArea.anchor == AttackAreaAnchor.Target && attackTarget != null;

        if (isAttackActive)
            Debug.Log($"{name} >> 이전 공격의 OnAttackHit 이벤트 없음, 애니메이션 이벤트 확인 필요");

        SetAttackActive(true);

        if(agent.enabled && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.velocity = Vector3.zero;
        }

        hitAcceptStartTime = Time.time + currentPattern.Telegraph;

        CurrentAttackPattern = currentPattern;
        AttackOrigin = isTargetAnchor ? attackTarget.transform.position : transform.position;
        AttackRotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        ShowTelegraph();
        enemy.SendShowTelegraph(currentPattern.PatternId, AttackOrigin, AttackRotation.eulerAngles.y);

        return currentPattern;
    }

    // 그로기·사망 시 진행 중인 공격 취소 (로컬 처리만. 전송은 Enemy가 담당)
    public void CancelAttack()
    {
        CurrentAttackPattern = null;
        SetHeldThrowVisual(false);
        hasPendingThrow = false;   // 던지기 직전에 취소되면 던지지 않는다
        StopFollowingSkillParticle();   // 사망,그로기,비활성화시 따라다니던 파티클 Off

        if (isAttackActive)
            SetAttackActive(false);

        // 이미 던진 투척형은 몬스터 상태와 상관없이 떨어지므로, 착지 전까지 예고 표시를 남긴다
        if (attackIndicator != null && !isWaitingThrowLanding)
            attackIndicator.Hide();

        // 취소된 공격의 예고음 정지 (이미 끝났거나 다른 소리가 슬롯을 쓰면 audioManager가 무시
        if (AudioManager.Instance != null)
            AudioManager.Instance.StopSfx(telegraphSoundHandle);

        telegraphSoundHandle = default;
    }

    // 다른 클라이언트: 방장이 보낸 공격 정보로 표시
    public void ShowRemoteTelegraph(EnemyPatternDataSO patternData, Vector3 origin, Quaternion rotation)
    {
        CurrentAttackPattern = patternData;
        AttackOrigin = origin;
        AttackRotation = rotation;

        hitAcceptStartTime = Time.time + patternData.Telegraph;

        ShowTelegraph();
    }

    private void ShowTelegraph()
    {
        isWaitingThrowLanding = false;  // 새 예고가 표시를 가져간다 (이전 투척형 착지가 새 표시를 끄지 않도록)
        SetHeldThrowVisual(IsThrowProjectile(GetProjectilePrefab(CurrentAttackPattern))); // 투척형 예고면 손에 든다.


        //PlayPatternSound(CurrentAttackPattern.TelegraphSound, transform.position); // 기 모으는 몬스터 위치에서 소리 재생
        telegraphSoundHandle = PlayPatternSound(CurrentAttackPattern.TelegraphSound, transform.position); //  기 모으는 몬스터 위치에서 소리 재생ㅇ

        if (attackIndicator == null || CurrentAttackPattern.AttackArea.shape == AttackAreaShape.None)
            return;

        attackIndicator.Show(CurrentAttackPattern.AttackArea, CurrentAttackPattern.SkillEffect, AttackOrigin, AttackRotation, CurrentAttackPattern.Telegraph);
    }

    // 미리 정해진 다음 패턴의 사용 사거리로 BG 사거리를 맞춤
    private void ApplyNextPatternRange()
    {
        EnemyPatternDataSO nextPattern = skillPattern.NextPattern;

        float useRange = nextPattern != null && nextPattern.UseRange > 0f
            ? nextPattern.UseRange
            : enemy.Data.GetAttackRange();

        // 인식 범위를 넘으면 의미가 없으므로 제한 (큰 값 = 인식 범위 전체)
        float attackRange = Mathf.Min(useRange, enemy.Data.GetDetectRange());
        float chaseMargin = 0.3f;   // 경계 오차 여유 (공격 판정은 높이까지 포함한 거리라 조금 넉넉하게)

        // Navigate To Target은 정지 거리에 몸 콜라이더 크기를 더하므로 같은 값을 빼야 공격 사거리 안쪽에서 멈춘다
        float bodyExtent = bodyCollider != null
            ? Mathf.Max(bodyCollider.bounds.extents.x, bodyCollider.bounds.extents.z)
            : agent.radius;

        enemy.BehaviorGraphAgent.SetVariableValue("AttackRange", attackRange);
        enemy.BehaviorGraphAgent.SetVariableValue("ChaseDistance", Mathf.Max(0.1f, attackRange - bodyExtent - chaseMargin));
    }

    // 공격 진해 여부를 로컬 상태와 ㅎBG에 함께 반영한다.
    private void SetAttackActive(bool isActive)
    {
        isAttackActive = isActive;
        enemy.BehaviorGraphAgent.SetVariableValue("IsAttackActive", isActive);
    }

    // 범위 표시와 같은 중심 위치 (바닥 높이)
    private Vector3 GetAttackAreaCenter()
    {
        Vector3 areaOffset = CurrentAttackPattern.AttackArea.offset;
        Vector3 flatOffset = new Vector3(areaOffset.x, 0f, areaOffset.z);

        return AttackOrigin + AttackRotation * flatOffset;
    }

    // 범위 크기에 맞춘 소환 스케일. 소환 프리팹은 반지름 1(직사각형은 폭 1·길이 1, +Z 방향) 기준으로 만든다
    private Vector3 GetAttackAreaScale()
    {
        AttackAreaData area = CurrentAttackPattern.AttackArea;

        switch (area.shape)
        {
            case AttackAreaShape.Circle:
            case AttackAreaShape.Sector:
                return area.radius > 0f ? Vector3.one * area.radius : Vector3.one;

            case AttackAreaShape.Rectangle:
                return new Vector3(Mathf.Max(area.width, 0.01f), 1f, Mathf.Max(area.length, 0.01f));

            default:
                return CurrentAttackPattern.SkillParticle.transform.localScale;   // 범위 없음: 프리팹 원래 크기
        }
    }

    // 패턴의 스킬 파티클 프리팹에 붙은 투사체 (없으면 null)
    private static EnemyProjectile GetProjectilePrefab(EnemyPatternDataSO attackPattern)
    {
        if (attackPattern == null || attackPattern.SkillParticle == null)
            return null;

        return attackPattern.SkillParticle.GetComponentInChildren<EnemyProjectile>(true);
    }

    private static bool IsThrowProjectile(EnemyProjectile projectilePrefab)
    {
        return projectilePrefab != null && projectilePrefab.MoveType == ProjectileMoveType.Throw;
    }

    // 손에 든 투척물 표시 (예고 시작에 켜고, 던질 때, 취소될 때 끈다)
    private void SetHeldThrowVisual(bool isVisible)
    {
        if (heldThrowVisual != null && heldThrowVisual.activeSelf != isVisible)
            heldThrowVisual.SetActive(isVisible);
    }

    // 스킬 파티클 소환: 범위 중심에 패턴별 위치·회전 보정을 더함 (보정은 공격 방향 기준)
    // 투사체 패턴이면 꺼낸 투사체에 패턴 SO 값을 넘겨 발사한다. 투척형은 몬스터 위치에서 출발
    private void SpawnSkillParticle(float damagePercent, EnemyProjectile projectilePrefab)
    {
        EnemyPatternDataSO attackPattern = CurrentAttackPattern;
        bool isThrow = projectilePrefab != null && projectilePrefab.MoveType == ProjectileMoveType.Throw;

        // 투척형은 손 위치가 있으면 거기서, 없으면 몬스터 위치 + 패턴 Offset에서 출발
        Vector3 spawnPosition;
        if (isThrow && throwOrigin != null)
        {
            spawnPosition = throwOrigin.position;
        }
        else
        {
            Vector3 spawnBasePosition = isThrow ? transform.position : GetAttackAreaCenter();
            spawnPosition = spawnBasePosition + AttackRotation * attackPattern.SkillParticleOffset;
        }
        Quaternion spawnRotation = AttackRotation * Quaternion.Euler(attackPattern.SkillParticleRotation);

        // 투사체는 범위 크기에 맞춰 늘리지 않는다 (사거리·반경은 발사 값으로 처리)
        bool useAreaScale = attackPattern.ScaleSkillParticleWithArea && projectilePrefab == null;
        Vector3 spawnScale = useAreaScale
            ? GetAttackAreaScale()
            : attackPattern.SkillParticle.transform.localScale;

        GameObject particleInstance = SkillParticlePool.Instance.Spawn(attackPattern.SkillParticle, spawnPosition, spawnRotation, spawnScale);

        // 오라처럼 따라다니는 패턴은 몬스터와의 거리를 기억해 두고 LateUpdate에서 따라간다 (투사체는 제외)
        if (attackPattern.FollowCaster && projectilePrefab == null)
        {
            StopFollowingSkillParticle();   // 이전 오라가 남아 있으면 끈다 (겹쳐서 두 번 걸리지 않도록)
            followingSkillParticle = particleInstance;
            followOffset = particleInstance.transform.position - transform.position;
        }

        if (projectilePrefab == null)
            return;

        EnemyProjectile projectile = particleInstance.GetComponentInChildren<EnemyProjectile>();
        if (projectile == null)
            return;

        AttackAreaData area = attackPattern.AttackArea;
        int damage = Mathf.RoundToInt(attackPattern.GetDamageValue() * damagePercent / 100f);

        if (isThrow)
        {
            isWaitingThrowLanding = true;
            projectile.LaunchThrow(enemy, damage, GetAttackAreaCenter(), area.radius, HideThrowIndicator);
        }
        else
        {
            projectile.LaunchStraight(enemy, damage, area.length, area.width * 0.5f);
        }
    }



    /// 투척형 착지 알림: 그 사이 다음 예고가 시작되지 않았을 때만 표시를 끈다
    private void HideThrowIndicator()
    {
        if (!isWaitingThrowLanding)
            return;

        isWaitingThrowLanding = false;

        if (attackIndicator != null)
            attackIndicator.Hide();
    }

    // 따라다니는 스킬 파티클을 몬스터 위치로 옮긴다. 파티클이 꺼지면(Stop Action : Disable) 따라가기를 멈춘다
    private void UpdateFollowingSkillParticle()
    {
        if (followingSkillParticle == null)
            return;

        if (!followingSkillParticle.activeSelf)
        {
            followingSkillParticle = null;
            return;
        }

        followingSkillParticle.transform.position = transform.position + followOffset;
    }


    // 따라다니는 스킬 파티클을 풀로 돌려보내고 따라가기를 멈춘다.
    private void StopFollowingSkillParticle()
    {
        if (followingSkillParticle != null && followingSkillParticle.activeSelf)
            followingSkillParticle.SetActive(false);

        followingSkillParticle = null;
    }


    public void SpawnHitParticle(EnemyPatternDataSO attackPattern, Vector3 hitPosition)
    {
        if (attackPattern.HitParticle == null)
            return;

        SkillParticlePool.Instance.Spawn(attackPattern.HitParticle, hitPosition, AttackRotation, attackPattern.HitParticle.transform.localScale);
    }



    // 애니메이션 이벤트에서 호출 (Function: OnAttackHit, Float: 피해 배율 %)
    // Int : 1이면 뒤에 타격이 더 남음
    public void OnAttackHit(AnimationEvent attackHitEvent)
    {
        float damagePercent = attackHitEvent.floatParameter;
        bool hasNextHit = attackHitEvent.intParameter == 1;

        // 예고 중에 들어온 이벤트 = 기절로 멈췄다가 다시 재생된 이전 공격 모션의 것 → 표시·판정 모두 건드리지 않음
        // 예고 종료와 같은 프레임에 들어온 이벤트는 받아들인다
        const float hitAcceptTolerance = 0.1f;

        if (Time.time < hitAcceptStartTime - hitAcceptTolerance)
            return;

        EnemyProjectile projectilePrefab = GetProjectilePrefab(CurrentAttackPattern);
        bool isThrow = projectilePrefab != null && projectilePrefab.MoveType == ProjectileMoveType.Throw;
        SetHeldThrowVisual(false);  // 던지는 순간 손에서 놓는다.

        // Animator는 모든 클라이언트에서 재생되므로, 표시 숨김은 판정 권한과 상관없이 모두 처리
        // 투척형은 착지할 때 끈다 (HideThrowIndicator)
        if (attackIndicator != null && !isThrow)
            attackIndicator.Hide();

        // 공격음이 있을 때만 예고음을 끊고 공격음으로 넘어감(다단히트는 첫 타격에서만 정지됨)
        // 공격음이 없는 패턴은 예고음이 끝까지 재생되도록 둔다
        bool hasAttackSound = CurrentAttackPattern != null && CurrentAttackPattern.AttackSound != null;

        if (hasAttackSound && AudioManager.Instance != null)
            AudioManager.Instance.StopSfx(telegraphSoundHandle);

        telegraphSoundHandle = default;

        if (CurrentAttackPattern != null && CurrentAttackPattern.SkillParticle != null)
        {
            if (isThrow)
            {
                // 애니메이션 이벤트 시점에는 손 뼈가 아직 이전 프레임 위치라, 같은 프레임 LateUpdate에서 던진다
                hasPendingThrow = true;
                pendingThrowPattern = CurrentAttackPattern;
                pendingThrowDamagePercent = damagePercent;
            }
            else
            {
                SpawnSkillParticle(damagePercent, projectilePrefab);
            }
        }

        // 타격·직선형은 공격 범위 위치, 투척형은 던지는 몬스터 위치에서 소리 재생
        if (CurrentAttackPattern != null)
        {
            Vector3 attackSoundPosition = isThrow ? transform.position : GetAttackAreaCenter();
            PlayPatternSound(CurrentAttackPattern.AttackSound, attackSoundPosition);
        }

        if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient || !isAttackActive)
            return;

        // 마지막 타격에서만 공격 종료 (다단 히트는 중간 이벤트에서 상태를 유지)
        if (!hasNextHit)
        {
            SetAttackActive(false);

            // 이번 스킬을 끝냈으므로 다음 스킬을 사용할 대상을 지금 가장 가까운 플레이어로 정한다
            enemy.RetargetToNearest();
        }

        // 투사체 패턴은 투사체가 직접 판정하므로 범위 판정(패링 포함)을 하지 않는다
        if (projectilePrefab != null)
            return;

        if (!enemy.CanDoAttack || CurrentAttackPattern == null)
            return;

        // 자기 회복 패턴은 범위 판정 없이 자신의 HP만 회복한다 (HP 동기화는 Enemy.Heal이 처리)
        if (CurrentAttackPattern.SkillEffect == SkillEffectType.SelfHeal)
        {
            int healAmount = Mathf.RoundToInt(CurrentAttackPattern.Value * damagePercent / 100f);
            enemy.Heal(healAmount);
            return;
        }

        if (CurrentAttackPattern.AttackArea.shape == AttackAreaShape.None)
            return;

        AttackAreaData area = CurrentAttackPattern.AttackArea;
        Vector3 attackForward = AttackRotation * Vector3.forward;
        Vector3 areaCenter = AttackOrigin + AttackRotation * area.offset;

        int hitCount = OverlapArea(area, areaCenter, attackForward);
        int damage = Mathf.RoundToInt(CurrentAttackPattern.GetDamageValue() * damagePercent / 100f);

        CollectHitTargets(hitCount, area, areaCenter, attackForward);

        // 패링 가능한 대상이 하나라도 맞았으면 이번 타격 전체를 취소하고 몬스터를 그로기 상태로 만든다
        if (CurrentAttackPattern.CanBeParried && TryGetParryingTarget(out Entity parryingTarget))
        {
            enemy.EnterParryGroggy(parryingTarget.transform.position);
            return;
        }

        hitParticlePositions.Clear();

        foreach (IDamageable damageTarget in hitTargets)
        {
            Component targetComponent = (Component)damageTarget;
            damageTarget.TakeDamage(damage, AttackOrigin);

            // 맞은 대상 위치에 피격 파티클. 방장은 바로 생성하고 다른 플레이어에게는 반복문이 끝난 뒤 한 번에 보낸다
            if (CurrentAttackPattern.HitParticle != null)
            {
                Vector3 hitPosition = targetComponent.transform.position;
                SpawnHitParticle(CurrentAttackPattern, hitPosition);
                hitParticlePositions.Add(hitPosition);
            }
        }

        if (hitParticlePositions.Count > 0)
            enemy.SendShowHitParticle(CurrentAttackPattern.PatternId, hitParticlePositions);
    }




    // 범위 검색 결과에서 실제로 맞은 대상을 모은다. 자기 자신, 중복, 부채꼴 각도 밖의 대상은 제외한다
    private void CollectHitTargets(int hitCount, AttackAreaData area, Vector3 areaCenter, Vector3 attackForward)
    {
        hitTargets.Clear();
        alreadyHitTargets.Clear();

        for (int index = 0; index < hitCount; index++)
        {
            IDamageable damageTarget = hitColliders[index].GetComponentInParent<IDamageable>();
            if (damageTarget is not Component targetComponent) continue;          // 못 찾음
            if (targetComponent.gameObject == gameObject) continue;               // 자기 자신 제외
            if (!alreadyHitTargets.Add(damageTarget)) continue;                   // 중복 타격 방지

            if (area.shape == AttackAreaShape.Sector)
            {
                Vector3 directionToTarget = targetComponent.transform.position - areaCenter;
                directionToTarget.y = 0f;

                if (Vector3.Angle(attackForward, directionToTarget) > area.angle * 0.5f)
                    continue;
            }

            hitTargets.Add(damageTarget);
        }
    }



    // 맞은 대상 중 패링할 수 있는 상태(석화 등)인 첫 번째 대상을 찾는다
    private bool TryGetParryingTarget(out Entity parryingTarget)
    {
        foreach (IDamageable damageTarget in hitTargets)
        {
            if (damageTarget is Entity entity && entity.CanParry && !entity.CheckDie())
            {
                parryingTarget = entity;
                return true;
            }
        }

        parryingTarget = null;
        return false;
    }



    // 사각형은 박스로, 원과 부채꼴은 구로 후보를 수집하며 부채꼴 각도는 호출부에서 추가 검사한다.
    private int OverlapArea(AttackAreaData area, Vector3 areaCenter, Vector3 attackForward)
    {
        if (area.shape == AttackAreaShape.Rectangle)
        {
            Vector3 boxCenter = areaCenter + attackForward * (area.length * 0.5f);
            Vector3 halfExtents = new Vector3(area.width * 0.5f, hitHeight * 0.5f, area.length * 0.5f);

            return Physics.OverlapBoxNonAlloc(boxCenter, halfExtents, hitColliders, AttackRotation, hitLayers, QueryTriggerInteraction.Ignore);
        }

        return Physics.OverlapSphereNonAlloc(areaCenter, area.radius, hitColliders, hitLayers, QueryTriggerInteraction.Ignore);
    }



    // 전용 패턴과 기본 공격에서 사용하는 공격, 피격 파티클을 풀에 미리 준비한다.
    public void PrewarmParticles()
    {
        CacheComponents();

        IReadOnlyList<EnemyPatternDataSO> enemyPatterns = DataDBManager.Instance.PatternDatabase.GetPatternsByEnemyId(enemy.Data.GetEnemyId());

        foreach (EnemyPatternDataSO patternData in enemyPatterns)
        {
            PrewarmPattern(patternData);
        }

        PrewarmPattern(enemy.Data.GetNormalAttackPattern());
    }



    private void PrewarmPattern(EnemyPatternDataSO patternData)
    {
        if (patternData == null)
            return;

        SkillParticlePool.Instance.Prewarm(patternData.SkillParticle);
        SkillParticlePool.Instance.Prewarm(patternData.HitParticle);
    }



    public AudioManager.SoundHandle PlayPatternSound(AudioSO patternSound, Vector3 soundPosition)
    {
        if (patternSound == null || AudioManager.Instance == null)
            return default;

        return AudioManager.Instance.PlaySound(patternSound, soundPosition);
    }

#if UNITY_EDITOR
    // 플레이 중 선택하면 마지막 공격의 판정 범위를 표시
    private void OnDrawGizmosSelected()
    {
        if (CurrentAttackPattern == null)
            return;

        AttackAreaData area = CurrentAttackPattern.AttackArea;
        Vector3 attackForward = AttackRotation * Vector3.forward;
        Vector3 areaCenter = AttackOrigin + AttackRotation * area.offset;

        Gizmos.color = Color.red;

        switch (area.shape)
        {
            case AttackAreaShape.Circle:
                Gizmos.DrawWireSphere(areaCenter, area.radius);
                break;

            case AttackAreaShape.Sector:
                Gizmos.DrawWireSphere(areaCenter, area.radius);
                Vector3 leftEdge = Quaternion.Euler(0f, -area.angle * 0.5f, 0f) * attackForward;
                Vector3 rightEdge = Quaternion.Euler(0f, area.angle * 0.5f, 0f) * attackForward;
                Gizmos.DrawLine(areaCenter, areaCenter + leftEdge * area.radius);
                Gizmos.DrawLine(areaCenter, areaCenter + rightEdge * area.radius);
                break;

            case AttackAreaShape.Rectangle:
                Gizmos.matrix = Matrix4x4.TRS(areaCenter + attackForward * (area.length * 0.5f), AttackRotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, new Vector3(area.width, hitHeight, area.length));
                break;
        }
    }
#endif
}
