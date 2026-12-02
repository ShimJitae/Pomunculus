using System;
using UnityEngine;

// 저항 포션 자동 사용 여부. 이 컴퓨터만의 개인 설정이라 PlayerPrefs에 저장한다
public static class AutoResistSetting
{
    private const string PrefsKey = "Pomunculus.AutoResistPotion";

    public static event Action<bool> OnChanged;

    // 켜져 있으면 저주가 걸리기 직전에 인벤토리의 저항 포션을 자동으로 쓴다. 기본값은 켜짐
    public static bool IsEnabled
    {
        get => PlayerPrefs.GetInt(PrefsKey, 1) == 1;
        set
        {
            if (IsEnabled == value) return;
            PlayerPrefs.SetInt(PrefsKey, value ? 1 : 0);
            PlayerPrefs.Save();
            OnChanged?.Invoke(value);
        }
    }
}
