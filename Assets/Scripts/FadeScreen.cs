using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FadeScreen : MonoBehaviour
{
    public bool fadeOnStart = true;
    public float fadeDuration = 2;
    public Color fadeColor;
    public AnimationCurve fadeCurve;
    public string colorPropertyName = "_Color";
    private Renderer rend;

    // Start is called before the first frame update
    void Start()
    {
        rend = GetComponent<Renderer>();
        if (rend != null) rend.enabled = false;

        if (fadeOnStart)
            FadeIn();
    }

    public void FadeIn()
    {
        Fade(1, 0);
    }
    
    public void FadeOut()
    {
        Fade(0, 1);
    }

    public void Fade(float alphaIn, float alphaOut)
    {
        if (rend == null) rend = GetComponent<Renderer>();
        if (rend == null) return;
        StartCoroutine(FadeRoutine(alphaIn, alphaOut));
    }

    public IEnumerator FadeRoutine(float alphaIn, float alphaOut)
    {
        if (rend == null) yield break;
        rend.enabled = true;

        float dur = Mathf.Max(0.01f, fadeDuration);
        float timer = 0f;
        while (timer <= dur)
        {
            Color newColor = fadeColor;
            float t = fadeCurve != null && fadeCurve.length > 0 ? fadeCurve.Evaluate(timer / dur) : (timer / dur);
            newColor.a = Mathf.Lerp(alphaIn, alphaOut, t);

            ApplyColor(newColor);

            timer += Time.deltaTime;
            yield return null;
        }

        Color newColor2 = fadeColor;
        newColor2.a = alphaOut;
        ApplyColor(newColor2);

        if (alphaOut <= 0.001f)
            rend.enabled = false;
    }

    private void ApplyColor(Color c)
    {
        if (rend == null || rend.material == null) return;
        if (rend.material.HasProperty(colorPropertyName)) rend.material.SetColor(colorPropertyName, c);
        if (rend.material.HasProperty("_BaseColor")) rend.material.SetColor("_BaseColor", c);
        if (rend.material.HasProperty("_Color")) rend.material.SetColor("_Color", c);
    }
}
