using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FearExposure.Level1
{
    /// <summary>
    /// STEP 0 - VR controls training room (about 2 minutes), before the Safe Room.
    /// The player starts in a closed, quiet training room (its own room tone, the city is muted). A console offers
    /// START PRACTICE or SKIP TUTORIAL. The practice teaches only the controls used in Level-01 and Level-01 Part 2:
    /// walk (left stick), turn (right stick), look + trigger to identify, press an elevator button (trigger / touch),
    /// grab (grip) and hold a bar with both grips (zipline). A stand shows two big controllers with the right button
    /// lit; the marker turns green while the player holds that button. Afterwards (or after Skip) the screen fades,
    /// the player is put back on the normal Level-01 spawn, city sound comes back, and the level runs as before.
    ///
    /// Hold A (right controller) 1.5 s skips a lesson. Editor: N skips a lesson, Space = start / continue,
    /// F6 (Level1Director) skips the whole room.
    /// Level1Director > On Level Started calls MoveToRoomNow() so the player is already in the room when the
    /// screen fades in. Everything (room, stand, cards, props) is saved in the scene under this object.
    /// </summary>
    public class ControlsTutorialStep : LevelStep
    {
        private enum Lesson { Welcome, Move, Turn, Look, Press, Grab, Hold, Ready }

        [Header("Room")]
        [Tooltip("Root of the training room (a separate scene object, always in the scene). Its sounds are not muted.")]
        [SerializeField] private Transform roomRoot;
        [Tooltip("Where the player stands when the room starts (feet position + facing).")]
        [SerializeField] private Transform roomSpawn;
        [Tooltip("The normal Level-01 start (the [Level1]/SpawnPoint). The player is put back here afterwards.")]
        [SerializeField] private Transform levelSpawn;
        [Tooltip("Looping room tone of the training room.")]
        [SerializeField] private AudioSource roomAmbience;
        [Tooltip("Comfort Return (hold both grips = go to a safe spot). Paused in the room so holding GRIP does not teleport the player.")]
        [SerializeField] private Behaviour comfortReturn;
        [Tooltip("Mute every other sound in the scene (city, wind, birds, helicopters) while the player is in the room.")]
        [SerializeField] private bool muteWorldAudio = true;
        [Tooltip("Room atmosphere while inside: soft haze and a calm, dim ambient light. The level's own settings come back afterwards.")]
        [SerializeField] private bool roomAtmosphere = true;
        [SerializeField] private Color roomFogColor = new Color(0.05f, 0.075f, 0.095f, 1f);
        [SerializeField] private float roomFogDensity = 0.025f;
        [SerializeField] private Color roomAmbientColor = new Color(0.2f, 0.23f, 0.27f, 1f);

        [Header("Performance")]
        [Tooltip("Camera far clip while inside the room. The room is ~22 m long, so the city far below is not drawn while training. The level's own value comes back afterwards.")]
        [SerializeField] private float roomFarClip = 60f;
        [Tooltip("Switch the whole training room off once the player leaves it, so it costs nothing for the rest of the level.")]
        [SerializeField] private bool disableRoomWhenDone = true;

        [Header("Welcome console")]
        [SerializeField] private WorldButton startButton;
        [SerializeField] private WorldButton skipButton;

        [Header("Tutor board")]
        [Tooltip("The board with the lesson text and the two big controllers. It glides to the station of each lesson.")]
        [SerializeField] private Transform board;
        [Tooltip("Where the board stands for each lesson, in order: Welcome, Move, Turn, Look, Press, Grab, Hold, Ready (empty = board hidden).")]
        [SerializeField] private Transform[] boardAnchors = new Transform[0];
        [SerializeField] private float boardGlideSpeed = 4f;
        [SerializeField] private ControllerGuide guide;
        [SerializeField] private TMP_Text eyebrowText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private TMP_Text footerText;
        [Tooltip("One dot per practice lesson (Move, Turn, Look, Press, Grab, Hold).")]
        [SerializeField] private Image[] progressDots = new Image[0];
        [SerializeField] private CanvasGroup successBadge;
        [SerializeField] private TMP_Text successText;

        [Header("Practice props")]
        [SerializeField] private ZoneVolume moveRing;
        [Tooltip("The ball on the wall for the look + trigger lesson.")]
        [SerializeField] private Transform lookTarget;
        [SerializeField] private Renderer lookTargetRenderer;
        [SerializeField] private WorldButton elevatorButton;
        [Tooltip("Parent of the grabbable practice cube (its XR Grab Interactable is found in the children).")]
        [SerializeField] private Transform grabItemRoot;
        [Tooltip("The two-hand bar (zipline practice). Its local X axis runs along the bar.")]
        [SerializeField] private Transform gripBar;
        [SerializeField] private float gripBarHalfLength = 0.45f;
        [SerializeField] private float gripBarReach = 0.3f;
        [Tooltip("Objects shown only during one lesson, in order: Welcome, Move, Turn, Look, Press, Grab, Hold, Ready (empty = nothing).")]
        [SerializeField] private GameObject[] lessonHighlights = new GameObject[0];

        [Header("Feedback")]
        [SerializeField] private AudioSource sfx;
        [SerializeField] private AudioClip successClip;
        [SerializeField] private AudioClip exitClip;
        [SerializeField] private Color dotTodo = new Color(1f, 1f, 1f, 0.18f);
        [SerializeField] private Color dotCurrent = new Color(0.16f, 0.72f, 1f, 1f);
        [SerializeField] private Color dotDone = new Color(0.3f, 1f, 0.5f, 1f);
        [SerializeField] private Color lookIdle = new Color(1f, 0.55f, 0.1f, 0.9f);
        [SerializeField] private Color lookAimed = new Color(1f, 0.9f, 0.3f, 1f);

        [Header("Rules")]
        [SerializeField] private float turnDegreesRequired = 80f;
        [SerializeField] private int turnFlicksRequired = 3;
        [SerializeField, Range(0.9f, 1f)] private float lookDot = 0.97f;
        [SerializeField] private float holdSeconds = 1f;
        [SerializeField] private float skipHoldSeconds = 1.5f;
        [Tooltip("After this many seconds on one lesson the footer offers the skip more clearly.")]
        [SerializeField] private float offerSkipAfter = 35f;
        [SerializeField] private int courageReward = 3;

        [Header("Input bindings (Input System paths)")]
        [SerializeField] private string leftStickBinding = "<XRController>{LeftHand}/{Primary2DAxis}";
        [SerializeField] private string rightStickBinding = "<XRController>{RightHand}/{Primary2DAxis}";
        [SerializeField] private string leftTriggerBinding = "<XRController>{LeftHand}/{TriggerButton}";
        [SerializeField] private string rightTriggerBinding = "<XRController>{RightHand}/{TriggerButton}";
        [SerializeField] private string leftGripBinding = "<XRController>{LeftHand}/{GripButton}";
        [SerializeField] private string rightGripBinding = "<XRController>{RightHand}/{GripButton}";
        [SerializeField] private string skipBinding = "<XRController>{RightHand}/{PrimaryButton}";

        private InputAction _leftStick, _rightStick, _leftTrigger, _rightTrigger, _leftGrip, _rightGrip, _skip;
        private XRGrabInteractable _grabItem;
        private Rigidbody _grabBody;
        private Vector3 _grabHomePos;
        private Quaternion _grabHomeRot;
        private Material _lookMat;
        private readonly List<AudioSource> _muted = new List<AudioSource>();
        private float _nextMuteScan;
        private bool _inRoom;
        private bool _leaving;
        private bool _start, _grabbed, _released, _pressed;
        private float _skipHeld;
        private bool _skipLesson;
        private bool _skipAll;
        private float _turned;
        private float _lastRigYaw;
        private int _flicks;
        private bool _flickArmed = true;
        private float _held;
        private int _doneMask;
        private bool _atmosphereSaved;
        private Camera _roomCam;
        private float _savedFarClip = -1f;
        private bool _savedFog;
        private FogMode _savedFogMode;
        private Color _savedFogColor;
        private float _savedFogDensity;
        private UnityEngine.Rendering.AmbientMode _savedAmbientMode;
        private Color _savedAmbientLight;
        private float _offFloorTime;
        private Transform _boardTarget;

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            _leftStick = new InputAction("TutLeftStick", InputActionType.Value, leftStickBinding);
            _rightStick = new InputAction("TutRightStick", InputActionType.Value, rightStickBinding);
            _leftTrigger = new InputAction("TutLeftTrigger", InputActionType.Button, leftTriggerBinding);
            _rightTrigger = new InputAction("TutRightTrigger", InputActionType.Button, rightTriggerBinding);
            _leftGrip = new InputAction("TutLeftGrip", InputActionType.Button, leftGripBinding);
            _rightGrip = new InputAction("TutRightGrip", InputActionType.Button, rightGripBinding);
            _skip = new InputAction("TutSkip", InputActionType.Button, skipBinding);

            if (grabItemRoot != null)
            {
                _grabItem = grabItemRoot.GetComponentInChildren<XRGrabInteractable>(true);
                if (_grabItem != null)
                {
                    _grabBody = _grabItem.GetComponent<Rigidbody>();
                    _grabHomePos = _grabItem.transform.position;
                    _grabHomeRot = _grabItem.transform.rotation;
                }
            }
            if (lookTargetRenderer != null)
            {
                _lookMat = MaterialUtil.Clone(lookTargetRenderer.sharedMaterial);
                if (_lookMat != null) lookTargetRenderer.sharedMaterial = _lookMat;
                MaterialUtil.SetColor(_lookMat, lookIdle);
            }
            if (successBadge != null) successBadge.alpha = 0f;
        }

        private void OnEnable()
        {
            SetActions(true);
            if (_grabItem != null)
            {
                _grabItem.selectEntered.AddListener(OnGrabbed);
                _grabItem.selectExited.AddListener(OnReleased);
            }
            if (elevatorButton != null) elevatorButton.Pressed += OnElevatorPressed;
            if (startButton != null) startButton.Pressed += OnStartPressed;
            if (skipButton != null) skipButton.Pressed += OnSkipPressed;
        }

        private void OnDisable()
        {
            SetActions(false);
            if (_grabItem != null)
            {
                _grabItem.selectEntered.RemoveListener(OnGrabbed);
                _grabItem.selectExited.RemoveListener(OnReleased);
            }
            if (elevatorButton != null) elevatorButton.Pressed -= OnElevatorPressed;
            if (startButton != null) startButton.Pressed -= OnStartPressed;
            if (skipButton != null) skipButton.Pressed -= OnSkipPressed;
        }

        private void OnDestroy()
        {
            InputAction[] all = { _leftStick, _rightStick, _leftTrigger, _rightTrigger, _leftGrip, _rightGrip, _skip };
            for (int i = 0; i < all.Length; i++) if (all[i] != null) all[i].Dispose();
            if (_lookMat != null) Destroy(_lookMat);
            RestoreWorldAudio();
        }

        private void SetActions(bool on)
        {
            InputAction[] all = { _leftStick, _rightStick, _leftTrigger, _rightTrigger, _leftGrip, _rightGrip, _skip };
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (on) all[i].Enable();
                else all[i].Disable();
            }
        }

        private void OnGrabbed(SelectEnterEventArgs args) { _grabbed = true; }
        private void OnReleased(SelectExitEventArgs args) { if (_grabbed) _released = true; }
        private void OnElevatorPressed() { _pressed = true; }
        private void OnStartPressed() { _start = true; }
        private void OnSkipPressed() { _skipAll = true; }

        // ------------------------------------------------------------------ room enter / leave

        /// <summary>
        /// Puts the player in the training room and mutes the city. Called by Level1Director > On Level Started
        /// (while the screen is still black), and again by OnBegin in case that event is not wired.
        /// </summary>
        public void MoveToRoomNow()
        {
            // The director switches every step object off at start, and the room (floor colliders included)
            // lives under this object. Switch it on first, or the player is placed in empty air and falls.
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (roomRoot != null && !roomRoot.gameObject.activeSelf) roomRoot.gameObject.SetActive(true);
            Physics.SyncTransforms();

            if (comfortReturn != null) comfortReturn.enabled = false;
            MuteWorldAudio();
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || roomSpawn == null) { _inRoom = true; return; }

            // Already in the room and standing on its floor: nothing to do.
            if (_inRoom && rig.RigRoot != null && Mathf.Abs(rig.RigRoot.position.y - roomSpawn.position.y) < 1.5f) return;

            rig.TeleportFeetTo(roomSpawn.position, roomSpawn.eulerAngles.y);
            _inRoom = true;
            ApplyAtmosphere();
            ApplyRoomCulling();
        }

        private void ApplyAtmosphere()
        {
            if (!roomAtmosphere || _atmosphereSaved) return;
            _savedFog = RenderSettings.fog;
            _savedFogMode = RenderSettings.fogMode;
            _savedFogColor = RenderSettings.fogColor;
            _savedFogDensity = RenderSettings.fogDensity;
            _savedAmbientMode = RenderSettings.ambientMode;
            _savedAmbientLight = RenderSettings.ambientLight;
            _atmosphereSaved = true;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = roomFogColor;
            RenderSettings.fogDensity = roomFogDensity;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = roomAmbientColor;
        }

        private void ApplyRoomCulling()
        {
            if (roomFarClip <= 0f || _savedFarClip > 0f) return;
            PlayerRig rig = PlayerRig.Instance;
            _roomCam = rig != null && rig.Head != null ? rig.Head.GetComponent<Camera>() : null;
            if (_roomCam == null) return;
            _savedFarClip = _roomCam.farClipPlane;
            _roomCam.farClipPlane = Mathf.Min(_savedFarClip, roomFarClip);
        }

        private void RestoreRoomCulling()
        {
            if (_roomCam != null && _savedFarClip > 0f) _roomCam.farClipPlane = _savedFarClip;
            _savedFarClip = -1f;
            _roomCam = null;
        }

        private void RestoreAtmosphere()
        {
            if (!_atmosphereSaved) return;
            RenderSettings.fog = _savedFog;
            RenderSettings.fogMode = _savedFogMode;
            RenderSettings.fogColor = _savedFogColor;
            RenderSettings.fogDensity = _savedFogDensity;
            RenderSettings.ambientMode = _savedAmbientMode;
            RenderSettings.ambientLight = _savedAmbientLight;
            _atmosphereSaved = false;
        }

        /// <summary>
        /// Safety net: while in the room the player must stand on its floor. If anything puts them above the
        /// ceiling or below the floor (tracking jump, physics push), put them back on the room spawn.
        /// </summary>
        private void KeepPlayerInRoom()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.RigRoot == null || roomSpawn == null || rig.IsAttached) { _offFloorTime = 0f; return; }
            float dy = rig.RigRoot.position.y - roomSpawn.position.y;
            _offFloorTime = Mathf.Abs(dy) > 1.2f ? _offFloorTime + Time.deltaTime : 0f;
            if (_offFloorTime > 0.25f)
            {
                _offFloorTime = 0f;
                rig.TeleportFeetTo(roomSpawn.position, roomSpawn.eulerAngles.y);
            }
        }

        private IEnumerator LeaveRoom()
        {
            _leaving = true;
            SetButtons(false);
            if (sfx != null && exitClip != null) sfx.PlayOneShot(exitClip, 0.6f);
            FadeOverlay fade = Director != null ? Director.Fade : null;
            if (fade != null) yield return fade.StartFade(1f, 0.7f);
            else yield return new WaitForSeconds(0.4f);

            if (roomAmbience != null) roomAmbience.Stop();
            PutPlayerBack();
            yield return new WaitForSeconds(0.3f);
            if (fade != null) yield return fade.StartFade(0f, 0.9f);
            _leaving = false;
            Finish();
        }

        private void PutPlayerBack()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (_inRoom && rig != null && levelSpawn != null) rig.TeleportFeetTo(levelSpawn.position, levelSpawn.eulerAngles.y);
            _inRoom = false;
            if (roomAmbience != null) roomAmbience.Stop();
            RestoreAtmosphere();
            RestoreWorldAudio();
            if (comfortReturn != null) comfortReturn.enabled = true;
            RestoreRoomCulling();
            if (disableRoomWhenDone && roomRoot != null) roomRoot.gameObject.SetActive(false);
        }

        private void MuteWorldAudio()
        {
            if (!muteWorldAudio) return;
            AudioSource[] all = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
            Transform rigRoot = PlayerRig.Instance != null ? PlayerRig.Instance.transform : null;
            for (int i = 0; i < all.Length; i++)
            {
                AudioSource s = all[i];
                if (s == null || s.mute) continue;
                if (s.transform.IsChildOf(transform)) continue;
                if (roomRoot != null && s.transform.IsChildOf(roomRoot)) continue;
                if (rigRoot != null && s.transform.IsChildOf(rigRoot)) continue;
                s.mute = true;
                _muted.Add(s);
            }
        }

        private void RestoreWorldAudio()
        {
            for (int i = 0; i < _muted.Count; i++) if (_muted[i] != null) _muted[i].mute = false;
            _muted.Clear();
        }

        // ------------------------------------------------------------------ step

        protected override void OnBegin()
        {
            _doneMask = 0;
            _skipAll = _skipLesson = _start = false;
            _leaving = false;
            MoveToRoomNow();
            if (roomAmbience != null && !roomAmbience.isPlaying) roomAmbience.Play();
            if (elevatorButton != null) elevatorButton.SetInteractable(false);
            StartCoroutine(Flow());
        }

        protected override void OnFinished()
        {
            // Normal end: LeaveRoom already put the player back. Skip (F6) or any early end: do it now.
            PutPlayerBack();
            SetButtons(false);
            if (elevatorButton != null)
            {
                elevatorButton.SetAttention(false);
                elevatorButton.SetInteractable(false);
            }
            SetHighlight(-1);
            for (int i = 0; i < 6; i++) guide?.SetPressed((ControllerInput)i, false);
        }

        private void SetButtons(bool on)
        {
            if (startButton != null) { startButton.SetInteractable(on); startButton.SetAttention(on); }
            if (skipButton != null) { skipButton.SetInteractable(on); skipButton.SetAttention(false); }
        }

        private IEnumerator Flow()
        {
            PlayerRig.Instance?.SetMovementEnabled(true, true);

            // Welcome: START PRACTICE or SKIP TUTORIAL on the console.
            ShowLesson(Lesson.Welcome);
            SetButtons(true);
            while (!_start && !_skipAll) yield return null;
            SetButtons(false);
            if (_skipAll)
            {
                Say("Tutorial skipped. Starting the mission.", 3f);
                yield return LeaveRoom();
                yield break;
            }
            Chime();
            yield return new WaitForSeconds(0.4f);

            for (int i = (int)Lesson.Move; i <= (int)Lesson.Hold; i++)
                yield return RunLesson((Lesson)i);

            ShowLesson(Lesson.Ready);
            yield return new WaitForSeconds(0.6f);
            _skipLesson = false;
            while (!TriggerPressedThisFrame() && !_skipLesson) yield return null;
            Chime();
            Award(courageReward, "Learned the VR controls");
            yield return LeaveRoom();
        }

        private IEnumerator RunLesson(Lesson lesson)
        {
            _grabbed = _released = _pressed = false;
            _skipLesson = false;
            _turned = 0f;
            _flicks = 0;
            _flickArmed = true;
            _held = 0f;
            if (PlayerRig.Instance != null && PlayerRig.Instance.RigRoot != null) _lastRigYaw = PlayerRig.Instance.RigRoot.eulerAngles.y;

            ShowLesson(lesson);
            if (lesson == Lesson.Grab) ResetGrabItem();
            if (lesson == Lesson.Press && elevatorButton != null) { elevatorButton.SetInteractable(true); elevatorButton.SetAttention(true); }

            float start = Time.time;
            bool offered = false;
            bool done = false;
            float grabbedAt = -1f;
            bool aimSaid = false;
            while (!done && !_skipLesson)
            {
                switch (lesson)
                {
                    case Lesson.Move:
                        done = moveRing != null ? moveRing.PlayerInside : Read(_leftStick).sqrMagnitude > 0.5f;
                        break;
                    case Lesson.Turn:
                        done = _turned >= turnDegreesRequired || _flicks >= turnFlicksRequired;
                        break;
                    case Lesson.Look:
                    {
                        bool aimed = LookingAtTarget();
                        if (_lookMat != null) MaterialUtil.SetColor(_lookMat, aimed ? lookAimed : lookIdle);
                        if (aimed && !aimSaid) { aimSaid = true; if (titleText != null) titleText.text = "That's it! Now pull the TRIGGER"; }
                        done = aimed && TriggerPressedThisFrame();
                        break;
                    }
                    case Lesson.Press:
                        done = _pressed;
                        break;
                    case Lesson.Grab:
                        if (_grabbed && grabbedAt < 0f)
                        {
                            grabbedAt = Time.time;
                            if (titleText != null) titleText.text = "Got it! Let go of GRIP to drop it";
                            ShowSuccess("Holding!");
                        }
                        done = _released || (grabbedAt > 0f && Time.time - grabbedAt > 3f);
                        break;
                    case Lesson.Hold:
                    {
                        bool both = Pressed(_leftGrip) && Pressed(_rightGrip) && HandsOnBar();
                        _held = both ? _held + Time.deltaTime : 0f;
                        done = _held >= holdSeconds;
                        break;
                    }
                }
                if (!offered && Time.time - start > offerSkipAfter)
                {
                    offered = true;
                    if (footerText != null) footerText.text = "Stuck? Hold <b>A</b> on the right controller to skip this one.";
                }
                yield return null;
            }

            if (lesson == Lesson.Press && elevatorButton != null) elevatorButton.SetAttention(false);
            if (lesson == Lesson.Look && _lookMat != null) MaterialUtil.SetColor(_lookMat, lookIdle);
            if (done) _doneMask |= 1 << ((int)lesson - 1);
            SetDot((int)lesson - 1, done ? dotDone : dotTodo);
            if (done)
            {
                Chime();
                ShowSuccess(Praise(lesson));
                yield return new WaitForSeconds(1.4f);
            }
            else yield return new WaitForSeconds(0.2f);
        }

        // ------------------------------------------------------------------ per-frame input

        private void Update()
        {
            if (_inRoom && !_leaving) KeepPlayerInRoom();
            if (board != null && _boardTarget != null)
            {
                float k = 1f - Mathf.Exp(-boardGlideSpeed * Time.deltaTime);
                board.SetPositionAndRotation(Vector3.Lerp(board.position, _boardTarget.position, k),
                    Quaternion.Slerp(board.rotation, _boardTarget.rotation, k));
            }
            if (_inRoom && Time.time >= _nextMuteScan)
            {
                _nextMuteScan = Time.time + 0.5f;
                MuteWorldAudio();
            }
            if (!IsRunning || _leaving) return;

            Vector2 ls = Read(_leftStick), rs = Read(_rightStick);
            if (guide != null)
            {
                guide.SetPressed(ControllerInput.LeftStick, ls.sqrMagnitude > 0.25f);
                guide.SetPressed(ControllerInput.RightStick, rs.sqrMagnitude > 0.25f);
                guide.SetPressed(ControllerInput.LeftTrigger, Pressed(_leftTrigger));
                guide.SetPressed(ControllerInput.RightTrigger, Pressed(_rightTrigger));
                guide.SetPressed(ControllerInput.LeftGrip, Pressed(_leftGrip));
                guide.SetPressed(ControllerInput.RightGrip, Pressed(_rightGrip));
            }

            // Turning: count real body rotation (snap or smooth turn) and stick flicks.
            PlayerRig rig = PlayerRig.Instance;
            if (rig != null && rig.RigRoot != null)
            {
                float yaw = rig.RigRoot.eulerAngles.y;
                _turned += Mathf.Abs(Mathf.DeltaAngle(_lastRigYaw, yaw));
                _lastRigYaw = yaw;
            }
            if (Mathf.Abs(rs.x) > 0.7f && _flickArmed) { _flicks++; _flickArmed = false; }
            else if (Mathf.Abs(rs.x) < 0.3f) _flickArmed = true;

            // Hold A to skip a lesson (on the welcome console: the whole tutorial).
#if UNITY_EDITOR
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.nKey.wasPressedThisFrame) _skipLesson = true;
            if (kb != null && kb.spaceKey.wasPressedThisFrame) _start = true;
