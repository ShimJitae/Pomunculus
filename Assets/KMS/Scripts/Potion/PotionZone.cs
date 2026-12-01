// 바닥에 깔려 일정 시간 동안 범위 안 대상에게 주기적으로 효과를 준다
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PotionZone : MonoBehaviour
{
    private readonly Collider[] hitBuffer = new Collider[64];
    private readonly HashSet<IDamageable> zoneTargets = new HashSet<IDamageable>();

    private IReadOnlyList<PotionEffect> tickEffects;
    private float radius;
    private float tickInterval;
    private float nextTickTime;
    private LayerMask hitLayers;
    private GameObject thrower;
    private bool isBurst;                  // 지연 폭발: 한 번 터지고 사라진다
    private GameObject burstEffectPrefab;
    private float burstEffectLifetime;
    private AudioSO burstSound;                              // 지연 폭발이 터질 때 낼 소리
    private AudioManager.SoundHandle loopSoundHandle;        // 장판이 깔려 있는 동안 나는 반복 소리

    [Header("범위 표시")]
    [Tooltip("장판 범위 테두리. Loop 켜고 Use World Space는 끈다")]
    [SerializeField] private LineRenderer rangeCircle;
    [SerializeField] private int circleSegmentCount = 40;
    [SerializeField] private float circleHeightOffset = 0.05f;   // 바닥에 묻히지 않게 살짝 띄움

    // 장판 설정을 받고 duration 뒤에 사라지도록 예약한다
    public void Initialize(float radius, float duration, float tickInterval,
        IReadOnlyList<PotionEffect> tickEffects, GameObject thrower, LayerMask hitLayers)
    {
        this.radius = radius;
        this.tickInterval = tickInterval;
        this.tickEffects = tickEffects;
        this.thrower = thrower;
        this.hitLayers = hitLayers;
        nextTickTime = Time.time;   // 깔리자마자 1회
        PotionFadeOut fadeOut = PotionFadeOut.Schedule(gameObject, duration);   // 바로 지우지 않고 서서히 사라지게
        fadeOut.OnFadeStarted += HandleFadeStarted;
        DrawRangeCircle();
    }

    // 장판이 깔려 있는 동안 반복 소리를 낸다 (AudioSO의 Loop를 켜 둔다). 장판이 사라지기 시작하면 멈춘다
    public void PlayLoopSound(AudioSO loopSound)
    {
        if (loopSound == null || AudioManager.Instance == null) return;
        StopLoopSound();
        loopSoundHandle = AudioManager.Instance.PlaySound(loopSound, transform.position);
    }

    // 지연 폭발이 터질 때 낼 소리를 정한다
    public void SetBurstSound(AudioSO sound) => burstSound = sound;

    // 사라지기 시작하면 효과 주기와 반복 소리를 멈춘다 (판정은 원래 지속시간에 끝난다)
    private void HandleFadeStarted()
    {
        tickEffects = null;
        StopLoopSound();
    }

    private void StopLoopSound()
    {
        if (!loopSoundHandle.IsValid) return;
        if (AudioManager.Instance != null) AudioManager.Instance.StopSfx(loopSoundHandle);
        loopSoundHandle = default;
    }

    // 장판이 다른 이유로 먼저 지워져도 반복 소리가 남지 않게 한다
    private void OnDestroy() => StopLoopSound();

    /// <summary>
    /// 지연 폭발로 쓴다. 범위 원을 바로 그려 경고로 보여 주고, delay 뒤 한 번만 효과를 준 뒤
    /// 터지는 이펙트(선택)를 남기고 사라진다.
    /// </summary>
    public void InitializeBurst(float radius, float delay, IReadOnlyList<PotionEffect> burstEffects,
        GameObject burstEffectPrefab, float burstEffectLifetime, GameObject thrower, LayerMask hitLayers)
    {
        this.radius = radius;
        tickEffects = burstEffects;
        this.burstEffectPrefab = burstEffectPrefab;
        this.burstEffectLifetime = burstEffectLifetime;
        this.thrower = thrower;
        this.hitLayers = hitLayers;
        isBurst = true;
        nextTickTime = Time.time + delay;
        DrawRangeCircle();
    }

    void Update()
    {
        if (tickEffects == null || Time.time < nextTickTime) return;
        nextTickTime = Time.time + tickInterval;
        ApplyTick();

        if (isBurst) Burst();
    }

    // 지연 폭발이 터진 뒤 이펙트를 남기고, 후처리가 끝나면 장판을 없앤다
    private void Burst()
    {
        IReadOnlyList<PotionEffect> burstEffects = tickEffects;
        tickEffects = null;
        if (burstEffectPrefab != null)
        {
            GameObject effect = Instantiate(burstEffectPrefab, transform.position, Quaternion.identity);
            Destroy(effect, burstEffectLifetime);
        }
        if (burstSound != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySound(burstSound, transform.position);
        StartCoroutine(FinishBurstRoutine(burstEffects));
    }

    // 폭발로 떨어진 드롭 아이템이 물리 검사에 잡히도록 한 프레임 기다린 뒤 후처리하고, 경고 원을 서서히 지운다
    private IEnumerator FinishBurstRoutine(IReadOnlyList<PotionEffect> burstEffects)
    {
        yield return null;
        PotionImpactContext context = new PotionImpactContext(transform.position, thrower, hitLayers);
        foreach (PotionEffect effect in burstEffects)
            effect?.OnBurstApplied(context);
        PotionFadeOut.Schedule(gameObject, 0f);
    }

    // 범위 안 대상을 모아 결정권이 있는 대상에게만 효과를 준다
    private void ApplyTick()
    {
        zoneTargets.Clear();
        int count = Physics.OverlapSphereNonAlloc(transform.position, radius, hitBuffer, hitLayers);
        for (int i = 0; i < count; i++)
        {
            IDamageable target = hitBuffer[i].GetComponentInParent<IDamageable>();
            if (target != null) zoneTargets.Add(target);
        }

        foreach (IDamageable target in zoneTargets)
        {
            Entity entity = target as Entity;
            if (!PotionTargeting.HasAuthority(entity)) continue;

            PotionTargetFlags relation = PotionTargeting.GetRelation(entity, thrower);
            PotionHitContext context = new PotionHitContext(entity, target, transform.position, thrower);
            PotionEffect.ApplyAll(tickEffects, relation, context);
        }
    }

    // 실제 판정 반경과 같은 크기로 범위 원을 그린다
    private void DrawRangeCircle()
    {
        if (rangeCircle == null) return;

        rangeCircle.useWorldSpace = false;   // 장판 위치 기준 로컬 좌표로 그린다
        rangeCircle.loop = true;
        rangeCircle.positionCount = circleSegmentCount;
        for (int i = 0; i < circleSegmentCount; i++)
        {
            float angle = 2f * Mathf.PI * i / circleSegmentCount;
            rangeCircle.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, circleHeightOffset, Mathf.Sin(angle) * radius));
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}