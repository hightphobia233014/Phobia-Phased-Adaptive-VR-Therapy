using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// End of the Skyline Mission (Level-01-pt2): the "you did it" moment, then the hand-off to Level02.
    /// Fireworks over the city, a fanfare, a haptic pulse, a results card that names what the player achieved,
    /// and two choices: continue to Level 2 (Fear Of Confined Spaces) or stay and enjoy the view.
    /// Every piece is a scene object built by "Level 1 Part 2 > Add Completion Celebration"; nothing is created at runtime.
    /// </summary>
    public class SkylineCompletionCelebration : MonoBehaviour
    {
        [Header("Card (world-space canvas, scale 0.001)")]
        [SerializeField] private Canvas canvas;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private FollowPanel follow;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private TMP_Text statsText;
        [SerializeField] private TMP_Text badgesText;
        [SerializeField] private TMP_Text nextText;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button stayButton;
        [Tooltip("Small separate canvas with one button, shown while the card is hidden for the view.")]
        [SerializeField] private Canvas showAgainChip;
        [SerializeField] private Button showAgainButton;

        [Header("Celebration")]
        [SerializeField] private ParticleSystem[] fireworks = new ParticleSystem[0];
        [SerializeField] private AudioSource fanfareSource;
        [SerializeField] private AudioSource fireworkSource;
        [SerializeField] private AudioClip fanfare;
        [SerializeField] private AudioClip fireworkBurst;
        [Tooltip("Seconds between firework bursts while the card is up.")]
        [SerializeField] private Vector2 burstInterval = new Vector2(1.2f, 2.6f);

        [Header("Next level")]
        [SerializeField] private string nextSceneName = "Level02";
        [SerializeField] private float fadeSeconds = 0.8f;

        public bool Visible { get; private set; }

        private string _handoffSummary = "";
        private bool _loading;
        private bool _stayed;
        private Coroutine _show;

        private void Awake()
        {
            if (continueButton != null) continueButton.onClick.AddListener(ContinueToNextLevel);
            if (stayButton != null) stayButton.onClick.AddListener(ToggleStay);
            if (showAgainButton != null) showAgainButton.onClick.AddListener(ToggleStay);
            SetCardVisible(false, 0f);
            if (showAgainChip != null) showAgainChip.enabled = false;
        }

        /// <summary>Starts the celebration. The texts come from Level2Director (task records).</summary>
        public void Show(string stats, string badges, string handoffSummary)
        {
            _handoffSummary = handoffSummary ?? "";
            if (titleText != null) titleText.text = "Skyline Mission Complete!";
            if (subtitleText != null)
                subtitleText.text = "You rode to the top of the tower, walked the plank maze, crossed the crumbling bridge and flew the 375 m zipline.";
            if (statsText != null) statsText.text = stats;
            if (badgesText != null) badgesText.text = badges;
            if (nextText != null)
                nextText.text = "<b>Next: Level 2 — Fear Of Confined Spaces.</b>\nA new place and a new challenge. Take a breath first if you need one.";
            _stayed = false;
            if (_show != null) StopCoroutine(_show);
            _show = StartCoroutine(ShowRoutine());
        }

        private IEnumerator ShowRoutine()
        {
            Visible = true;
            if (PlayerRig.Instance != null) PlayerRig.Instance.Pulse(0.5f, 0.25f);
            if (fanfareSource != null && fanfare != null) fanfareSource.PlayOneShot(fanfare, 0.85f);
            Burst();
            if (follow != null) follow.Snap();
            yield return FadeCard(true, 0.6f);
            // Keep the sky lively while the player reads.
            while (Visible && !_loading)
            {
                yield return new WaitForSeconds(Random.Range(burstInterval.x, burstInterval.y));
                Burst();
            }
        }

        private void Burst()
        {
            if (fireworks == null || fireworks.Length == 0) return;
            ParticleSystem ps = fireworks[Random.Range(0, fireworks.Length)];
            if (ps == null) return;
            ps.Play(true);
            if (fireworkSource != null && fireworkBurst != null)
            {
                fireworkSource.transform.position = ps.transform.position;
                fireworkSource.PlayOneShot(fireworkBurst, Random.Range(0.55f, 0.85f));
            }
        }

        private void ToggleStay()
        {
            // "Enjoy the view": hide the card so nothing blocks the skyline; the small chip brings it back.
            _stayed = !_stayed;
            if (showAgainChip != null) showAgainChip.enabled = _stayed;
            if (!_stayed && follow != null) follow.Snap();
            StartCoroutine(FadeCard(!_stayed, 0.4f));
        }

        public void ContinueToNextLevel()
        {
            if (_loading) return;
            _loading = true;
            LevelProgress.UnlockLevel(2);
            LevelProgress.SetPendingConfinedIntro(true, _handoffSummary);
            StartCoroutine(LoadRoutine());
        }

        private IEnumerator LoadRoutine()
        {
            Time.timeScale = 1f;
            if (continueButton != null) continueButton.interactable = false;
            if (showAgainChip != null) showAgainChip.enabled = false;
            FadeOverlay fade = FindAnyObjectByType<FadeOverlay>();
            if (fade != null) yield return fade.StartFade(1f, fadeSeconds);
            else yield return new WaitForSeconds(fadeSeconds);
            string target = Application.CanStreamedLevelBeLoaded(nextSceneName) ? nextSceneName : null;
            if (target == null)
            {
                int next = SceneManager.GetActiveScene().buildIndex + 1;
                if (next < SceneManager.sceneCountInBuildSettings) { SceneManager.LoadSceneAsync(next); yield break; }
                Debug.LogError("[Level2] '" + nextSceneName + "' is not in the Build Profiles scene list.", this);
                _loading = false;
                if (fade != null) yield return fade.StartFade(0f, 0.4f);
                yield break;
            }
            SceneManager.LoadSceneAsync(target);
        }

        private IEnumerator FadeCard(bool on, float seconds)
        {
            if (group == null) yield break;
            if (on) SetCardVisible(true, group.alpha);
            float from = group.alpha, to = on ? 1f : 0f, t = 0f;
            while (t < seconds)
            {
                t += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            if (on) group.alpha = 1f;
            else SetCardVisible(false, 0f);
        }

        private void SetCardVisible(bool on, float alpha)
        {
            if (group != null)
            {
                group.alpha = alpha;
                group.interactable = on;
                group.blocksRaycasts = on;
            }
            if (canvas != null) canvas.enabled = on;
        }

        private void Update()
        {
            if (!Visible || _loading) return;
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Keyboard k = UnityEngine.InputSystem.Keyboard.current;
            if (k == null) return;
            if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) ContinueToNextLevel();
            else if (k.vKey.wasPressedThisFrame) ToggleStay();
#endif
        }

#if UNITY_EDITOR
        public void EditorConfigure(Canvas c, CanvasGroup g, FollowPanel f, TMP_Text title, TMP_Text sub, TMP_Text stats, TMP_Text badges,
            TMP_Text next, Button cont, Button stay, Canvas chip, Button chipButton, ParticleSystem[] fx, AudioSource fanSrc, AudioSource fxSrc,
            AudioClip fan, AudioClip burst)
        {
            canvas = c; group = g; follow = f; titleText = title; subtitleText = sub; statsText = stats; badgesText = badges;
            nextText = next; continueButton = cont; stayButton = stay; showAgainChip = chip; showAgainButton = chipButton; fireworks = fx;
            fanfareSource = fanSrc; fireworkSource = fxSrc; fanfare = fan; fireworkBurst = burst;
        }
#endif
    }
}
