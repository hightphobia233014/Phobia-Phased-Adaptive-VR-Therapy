using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// The one world-space dialog of Level02 (start warning, pause, failure, results). A real canvas built in the
    /// scene (scale 0.001, TMP, Tracked Device Graphic Raycaster) with up to four buttons; it lazy-follows the
    /// head with the shared FollowPanel. Works while Time.timeScale is 0 (pause).
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class ConfinedDialog : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private Button[] buttons = new Button[0];
        [SerializeField] private TMP_Text[] buttonLabels = new TMP_Text[0];
        [SerializeField] private FollowPanel follow;
        [SerializeField] private AudioSource clickSource;

        private CanvasGroup _group;
        private Action[] _actions = new Action[0];

        public bool Visible { get; private set; }

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            for (int i = 0; i < buttons.Length; i++)
            {
                int idx = i;
                if (buttons[i] != null) buttons[i].onClick.AddListener(() => OnButton(idx));
            }
            SetVisible(false);
        }

        public void Show(string title, string body, string[] labels, Action[] actions)
        {
            if (titleText != null) titleText.text = title;
            if (bodyText != null) bodyText.text = body;
            _actions = actions ?? new Action[0];
            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = labels != null && i < labels.Length;
                if (buttons[i] != null) buttons[i].gameObject.SetActive(on);
                if (on && i < buttonLabels.Length && buttonLabels[i] != null) buttonLabels[i].text = labels[i];
            }
            SetVisible(true);
            if (follow != null) follow.Snap();
        }

        public void Hide() { SetVisible(false); }

        private void SetVisible(bool on)
        {
            Visible = on;
            if (_group == null) _group = GetComponent<CanvasGroup>();
            _group.alpha = on ? 1f : 0f;
            _group.interactable = on;
            _group.blocksRaycasts = on;
            Canvas c = GetComponent<Canvas>();
            if (c != null) c.enabled = on;
        }

        private void OnButton(int i)
        {
            if (!Visible) return;
            if (clickSource != null && clickSource.clip != null) clickSource.PlayOneShot(clickSource.clip);
            Action a = i < _actions.Length ? _actions[i] : null;
            Hide();
            a?.Invoke();
        }

        /// <summary>Keyboard test path (1-4) for the XR Device Simulator.</summary>
        private void Update()
        {
            if (!Visible) return;
            UnityEngine.InputSystem.Keyboard k = UnityEngine.InputSystem.Keyboard.current;
            if (k == null) return;
            if (k.digit1Key.wasPressedThisFrame) OnButton(0);
            else if (k.digit2Key.wasPressedThisFrame) OnButton(1);
            else if (k.digit3Key.wasPressedThisFrame) OnButton(2);
            else if (k.digit4Key.wasPressedThisFrame) OnButton(3);
        }

#if UNITY_EDITOR
        public void EditorConfigure(TMP_Text t, TMP_Text b, Button[] bs, TMP_Text[] ls, FollowPanel f, AudioSource click)
        {
            titleText = t; bodyText = b; buttons = bs; buttonLabels = ls; follow = f; clickSource = click;
        }
#endif
    }
}
