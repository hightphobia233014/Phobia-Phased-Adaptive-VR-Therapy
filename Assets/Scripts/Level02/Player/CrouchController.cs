using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Crouch, crawl and squeeze for Level02, on top of the shared PlayerRig.
    /// - Physical crouching always works (XRI sizes the CharacterController to the head height).
    /// - Right-stick click (or C) toggles a crouch for seated play.
    /// - Inside a CrouchZone the view lowers automatically to the zone's eye height and walking slows.
    /// - In Crawl zones, holding both grips and pulling the hands back drags the player forward.
    /// - In Squeeze zones, walking is fast only while the body is turned sideways.
    /// Lowering is done on the XR Origin's Camera Offset, never by moving the camera without the player's intent.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class CrouchController : MonoBehaviour
    {
        [SerializeField] private float stickCrouchEyeHeight = 1.05f;
        [SerializeField] private float minEyeHeight = 0.38f;
        [SerializeField] private float lowerSpeed = 3f;
        [SerializeField] private float crawlPullGain = 1.15f;
        [SerializeField] private float maxCrawlSpeed = 1.2f;
        [Tooltip("Body (CharacterController) radius inside Squeeze zones: the 0.6 m cracks are too narrow for the normal 0.2 m radius plus skin.")]
        [SerializeField] private float squeezeBodyRadius = 0.14f;
        [SerializeField] private InputAction crouchToggle = new InputAction("CrouchToggle", InputActionType.Button);
        [SerializeField] private InputAction leftGrip = new InputAction("LeftGrip", InputActionType.Button);
        [SerializeField] private InputAction rightGrip = new InputAction("RightGrip", InputActionType.Button);

        public bool StickCrouch { get; private set; }

        /// <summary>Section pacing (SectionPacing): Section 1 walks slowly so the corridor feels heavy. 1 = normal.</summary>
        public static float GlobalSpeedScale = 1f;
        /// <summary>Set by WallShimmy / ParkourVault while they drive the body themselves.</summary>
        public static bool ExternalControl;
        public CrouchZone CurrentZone { get; private set; }

        private Transform _offset;
        private float _baseOffsetY;
        private bool _baseCaptured;
        private float _lowered;
        private readonly List<ContinuousMoveProvider> _movers = new List<ContinuousMoveProvider>();
        private readonly List<float> _baseSpeeds = new List<float>();
        private Vector3 _lastL, _lastR;
        private bool _pulling;
        private float _startTime;
        private float _baseRadius = -1f;

        private void Awake()
        {
            if (crouchToggle.bindings.Count == 0)
            {
                crouchToggle.AddBinding("<XRController>{RightHand}/primary2DAxisClick");
                crouchToggle.AddBinding("<XRController>{RightHand}/thumbstickClicked");
                crouchToggle.AddBinding("<Keyboard>/c");
            }
            if (leftGrip.bindings.Count == 0) { leftGrip.AddBinding("<XRController>{LeftHand}/gripPressed"); leftGrip.AddBinding("<Keyboard>/z"); }
            if (rightGrip.bindings.Count == 0) { rightGrip.AddBinding("<XRController>{RightHand}/gripPressed"); rightGrip.AddBinding("<Keyboard>/z"); }
        }

        private void OnEnable() { crouchToggle.Enable(); leftGrip.Enable(); rightGrip.Enable(); _startTime = Time.time; }
        private void OnDisable() { crouchToggle.Disable(); leftGrip.Disable(); rightGrip.Disable(); RestoreSpeeds(); }

        private void CacheRig()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || _offset != null) return;
            XROrigin xo = rig.RigRoot.GetComponent<XROrigin>();
            _offset = xo != null && xo.CameraFloorOffsetObject != null ? xo.CameraFloorOffsetObject.transform : rig.RigRoot.Find("Camera Offset");
            rig.RigRoot.GetComponentsInChildren(true, _movers);
            _baseSpeeds.Clear();
            for (int i = 0; i < _movers.Count; i++) _baseSpeeds.Add(_movers[i].moveSpeed);
        }

        private void LateUpdate()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            CacheRig();
            if (_offset == null) return;

            // PlayerRig calibrates the standing height during the first ~2.5 s; capture the base after that.
            if (!_baseCaptured)
            {
                if (Time.time - _startTime < 3f) return;
                _baseOffsetY = _offset.localPosition.y;
                _baseCaptured = true;
            }

            if (crouchToggle.WasPressedThisFrame()) StickCrouch = !StickCrouch;

            Vector3 head = rig.Head.position;
            CurrentZone = FindZone(head, rig.FeetPosition);

            float floorY = rig.RigRoot.position.y;
            float naturalEye = head.y + _lowered - floorY;          // eye height without our lowering
            float target = naturalEye;
            if (StickCrouch) target = Mathf.Min(target, stickCrouchEyeHeight);
            if (CurrentZone != null) target = Mathf.Min(target, CurrentZone.MaxEyeWorldY - floorY);
            // XRI sizes the body to the eye height; a capsule shorter than its own width cannot move at all
            // (the crawlspace froze the player at 0.38 m), so never go below the body's width plus a margin.
            float minEye = Mathf.Max(minEyeHeight, rig.Controller != null ? rig.Controller.radius * 2f + 0.05f : 0.45f);
            target = Mathf.Max(minEye, target);
            float wantLowered = Mathf.Clamp(naturalEye - target, 0f, Mathf.Max(0f, naturalEye - minEye));
            _lowered = Mathf.MoveTowards(_lowered, wantLowered, lowerSpeed * Time.deltaTime);

            Vector3 lp = _offset.localPosition;
            lp.y = _baseOffsetY - _lowered;
            _offset.localPosition = lp;
            rig.SuppressHeightCalibration = _lowered > 0.01f;

            ApplySpeed(rig);
            ApplyBodyRadius(rig);
            ApplyStepOffset(rig);
            SyncBodyHeight(rig);
            UpdateCrawlPull(rig);
            LogBody(rig);

            if (ConfinedAudio.Instance != null)
                ConfinedAudio.Instance.Tightness = Mathf.MoveTowards(ConfinedAudio.Instance.Tightness,
                    CurrentZone != null ? CurrentZone.Tightness : 0f, Time.deltaTime * 0.5f);
        }

        private static CrouchZone FindZone(Vector3 head, Vector3 feet)
        {
            CrouchZone best = null;
            Vector3 probe = new Vector3(head.x, feet.y + 0.3f, head.z);
            for (int i = 0; i < CrouchZone.Active.Count; i++)
            {
                CrouchZone z = CrouchZone.Active[i];
                if (z == null || !z.Contains(probe)) continue;
                if (best == null || z.MaxEyeWorldY < best.MaxEyeWorldY) best = z;
            }
            return best;
        }

        private void ApplySpeed(PlayerRig rig)
        {
            float scale = 1f;
            if (CurrentZone != null)
            {
                scale = CurrentZone.SpeedScale;
                if (CurrentZone.Kind == TightSpaceKind.Squeeze)
                {
                    Vector3 f = rig.Head.forward; f.y = 0f;
                    Vector3 way = CurrentZone.transform.forward; way.y = 0f;
                    bool sideways = f.sqrMagnitude > 0.001f && Mathf.Abs(Vector3.Dot(f.normalized, way.normalized)) < 0.55f;
                    scale = sideways ? Mathf.Max(scale, 0.55f) : scale * 0.5f;
                }
            }
            else if (StickCrouch) scale = 0.65f;
            scale *= Mathf.Clamp(GlobalSpeedScale, 0.1f, 2f);
            for (int i = 0; i < _movers.Count; i++)
                if (_movers[i] != null) _movers[i].moveSpeed = _baseSpeeds[i] * scale;
        }

        /// <summary>
        /// Keeps the body capsule as tall as the view, every frame. XRI only resizes it while a move is applied,
        /// so a lowered view could still carry a full-height body into a hatch or pipe and stop dead.
        /// </summary>
        private void SyncBodyHeight(PlayerRig rig)
        {
            CharacterController cc = rig.Controller;
            if (cc == null || !cc.enabled || rig.Head == null) return;
            Vector3 cam = rig.RigRoot.InverseTransformPoint(rig.Head.position);
            float h = Mathf.Max(cam.y, cc.radius * 2f + 0.05f);
            if (Mathf.Abs(cc.height - h) < 0.02f) return;
            cc.height = h;
            cc.center = new Vector3(cam.x, h * 0.5f + cc.skinWidth, cam.z);
        }

        private float _baseStep = -1f;
        /// <summary>
        /// A 0.35 m step lets the body climb kerbs, but under a low opening PhysX first lifts the body by the step
        /// height, hits the ceiling and stops: the player froze at the crawlspace and hatch entrances.
        /// With the view lowered, the step drops to 0.1 m (sills and small rubble still work).
        /// </summary>
        private void ApplyStepOffset(PlayerRig rig)
        {
            CharacterController cc = rig.Controller;
            if (cc == null) return;
            if (_baseStep < 0f) _baseStep = cc.stepOffset;
            float want = _lowered > 0.25f ? Mathf.Min(_baseStep, 0.1f) : _baseStep;
            if (!Mathf.Approximately(cc.stepOffset, want)) cc.stepOffset = want;
        }

        private float _nextLog;
        /// <summary>Development builds only: one line a second inside a tight space, readable over USB (adb logcat -s Unity).</summary>
        private void LogBody(PlayerRig rig)
        {
            if (!Debug.isDebugBuild || CurrentZone == null || Time.unscaledTime < _nextLog) return;
            _nextLog = Time.unscaledTime + 1f;
            CharacterController cc = rig.Controller;
            Debug.Log("[Crouch] zone " + CurrentZone.name + " feet " + rig.RigRoot.position.ToString("F2") + " head " + rig.Head.position.ToString("F2")
                + " lowered " + _lowered.ToString("F2") + (cc != null ? " body h " + cc.height.ToString("F2") + " c " + cc.center.ToString("F2") + " r " + cc.radius.ToString("F2") + " step " + cc.stepOffset.ToString("F2") + " skin " + cc.skinWidth.ToString("F2") + " on " + cc.enabled : " no body"));
        }

        private void ApplyBodyRadius(PlayerRig rig)
        {
            CharacterController cc = rig.Controller;
            if (cc == null) return;
            if (_baseRadius < 0f) _baseRadius = cc.radius;
            bool squeeze = CurrentZone != null && CurrentZone.Kind == TightSpaceKind.Squeeze;
            float want = squeeze ? Mathf.Min(_baseRadius, squeezeBodyRadius) : _baseRadius;
            if (!Mathf.Approximately(cc.radius, want)) cc.radius = want;
        }

        private void RestoreSpeeds()
        {
            for (int i = 0; i < _movers.Count && i < _baseSpeeds.Count; i++)
                if (_movers[i] != null) _movers[i].moveSpeed = _baseSpeeds[i];
        }

        private void UpdateCrawlPull(PlayerRig rig)
        {
            bool crawl = CurrentZone != null && CurrentZone.Kind == TightSpaceKind.Crawl;
            bool both = leftGrip.IsPressed() && rightGrip.IsPressed();
            if (!crawl || !both || rig.LeftHand == null || rig.RightHand == null || rig.InputLocked)
            {
                _pulling = false;
                return;
            }
            Vector3 l = rig.LeftHand.position, r = rig.RightHand.position;
            if (!_pulling) { _lastL = l; _lastR = r; _pulling = true; return; }
            Vector3 delta = ((_lastL - l) + (_lastR - r)) * 0.5f;   // hands move back -> body moves forward
            _lastL = l; _lastR = r;
            delta.y = 0f;
            delta *= crawlPullGain;
            float max = maxCrawlSpeed * Time.deltaTime;
            if (delta.magnitude > max) delta = delta.normalized * max;
            if (delta.sqrMagnitude < 1e-8f) return;
            CharacterController cc = rig.Controller;
            if (cc != null && cc.enabled) cc.Move(delta);
            else rig.RigRoot.position += delta;
            // the hands moved with the rig: keep the reference in rig space
            _lastL += delta; _lastR += delta;
        }
    }
}
