using Pomunculus.Items;
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Behavior;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(BehaviorGraphAgent)), RequireComponent(typeof(NavMeshAgent)), RequireComponent(typeof(EnemySkill)), RequireComponent(typeof(EnemyMovement))]
public class Enemy : Entity, IWorldRPC, IHealable
{
    public BehaviorGraphAgent BehaviorGraphAgent => behaviorGraphAgent;
    public GameObject Target => target;
    public bool CanDoAttack => !isDie && CanAttack;
    public EnemyDataSO Data => EnemySo;

    public event Action<int, int> OnHpChanged; // (현재HP / 최대HP)

    public override int MaxHp => runtimeMaxHp > 0 ? runtimeMaxHp : base.MaxHp;

    [SerializeField] private BehaviorGraphAgent behaviorGraphAgent;
    [SerializeField] private GameObject target;
    [SerializeField] private EnemyDetector detector;
    [SerializeField] private float knockbackDistance;
    [SerializeField] private float detectRangeBonus = 10f; // 피격 시 추가되는 감지 범위
    [SerializeField] private float chaseSpeedMultiplier = 2f; // 추적 시 이동속도 배율
    [SerializeField] private float parryKnockbackDistance = 2f;    // 패링당했을 때 밀려나는 거리(m)
    [SerializeField] private float parryKnockbackDuration = 0.2f;  // 그 거리를 밀려나는 데 걸리는 시간(초)
    [SerializeField] private float dropItemSpawnPositionYOffset = 0.5f; // 아이템 드랍 시 y축 위로 여유공간 두고 생성

    private bool IsDamageBlock => IsInvincible || CheckDie();
    private NavMeshAgent agent;
    private Animator animator;
    private EnemyMovement movement;
    private EnemySkill enemySkill;
    private bool hasDetectRangeExpanded;

    private WorldAnimatorSync worldAnimatorSync;

    private float groggyHpRatio = 0.5f;
    private bool hasGroggyTriggered;

    private const float HpMultiplierPerAdditionalPlayer = 1.5f;
    private int runtimeMaxHp;

    protected EnemyDataSO EnemySo
    {
        get { return so as EnemyDataSO; }
        private set { so = value; }
    }

    protected override void Awake()
    {
        base.Awake();

        behaviorGraphAgent = GetComponent<BehaviorGraphAgent>();
        detector = GetComponentInChildren<EnemyDetector>();
        agent = GetComponent<NavMeshAgent>();
        animator = GetComponent<Animator>();
        movement = GetComponent<EnemyMovement>();
        enemySkill = GetComponentInChildren<EnemySkill>();
        worldAnimatorSync = GetComponent<WorldAnimatorSync>();
    }

    // 적의 행동 그래프와 전투 상태를 초기화하고 실행 권한에 따라 감지와 공격 준비를 수행
    protected override void OnEnable()
    {
        if (EnemySo == null)
        {
            Debug.Log("SO 데이터가 연결되어있지 않습니다.");
            gameObject.SetActive(false);
            return;
        }
        movement.InitSpawnCenter(transform.position);

        behaviorGraphAgent.Graph = EnemySo.GetBehaviorGraph();
        behaviorGraphAgent.SetVariableValue("SpawnPosition", movement.SpawnCenter);

        runtimeMaxHp = base.MaxHp;

        base.OnEnable();

        if (IsMaster)
        {
            int nextMaxHp = CalculateMaxHp(BossHealthScalingManager.PlayerCount);
            int nextCurrentHp = CalculateCurrentHp(CurrentHp, MaxHp, nextMaxHp);

            runtimeMaxHp = nextMaxHp;
            CurrentHp = nextCurrentHp;
        }

        isDie = CurrentHp <= 0;

        OnHpChanged?.Invoke(CurrentHp, MaxHp);

        ApplyAuthority(IsMaster);

        hasGroggyTriggered = false;
        hasDetectRangeExpanded = false;
        behaviorGraphAgent.SetVariableValue("IsGroggy", false);

        enemySkill.PrewarmParticles();

        // 방장만 범위 감지를 함, 공격 패턴 로드
        if (!IsMaster)
            return;

        detector.SetRadius(EnemySo.GetDetectRange());
        detector.OnPlayersChanged += RefreshTarget;

        enemySkill.Initialize();
    }

