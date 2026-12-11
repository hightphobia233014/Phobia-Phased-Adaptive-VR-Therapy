using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using FearExposure.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FearExposure.Level1
{
    /// <summary>
    /// Fall = death. When the player drops more than "Death Fall Height" below the last ground they stood
    /// on (or below Kill Y), the view fades out, the player is parked safely, and a calm panel asks:
    /// "Where would you like to continue?  [Floor 25] [Floor 50] [Floor 75]".
    /// Choosing a floor fades back in standing at that floor's respawn point, facing away from the elevator.
    ///
    /// Each death is logged as a "slip" (Design doc 3.1 / 11). The panel draws on top of the fade, so it is
    /// readable while the world is dimmed. Point with the controller ray and pull the trigger,
    /// or press 1 / 2 / 3 on the keyboard in the editor.
    ///
    /// Put on [Level1]/Systems/FallDeath (Level 1 > Skyline Fixes > 4 does it for you).
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class FallDeath : MonoBehaviour
    {
        [Serializable]
        public class RespawnOption
        {
            public string label = "Floor 50";
            public Transform point;
        }

        public static FallDeath Instance { get; private set; }

        [Header("Detection")]
        [Tooltip("Metres below the last ground the player stood on that count as a deadly fall.")]
        [SerializeField] private float deathFallHeight = 3.5f;
        [Tooltip("Absolute safety net: anything below this height is a fall.")]
        [SerializeField] private float killY = -15f;
        [Tooltip("Layers that count as ground. Leave as Default + everything solid.")]
        [SerializeField] private LayerMask groundMask = Physics.DefaultRaycastLayers;

        [Header("Respawn")]
        [SerializeField] private List<RespawnOption> options = new List<RespawnOption>();
        [Tooltip("Where the player waits while choosing (usually the Floor 50 point). Empty = first option.")]
        [SerializeField] private Transform waitingPoint;
        [SerializeField] private FadeOverlay fade;
        [Tooltip("Optional: plays the fall (camera keeps dropping, Doppler scream, wind roar) before the menu. Empty = quick fade.")]
        [SerializeField] private FallCinematic fallCinematic;
        [Range(0.5f, 1f)]
        [Tooltip("How dark the world gets behind the panel. 1 = black (the controller ray is then hard to see).")]
        [SerializeField] private float menuDim = 0.82f;
        [SerializeField] private float panelDistance = 1.15f;

        [Header("Text")]
        [SerializeField] private string title = "You fell";
        [SerializeField, TextArea] private string body = "You are safe - nothing here can hurt you.\nWhere would you like to continue?";
        [SerializeField, TextArea] private string respawnedMessage = "You are back on {0}. Take a slow breath and continue when you are ready.";

        public event Action Died;
        public event Action<string> Respawned;

        public int Slips { get; private set; }
        public bool IsDead { get; private set; }

        private float _lastGroundY;
        private bool _hasGround;
        private Vector3 _lastFeet;
        private bool _hasLastFeet;
        [Header("Menu (scene objects, made by UI > Build Panels Into Scenes)")]
        [SerializeField] private GameObject menuPanel;
        [SerializeField] private TMP_Text menuTitle;
        [SerializeField] private TMP_Text menuBody;
        [SerializeField] private Button[] menuButtons;

        private GameObject _menu;
        private bool _menuPrepared;
        private Coroutine _routine;
        private int _chosen = -1;
        private readonly List<Material> _runtimeMaterials = new List<Material>();

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            for (int i = 0; i < _runtimeMaterials.Count; i++)
                if (_runtimeMaterials[i] != null) Destroy(_runtimeMaterials[i]);
        }

        /// <summary>The respawn point whose floor is closest to a height (used by Comfort Return).</summary>
        public Transform RespawnPointNear(float y)
        {
            Transform best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].point == null) continue;
                float d = Mathf.Abs(options[i].point.position.y - y);
                if (d < bestD) { bestD = d; best = options[i].point; }
            }
            return best;
        }

        private void Update()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;

#if ENABLE_INPUT_SYSTEM
            if (IsDead && _menu != null)
            {
                Keyboard k = Keyboard.current;
                if (k != null)
                {
                    if (k.digit1Key.wasPressedThisFrame) Choose(0);
                    if (k.digit2Key.wasPressedThisFrame) Choose(1);
                    if (k.digit3Key.wasPressedThisFrame) Choose(2);
                }
            }
