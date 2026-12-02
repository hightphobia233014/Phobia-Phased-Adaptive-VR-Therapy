using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

public class SetOptionFromUI : MonoBehaviour
{
    public Scrollbar volumeSlider;
    public TMPro.TMP_Dropdown turnDropdown;
    public SetTurnTypeFromPlayerPref turnTypeFromPlayerPref;

    private void Start()
    {
        if (PlayerPrefs.HasKey("volume"))
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat("volume", 1f));
        else if (AudioListener.volume <= 0.01f)
            AudioListener.volume = 1f;

        if (volumeSlider != null)
        {
            volumeSlider.SetValueWithoutNotify(AudioListener.volume);
            volumeSlider.onValueChanged.AddListener(SetGlobalVolume);
        }

        if (turnDropdown != null)
        {
            turnDropdown.onValueChanged.AddListener(SetTurnPlayerPref);
            if (PlayerPrefs.HasKey("turn"))
                turnDropdown.SetValueWithoutNotify(PlayerPrefs.GetInt("turn"));
        }
    }

    public void SetGlobalVolume(float value)
    {
        float v = Mathf.Clamp01(value);
        AudioListener.volume = v;
        PlayerPrefs.SetFloat("volume", v);
    }

    public void SetTurnPlayerPref(int value)
    {
        PlayerPrefs.SetInt("turn", value); 
        turnTypeFromPlayerPref.ApplyPlayerPref();
    }
}