    protected override void OnDisable()
    {
        base.OnDisable();

        detector.OnPlayersChanged -= RefreshTarget;

        enemySkill.CancelAttack();
    }

    //private void Start()
    //{
    //    float attackRange = enemySO.GetAttackRange();
    //    float bodyRadius = agent.radius;   // Navigate가 더하는 몸 반지름
    //    float chaseMargin = 0.2f;                                  // 경계 오차 여유

    //    behaviorGraphAgent.SetVariableValue("AttackRange", attackRange);
    //    behaviorGraphAgent.SetVariableValue("ChaseDistance", Mathf.Max(0.1f, attackRange - bodyRadius - chaseMargin));
    //}

    // 실행 권한이 있는 경우 피해 배율을 적용하고 HP 동기화 및ㅊ 사망, 그로기 판정을 수행
    public override void TakeDamage(int damage)
    {
        if (!IsMaster)
            return;

        if (IsDamageBlock || damage <= 0)
            return;

        CurrentHp -= Mathf.CeilToInt(damage * DamageTakenRatio);
        OnHpChanged?.Invoke(CurrentHp, MaxHp);
        SendHpSync();

        if (CurrentHp <= 0)
        {
            isDie = true;

            OnDie();
        }
        else
        {
            TryExpandDetectRange();
            TryEnterGroggy();
        }
    }

    public void Heal(int amount)
    {
        if (!IsMaster || amount <= 0)
            return;

        CurrentHp += amount;
        OnHpChanged?.Invoke(CurrentHp, MaxHp);
        SendHpSync();
    }

    [ContextMenu("HP 회복")]
    public void Heal10()
    {
        Heal(10);
    }

    // 활성화 후 최초로 체력 비율이 기준 이하가 되면 그로기 상태가 되어 공격이 끊기고 피격 모션 재생
    private void TryEnterGroggy()
    {
        if (hasGroggyTriggered || CurrentHp > MaxHp * groggyHpRatio)
            return;

        hasGroggyTriggered = true;

        PlayEnemySound(EnemySo.GroggySound);

        behaviorGraphAgent.SetVariableValue("IsGroggy", true);
        CancelCurrentAttack();
    }

    private void TryExpandDetectRange()
    {
        if (hasDetectRangeExpanded)
            return;

        hasDetectRangeExpanded = true;
        detector.SetRadius(EnemySo.GetDetectRange() + detectRangeBonus);
    }

    // 넉백을 포함한 takeDamage
    //public override void TakeDamage(int damage, Vector3 sourcePosition)
    //{
    //    if (isDamageBlock || damage <= 0)
    //        return;

    //    CurrentHp -= damage;

    //    if (CurrentHp <= 0)
    //    {
    //        isDie = true;

    //        if (TryGetComponent<ItemDropper>(out ItemDropper dropper))
    //            dropper.DropItems();

    //        OnDie();
    //    }
    //
    //    OnHpChanged?.Invoke(currentHp, MaxHp);

    //    transform.position += (transform.position - sourcePosition).norm * knockbackDistance;
    //}

    // 상태 이상에 변화가 생기면 호출됨
    protected override void OnStatusModifiersChanged(StatusModifiers modifiers)
    {
        base.OnStatusModifiersChanged(modifiers);


        float currentMoveSpeed = CanMove ? EnemySo.GetSpeed() * MoveSpeedRatio : 0f;
        float currentChaseSpeed = currentMoveSpeed * chaseSpeedMultiplier;

        behaviorGraphAgent.SetVariableValue("MoveSpeed", currentMoveSpeed);
        behaviorGraphAgent.SetVariableValue("ChaseSpeed", currentChaseSpeed);
        agent.speed = currentMoveSpeed;
        // 기절 0 / 구속 1 / 그외 >> 이동 배율대로
        float animationSpeedRatio = !CanAttack ? 0f : (CanMove ? MoveSpeedRatio : 1f);
        animator.SetFloat("MoveAnimSpeed", animationSpeedRatio);

        bool isStunned = !CanAttack;
        behaviorGraphAgent.SetVariableValue("IsStunned", isStunned);

        if (isStunned && IsMaster && enemySkill.IsAttackActive)
            CancelCurrentAttack();
    }

