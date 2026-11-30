using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using FearExposure.Level1;
using XRInputDevice = UnityEngine.XR.InputDevice;

namespace FearExposure.Level2
{
    /// <summary>
    /// Emergency Safe Room toggle mapped to a single button on either XR controller
    /// (Menu / B / Y button) or F9/Backquote on desktop simulator. Works anywhere,
    /// including mid-ride on the zipline, fading into a calm sanctuary and pausing the task.
    /// </summary>
    public class SafeRoomButton : MonoBehaviour
    {
        public static SafeRoomButton Instance { get; private set; }

        [Header("Safe Room Settings")]
        [SerializeField] private Transform safeRoomSpawnPoint;
        [SerializeField] private float fadeSeconds = 0.45f;

        private static readonly List<XRInputDevice> s_Left = new List<XRInputDevice>(2);
        private static readonly List<XRInputDevice> s_Right = new List<XRInputDevice>(2);

        private bool _inSafeRoom;
        private bool _transitioning;
        private bool _prevControllerBtn;
        private Vector3 _savedFeetPos;
        private float _savedYaw;

        private Canvas _safeCanvas;
        private TMP_Text _breatheText;
        private GameObject _sanctuaryRoot;
        private FadeOverlay _fade;

        public bool IsInSafeRoom => _inSafeRoom;

        public event Action EnteredSafeRoom;
        public event Action ExitedSafeRoom;
        public event Action RestartRequested;