#endif
            if (IsDead) return;

            Vector3 feet = rig.FeetPosition;

            // Riding the elevator, or any scripted move: never a fall.
            if (rig.IsAttached || rig.InputLocked)
            {
                ResetGround(feet);
                return;
            }

            // A big jump in one frame is a teleport (respawn, comfort return), not a fall.
            if (_hasLastFeet && (feet - _lastFeet).sqrMagnitude > 9f) ResetGround(feet);
            _lastFeet = feet;
            _hasLastFeet = true;

            RaycastHit hit;
            bool grounded = rig.RaycastGround(feet + Vector3.up * 0.6f, 1.0f, out hit)
                            && ((1 << hit.collider.gameObject.layer) & groundMask.value) != 0;
            if (grounded)
            {
                _lastGroundY = hit.point.y;
                _hasGround = true;
            }
            else if (!_hasGround)
            {
                _lastGroundY = feet.y;
                _hasGround = true;
            }

            if (feet.y < killY || (_hasGround && _lastGroundY - feet.y > deathFallHeight))
                Die();
        }

        private void ResetGround(Vector3 feet)
        {
            _lastGroundY = feet.y;
            _hasGround = true;
            _lastFeet = feet;
            _hasLastFeet = true;
        }

        /// <summary>Kill the player (fall, or call it from a trigger / test).</summary>
        [ContextMenu("Die (test)")]
        public void Die()
        {
            if (IsDead) return;
            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(DeathRoutine());
        }

        private FadeOverlay GetFade()
        {
            if (fade != null) return fade;
            if (Level1Director.Current != null) return Level1Director.Current.Fade;
            return null;
        }

        private IEnumerator DeathRoutine()
        {
            IsDead = true;
            Slips++;
            Debug.Log("[FallDeath] Slip #" + Slips + " logged.", this);
            if (Died != null) Died();

            PlayerRig rig = PlayerRig.Instance;
            FadeOverlay f = GetFade();
            rig.SetMovementEnabled(false, true);
            rig.SetCharacterControllerEnabled(false);

            if (fallCinematic != null) yield return fallCinematic.Play(rig, f);
            else if (f != null) yield return f.StartFade(1f, 0.35f);

            // Park the player somewhere solid while they choose.
            Transform wait = waitingPoint != null ? waitingPoint : (options.Count > 0 ? options[0].point : null);
            if (wait != null) rig.PlaceFeetAt(wait.position, wait.eulerAngles.y);
            Physics.SyncTransforms();

            Level1Director d = Level1Director.Current;
            if (d != null && d.Instructions != null) d.Instructions.Hide();

            _chosen = -1;
            BuildMenu(rig.Head);
            if (f != null) yield return f.StartFade(menuDim, 0.6f);

            while (_chosen < 0) yield return null;

            if (f != null) yield return f.StartFade(1f, 0.4f);
            HideMenu();

            RespawnOption opt = options[Mathf.Clamp(_chosen, 0, options.Count - 1)];
            if (opt.point != null) rig.PlaceFeetAt(opt.point.position, opt.point.eulerAngles.y);
            Physics.SyncTransforms();
            rig.SetCharacterControllerEnabled(true);
            ResetGround(rig.FeetPosition);
            yield return new WaitForSeconds(0.3f);
            rig.SetMovementEnabled(true, true);

            if (f != null) yield return f.StartFade(0f, 0.9f);
            if (d != null && d.Instructions != null) d.Instructions.Show(string.Format(respawnedMessage, opt.label), 7f);

            IsDead = false;
            _routine = null;
            if (Respawned != null) Respawned(opt.label);
        }

        private void Choose(int index)
        {
            if (!IsDead || index < 0 || index >= options.Count) return;
            _chosen = index;
        }

        // ------------------------------------------------------------------ menu (a real scene object, hidden until needed)

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the respawn menu as a hidden child of this object (UI > Build Panels Into Scenes).</summary>
        public void EditorBake()
        {
            if (menuPanel != null) DestroyImmediate(menuPanel);
            menuPanel = CreateMenuObjects(false);
            menuPanel.name = "FallRespawnMenu";
            menuPanel.transform.SetParent(transform, false);
            menuPanel.SetActive(false);
        }
