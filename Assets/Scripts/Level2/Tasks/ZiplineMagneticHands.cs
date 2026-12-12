using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Magnetic zipline grips + visible gripping hands.
    /// When a hand comes close to the zipline bar while its grip button is held, the hand snaps onto the bar with
    /// a little haptic clunk and stays there (left hand on the left grip, right hand on the right grip) until that
    /// grip button is released. Task3Zipline reads LeftSnapped / RightSnapped: both must be on the bar to launch
    /// and to ride.
    ///
    /// What the player SEES while a hand is on the bar:
    ///  - the hand model's palm (its grip bone, e.g. hands:b_l_grip on the Oculus hands) sits on the bar,
    ///    not the wrist;
    ///  - the hand keeps the angle it had when it grabbed, locked to the bar, so it rides with the bar's pitch
    ///    instead of drifting with the real controller;
    ///  - the fingers are closed round the bar (Animator "Grip" and "Trigger" forced to 1).
    /// Task3Zipline also calls SetForcedHold(true) for the whole ride when the player rides without the
    /// magnetic path (simulator latch, XR grab), so the hands are always shown gripping during a ride.
    ///
    /// Only the hand MODELS are moved, never the tracked controller objects, so tracking and
    /// interactors keep working. Lives on [Level2]/Task3_Zipline next to Task3Zipline.
    /// Scene wiring: Level 1 Part 2 > Bridge Fall + Zipline Grip Hands.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class ZiplineMagneticHands : MonoBehaviour
    {
        [Tooltip("Hand/controller model under XR Origin > Left Controller. Empty = found at runtime (first child with a renderer).")]
        [SerializeField] private Transform leftModel;
        [SerializeField] private Transform rightModel;
        [Tooltip("Palm point of the hand model that goes onto the bar (hands:b_l_grip). Empty = found by name, else the model origin.")]
        [SerializeField] private Transform leftGripBone;
        [SerializeField] private Transform rightGripBone;
        [Tooltip("A hand this close to its grip point (or the bar) snaps on when its grip button is held.")]
        [SerializeField] private float snapRadius = 0.45f;
        [Tooltip("Distance from the bar centre to each grip.")]
        [SerializeField] private float gripHalfWidth = 0.22f;
        [Tooltip("Seconds the model takes to slide onto the bar.")]
        [SerializeField] private float snapSeconds = 0.08f;
        [Tooltip("Close the hand's fingers round the bar while it holds it (Animator floats below set to 1).")]
        [SerializeField] private bool closeFingersOnBar = true;
        [SerializeField] private string gripParam = "Grip";
        [SerializeField] private string triggerParam = "Trigger";

        public bool LeftSnapped { get; private set; }
        public bool RightSnapped { get; private set; }
        public bool BothSnapped => LeftSnapped && RightSnapped;

        private bool LeftShown => LeftSnapped || _forced;
        private bool RightShown => RightSnapped || _forced;

        private Vector3 _barCenter;
        private Vector3 _barAxis = Vector3.right;
        private Transform _barTransform;
        private bool _hasBar;
        private bool _forced;
        private PlayerRig _rig;
        private readonly HandState _left = new HandState();
        private readonly HandState _right = new HandState();

        private class HandState
        {
            public bool cached, shown;
            public float blend;
            public Vector3 restLocalPos;
            public Quaternion restLocalRot;
            public Quaternion relToBar = Quaternion.identity;   // model rotation relative to the bar, taken at grab time
            public Animator animator;
            public bool hasGrip, hasTrigger;
        }

        private void OnEnable() { Application.onBeforeRender += ApplyPoses; }

        private void OnDisable()
        {
            Application.onBeforeRender -= ApplyPoses;
            ReleaseAll();
        }

        /// <summary>Bar centre and its long axis (world), every frame from Task3Zipline.</summary>
        public void SetBar(Vector3 center, Vector3 axis) => SetBar(center, axis, null);

        /// <summary>Same, plus the bar's transform so the gripping hands keep their angle on it while it pitches.</summary>
        public void SetBar(Vector3 center, Vector3 axis, Transform bar)
        {
            _barCenter = center;
            _barAxis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.right;
            if (bar != null) _barTransform = bar;
            _hasBar = true;
        }

        /// <summary>Updates snapping from the grip buttons. Call every frame while the zipline task runs.</summary>
        public void Tick(PlayerRig rig, bool leftGrip, bool rightGrip)
        {
            if (rig == null || !_hasBar) return;
            _rig = rig;
            ResolveModels(rig);

            bool l = LeftSnapped, r = RightSnapped;
            LeftSnapped = UpdateHand(LeftSnapped, leftGrip, rig.LeftHand, LeftGrip);
            RightSnapped = UpdateHand(RightSnapped, rightGrip, rig.RightHand, RightGrip);
            if ((LeftSnapped && !l) || (RightSnapped && !r)) rig.Pulse(0.35f, 0.05f);   // magnetic clunk
            RefreshShown();
        }

        /// <summary>
        /// Shows BOTH hands gripping the bar regardless of the grip buttons (whole ride in the simulator / XR-grab
        /// paths). Does not change LeftSnapped / RightSnapped, so it never launches or holds a ride by itself.
        /// </summary>
        public void SetForcedHold(PlayerRig rig, bool on)
        {
            if (on && (rig == null || !_hasBar)) on = false;
            if (rig != null) { _rig = rig; ResolveModels(rig); }
            if (_forced == on) return;
            _forced = on;
            RefreshShown();
        }

        public void ReleaseAll()
        {
            LeftSnapped = RightSnapped = false;
            _forced = false;
            RefreshShown();
            _left.blend = _right.blend = 0f;
        }

        private Vector3 LeftGrip => _barCenter - _barAxis * gripHalfWidth;
        private Vector3 RightGrip => _barCenter + _barAxis * gripHalfWidth;

        private bool UpdateHand(bool snapped, bool grip, Transform hand, Vector3 gripPoint)
        {
            if (!grip) return false;              // let go of the grip button = hand comes off
            if (snapped) return true;             // magnetic: stays on while the grip is held
            if (hand == null) return false;
            float near = Mathf.Min((hand.position - gripPoint).magnitude, (hand.position - _barCenter).magnitude);
            return near <= snapRadius;
        }

        /// <summary>Starts / ends the on-bar pose of each hand when its shown state changes.</summary>
        private void RefreshShown()
        {
            SetShown(_left, leftModel, LeftShown);
            SetShown(_right, rightModel, RightShown);
        }

        private void SetShown(HandState h, Transform model, bool show)
        {
            if (h.shown == show) return;
            h.shown = show;
            if (model == null || !h.cached) return;
            if (show)
            {
                // Keep the angle the hand had at the moment it grabbed, relative to the bar.
                Quaternion handRot = model.parent != null ? model.parent.rotation * h.restLocalRot : model.rotation;
                Quaternion barRot = _barTransform != null ? _barTransform.rotation : Quaternion.identity;
                h.relToBar = Quaternion.Inverse(barRot) * handRot;
            }
            else
            {
                model.localPosition = h.restLocalPos;
                model.localRotation = h.restLocalRot;
            }
        }

        private void Update()
        {
            // Runs after AnimateHandOnInput (default order), before the Animator evaluates: closed fist on the bar.
            if (!closeFingersOnBar) return;
            CloseFingers(_left, LeftShown);
            CloseFingers(_right, RightShown);
        }

        private void CloseFingers(HandState h, bool shown)
        {
            if (!shown || h.animator == null || !h.animator.isActiveAndEnabled) return;
            if (h.hasGrip) h.animator.SetFloat(gripParam, 1f);
            if (h.hasTrigger) h.animator.SetFloat(triggerParam, 1f);
        }

        private void LateUpdate() { ApplyPoses(); }

        private void ApplyPoses()
        {
            if (!_hasBar) return;
            float dt = Time.deltaTime;
            float rate = snapSeconds > 0.001f ? dt / snapSeconds : 1f;
            _left.blend = Mathf.MoveTowards(_left.blend, LeftShown ? 1f : 0f, rate);
            _right.blend = Mathf.MoveTowards(_right.blend, RightShown ? 1f : 0f, rate);
            if (LeftShown) Pin(leftModel, leftGripBone, LeftGrip, _left);
            if (RightShown) Pin(rightModel, rightGripBone, RightGrip, _right);
        }

        private void Pin(Transform model, Transform gripBone, Vector3 gripPoint, HandState h)
        {
            if (model == null || model.parent == null || !h.cached) return;

            // Start from the tracked rest pose every time, so this is safe to run twice a frame.
            model.localPosition = h.restLocalPos;
            model.localRotation = h.restLocalRot;
            Quaternion restRot = model.rotation;
            Quaternion barRot = (_barTransform != null ? _barTransform.rotation : Quaternion.identity) * h.relToBar;
            model.rotation = Quaternion.Slerp(restRot, barRot, h.blend);

            // Move so the palm (grip bone), not the wrist, lands on the grip point.
            Vector3 anchor = gripBone != null ? gripBone.position : model.position;
            model.position += (gripPoint - anchor) * h.blend;
        }

        private void ResolveModels(PlayerRig rig)
        {
            if (leftModel == null) leftModel = FindModel(rig.LeftHand);
            if (rightModel == null) rightModel = FindModel(rig.RightHand);
            if (leftGripBone == null) leftGripBone = FindGripBone(leftModel);
            if (rightGripBone == null) rightGripBone = FindGripBone(rightModel);
            Cache(_left, leftModel);
            Cache(_right, rightModel);
        }

        private void Cache(HandState h, Transform model)
        {
            if (model == null || h.cached) return;
            h.restLocalPos = model.localPosition;
            h.restLocalRot = model.localRotation;
            h.animator = model.GetComponentInChildren<Animator>(true);
            if (h.animator != null)
            {
                foreach (AnimatorControllerParameter p in h.animator.parameters)
                {
                    if (p.type != AnimatorControllerParameterType.Float) continue;
                    if (p.name == gripParam) h.hasGrip = true;
                    if (p.name == triggerParam) h.hasTrigger = true;
                }
            }
            h.cached = true;
        }

        /// <summary>The direct child of the controller that holds its visible mesh (controller or hand model).</summary>
        public static Transform FindModel(Transform hand)
        {
            if (hand == null) return null;
            for (int i = 0; i < hand.childCount; i++)
            {
                Transform c = hand.GetChild(i);
                if (!c.gameObject.activeInHierarchy) continue;
                string n = c.name.ToLowerInvariant();
                if (n.Contains("model") || n.Contains("visual") || n.Contains("hand"))
                    if (c.GetComponentInChildren<MeshRenderer>() != null || c.GetComponentInChildren<SkinnedMeshRenderer>() != null) return c;
            }
            for (int i = 0; i < hand.childCount; i++)
            {
                Transform c = hand.GetChild(i);
                if (c.gameObject.activeInHierarchy && (c.GetComponentInChildren<MeshRenderer>() != null || c.GetComponentInChildren<SkinnedMeshRenderer>() != null))
                    return c;
            }
            return null;
        }

        /// <summary>Grip bone of an Oculus hand (hands:b_l_grip / hands:b_r_grip), or null.</summary>
        public static Transform FindGripBone(Transform model)
        {
            if (model == null) return null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n.EndsWith("_grip") || n.EndsWith(":grip") || n == "grip") return t;
            }
            return null;
        }

#if UNITY_EDITOR
        public void EditorSetHands(Transform left, Transform right, Transform leftGrip, Transform rightGrip)
        {
            leftModel = left;
            rightModel = right;
            leftGripBone = leftGrip;
            rightGripBone = rightGrip;
        }

        private void OnDrawGizmosSelected()
        {
            if (!_hasBar) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(LeftGrip, 0.05f);
            Gizmos.DrawWireSphere(RightGrip, 0.05f);
        }
#endif
    }
}
