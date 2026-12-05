using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

namespace FearExposure.Level1
{
    /// <summary>
    /// One place that knows about the player. Put it on the XR Origin (XR Rig) object.
    /// Every other script asks PlayerRig for the head position, feet position, teleporting,
    /// locking movement and haptics, so none of them need XR references of their own.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class PlayerRig : MonoBehaviour
    {
        public static PlayerRig Instance { get; private set; }

        [Header("References (auto-filled when left empty)")]
        [Tooltip("The XR Origin root. Empty = this object.")]
        [SerializeField] private Transform rigRoot;
        [Tooltip("The Main Camera under Camera Offset. Empty = first Camera found under this object.")]
        [SerializeField] private Camera headCamera;
        [Tooltip("The Character Controller on the XR Origin (optional).")]
        [SerializeField] private CharacterController characterController;

        [Header("Assign by hand")]
        [Tooltip("XR Origin > Locomotion. Switched off during the elevator ride so the player cannot walk.")]
        [SerializeField] private GameObject locomotionRoot;
        [Tooltip("XR Origin > Camera Offset > Left Controller (optional, used for reaching collectibles).")]
        [SerializeField] private Transform leftHand;
        [Tooltip("XR Origin > Camera Offset > Right Controller (optional).")]
        [SerializeField] private Transform rightHand;

        [Header("Collision (stops walking through glass, walls and floors)")]
        [Tooltip("Forces XR Body Transformer > 'Use Character Controller If Exists' ON at runtime. It was OFF in the scene, so the player had NO collisions: walked through the floor-50 glass and fell, and tunnelled through the ground.")]
        [SerializeField] private bool forceCharacterControllerCollisions = true;
        [Tooltip("Capsule radius. The prefab uses 0.1 m, which squeezes through gaps; 0.2 m is a real body.")]
        [SerializeField] private float minCapsuleRadius = 0.2f;
        [Tooltip("ON = while movement is locked (elevator, menus) the player can still snap/smooth turn and look around.")]
        [SerializeField] private bool keepTurningWhenLocked = true;

        [Header("Standing Height (Balcony & Exposure Visibility)")]
        [Tooltip("Target standing eye height above the floor (m). Prefab defaults to ~1.36 m which makes the 1.15 m railing block the view; 1.72 m gives clear visibility.")]
        [SerializeField] private float targetEyeHeight = 1.72f;
        [Tooltip("Minimum CharacterController capsule height (m), applied even on existing prefab controllers.")]
        [SerializeField] private float minCharacterHeight = 1.78f;
        [Tooltip("Ensures Floor tracking / seated / XR Simulator viewpoints start at a comfortable standing eye height.")]
        [SerializeField] private bool enforceMinimumEyeHeight = true;
        [SerializeField] private float minStandingEyeHeight = 1.65f;

        private static readonly List<InputDevice> s_Devices = new List<InputDevice>(4);
        private readonly List<Behaviour> _pausedProviders = new List<Behaviour>();
        private readonly List<Behaviour> _pausedTeleportBehaviours = new List<Behaviour>();
        private Transform _originalParent;
        private XROrigin _xrOrigin;
        private Transform _cameraOffsetTransform;
        private float _floorHeightBoost;
        private bool _floorHeightCalibrated;
        private float _heightCalibElapsed;

        public float TargetEyeHeight => targetEyeHeight;
        public float CurrentEyeHeight => headCamera != null && rigRoot != null ? headCamera.transform.position.y - rigRoot.position.y : targetEyeHeight;
        public bool SuppressHeightCalibration { get; set; }

        public Transform RigRoot { get { return rigRoot; } }
        public Transform Head { get { return headCamera != null ? headCamera.transform : null; } }
        public Transform LeftHand { get { return leftHand; } }
        public Transform RightHand { get { return rightHand; } }
        public CharacterController Controller { get { return characterController; } }

        /// <summary>True while the rig is parented to a moving object (elevator cab).</summary>
        public bool IsAttached { get; private set; }

        /// <summary>True while a script (the elevator) has taken movement away from the player.</summary>
        public bool InputLocked { get; private set; }

        /// <summary>Point on the floor directly below the head.</summary>
        public Vector3 FeetPosition
        {
            get
            {
                Vector3 h = headCamera.transform.position;
                return new Vector3(h.x, rigRoot.position.y, h.z);
            }
        }

        /// <summary>Waist-height point below the head. Zones test this point.</summary>
        public Vector3 BodyPosition { get { return FeetPosition + Vector3.up * 0.5f; } }

        /// <summary>Compass direction the head faces, in degrees (0 = world +Z).</summary>
        public float HeadYaw
        {
            get
            {
                Vector3 f = headCamera.transform.forward;
                return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            }
        }

        /// <summary>Degrees the head looks DOWN (negative when looking up).</summary>
        public float HeadPitchDown
        {
            get
            {
                float y = Mathf.Clamp(-headCamera.transform.forward.y, -1f, 1f);
                return Mathf.Asin(y) * Mathf.Rad2Deg;
            }
        }

        private void Awake()
        {
            Instance = this;
            if (rigRoot == null) rigRoot = transform;
            if (headCamera == null) headCamera = GetComponentInChildren<Camera>(true);
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (leftHand == null)
            {
                var lc = transform.Find("Camera Offset/Left Controller");
                if (lc != null) leftHand = lc;
            }
            if (rightHand == null)
            {
                var rc = transform.Find("Camera Offset/Right Controller");
                if (rc != null) rightHand = rc;
            }
            _originalParent = rigRoot.parent;
            _xrOrigin = rigRoot.GetComponent<XROrigin>();
            if (_xrOrigin != null && _xrOrigin.CameraFloorOffsetObject != null)
                _cameraOffsetTransform = _xrOrigin.CameraFloorOffsetObject.transform;
            else
                _cameraOffsetTransform = rigRoot.Find("Camera Offset");

            if (headCamera != null)
            {
                if (headCamera.nearClipPlane > 0.05f) headCamera.nearClipPlane = 0.05f;
                if (headCamera.farClipPlane < 2500f) headCamera.farClipPlane = 2500f;
                if (headCamera.GetComponent<GazeReticle>() == null)
                    headCamera.gameObject.AddComponent<GazeReticle>();
                EnsureAudioListener();
            }
        }

        private void EnsureAudioListener()
        {
            AudioListener.pause = false;
            if (PlayerPrefs.HasKey("volume"))
                AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat("volume", 1f));
            else if (AudioListener.volume <= 0.01f)
                AudioListener.volume = 1f;

            AudioListener onHead = headCamera.GetComponent<AudioListener>();
            if (onHead == null) onHead = headCamera.gameObject.AddComponent<AudioListener>();
            onHead.enabled = true;

            AudioListener[] all = FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i] != onHead && all[i].enabled)
                    all[i].enabled = false;
            }
        }

        private void Start()
        {
            ApplyStandingHeightConfig();
            EnsureCollisions();
            CheckHeadTracking();
        }

        private void LateUpdate()
        {
            if (!enforceMinimumEyeHeight || IsAttached || SuppressHeightCalibration) return;
            if (headCamera == null || _cameraOffsetTransform == null || rigRoot == null) return;

            // Keep Floor tracking / seated / XR Simulator viewpoints tall enough to see cleanly over 1.15m railings.
            // Wait until valid head pose appears or recalibrate during the first ~2.5s, then freeze boost so physical crouching still works.
            if (!_floorHeightCalibrated)
            {
                _heightCalibElapsed += Time.unscaledDeltaTime;
                float camLocalY = headCamera.transform.localPosition.y;
                float currentOffsetY = _cameraOffsetTransform.localPosition.y;

                if (camLocalY <= 0.05f)
                {
                    // Device / Simulator mode without floor head Y: ensure Camera Offset sits at targetEyeHeight.
                    if (currentOffsetY < targetEyeHeight - 0.02f)
                    {
                        Vector3 lp = _cameraOffsetTransform.localPosition;
                        lp.y = targetEyeHeight;
                        _cameraOffsetTransform.localPosition = lp;
                        if (_xrOrigin != null) _xrOrigin.CameraYOffset = targetEyeHeight;
                    }
                    if (_heightCalibElapsed >= 1.0f) _floorHeightCalibrated = true;
                }
                else
                {
                    float eyeHeight = headCamera.transform.position.y - rigRoot.position.y;
                    if (eyeHeight < minStandingEyeHeight)
                    {
                        float neededBoost = Mathf.Clamp(targetEyeHeight - camLocalY, 0f, 0.85f);
                        _floorHeightBoost = Mathf.Max(_floorHeightBoost, neededBoost);
                        Vector3 lp = _cameraOffsetTransform.localPosition;
                        if (lp.y < _floorHeightBoost - 0.01f)
                        {
                            lp.y = _floorHeightBoost;
                            _cameraOffsetTransform.localPosition = lp;
                        }
                    }
                    if (_heightCalibElapsed >= 2.5f) _floorHeightCalibrated = true;
                }
            }
        }

        /// <summary>Recalibrates standing eye height (e.g., if the player changes posture or re-centers headset).</summary>
        public void RecalibrateStandingHeight()
        {
            _floorHeightCalibrated = false;
            _heightCalibElapsed = 0f;
            _floorHeightBoost = 0f;
            ApplyStandingHeightConfig();
        }

        private void ApplyStandingHeightConfig()
        {
            if (_xrOrigin != null && _xrOrigin.CameraYOffset < targetEyeHeight)
                _xrOrigin.CameraYOffset = targetEyeHeight;

            if (_cameraOffsetTransform != null)
            {
                Vector3 lp = _cameraOffsetTransform.localPosition;
                if (lp.y > 0.01f && lp.y < targetEyeHeight)
                {
                    lp.y = targetEyeHeight;
                    _cameraOffsetTransform.localPosition = lp;
                }
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Turns real collisions on: a CharacterController on the XR Origin and every XR Body Transformer told
        /// to use it. The transformer only picks the controller up in OnEnable, so it is toggled once.
        /// </summary>
        public void EnsureCollisions()
        {
            if (!forceCharacterControllerCollisions || rigRoot == null) return;

            if (characterController == null) characterController = rigRoot.GetComponent<CharacterController>();
            if (characterController == null)
            {
                characterController = rigRoot.gameObject.AddComponent<CharacterController>();
                characterController.height = minCharacterHeight;
                characterController.center = new Vector3(0f, minCharacterHeight * 0.5f, 0f);
                characterController.stepOffset = 0.35f;
                characterController.skinWidth = 0.04f;
                characterController.slopeLimit = 45f;
            }
            else if (characterController.height < minCharacterHeight)
            {
                characterController.height = minCharacterHeight;
                characterController.center = new Vector3(0f, minCharacterHeight * 0.5f, 0f);
            }
            if (characterController.radius < minCapsuleRadius) characterController.radius = minCapsuleRadius;
            if (characterController.stepOffset < 0.25f) characterController.stepOffset = 0.35f;
            if (characterController.stepOffset > characterController.height * 0.5f) characterController.stepOffset = 0.35f;

            XRBodyTransformer[] bodies = rigRoot.GetComponentsInChildren<XRBodyTransformer>(true);
            for (int i = 0; i < bodies.Length; i++)
            {
                XRBodyTransformer b = bodies[i];
                if (b.useCharacterControllerIfExists) continue;
                bool wasEnabled = b.enabled;
                b.enabled = false;
                b.useCharacterControllerIfExists = true;
                b.enabled = wasEnabled;
                Debug.Log("[PlayerRig] Collisions ON: 'Use Character Controller If Exists' was OFF on " + b.name + ".", b);
            }
            Physics.SyncTransforms();
        }

        private void CheckHeadTracking()
        {
            if (headCamera == null) return;
            MonoBehaviour[] all = headCamera.GetComponents<MonoBehaviour>();
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].GetType().Name.Contains("TrackedPoseDriver") && all[i].enabled) return;
            Debug.LogError("[PlayerRig] The Main Camera has no enabled Tracked Pose Driver - the view will NOT follow the headset. Add 'Tracked Pose Driver (Input System)' to the Main Camera.", headCamera);
        }

        private void OnDisable()
        {
            // Never leave the player locked if this object is switched off mid-ride.
            if (InputLocked) SetLocomotionEnabled(true);
        }

        // ---------------------------------------------------------------- movement

        public void SetLocomotionEnabled(bool on)
        {
            SetMovementEnabled(on, keepTurningWhenLocked);
        }

        /// <summary>
        /// Pause / resume walking, teleporting, climbing and gravity. With keepTurning ON the turn providers
        /// stay active, so the player can still turn and look around (free look in the elevator).
        /// </summary>
        public void SetMovementEnabled(bool on, bool keepTurning)
        {
            InputLocked = !on;
            if (locomotionRoot == null) return;

            if (!keepTurning)
            {
                locomotionRoot.SetActive(on);
                return;
            }

            if (!locomotionRoot.activeSelf) locomotionRoot.SetActive(true);
            if (!on)
            {
                LocomotionProvider[] providers = locomotionRoot.GetComponentsInChildren<LocomotionProvider>(true);
                for (int i = 0; i < providers.Length; i++)
                {
                    LocomotionProvider p = providers[i];
                    if (p == null || !p.enabled) continue;
                    if (p.GetType().Name.Contains("Turn")) continue;
                    p.enabled = false;
                    _pausedProviders.Add(p);
                }
            }
            else
            {
                for (int i = 0; i < _pausedProviders.Count; i++)
                    if (_pausedProviders[i] != null) _pausedProviders[i].enabled = true;
                _pausedProviders.Clear();
            }
        }

        /// <summary>
        /// Enables or disables only teleportation (providers + controller teleport rays) while keeping
        /// smooth locomotion, room-scale walking, and turning active (e.g. Task 1 planks/beam, Task 2 bridge).
        /// </summary>
        public void SetTeleportEnabled(bool on)
        {
            if (rigRoot == null) return;

            if (!on)
            {
                if (_pausedTeleportBehaviours.Count > 0) return;

                LocomotionProvider[] providers = rigRoot.GetComponentsInChildren<LocomotionProvider>(true);
                for (int i = 0; i < providers.Length; i++)
                {
                    LocomotionProvider p = providers[i];
                    if (p != null && p.enabled && p.GetType().Name.IndexOf("Teleport", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        p.enabled = false;
                        _pausedTeleportBehaviours.Add(p);
                    }
                }

                // Also disable Teleport Interactors so the teleport arc ray does not appear over no-teleport planks/bridges.
                MonoBehaviour[] allBehaviours = rigRoot.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < allBehaviours.Length; i++)
                {
                    MonoBehaviour mb = allBehaviours[i];
                    if (mb == null || !mb.enabled) continue;
                    string goName = mb.gameObject.name;
                    string typeName = mb.GetType().Name;
                    if (goName.IndexOf("Teleport", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                        (typeName.IndexOf("Ray", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                         typeName.IndexOf("Interactor", System.StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        mb.enabled = false;
                        _pausedTeleportBehaviours.Add(mb);
                    }
                }
            }
            else
            {
                for (int i = 0; i < _pausedTeleportBehaviours.Count; i++)
                {
                    if (_pausedTeleportBehaviours[i] != null)
                        _pausedTeleportBehaviours[i].enabled = true;
                }
                _pausedTeleportBehaviours.Clear();
            }
        }

        /// <summary>Parent the whole rig to a moving object (physical elevator).</summary>
        public void AttachTo(Transform parent)
        {
            SetCharacterControllerEnabled(false);
            rigRoot.SetParent(parent, true);
            IsAttached = true;
        }

        /// <summary>Undo AttachTo.</summary>
        public void Detach()
        {
            rigRoot.SetParent(_originalParent, true);
            IsAttached = false;
            SetCharacterControllerEnabled(true);
            Physics.SyncTransforms();
        }

        /// <summary>
        /// Safe teleport: switches the CharacterController off while moving (otherwise it can snap the rig
        /// back), places the feet, then switches it back on.
        /// </summary>
        public void TeleportFeetTo(Vector3 floorPoint, float yawDegrees)
        {
            bool cc = characterController != null && characterController.enabled;
            SetCharacterControllerEnabled(false);
            // Markers placed a little below a deck's walkable top (e.g. 0.3 m) would put the body inside the deck,
            // where the CharacterController cannot move. Lift the point onto the surface if it is just above.
            if (Physics.Raycast(floorPoint + Vector3.up * 0.6f, Vector3.down, out RaycastHit top, 0.62f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !top.collider.transform.IsChildOf(rigRoot) && top.point.y > floorPoint.y)
                floorPoint.y = top.point.y;
            PlaceFeetAt(floorPoint, yawDegrees);
            if (cc) SetCharacterControllerEnabled(true);
            Physics.SyncTransforms();
        }

        public void SetCharacterControllerEnabled(bool on)
        {
            if (characterController != null) characterController.enabled = on;
        }

        /// <summary>
        /// Moves the rig so the player's HEAD ends up above floorPoint and faces yawDegrees.
        /// Works for any play-space position, in headset or simulator.
        /// </summary>
        public void PlaceFeetAt(Vector3 floorPoint, float yawDegrees)
        {
            Transform head = headCamera.transform;
            float delta = Mathf.DeltaAngle(HeadYaw, yawDegrees);
            rigRoot.RotateAround(head.position, Vector3.up, delta);

            Vector3 headPos = head.position;
            rigRoot.position += new Vector3(
                floorPoint.x - headPos.x,
                floorPoint.y - rigRoot.position.y,
                floorPoint.z - headPos.z);

            Physics.SyncTransforms();
        }

        private static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        /// <summary>Downward ray that ignores the player's own colliders (capsule, hands, feet).</summary>
        public bool RaycastGround(Vector3 from, float distance, out RaycastHit ground)
        {
            ground = new RaycastHit();
            int n = Physics.RaycastNonAlloc(from, Vector3.down, s_Hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = s_Hits[i].collider;
                if (c == null || c.transform.IsChildOf(rigRoot)) continue;
                if (s_Hits[i].distance < best) { best = s_Hits[i].distance; ground = s_Hits[i]; found = true; }
            }
            return found;
        }

        // ---------------------------------------------------------------- reach + haptics

        /// <summary>True when the head or either hand is close enough to a point.</summary>
        public bool IsWithinReach(Vector3 point, float headRadius, float handRadius)
        {
            Transform h = Head;
            if (h != null && (h.position - point).sqrMagnitude <= headRadius * headRadius) return true;
            float hr = handRadius * handRadius;
            if (leftHand != null && (leftHand.position - point).sqrMagnitude <= hr) return true;
            if (rightHand != null && (rightHand.position - point).sqrMagnitude <= hr) return true;
            return false;
        }

        /// <summary>
        /// True when the point is inside the player's body (a vertical capsule from the feet to just above the head)
        /// or within handRadius of either hand. Used for things you collect by walking through them, like coins.
        /// </summary>
        public bool TouchesBody(Vector3 point, float bodyRadius, float handRadius)
        {
            Transform h = Head;
            if (h != null)
            {
                Vector3 feet = FeetPosition;
                float dx = point.x - h.position.x, dz = point.z - h.position.z;
                if (dx * dx + dz * dz <= bodyRadius * bodyRadius && point.y >= feet.y - 0.25f && point.y <= h.position.y + 0.3f)
                    return true;
            }
            return IsWithinReach(point, 0f, handRadius);
        }

        /// <summary>True if either hand is within radius of the bounds (anywhere on a pole, not only its centre).</summary>
        public bool HandTouches(Bounds b, float radius)
        {
            float r = radius * radius;
            if (leftHand != null && b.SqrDistance(leftHand.position) <= r) return true;
            if (rightHand != null && b.SqrDistance(rightHand.position) <= r) return true;
            return false;
        }

        /// <summary>Short buzz on both controllers. Silently does nothing in the simulator.</summary>
        public void Pulse(float amplitude, float seconds)
        {
            s_Devices.Clear();
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Controller, s_Devices);
            for (int i = 0; i < s_Devices.Count; i++)
                s_Devices[i].SendHapticImpulse(0, amplitude, seconds);
        }

        // ---------------------------------------------------------------- validation

        public void Validate(ValidationReport report)
        {
            Camera cam = headCamera != null ? headCamera : GetComponentInChildren<Camera>(true);
            report.Require(cam, "Head Camera (no Camera found under the XR Origin)", this);
            if (cam != null && cam.nearClipPlane > 0.15f)
                report.Warn("Camera Near Clip is " + cam.nearClipPlane.ToString("0.00") + ". Set it to 0.1 or lower so the fade overlay can be seen.", this);
            if (locomotionRoot == null)
                report.Warn("Locomotion Root is empty - the player will still be able to walk during the elevator ride.", this);
            if (leftHand == null || rightHand == null)
                report.Warn("Left/Right Hand are empty - collectibles can only be picked up by walking close to them.", this);
        }
    }
}
