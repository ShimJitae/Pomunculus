using UnityEngine;

public enum PickupCategory { Material, Potion }

// 토스트 한 장에 표시할 값
public readonly struct PickupToastData
{
    public readonly string ItemName;
    public readonly int Amount;
    public readonly Sprite Icon;
    public readonly PickupCategory Category;
    public readonly string CategoryLabel;   // 비어 있으면 분류 이름(포션/재료)을 쓴다
    public readonly string AmountLabel;     // 비어 있으면 ×수량을 쓴다

    // 생성자. 획득이 아닌 알림(자동 사용, 설정 변경)은 categoryLabel·amountLabel로 문구를 바꾼다
    public PickupToastData(string itemName, int amout, Sprite icon, PickupCategory category,
        string categoryLabel = null, string amountLabel = null)
    {
        ItemName = itemName;
        Amount = amout;
        Icon = icon;
        Category = category;
        CategoryLabel = categoryLabel;
        AmountLabel = amountLabel;
    }
}
