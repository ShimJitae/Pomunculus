using Photon.Pun;
using System;
using System.Collections.Generic;
using UnityEngine;

public enum ProjectileMoveType
{
    Straight,   // 직선형: 방향으로 날아가다 처음 닿은 플레이어 1명에게 피해, 벽·사거리 끝에서는 그냥 사라짐
    Throw,      // 투척형: 정해진 위치로 던짐. 날아가다 플레이어에 닿거나 착지하면 그 자리 반경 안의 모두에게 피해
}


// 스킬 파티클 프리팹 안에서 날아가는 투사체 (직선형 / 투척형).
// EnemySkill이 스킬 파티클을 꺼낸 직후 LaunchStraight / LaunchThrow로 피해·거리·반경을 넘겨야 출발한다 (값은 패턴 SO에서).
// 이동·판정은 모든 클라이언트에서 같이 돌고, 피해는 방장만 준다.
public class EnemyProjectile : MonoBehaviour
{
    [Header("이동")]
    [SerializeField] private ProjectileMoveType moveType = ProjectileMoveType.Straight;
    [SerializeField] private Vector3 localMoveAxis = Vector3.forward;  // 직선형 진행 방향 (Vefects 이펙트는 +X)
    [SerializeField, Min(0f)] private float moveSpeed = 25f;           // 직선형 속도
    [SerializeField, Min(0.05f)] private float throwDuration = 0.6f;   // 투척형 비행 시간(초)
    [SerializeField, Min(0f)] private float throwHeight = 2f;          // 투척형 최고 높이 (연출용, 판정과 무관)

    [Header("판정")]
    [SerializeField] private LayerMask hitLayers;                      // 피해 대상 (Player)
    [SerializeField] private LayerMask blockLayers;                    // 직선형 : 닿으면 피해 없이 터지는 레이어 (벽)
    [SerializeField, Min(0f)] private float throwTouchRadius = 0.5f;   // 투척형 : 날아가는 중 닿는 반경 (모델 크기에 맞춤)

    [Header("이펙트")]
    [SerializeField] private GameObject projectileVisual;              // 날아가는 모델 (이 오브젝트의 자식). 맞으면 끄고 발사 때 켠다
    [SerializeField] private ParticleSystem projectileEffect;          // 날아가는 파티클 (선택)
    [SerializeField] private ParticleSystem impactEffect;              // 터지는 이펙트 (이 오브젝트 밖, 루트의 자식)
    [SerializeField] private ParticleSystem[] extraClearEffects;       // 스스로 날아가는 다른 파티클 (루트의 불덩이 머리 등). 끝날 때 입자만 지운다

    [Header("사운드")]
    [SerializeField] private AudioSO impactSound; // 터지는 순간의 소리

    private readonly RaycastHit[] targetHits = new RaycastHit[8];
    private readonly Collider[] landingHits = new Collider[16];
    private readonly HashSet<IDamageable> landingTargets = new();

    public ProjectileMoveType MoveType => moveType;

    private Vector3 startLocalPosition;
    private Vector3 moveDirection;
    private Vector3 sourcePosition;
    private bool isFlying;

    // 발사할 때 패턴 SO 값으로 채워진다
    private IDamageable ownerTarget;        // 발사한 몬스터 (자기 공격에 맞지 않는다)

    private int damage;
    private float remainingDistance;        // 직선형: 남은 거리
    private float hitRadius;                // 직선형: 닿는 반경

    private Vector3 throwStartPosition;     // 투척형: 출발 위치
    private Vector3 landingPosition;        // 투척형: 떨어질 위치
    private float explosionRadius;          // 투척형: 폭발 반경
    private float throwElapsed;             // 투척형: 날아간 시간
    private Action onLanded;                // 투척형: 착지(또는 중간에 꺼짐) 알림

    private void Awake()
    {
        startLocalPosition = transform.localPosition;
    }

    // 스킬 파티클이 켜질 때마다 출발 위치로 돌려놓고 발사 명령을 기다린다
    private void OnEnable()
    {
        transform.localPosition = startLocalPosition;
        moveDirection = transform.TransformDirection(localMoveAxis).normalized;
        sourcePosition = transform.position;
        isFlying = false;
        onLanded = null;

        if (projectileVisual != null)
            projectileVisual.SetActive(true);
    }

