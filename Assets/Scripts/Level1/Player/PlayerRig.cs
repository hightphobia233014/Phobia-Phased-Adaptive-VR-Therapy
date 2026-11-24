using System.Collections.Generic;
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

        private static readonly List<InputDevice> s_Devices = new List<InputDevice>(4);
        private readonly List<Behaviour> _pausedProviders = new List<Behaviour>();
        private Transform _originalParent;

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

            if (headCamera != null && headCamera.GetComponent<GazeReticle>() == null)
            {
                headCamera.gameObject.AddComponent<GazeReticle>();
            }
        }

        private void Start()
        {
            EnsureCollisions();
            CheckHeadTracking();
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
                characterController.height = 1.6f;
                characterController.center = new Vector3(0f, 0.8f, 0f);
                characterController.stepOffset = 0.3f;
                characterController.skinWidth = 0.04f;
                characterController.slopeLimit = 45f;
            }
            if (characterController.radius < minCapsuleRadius) characterController.radius = minCapsuleRadius;
            if (characterController.stepOffset > characterController.height * 0.5f) characterController.stepOffset = 0.3f;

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