    // 죽었을 시 아이템 스폰 and 적 사라지기 (하던 행동 끊김)
    protected override void OnDie()
    {
        PlayEnemySound(EnemySo.DieSound);

        behaviorGraphAgent.SetVariableValue<bool>("IsDie", true);
        CancelCurrentAttack();

        if (IsMaster)
        {
            int dropItemId = DataDBManager.Instance.TryGetDropItemID(GetId());

            if (dropItemId > 0)
            {
                GameObject dropItemPrefab = DataDBManager.Instance.ItemDatabase.GetItemPrefab(dropItemId);

                if (dropItemPrefab != null)
                {
                    // 드랍 아이템 중첩 수 변경
                    dropItemPrefab.GetComponent<MaterialPickup>().SetAmount(EnemySo.DropItemAmount);

                    // 드랍 아이템 갯수만큼 반복 (위치도 조금씩 조정)
                    for (int i = 0; i < EnemySo.DropItemCount; i++)
                    {
                        Vector3 dropPosition = transform.position + DataDBManager.Instance.ItemDropOffset + Vector3.up * (i * dropItemSpawnPositionYOffset);
                        WorldManager.Instance.Spawn(dropItemPrefab.name, FindFreeDropPosition(dropPosition), Quaternion.identity);
                    }
                }
            }
            StartCoroutine(WaitDieAnimation());
        }
    }

    // 재료가 다른 콜라이더(장식품 등) 안에서 생기지 않도록, 겹치면 빈 자리가 나올 때까지 조금씩 위로 올린다
    private static Vector3 FindFreeDropPosition(Vector3 start)
    {
        int ingredientLayer = LayerMask.NameToLayer("Ingredient");
        int mask = 0;
        for (int i = 0; i < 32; i++)
        {
            if (!Physics.GetIgnoreLayerCollision(ingredientLayer, i)) mask |= 1 << i;
        }

        Vector3 position = start;
        for (int i = 0; i < 10 && Physics.CheckSphere(position, 0.3f, mask, QueryTriggerInteraction.Ignore); i++)
        {
            position += Vector3.up * 0.5f;
        }
        return position;
    }

    // 몬스터 죽고 1초 대기
    private IEnumerator WaitDieAnimation()
    {
        yield return new WaitForSeconds(1f);

        WorldManager.Instance.Despawn(ID);
    }

    // 타겟 참조와 BG의 Target 및 HasTarget 값을 함께 갱신
    public void SetTarget(GameObject player)
    {
        target = player;
        behaviorGraphAgent.SetVariableValue<GameObject>("Target", player);
        behaviorGraphAgent.SetVariableValue("HasTarget", player != null);
    }

    // 기존 타겟이 유효하면 유지, 유효하지 않을 때만 감지 범위의 가장 가까운 플레이어를 선택(A를 타겟으로 잡고 있다가 
    //  >> 타겟이 멀어지거나 죽어서 사라지면 다시 범위 내의 플레이어를 타겟으로 설정
    public void RefreshTarget()
    {
        if (target != null && target.activeInHierarchy && detector.Contains(target))
            return;

        SetTarget(detector.GetNearestPlayer());

        // 넓힌 범위 안에도 플레이어가 없으면 감지 범위로 복구
        if (target == null)
            ResetDetectRange();
    }

    // 스킬 사용 직전에 호출. 감지 범위 안에서 가장 가까운 플레이어로 타겟을 바꾼다 (방장에서만 실행)
    public void RetargetToNearest()
    {
        GameObject nearestPlayer = detector.GetNearestPlayer();

        // 후보가 없으면 기존 타겟 유지 (타겟 정리는 RefreshTarget이 담당)
        if (nearestPlayer == null || nearestPlayer == target)
            return;

        SetTarget(nearestPlayer);
    }

    // 루트 모션이 있는 클립(드롭킥처럼 몸이 이동하는 공격)의 이동량을 NavMeshAgent 이동으로 반영해 루트(콜라이더)가 몸을 따라가게 한다
    // Root Motion Node가 없는 다른 클립은 이동량이 0이라 영향 없음. 실행 권한이 있을 때만 이동하고 다른 플레이어는 위치 동기화를 따른다
    private void OnAnimatorMove()
    {
        if (!IsMaster || !agent.enabled || !agent.isOnNavMesh)
            return;

        Vector3 rootMotionDelta = animator.deltaPosition;
        rootMotionDelta.y = 0f;   // 높이는 NavMesh가 결정

        if (rootMotionDelta.sqrMagnitude > 0f)
            agent.Move(rootMotionDelta);
    }