        public static SafeRoomButton EnsureInScene(Transform safeRoomAnchor = null)
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<SafeRoomButton>();
            if (existing != null)
            {
                if (safeRoomAnchor != null && existing.safeRoomSpawnPoint == null)
                    existing.safeRoomSpawnPoint = safeRoomAnchor;
                return existing;
            }
            GameObject go = new GameObject("SafeRoomSystem");
            var srb = go.AddComponent<SafeRoomButton>();
            srb.safeRoomSpawnPoint = safeRoomAnchor;
            return srb;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EnsureSafeRoomSanctuary();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void EnsureSafeRoomSanctuary()
        {
            if (safeRoomSpawnPoint == null)
            {
                GameObject existingAnchor = GameObject.Find("SafeRoom_SanctuaryAnchor");
                if (existingAnchor != null) safeRoomSpawnPoint = existingAnchor.transform;
            }

            if (safeRoomSpawnPoint != null) return;

            // Build a quiet, warmly enclosed calm room far from any cliff edge.
            _sanctuaryRoot = new GameObject("SafeRoom_Sanctuary");
            _sanctuaryRoot.transform.position = new Vector3(120f, 120f, 120f);

            Color wallCol = new Color(0.20f, 0.24f, 0.30f, 1f);
            Color floorCol = new Color(0.14f, 0.17f, 0.22f, 1f);

            CreateRoomPart("Floor", new Vector3(0f, -0.1f, 0f), new Vector3(8f, 0.2f, 8f), floorCol);
            CreateRoomPart("Ceiling", new Vector3(0f, 3.6f, 0f), new Vector3(8f, 0.2f, 8f), wallCol);
            CreateRoomPart("Wall_N", new Vector3(0f, 1.75f, 4f), new Vector3(8f, 3.6f, 0.2f), wallCol);
            CreateRoomPart("Wall_S", new Vector3(0f, 1.75f, -4f), new Vector3(8f, 3.6f, 0.2f), wallCol);
            CreateRoomPart("Wall_E", new Vector3(4f, 1.75f, 0f), new Vector3(0.2f, 3.6f, 8f), wallCol);
            CreateRoomPart("Wall_W", new Vector3(-4f, 1.75f, 0f), new Vector3(0.2f, 3.6f, 8f), wallCol);

            GameObject lightGo = new GameObject("SafeRoom_WarmLight");
            lightGo.transform.SetParent(_sanctuaryRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 3.1f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 14f;
            light.intensity = 2.5f;
            light.color = new Color(1f, 0.94f, 0.85f, 1f);

            GameObject spawnGo = new GameObject("SafeRoom_SanctuaryAnchor");
            spawnGo.transform.SetParent(_sanctuaryRoot.transform, false);
            spawnGo.transform.localPosition = new Vector3(0f, 0.02f, -1.2f);
            safeRoomSpawnPoint = spawnGo.transform;

            BuildSafeRoomUI();
        }

        private void CreateRoomPart(string partName, Vector3 localPos, Vector3 scale, Color color)
        {
            GameObject prim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prim.name = partName;
            prim.transform.SetParent(_sanctuaryRoot.transform, false);
            prim.transform.localPosition = localPos;
            prim.transform.localScale = scale;
            Renderer r = prim.GetComponent<Renderer>();
            if (r != null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (s != null)
                {
                    Material mat = new Material(s);
                    MaterialUtil.SetColor(mat, color);
                    r.sharedMaterial = mat;
                }
            }
        }

        private void BuildSafeRoomUI()
        {
            if (_safeCanvas != null) return;
            _safeCanvas = Level2WorldUIFactory.CreateWorldCanvas("SafeRoom_UI", _sanctuaryRoot.transform, new Vector2(1050, 620), true);
            _safeCanvas.transform.localPosition = new Vector3(0f, 1.75f, 1.9f);
            _safeCanvas.transform.localRotation = Quaternion.identity;

            Level2WorldUIFactory.CreateLabel(
                _safeCanvas.transform, "Title", "Safe Room — Take Your Time",
                new Vector2(0, 210), new Vector2(920, 90), 50f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentCyan, FontStyles.Bold);

            Level2WorldUIFactory.CreateLabel(
                _safeCanvas.transform, "Subtitle", "Your current task is paused safely.\nDrop your shoulders and breathe slowly until you feel ready.",
                new Vector2(0, 100), new Vector2(900, 110), 34f, TextAlignmentOptions.Center, Color.white);

            _breatheText = Level2WorldUIFactory.CreateLabel(
                _safeCanvas.transform, "BreathingGuide", "Inhale slowly...",
                new Vector2(0, -15), new Vector2(760, 75), 40f, TextAlignmentOptions.Center, Level2WorldUIFactory.AccentEmerald, FontStyles.Bold);

            Button resumeBtn = Level2WorldUIFactory.CreateButton(
                _safeCanvas.transform, "ResumeBtn", "Return to Task",
                new Vector2(-210, -175), new Vector2(360, 120), Level2WorldUIFactory.AccentEmerald, 36f);
            resumeBtn.onClick.AddListener(OnResumeClicked);

            Button restartBtn = Level2WorldUIFactory.CreateButton(
                _safeCanvas.transform, "RestartBtn", "Restart Task",
                new Vector2(210, -175), new Vector2(340, 120), Level2WorldUIFactory.ButtonSlate, 34f);
            restartBtn.onClick.AddListener(OnRestartClicked);

            _safeCanvas.gameObject.SetActive(false);
        }

        private FadeOverlay EnsureFade()
        {
            if (_fade == null) _fade = FindAnyObjectByType<FadeOverlay>();
            if (_fade == null && PlayerRig.Instance != null && PlayerRig.Instance.Head != null)
            {
                GameObject fg = new GameObject("Level2_FadeOverlay");
                fg.transform.SetParent(PlayerRig.Instance.Head, false);
                _fade = fg.AddComponent<FadeOverlay>();
            }
            return _fade;
        }

        private void Update()
        {
            if (_inSafeRoom && _breatheText != null)
            {
                float cycle = Time.unscaledTime % 10f;
                if (cycle < 4f) _breatheText.text = $"Inhale slowly... ({4 - Mathf.FloorToInt(cycle)})";
                else if (cycle < 5.5f) _breatheText.text = "Hold gently...";
                else _breatheText.text = $"Exhale slowly... ({10 - Mathf.FloorToInt(cycle)})";
            }

            if (_transitioning) return;

            bool pressed = PollSafeButtonDown();
            if (pressed)
            {
                if (_inSafeRoom) OnResumeClicked();
                else EnterSafeRoom();
            }
        }

        private bool PollSafeButtonDown()
        {
            bool downNow = false;

            // Left controller secondary (Y) or Menu
            s_Left.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, s_Left);
            for (int i = 0; i < s_Left.Count; i++)
            {
                if (s_Left[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool yBtn) && yBtn) downNow = true;
                if (s_Left[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool menuBtn) && menuBtn) downNow = true;
            }

            // Right controller secondary (B) or Menu
            s_Right.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, s_Right);
            for (int i = 0; i < s_Right.Count; i++)
            {
                if (s_Right[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool bBtn) && bBtn) downNow = true;
                if (s_Right[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool rMenu) && rMenu) downNow = true;
            }