    // 날아가는 중에 꺼지면(루트 파티클이 먼저 끝남 등) 착지 알림만 보내서 예고 표시가 남지 않게 한다
    private void OnDisable()
    {
        isFlying = false;
        NotifyLanded();
    }

    // 직선형 발사: 피해, 날아갈 거리(공격 범위 length), 닿는 반경(공격 범위 width / 2)
    public void LaunchStraight(IDamageable owner, int projectileDamage, float travelDistance, float touchRadius)
    {
        StopImpactEffect();
        ownerTarget = owner;

        damage = projectileDamage;
        remainingDistance = travelDistance;
        hitRadius = touchRadius;
        isFlying = true;
    }

    // 투척형 발사: 피해, 떨어질 위치(공격 범위 중심), 폭발 반경(공격 범위 radius), 착지했을 때 부를 함수
    public void LaunchThrow(IDamageable owner, int projectileDamage, Vector3 targetPosition, float blastRadius, Action landedCallback)
    {
        StopImpactEffect();
        ownerTarget = owner;

        damage = projectileDamage;
        throwStartPosition = transform.position;
        landingPosition = targetPosition;
        explosionRadius = blastRadius;
        throwElapsed = 0f;
        onLanded = landedCallback;
        isFlying = true;
    }

    private void Update()
    {
        if (!isFlying)
            return;

        if (moveType == ProjectileMoveType.Throw)
            UpdateThrow();
        else
            UpdateStraight();
    }

    private void UpdateStraight()
    {
        Vector3 currentPosition = transform.position;
        float stepDistance = Mathf.Min(moveSpeed * Time.deltaTime, remainingDistance);

        // 벽으로 가는 선으로 검사 (판정 반경이 커도 바닥에 걸리지 않게)
        float blockDistance = float.MaxValue;

        if(blockLayers != 0 && Physics.Raycast(currentPosition, moveDirection, out RaycastHit blockHit, stepDistance, blockLayers, QueryTriggerInteraction.Ignore))
        {
            blockDistance = blockHit.distance;
        }

        // 플레이어는 이번 프레임 이동 구간 전체를 구로 쓸어서 검사(빨라도 건너뛰지 않음)
        IDamageable hitTarget = FindNearestTarget(currentPosition, moveDirection, stepDistance, hitRadius, out float targetDistance);

        if(hitTarget != null && targetDistance <= blockDistance)
        {
            if(!PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient)
                hitTarget.TakeDamage(damage, sourcePosition);

            Finish(currentPosition + moveDirection * targetDistance, true); // 플레이어에 맞으면 터지는 이펙트
            
            return;
        }

        if (blockDistance < float.MaxValue)
        {
            Finish(currentPosition + moveDirection * blockDistance, false);   // 벽: 그냥 사라짐
            return;
        }

        transform.position = currentPosition + moveDirection * stepDistance;
        remainingDistance -= stepDistance;

        if (remainingDistance <= 0f)
            Finish(transform.position, false);  // 사거리 끝 : 그냥 사라짐
    }

    // 바닥 위치는 직선으로 옮기고, 높이만 포물선(중간 지점에서 throwHeight)으로 더한다
    // 날아가는 중에 플레이어에 닿으면 그 자리에서, 끝까지 가면 착지 위치에서 폭발한다
    private void UpdateThrow()
    {
        Vector3 previousPosition = transform.position;

        throwElapsed += Time.deltaTime;
        float progress = Mathf.Clamp01(throwElapsed / throwDuration);

        Vector3 groundPosition = Vector3.Lerp(throwStartPosition, landingPosition, progress);
        float arcHeight = throwHeight * 4f * progress * (1f - progress);
        Vector3 nextPosition = groundPosition + Vector3.up * arcHeight;

        // 이번 프레임 이동 구간 전체를 구로 쓸어서 검사 (빨라도 건너뛰지 않음)
        Vector3 stepVector = nextPosition - previousPosition;
        float stepDistance = stepVector.magnitude;

        if (stepDistance > 0f)
        {
            Vector3 stepDirection = stepVector / stepDistance;
            IDamageable touchedTarget = FindNearestTarget(previousPosition, stepDirection, stepDistance,
                throwTouchRadius, out float touchDistance);

            if (touchedTarget != null)
            {
                Explode(previousPosition + stepDirection * touchDistance);
                return;
            }
        }

        transform.position = nextPosition;

        if (progress >= 1f)
            Explode(landingPosition);
    }