    protected override int GetId()
    {
        return EnemySo.GetEnemyId();
    }

    // 데이터 세이브
    public override void SaveData(SaveData saveData)
    {
        SaveData enemyHpData = new SaveData();
        enemyHpData.SetData(CurrentHp);
        saveData.Child["enemyHp"] = enemyHpData;

        SaveData enemyMaxHpData = new SaveData();
        enemyMaxHpData.SetData(MaxHp);
        saveData.Child["enemyMaxHp"] = enemyMaxHpData;

        base.SaveData(saveData);
    }

    // 데이터 로드
    public override void LoadData(SaveData saveData)
    {
        base.LoadData(saveData);

        if (!saveData.Child.TryGetValue("enemyHp", out SaveData enemyHpData))
            return;

        int savedHp = enemyHpData.GetData<int>();
        int savedMaxHp = base.MaxHp;

        if (saveData.Child.TryGetValue("enemyMaxHp", out SaveData enemyMaxHpData))
        {
            savedMaxHp = enemyMaxHpData.GetData<int>();
        }

        savedMaxHp = Mathf.Max(1, savedMaxHp);

        if (IsMaster)
        {
            runtimeMaxHp = CalculateMaxHp(BossHealthScalingManager.PlayerCount);
            savedHp = CalculateCurrentHp(savedHp, savedMaxHp, runtimeMaxHp);
        }
        else
        {
            runtimeMaxHp = savedMaxHp;
        }

        ApplyHp(savedHp, false);
    }

    // 마스터가 넘어갔을 시 그 마스터에게만 동작 권한 넘기기용 함수
    // 실행 권한에 따라 BG, agent, detector 오브젝트를 켜거나 끈다.
    private void ApplyAuthority(bool isAuthority)
    {
        behaviorGraphAgent.enabled = isAuthority;
        agent.enabled = isAuthority;
        detector.gameObject.SetActive(isAuthority);
    }

    // 몬스터 위치에서 소리 재생 (각 클라이언트에서 로컬로). AudioManager가 없는 씬에서도 게임 로직이 멈추지 않도록 확인
    private void PlayEnemySound(AudioSO enemySound)
    {
        if (enemySound == null || AudioManager.Instance == null)
            return;

        AudioManager.Instance.PlaySound(enemySound, transform.position);
    }

    private void ResetDetectRange()
    {
        if (!hasDetectRangeExpanded)
            return;

        hasDetectRangeExpanded = false;
        detector.SetRadius(EnemySo.GetDetectRange());
    }

    // 패링당하면 그로기 상태이상을 걸고, 패링한 대상 반대쪽으로 밀려나며 튕겨나가는 모션을 재생한다 (방장만)
    public void EnterParryGroggy(Vector3 parrySourcePosition)
    {
        if (!IsMaster)
            return;

        RegisterStatusEffect(StatusEffectType.ParryGroggy);
        PlayParriedAnimation();
        ApplyParryKnockback(parrySourcePosition);
    }

    // 패링한 대상 반대 방향으로 NavMesh 위에서 밀어낸다. 위치는 WorldTransformSync가 다른 클라이언트에 전한다
    private void ApplyParryKnockback(Vector3 parrySourcePosition)
    {
        if (parryKnockbackDistance <= 0f || parryKnockbackDuration <= 0f)
            return;

        Vector3 awayFromSource = transform.position - parrySourcePosition;
        awayFromSource.y = 0f;
        Vector3 knockbackDirection = awayFromSource.sqrMagnitude > 0.0001f ? awayFromSource.normalized : -transform.forward;

        if (!TryGetComponent(out PotionKnockbackMover knockbackMover))
            knockbackMover = gameObject.AddComponent<PotionKnockbackMover>();

        knockbackMover.Push(knockbackDirection * parryKnockbackDistance, parryKnockbackDuration);
    }