#endif

        private void BuildMenu(Transform head)
        {
            if (menuPanel != null)
            {
                _menu = menuPanel;
                if (!_menuPrepared)
                {
                    // Draw on top of the fade: material copies are made at runtime, the objects already exist.
                    Material uiOnTop = MakeOnTopMaterial(Canvas.GetDefaultCanvasMaterial());
                    foreach (Image img in _menu.GetComponentsInChildren<Image>(true)) img.material = uiOnTop;
                    foreach (TMP_Text t in _menu.GetComponentsInChildren<TMP_Text>(true))
                        if (t.fontSharedMaterial != null) t.fontMaterial = MakeOnTopMaterial(t.fontSharedMaterial);
                    WireButtons();
                    _menuPrepared = true;
                }
                if (menuTitle != null) menuTitle.text = title;
                if (menuBody != null) menuBody.text = body;
                _menu.SetActive(true);
            }
            else
            {
                _menu = CreateMenuObjects(true);
                WireButtons();
            }

            RectTransform rt = (RectTransform)_menu.transform;
            Vector3 flat = head.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.001f) flat = Vector3.forward;
            flat.Normalize();
            rt.position = head.position + flat * panelDistance + Vector3.down * 0.1f;
            rt.rotation = Quaternion.LookRotation(flat, Vector3.up);
        }

        private void HideMenu()
        {
            if (_menu == null) return;
            if (_menu == menuPanel) _menu.SetActive(false);
            else Destroy(_menu);
            _menu = null;
        }

        private void WireButtons()
        {
            if (menuButtons == null) return;
            for (int i = 0; i < menuButtons.Length; i++)
            {
                int index = i;
                if (menuButtons[i] != null) menuButtons[i].onClick.AddListener(() => Choose(index));
            }
        }

        private GameObject CreateMenuObjects(bool onTop)
        {
            GameObject menu = new GameObject("FallRespawnMenu (runtime)", typeof(RectTransform));
            Canvas canvas = menu.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;
            menu.AddComponent<TrackedDeviceGraphicRaycaster>();

            RectTransform rt = (RectTransform)menu.transform;
            rt.sizeDelta = new Vector2(1000f, 640f);
            rt.localScale = Vector3.one * 0.001f; // 1 unit = 1 mm (VR UI rule)

            Material uiOnTop = onTop ? MakeOnTopMaterial(Canvas.GetDefaultCanvasMaterial()) : null;

            Image bg = NewImage(menu.transform, "Background", VRTheme.Backdrop, uiOnTop);
            VRTheme.Fill(bg, VRTheme.Backdrop, VRTheme.RadiusPanel);
            Stretch(bg.rectTransform, 0f);
            bg.raycastTarget = false;

            menuTitle = NewText(menu.transform, "Title", title, VRTheme.Size(TextRole.Display), true, VRTheme.TextHigh, onTop);
            Place(menuTitle.rectTransform, new Vector2(0f, 210f), new Vector2(900f, 110f));
            menuBody = NewText(menu.transform, "Body", body, VRTheme.Size(TextRole.Body) + 4f, false, VRTheme.TextMid, onTop);
            Place(menuBody.rectTransform, new Vector2(0f, 70f), new Vector2(880f, 150f));

            int n = Mathf.Max(1, options.Count);
            float width = 280f, gap = 40f;
            float total = n * width + (n - 1) * gap;
            menuButtons = new Button[options.Count];
            for (int i = 0; i < options.Count; i++)
            {
                float x = -total * 0.5f + width * 0.5f + i * (width + gap);
                ButtonKind kind = i == 0 ? ButtonKind.Primary : ButtonKind.Secondary;
                Image btnImg = NewImage(menu.transform, "Btn_" + options[i].label, VRTheme.ButtonFill(kind), uiOnTop);
                VRTheme.Fill(btnImg, VRTheme.ButtonFill(kind), VRTheme.RadiusControl);
                Place(btnImg.rectTransform, new Vector2(x, -160f), new Vector2(width, 140f));
                Button btn = btnImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = btnImg;
                TextMeshProUGUI label = NewText(btnImg.transform, "Label", options[i].label, 44f, true, VRTheme.ButtonText(kind), onTop);
                Stretch(label.rectTransform, 0f);
                VRTheme.StyleButton(btn, kind, false);
                menuButtons[i] = btn;
            }
            return menu;
        }

        private Material MakeOnTopMaterial(Material source)
        {
            if (source == null) return null;
            Material m = new Material(source);
            m.renderQueue = 4001; // after the FadeOverlay quad (4000)
            m.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            _runtimeMaterials.Add(m);
            return m;
        }

        private Image NewImage(Transform parent, string name, Color color, Material mat)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.color = color;
            if (mat != null) img.material = mat;
            return img;
        }

        private TextMeshProUGUI NewText(Transform parent, string name, string text, float size, bool strong, Color color, bool onTop)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            VRTheme.SetFont(t, strong); // before the on-top material copy below, so it copies the right atlas
            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyles.Normal;
            t.alignment = TextAlignmentOptions.Center;
            t.color = color;
            t.raycastTarget = false;
            if (onTop && t.fontSharedMaterial != null)
            {
                Material m = MakeOnTopMaterial(t.fontSharedMaterial);
                t.fontMaterial = m;
            }
            return t;
        }

        private static void Stretch(RectTransform rt, float pad)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
            rt.localScale = Vector3.one;
        }

        private static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;
        }

#if UNITY_EDITOR
        /// <summary>Used by the Skyline Fixes editor tool.</summary>
        public void EditorSetFallCinematic(FallCinematic cinematic) { fallCinematic = cinematic; }

        public void EditorConfigure(List<RespawnOption> newOptions, Transform wait, FadeOverlay newFade)
        {
            options = newOptions;
            waitingPoint = wait;
            fade = newFade;
        }
#endif

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.magenta;
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].point == null) continue;
                Gizmos.DrawWireSphere(options[i].point.position + Vector3.up * 0.1f, 0.3f);
                Gizmos.DrawRay(options[i].point.position + Vector3.up * 0.1f, options[i].point.forward);
            }
        }
    }
}