    // 이동 구간을 구로 쓸어서 가장 먼저 닿는 피해 대상을 찾는다 (직선형, 투척형 공용)
    private IDamageable FindNearestTarget(Vector3 startPosition, Vector3 castDirection, float stepDistance, float castRadius, out float nearestDistance)
    {
        nearestDistance = float.MaxValue;
        IDamageable nearestTarget = null;

        int hitCount = Physics.SphereCastNonAlloc(startPosition, castRadius, castDirection, targetHits,
            stepDistance, hitLayers, QueryTriggerInteraction.Ignore);

        for (int index = 0; index < hitCount; index++)
        {
            RaycastHit targetHit = targetHits[index];
            if (targetHit.distance >= nearestDistance) continue;

            IDamageable damageTarget = targetHit.collider.GetComponentInParent<IDamageable>();
            if (damageTarget == null) continue;
            if (damageTarget == ownerTarget) continue;   // 발사한 몬스터 자신 제외

            nearestTarget = damageTarget;
            nearestDistance = targetHit.distance;
        }

        return nearestTarget;
    }

    // 투척형 폭발: 닿은 곳 또는 착지 위치를 중심으로 반경 안의 모두에게 피해(방장만), 터지는 이펙트, 착지 알림
    private void Explode(Vector3 explosionCenter)
    {
        if (!PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient)
            DamageTargetsInRadius(explosionCenter);

        Finish(explosionCenter, true);
        NotifyLanded();
    }

    private void DamageTargetsInRadius(Vector3 explosionCenter)
    {
        landingTargets.Clear();

        int hitCount = Physics.OverlapSphereNonAlloc(explosionCenter, explosionRadius, landingHits,
            hitLayers, QueryTriggerInteraction.Ignore);

        for (int index = 0; index < hitCount; index++)
        {
            IDamageable damageTarget = landingHits[index].GetComponentInParent<IDamageable>();
            if (damageTarget == null) continue;
            if (damageTarget == ownerTarget) continue;   // 발사한 몬스터 자신 제외
            if (!landingTargets.Add(damageTarget)) continue;   // 콜라이더가 여러 개인 대상 중복 방지

            damageTarget.TakeDamage(damage, explosionCenter);
        }
    }

    // 착지 알림은 한 번만 보낸다 (착지 후 OnDisable에서 다시 부르지 않도록 비움)
    private void NotifyLanded()
    {
        Action landedCallback = onLanded;
        onLanded = null;
        landedCallback?.Invoke();
    }

    // 터지는 이펙트가 Play On Awake로 켜지자마자 재생되는 것을 막는다 (발사는 모든 OnEnable 이후에 불린다)
    private void StopImpactEffect()
    {
        if (impactEffect != null)
            impactEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    // 모델·파티클을 지우고 사라짐. 터지는 이펙트는 playImpact일 때만 (직선형: 플레이어에 맞았을 때, 투척형: 폭발할 때)
    // 루트는 파티클이 끝나면 Stop Action(Disable)으로 꺼진다
    private void Finish(Vector3 endPosition, bool playImpact)
    {
        isFlying = false;
        transform.position = endPosition;

        if (projectileVisual != null)
            projectileVisual.SetActive(false);

        if (projectileEffect != null)
            projectileEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // 루트처럼 멈추면 안되는 파티클은 입자만 지운다 (멈추면 Stop Action)
        if(extraClearEffects != null)
        {
            foreach (ParticleSystem clearEffect in extraClearEffects)
            {
                if (clearEffect != null)
                    clearEffect.Clear(false);
            }
        }

        if (playImpact && impactEffect != null)
        {
            impactEffect.transform.position = endPosition;
            impactEffect.Play(true);
        }

        if (playImpact)
            PlayImpactSound(endPosition);
    }

    // 터지는 순간 소리, 투사체는 모든 클라이언트에서 같이 날아가므로 각자 로컬에서 소리 출력
    private void PlayImpactSound(Vector3 impactPosition)
    {
        if (impactSound == null || AudioManager.Instance == null)
            return;

        AudioManager.Instance.PlaySound(impactSound, impactPosition);
    }
}
