using UnityEngine;
using UnityEngine.UI;

public class AudioPanelCtrl : MonoBehaviour
{
    [SerializeField] private GameObject audioPanel;
    
    public void OnClickAudioSettingsButton()
    {
        audioPanel.SetActive(true);
    }

    public void OnClickCloseAudioSettingButton()
    {
        audioPanel.SetActive(false);
    }
}
