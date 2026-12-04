// 모든 포션 효과의 기반. PotionData 안에 SerializeReference로 저장된다
using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public abstract class PotionEffect
{
    [Tooltip("이 효과가 적용될 대상 (Ally = 다른 플레이어, Self = 던진 사람, Gatherable = 채집물)")]
    [SerializeField] private PotionTargetFlags affectedTargets = PotionTargetFlags.Enemy;
    // 조준 원에 표시할 효과 범위. 범위가 없는 효과는 0
    public virtual float AreaRadius => 0f;

    // 이 대상 관계에 효과를 적용할 수 있는지 확인한다
    public bool CanAffect(PotionTargetFlags relation) => (affectedTargets & relation) != 0;

    // 대상 하나에 효과를 적용한다
    public abstract void Apply(in PotionHitContext context);

    // 착탄 시 대상과 상관없이 모든 클라이언트에서 한 번 호출된다 (장판 생성 등)
    public virtual void OnImpact(in PotionImpactContext context) { }

    // 지연 폭발이 범위 안 대상에게 효과를 준 뒤 모든 클라이언트에서 한 번 호출된다 (폭발로 생긴 드롭 아이템 처리 등)
    public virtual void OnBurstApplied(in PotionImpactContext context) { }

    /// <summary>
    /// 대상 관계에 맞는 효과를 대상 하나에 적용한다. 피해는 나머지 효과를 모두 적용한 뒤에 준다.
    /// 상태이상·채집 강화가 피해로 대상이 죽기 전에 걸려야 상태이상 드롭(숯 등)과 취약이 제대로 동작한다.
    /// </summary>
    public static void ApplyAll(IReadOnlyList<PotionEffect> effects, PotionTargetFlags relation, in PotionHitContext context)
    {
        foreach (PotionEffect effect in effects)
        {
            if (effect != null && effect is not DamagePotionEffect && effect.CanAffect(relation))
                effect.Apply(context);
        }

        foreach (PotionEffect effect in effects)
        {
            if (effect is DamagePotionEffect && effect.CanAffect(relation))
                effect.Apply(context);
        }
    }
}