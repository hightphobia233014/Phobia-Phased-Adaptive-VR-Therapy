using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using FearExposure.Level1;

public class GameStartMenu : MonoBehaviour
{
    [Header("UI Pages")]
    public GameObject mainMenu;
    public GameObject options;
    public GameObject about;

    [Header("Main Menu Buttons")]
    public Button startButton;
    [Tooltip("Resumes the last level reached (Level02: the last section reached). Greyed out when there is no save.")]
    public Button continueButton;
    public Button optionButton;
    public Button aboutButton;
    public Button quitButton;

    [Header("Level Select (always open, no Level-01 completion needed)")]
    public Button acrophobiaButton;
    [Tooltip("Scene loaded by the Acrophobia button (must be in Build Settings).")]
    public string acrophobiaScene = "Level-01";
    public Button claustrophobiaButton;
    [Tooltip("Scene loaded by the Claustrophobia button (must be in Build Settings).")]
    public string claustrophobiaScene = "Level02";

    public List<Button> returnButtons;

    // Start is called before the first frame update
    void Start()
    {
        EnableMainMenu();

        //Hook events
        startButton.onClick.AddListener(StartGame);
        if (continueButton != null)
        {
            continueButton.onClick.AddListener(ContinueGame);
            bool has = LevelProgress.HasSave;
            continueButton.interactable = has;
            TMP_Text label = continueButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = has ? "Continue\n<size=60%>" + LevelProgress.SavedLevelName + "</size>" : "Continue\n<size=60%>no saved session yet</size>";
        }
        if (acrophobiaButton != null)
        {
            acrophobiaButton.interactable = true;
            acrophobiaButton.onClick.AddListener(PlayAcrophobia);
        }
        if (claustrophobiaButton != null)
        {
            claustrophobiaButton.interactable = true;
            claustrophobiaButton.onClick.AddListener(PlayClaustrophobia);
        }
        optionButton.onClick.AddListener(EnableOption);
        aboutButton.onClick.AddListener(EnableAbout);
        quitButton.onClick.AddListener(QuitGame);

        foreach (var item in returnButtons)
        {
            item.onClick.AddListener(EnableMainMenu);
        }
    }

    public void QuitGame()
    {
        Application.Quit();
    }

    public void StartGame()
    {
        HideAll();
        SceneTransitionManager.singleton.GoToSceneAsync(1);
    }

    /// <summary>Acrophobia (heights): Level-01 from the start.</summary>
    public void PlayAcrophobia()
    {
        LoadLevel(acrophobiaScene);
    }

    /// <summary>Claustrophobia (confined spaces): Level02 from Section 1, open whether or not Level-01 was finished.</summary>
    public void PlayClaustrophobia()
    {
        LevelProgress.SavedConfinedSection = 0;          // fresh run (Continue still resumes a saved section)
        LevelProgress.SetPendingConfinedIntro(false);    // no "you finished the skyline" intro when picked from the menu
        LoadLevel(claustrophobiaScene);
    }

    public void LoadLevel(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError("[GameStartMenu] Scene '" + sceneName + "' is not in Build Settings.");
            return;
        }
        HideAll();
        if (SceneTransitionManager.singleton != null) SceneTransitionManager.singleton.GoToSceneAsync(sceneName);
        else SceneManager.LoadScene(sceneName);
    }

    public void ContinueGame()
    {
        if (!LevelProgress.HasSave) { StartGame(); return; }
        HideAll();
        SceneTransitionManager.singleton.GoToSceneAsync(LevelProgress.LastSceneIndex);
    }

    public void HideAll()
    {
        mainMenu.SetActive(false);
        options.SetActive(false);
        about.SetActive(false);
    }

    public void EnableMainMenu()
    {
        mainMenu.SetActive(true);
        options.SetActive(false);
        about.SetActive(false);
    }
    public void EnableOption()
    {
        mainMenu.SetActive(false);
        options.SetActive(true);
        about.SetActive(false);
    }
    public void EnableAbout()
    {
        mainMenu.SetActive(false);
        options.SetActive(false);
        about.SetActive(true);
    }
}