    // WorldAnimatorSync가 있으면 트리거를 다른 클라이언트에도 보내고, 없으면 이 컴퓨터에서만 재생한다
    private void PlayParriedAnimation()
    {
        const string parriedTrigger = "Parried";

        if (worldAnimatorSync != null)
            worldAnimatorSync.SetTrigger(parriedTrigger);
        else
            animator.SetTrigger(parriedTrigger);
    }


    // 기본 최대 HP에 방 인원수에 따른 보스 배율을 적용한다.
    private int CalculateMaxHp(int playerCount)
    {
        int baseMaxHp = base.MaxHp;

        if (!EnemySo.IsBoss)
            return baseMaxHp;

        int additionalPlayerCount = Mathf.Max(0, playerCount - 1);
        float multiplier = Mathf.Pow(HpMultiplierPerAdditionalPlayer, additionalPlayerCount);

        return Mathf.CeilToInt(baseMaxHp * multiplier);
    }

    // 최대 HP가 변경되어도 남은 체력 비율을 유지한다.
    private int CalculateCurrentHp(int previousHp, int previousMaxHp, int nextMaxHp)
    {
        if (previousHp <= 0 || previousMaxHp <= 0 || nextMaxHp <= 0)
            return 0;

        double hpRatio = (double)previousHp / previousMaxHp;

        return Mathf.Clamp((int)Math.Ceiling(hpRatio * nextMaxHp), 1, nextMaxHp);
    }

    // 방장이 보스의 최대 HP와 현재 HP를 변경하고 다른 플레이어에게 전달한다.
    public void RefreshHealthForPlayerCount(int playerCount)
    {
        if (!IsMaster || !EnemySo.IsBoss || isDie)
            return;

        int nextMaxHp = CalculateMaxHp(playerCount);

        if (nextMaxHp == MaxHp)
            return;

        int nextCurrentHp = CalculateCurrentHp(CurrentHp, MaxHp, nextMaxHp);

        runtimeMaxHp = nextMaxHp;
        CurrentHp = nextCurrentHp;

        OnHpChanged?.Invoke(CurrentHp, MaxHp);
        SendHpSync(false);
    }





    #region 네트워크
    // 방 밖에서는 로컬 실행을 허용하고, 방 안에서는 마스터 클라이언트만 실행 권한을 가진다.
    //private bool IsMaster => !PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient;

    private enum EnemyRPCType : byte
    {
        SyncHp,           // 방장 > 다른 플레이어 : 확정된 HP
        ShowTelegraph,    // 방장 > 다른 플레이어 : 공격 범위 표시
        CancelTelegraph,  // 방장 > 다른 플레이어 : 공격 취소 (그로기, 사망)
        ShowHitParticle, // 방장 > 다른 플레이어 : 피격 파티클 위치
        RegisterStatusEffect = RpcRegisterStatusEffect, // 결정권자 > 모두 : 상태이상 등록 (Entity 공용)
    }


    // 방장이 확정한 HP를 다른 플레이어에게 전송
    private void SendHpSync(bool playFeedback = true)
    {
        if (!IsMaster)
            return;

        PacketData packet = new();

        packet.Write((byte)EnemyRPCType.SyncHp);
        packet.Write(MaxHp);
        packet.Write(CurrentHp);
        packet.Write(playFeedback);

        this.SendRPC(packet, WorldRPCTarget.Others);   // 확장 메서드라 this. 필요. 방장은 이미 적용했으므로 나머지에게만
    }

    // EnemySkill.BeginAttack에서 호출 (방장만)
    public void SendShowTelegraph(int patternId, Vector3 origin, float yaw)
    {
        if (!IsMaster)
            return;

        PacketData packet = new();
        packet.Write((byte)EnemyRPCType.ShowTelegraph);
        packet.Write(patternId);
        packet.Write(origin);
        packet.Write(yaw);
        this.SendRPC(packet, WorldRPCTarget.Others);
    }

    // 그로기,사망 시 진행 중인 공격 취소. 방장이면 다른 플레이어에게도 전달
    private void CancelCurrentAttack()
    {
        enemySkill.CancelAttack();

        if (!IsMaster)
            return;

        // 스킬이 취소된 것도 스킬이 끝난 것으로 보고 다음 스킬 대상을 다시 정한다 (사망 시에는 제외)
        if (!isDie)
            RetargetToNearest();

        PacketData packet = new();
        packet.Write((byte)EnemyRPCType.CancelTelegraph);
        this.SendRPC(packet, WorldRPCTarget.Others);
    }