            // Desktop / Simulator hotkey fallback
            if (Keyboard.current != null &&
                (Keyboard.current.f9Key.isPressed || Keyboard.current.backquoteKey.isPressed))
            {
                downNow = true;
            }

            bool rising = downNow && !_prevControllerBtn;
            _prevControllerBtn = downNow;
            return rising;
        }

        public void EnterSafeRoom()
        {
            if (_inSafeRoom || _transitioning) return;
            StartCoroutine(EnterRoutine());
        }

        public void SetReturnPose(Vector3 safeFeetPos, float yawDegrees)
        {
            _savedFeetPos = safeFeetPos;
            _savedYaw = yawDegrees;
        }

        private IEnumerator EnterRoutine()
        {
            _transitioning = true;
            EnsureSafeRoomSanctuary();

            PlayerRig rig = PlayerRig.Instance;
            if (rig != null)
            {
                _savedFeetPos = rig.FeetPosition;
                _savedYaw = rig.HeadYaw;
                if (rig.IsAttached) rig.Detach();
                rig.SuppressHeightCalibration = false;
                rig.SetLocomotionEnabled(false);
            }

            EnteredSafeRoom?.Invoke();
            TherapyAudioController.Instance?.SetCalmSafeRoom(true);
            SafetyHarnessSystem.Instance?.SetMonitoring(false);

            FadeOverlay fade = EnsureFade();
            if (fade != null) yield return fade.StartFade(1f, fadeSeconds);

            _inSafeRoom = true;
            if (_safeCanvas != null) _safeCanvas.gameObject.SetActive(true);

            if (rig != null && safeRoomSpawnPoint != null)
            {
                rig.TeleportFeetTo(safeRoomSpawnPoint.position, safeRoomSpawnPoint.eulerAngles.y);
                rig.SetLocomotionEnabled(true);
            }

            if (fade != null) yield return fade.StartFade(0f, fadeSeconds);
            _transitioning = false;
        }

        private void OnResumeClicked()
        {
            if (!_inSafeRoom || _transitioning) return;
            TherapyAudioController.Instance?.PlayUiClick();
            StartCoroutine(ExitRoutine(false));
        }

        private void OnRestartClicked()
        {
            if (!_inSafeRoom || _transitioning) return;
            TherapyAudioController.Instance?.PlayUiClick();
            StartCoroutine(ExitRoutine(true));
        }

        private IEnumerator ExitRoutine(bool restartTask)
        {
            _transitioning = true;
            PlayerRig rig = PlayerRig.Instance;
            if (rig != null) rig.SetLocomotionEnabled(false);

            FadeOverlay fade = EnsureFade();
            if (fade != null) yield return fade.StartFade(1f, fadeSeconds);

            if (_safeCanvas != null) _safeCanvas.gameObject.SetActive(false);
            _inSafeRoom = false;

            if (restartTask)
            {
                RestartRequested?.Invoke();
            }
            else
            {
                if (rig != null) rig.TeleportFeetTo(_savedFeetPos, _savedYaw);
                ExitedSafeRoom?.Invoke();
            }

            TherapyAudioController.Instance?.SetCalmSafeRoom(false);
            if (rig != null) rig.SetLocomotionEnabled(true);

            if (fade != null) yield return fade.StartFade(0f, fadeSeconds);
            _transitioning = false;
        }
    }
}