#endif
            _skipHeld = Pressed(_skip) ? _skipHeld + Time.deltaTime : 0f;
            if (_skipHeld >= skipHoldSeconds)
            {
                _skipHeld = 0f;
                _skipLesson = true;
                if (!_start) _skipAll = true;
            }

            // Keep the practice cube within reach if it was thrown or dropped.
            if (_grabItem != null && !_grabItem.isSelected)
            {
                Vector3 p = _grabItem.transform.position;
                if (p.y < _grabHomePos.y - 2f || (p - _grabHomePos).sqrMagnitude > 36f) ResetGrabItem();
            }
        }

        private bool TriggerPressedThisFrame()
        {
            bool pressed = (_leftTrigger != null && _leftTrigger.WasPressedThisFrame())
                        || (_rightTrigger != null && _rightTrigger.WasPressedThisFrame());
#if UNITY_EDITOR
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) pressed = true;
#endif
            return pressed;
        }

        private bool LookingAtTarget()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || lookTarget == null) return false;
            Vector3 d = lookTarget.position - rig.Head.position;
            return d.sqrMagnitude > 0.01f && Vector3.Dot(rig.Head.forward, d.normalized) >= lookDot;
        }

        private bool HandsOnBar()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (gripBar == null || rig == null || rig.LeftHand == null || rig.RightHand == null) return true;
            return DistanceToBar(rig.LeftHand.position) <= gripBarReach && DistanceToBar(rig.RightHand.position) <= gripBarReach;
        }

        private float DistanceToBar(Vector3 p)
        {
            Vector3 a = gripBar.position - gripBar.right * gripBarHalfLength;
            Vector3 b = gripBar.position + gripBar.right * gripBarHalfLength;
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector3.Distance(p, a + ab * t);
        }

        private static Vector2 Read(InputAction a)
        {
            return a != null && a.enabled ? a.ReadValue<Vector2>() : Vector2.zero;
        }

        private static bool Pressed(InputAction a)
        {
            return a != null && a.enabled && a.IsPressed();
        }

        private void ResetGrabItem()
        {
            if (_grabItem == null || _grabItem.isSelected) return;
            _grabItem.transform.SetPositionAndRotation(_grabHomePos, _grabHomeRot);
            if (_grabBody != null && !_grabBody.isKinematic)
            {
                _grabBody.linearVelocity = Vector3.zero;
                _grabBody.angularVelocity = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------ card

        private void PlaceBoard(int index)
        {
            if (board == null) return;
            Transform anchor = boardAnchors != null && index >= 0 && index < boardAnchors.Length ? boardAnchors[index] : null;
            if (anchor == null)
            {
                _boardTarget = null;
                board.gameObject.SetActive(false);
                return;
            }
            if (!board.gameObject.activeSelf)
            {
                board.SetPositionAndRotation(anchor.position, anchor.rotation);
                board.gameObject.SetActive(true);
            }
            _boardTarget = anchor;
        }

        private void ShowLesson(Lesson lesson)
        {
            int i = (int)lesson;
            PlaceBoard(i);
            SetHighlight(i);
            for (int d = 0; d < progressDots.Length; d++)
                SetDot(d, (_doneMask & (1 << d)) != 0 ? dotDone : (d == i - 1 ? dotCurrent : dotTodo));

            const string skipHint = "Stuck? Hold <b>A</b> on the right controller to skip a lesson.";
            string eyebrow, title, body, footer = skipHint, hint = null;
            switch (lesson)
            {
                case Lesson.Welcome:
                    guide?.ShowAll();
                    eyebrow = "TRAINING ROOM";
                    title = "Welcome! Let's learn the controls";
                    body = "Press <b>START PRACTICE</b> or <b>SKIP TUTORIAL</b>.";
                    break;
                case Lesson.Move:
                    guide?.Show(ControllerInput.LeftStick);
                    eyebrow = "LESSON 1 OF 6  \u00B7  WALK";
                    title = "Walk with the LEFT thumbstick";
                    body = "Push the <b>LEFT THUMBSTICK</b> forward to walk.\nStop inside the <b>blue ring</b> on the floor.";
                    hint = "Walk into the blue ring with the LEFT thumbstick.";
                    break;
                case Lesson.Turn:
                    guide?.Show(ControllerInput.RightStick);
                    eyebrow = "LESSON 2 OF 6  \u00B7  TURN";
                    title = "Turn with the RIGHT thumbstick";
                    body = "Flick the <b>RIGHT THUMBSTICK</b> to the right to turn your body.\nTurn until you face this board on the right wall.";
                    hint = "The board moved to your RIGHT. Flick the RIGHT thumbstick to turn.";
                    break;
                case Lesson.Look:
                    guide?.Show(ControllerInput.LeftTrigger, ControllerInput.RightTrigger);
                    eyebrow = "LESSON 3 OF 6  \u00B7  LOOK AND IDENTIFY";
                    title = "Look at the ball, then pull the TRIGGER";
                    body = "In the mission you identify objects by <b>looking at them</b> and pulling the <b>TRIGGER</b>.\nLook at the <b>orange ball</b> next to this board until it turns yellow.";
                    hint = "Turn LEFT: look at the orange ball on the left wall.";
                    break;
                case Lesson.Press:
                    guide?.Show(ControllerInput.LeftTrigger, ControllerInput.RightTrigger);
                    eyebrow = "LESSON 4 OF 6  \u00B7  ELEVATOR";
                    title = "Call the elevator";
                    body = "Walk to the <b>elevator</b> on the right wall.\nPoint at the green <b>CALL</b> button and pull the <b>TRIGGER</b>, or push it with your hand.";
                    hint = "Walk to the elevator on the right wall.";
                    break;
                case Lesson.Grab:
                    guide?.Show(ControllerInput.LeftGrip, ControllerInput.RightGrip);
                    eyebrow = "LESSON 5 OF 6  \u00B7  GRAB";
                    title = "Grab with the GRIP button";
                    body = "The <b>GRIP</b> button is under your middle finger.\nReach for the <b>cube on the table</b> and hold GRIP to pick it up. Let go to drop it.";
                    hint = "Walk to the table on the left wall.";
                    break;
                case Lesson.Hold:
                    guide?.Show(ControllerInput.LeftGrip, ControllerInput.RightGrip);
                    eyebrow = "LESSON 6 OF 6  \u00B7  ZIPLINE GRIP";
                    title = "Hold the bar with BOTH grips";
                    body = "In Part 2 you ride a zipline holding a bar.\nPut <b>both hands</b> on the glowing spots of the yellow bar and hold <b>BOTH GRIPS</b>.";
                    hint = "Walk to the yellow bar at the end of the room.";
                    break;
                default:
                    guide?.ShowAll();
                    eyebrow = "ALL DONE";
                    title = "You are ready for the mission!";
                    body = "Walk: left stick  \u00B7  Turn: right stick  \u00B7  Press / identify: TRIGGER  \u00B7  Grab: GRIP\n" +
                           "Feeling uneasy? Hold <b>both grips</b> for 2 seconds to go to a safe spot.\n<b>Pull the TRIGGER to begin.</b>";
                    footer = "Nothing here can hurt you. Take your time.";
                    hint = "Pull the TRIGGER when you are ready.";
                    break;
            }
            if (eyebrowText != null) eyebrowText.text = eyebrow;
            if (titleText != null) titleText.text = title;
            if (bodyText != null) bodyText.text = body;
            if (footerText != null) footerText.text = footer;
            if (!string.IsNullOrEmpty(hint)) Say(hint, 4f);
        }

        private static string Praise(Lesson lesson)
        {
            switch (lesson)
            {
                case Lesson.Move: return "Nice walking!";
                case Lesson.Turn: return "Good turning!";
                case Lesson.Look: return "Identified!";
                case Lesson.Press: return "Pressed!";
                case Lesson.Grab: return "Great grab!";
                case Lesson.Hold: return "Strong grip!";
                default: return "Well done!";
            }
        }

        private void SetDot(int index, Color c)
        {
            if (index < 0 || index >= progressDots.Length || progressDots[index] == null) return;
            progressDots[index].color = c;
        }

        private void SetHighlight(int index)
        {
            if (lessonHighlights == null) return;
            for (int i = 0; i < lessonHighlights.Length; i++)
                if (lessonHighlights[i] != null) lessonHighlights[i].SetActive(i == index);
        }

        private void Chime()
        {
            if (sfx != null && successClip != null) sfx.PlayOneShot(successClip, 0.7f);
            PlayerRig.Instance?.Pulse(0.3f, 0.1f);
        }

        private void ShowSuccess(string text)
        {
            if (successBadge == null) return;
            if (successText != null) successText.text = text;
            StopCoroutine(nameof(BadgeRoutine));
            StartCoroutine(nameof(BadgeRoutine));
        }

        private IEnumerator BadgeRoutine()
        {
            float t = 0f;
            while (t < 0.2f) { t += Time.deltaTime; successBadge.alpha = t / 0.2f; yield return null; }
            successBadge.alpha = 1f;
            yield return new WaitForSeconds(1.1f);
            t = 0f;
            while (t < 0.3f) { t += Time.deltaTime; successBadge.alpha = 1f - t / 0.3f; yield return null; }
            successBadge.alpha = 0f;
        }

        public override void Validate(ValidationReport report)
        {
            report.Require(roomSpawn, "Room Spawn", this);
            report.Require(levelSpawn, "Level Spawn", this);
            report.Require(startButton, "Start Button", this);
            report.Require(skipButton, "Skip Button", this);
            report.Require(guide, "Controller Guide", this);
            report.Require(bodyText, "Body Text", this);
            report.Require(moveRing, "Move Ring", this);
            if (lookTarget == null) report.Warn("Look Target is empty - the look lesson can only be skipped.", this);
            if (elevatorButton == null) report.Warn("Elevator Button is empty - the press lesson can only be skipped.", this);
            if (grabItemRoot == null || grabItemRoot.GetComponentInChildren<XRGrabInteractable>(true) == null)
                report.Warn("Grab Item Root has no XR Grab Interactable - the grab lesson can only be skipped.", this);
            if (guide != null) guide.Validate(report);
        }
    }
}