    // EnemySkill.OnAttackHit 에서 호출(방장만) / 이번 타격에 맞은 위치를 한 번에 전송 >> 애니메이션 이벤트 한 번 >> 묶이는 건 같은 순간에 맞은 여러 대상
    public void SendShowHitParticle(int patternId, List<Vector3> hitPositions)
    {
        if (!IsMaster || hitPositions.Count == 0)
            return;

        PacketData packet = new();
        packet.Write((byte)EnemyRPCType.ShowHitParticle);
        packet.Write(patternId);
        packet.Write(hitPositions.Count);

        foreach(Vector3 hitPosition in hitPositions)
            packet.Write(hitPosition);

        this.SendRPC(packet, WorldRPCTarget.Others); // 방장은 판정 중에 이미 생성했으므로 나머지에게만 전송
    }

    // WorldManager가 ID로 찾아서 호출
    public void ReceiveRPC(PacketData packet)
    {
        EnemyRPCType rpcType = (EnemyRPCType)packet.ReadByte();

        switch (rpcType)
        {
            case EnemyRPCType.SyncHp:
                runtimeMaxHp = packet.ReadInt();
                int receivedHp = packet.ReadInt();
                bool playFeedback = packet.ReadBool();
                ApplyHp(receivedHp, playFeedback);
                break;
            case EnemyRPCType.ShowTelegraph:
                ReceiveShowTelegraph(packet);
                break;

            case EnemyRPCType.CancelTelegraph:
                enemySkill.CancelAttack();
                break;

            case EnemyRPCType.ShowHitParticle:
                ReceiveShowHitParticle(packet);
                break;

            case EnemyRPCType.RegisterStatusEffect:
                ReceiveRegisterStatusEffect(packet);
                break;
        }
    }

    // 피격 장판 생성 RPC Receive
    private void ReceiveShowTelegraph(PacketData packet)
    {
        int patternId = packet.ReadInt();
        Vector3 origin = packet.ReadVector3();
        float yaw = packet.ReadFloat();

        EnemyPatternDataSO patternData = DataDBManager.Instance.PatternDatabase.TryGetDataSO(patternId);

        if (patternData == null)
            return;

        enemySkill.ShowRemoteTelegraph(patternData, origin, Quaternion.Euler(0f, yaw, 0f));
    }

    // 피격 파티클 생성 RPC Receive
    private void ReceiveShowHitParticle(PacketData packet)
    {
        int patternId = packet.ReadInt();
        int hitPositionCount = packet.ReadInt();

        EnemyPatternDataSO patternData = DataDBManager.Instance.PatternDatabase.TryGetDataSO(patternId);

        // 패턴을 못 찾아도 패킷은 끝까지 읽는다.
        for(int i = 0; i < hitPositionCount; i++)
        {
            Vector3 hitPosition = packet.ReadVector3();

            if(patternData != null)
                enemySkill.SpawnHitParticle(patternData, hitPosition);
        }
    }

    // 방장이 확정한 HP나 저장된 HP를 적용 (드롭·파괴는 하지 않음)
    // playFeedback : 실시간 동기화면 true, 저장 데이터 로드면 false (입장 시 소리 재생 방지)
    private void ApplyHp(int hp, bool playFeedback)
    {
        bool wasDie = isDie;
        bool wasGroggyTriggered = hasGroggyTriggered;

        CurrentHp = hp;
        isDie = CurrentHp <= 0;

        if (CurrentHp <= MaxHp * groggyHpRatio)
            hasGroggyTriggered = true;

        behaviorGraphAgent.SetVariableValue("IsDie", isDie);

        if (isDie)
            enemySkill.CancelAttack();

        OnHpChanged?.Invoke(CurrentHp, MaxHp);

        if (!playFeedback)
            return;

        // 한 번에 죽으면 그로기음 없이 사망음만
        if (!wasDie && isDie)
            PlayEnemySound(EnemySo.DieSound);
        else if (!wasGroggyTriggered && hasGroggyTriggered)
            PlayEnemySound(EnemySo.GroggySound);
    }
    #endregion
}
