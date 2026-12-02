using Pomunculus.Items;
using System;
using System.Collections.Generic;

/// <summary>
/// 저주가 걸리기 직전, 그 저주를 막을 저항이 없으면 인벤토리의 저항 포션을 한 개 자동으로 쓴다.
/// 결정권자(소유자) 컴퓨터의 Entity.RegisterStatusEffect에서만 호출되므로 포션은 한 번만 줄어든다.
/// 저항 종류가 적은 포션부터 쓰므로, 세 저항을 모두 주는 정화 포션은 항상 가장 마지막에 쓴다.
/// </summary>
public class CurseAutoResist
{
    private readonly Entity owner;
    private readonly Inventory inventory;
    private readonly StatusEffectController statusController;

    public event Action<PotionData> OnPotionAutoUsed; // 포션을 자동으로 쓴 직후. 내 플레이어에서만 발생

    public CurseAutoResist(Entity owner, Inventory inventory, StatusEffectController statusController)
    {
        this.owner = owner;
        this.inventory = inventory;
        this.statusController = statusController;
    }

    // 들어오는 저주 incomingCount중첩을 다 막을 저항이 없으면, 맞는 저항 포션을 써서 저주보다 먼저 저항을 건다
    public void TryUseFor(StatusEffectType incomingType, int incomingCount = 1)
    {
        if (!AutoResistSetting.IsEnabled || inventory == null || statusController == null || owner.CheckDie())
            return;

        if (!IsCurse(incomingType) || GetResistanceStacks(incomingType) >= incomingCount)
            return;

        PotionData potion = FindPotionToUse(incomingType);
        if (potion == null || !inventory.RemoveItem(potion.Id))
            return;

        // 던진 포션이 나에게 맞은 것과 같은 저항을 건다. 저주 전송보다 먼저 보내므로 이번 저주부터 막힌다
        foreach (PotionEffect effect in potion.Effects)
        {
            if (effect is StatusPotionEffect status)
                owner.RegisterStatusEffect(status.StatusType, status.StackCount);
        }

        if (potion.ImpactSound != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySound(potion.ImpactSound, owner.transform.position);

        OnPotionAutoUsed?.Invoke(potion);
    }

    // 상태 데이터의 분류가 저주인지 확인한다
    private static bool IsCurse(StatusEffectType type)
    {
        StatusEffectManager manager = StatusEffectManager.Instance;
        StatusEffectData data = manager != null ? manager.GetSOData(type) : null;
        return data != null && data.EffectCategory == EffectCategory.Curse;
    }

    // 이 저주를 막을 수 있는 남은 저항 중첩 수 (충분하면 포션을 아낀다)
    private int GetResistanceStacks(StatusEffectType curseType)
    {
        List<StatusEffect> activeEffects = statusController.ActiveStatusEffects;
        if (activeEffects == null) return 0;

        int stacks = 0;
        foreach (StatusEffect effect in activeEffects)
        {
            StatusEffectData blocked = effect.Data != null ? effect.Data.BlockedStatusEffect : null;
            if (blocked != null && blocked.StatusEffectType == curseType && effect.RemainingDuration > 0f)
                stacks += effect.StackCount;
        }
        return stacks;
    }

    // 이 저주를 막는 저항 포션 중 저항 종류가 가장 적은 것을 고른다. 같으면 ID가 작은 쪽
    private PotionData FindPotionToUse(StatusEffectType curseType)
    {
        PotionDatabase database = PotionDatabase.Instance;
        if (database == null) return null;

        PotionData best = null;
        int bestResistanceCount = int.MaxValue;

        foreach (InventorySlot slot in inventory.Slots)
        {
            if (slot.Amount <= 0) continue;

            PotionData potion = database.Find(slot.ItemId);
            if (potion == null) continue;

            int resistanceCount = CountResistancesIfBlocks(potion, curseType);
            if (resistanceCount <= 0) continue;

            if (resistanceCount < bestResistanceCount ||
                (resistanceCount == bestResistanceCount && potion.Id < best.Id))
            {
                best = potion;
                bestResistanceCount = resistanceCount;
            }
        }
        return best;
    }

    /// <summary>
    /// 저항만 주는 포션이고 그중 하나가 curseType을 막으면 저항 종류 수를, 아니면 0을 돌려준다.
    /// 회복·피해 등 다른 효과가 섞인 포션(엘릭서 등)은 귀하므로 자동으로 쓰지 않는다.
    /// </summary>
    private static int CountResistancesIfBlocks(PotionData potion, StatusEffectType curseType)
    {
        StatusEffectManager manager = StatusEffectManager.Instance;
        if (manager == null || potion.Effects.Count == 0) return 0;

        int resistanceCount = 0;
        bool blocksCurse = false;

        foreach (PotionEffect effect in potion.Effects)
        {
            if (effect is not StatusPotionEffect status) return 0;

            StatusEffectData data = manager.GetSOData(status.StatusType);
            StatusEffectData blocked = data != null ? data.BlockedStatusEffect : null;
            if (blocked == null) return 0;

            resistanceCount++;
            if (blocked.StatusEffectType == curseType)
                blocksCurse = true;
        }
        return blocksCurse ? resistanceCount : 0;
    }
}
