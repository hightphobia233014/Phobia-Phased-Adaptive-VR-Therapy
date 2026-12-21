using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneTransitionManager : MonoBehaviour
{
    public FadeScreen fadeScreen;
    public static SceneTransitionManager singleton;

    private void Awake()
    {
        if (singleton && singleton != this)
            Destroy(singleton);

        singleton = this;
    }

    public void GoToScene(int sceneIndex)
    {
        StartCoroutine(GoToSceneRoutine(sceneIndex));
    }

    IEnumerator GoToSceneRoutine(int sceneIndex)
    {
        float wait = fadeScreen != null ? Mathf.Max(0.1f, fadeScreen.fadeDuration) : 0f;
        if (fadeScreen != null)
        {
            fadeScreen.FadeOut();
            yield return new WaitForSeconds(wait);
        }

        // Launch the new scene
        SceneManager.LoadScene(sceneIndex);
    }

    public void GoToSceneAsync(int sceneIndex)
    {
        StartCoroutine(GoToSceneAsyncRoutine(sceneIndex, null));
    }

    /// <summary>Same fade + async load, by scene name (used by the start menu level buttons).</summary>
    public void GoToSceneAsync(string sceneName)
    {
        StartCoroutine(GoToSceneAsyncRoutine(-1, sceneName));
    }

    IEnumerator GoToSceneAsyncRoutine(int sceneIndex, string sceneName)
    {
        float wait = fadeScreen != null ? Mathf.Max(0.1f, fadeScreen.fadeDuration) : 0f;
        if (fadeScreen != null) fadeScreen.FadeOut();

        AsyncOperation operation = string.IsNullOrEmpty(sceneName)
            ? SceneManager.LoadSceneAsync(sceneIndex)
            : SceneManager.LoadSceneAsync(sceneName);
        if (operation == null) yield break;
        operation.allowSceneActivation = false;

        float timer = 0f;
        while (timer <= wait)
        {
            timer += Time.deltaTime;
            yield return null;
        }

        operation.allowSceneActivation = true;
        while (!operation.isDone) yield return null;
    }
}
