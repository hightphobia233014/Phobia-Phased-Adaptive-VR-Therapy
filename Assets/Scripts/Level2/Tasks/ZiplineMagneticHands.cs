using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Magnetic zipline grips. When a hand comes close to the zipline bar while its grip button is held,
    /// the hand snaps onto the bar with a little haptic clunk and its model stays glued to the bar
    /// (left hand on the left grip, right hand on the right grip) until that grip button is released.
    /// Task3Zipline reads LeftSnapped / RightSnapped: both must be on the bar to launch and to ride.
    ///
    /// Only the hand MODELS are moved, never the tracked controller objects, so tracking and
    /// interactors keep working. Lives on [Level2]/Task3_Zipline next to Task3Zipline.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class ZiplineMagneticHands : MonoBehaviour
    {
        [Tooltip("Hand/controller model under XR Origin > Left Controller. Empty = found at runtime (first child with a renderer).")]
        [SerializeField] private Transform leftModel;
        [SerializeField] private Transform rightModel;
        [Tooltip("A hand this close to its grip point (or the bar) snaps on when its grip button is held.")]
        [SerializeField] private float snapRadius = 0.45f;
        [Tooltip("Distance from the bar centre to each grip.")]
        [SerializeField] private float gripHalfWidth = 0.22f;
        [Tooltip("Seconds the model takes to slide onto the bar.")]
        [SerializeField] private float snapSeconds = 0.08f;

        public bool LeftSnapped { get; private set; }
        public bool RightSnapped { get; private set; }
        public bool BothSnapped => LeftSnapped && RightSnapped;

        private Vector3 _barCenter;
        private Vector3 _barAxis = Vector3.right;
        private bool _hasBar;
        private float _leftBlend, _rightBlend;
        private Vector3 _leftLocalPos, _rightLocalPos;
        private Quaternion _leftLocalRot, _rightLocalRot;
        private bool _leftCached, _rightCached;

        private void OnEnable() { Application.onBeforeRender += ApplyPoses; }

        private void OnDisable()
        {
            Application.onBeforeRender -= ApplyPoses;
            ReleaseAll();
        }

        /// <summary>Bar centre and its long axis (world), every frame from Task3Zipline.</summary>
        public void SetBar(Vector3 center, Vector3 axis)
        {
            _barCenter = center;
            _barAxis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.right;
            _hasBar = true;
        }

        /// <summary>Updates snapping from the grip buttons. Call every frame while the zipline task runs.</summary>
        public void Tick(PlayerRig rig, bool leftGrip, bool rightGrip)
        {
            if (rig == null || !_hasBar) return;
            ResolveModels(rig);

            bool l = LeftSnapped, r = RightSnapped;
            LeftSnapped = UpdateHand(LeftSnapped, leftGrip, rig.LeftHand, LeftGrip);
            RightSnapped = UpdateHand(RightSnapped, rightGrip, rig.RightHand, RightGrip);
            if ((LeftSnapped && !l) || (RightSnapped && !r)) rig.Pulse(0.35f, 0.05f);   // magnetic clunk
            if (!LeftSnapped && l) RestoreModel(leftModel, _leftCached, _leftLocalPos, _leftLocalRot);
            if (!RightSnapped && r) RestoreModel(rightModel, _rightCached, _rightLocalPos, _rightLocalRot);
        }

        public void ReleaseAll()
        {
            if (LeftSnapped) RestoreModel(leftModel, _leftCached, _leftLocalPos, _leftLocalRot);
            if (RightSnapped) RestoreModel(rightModel, _rightCached, _rightLocalPos, _rightLocalRot);
            LeftSnapped = RightSnapped = false;
            _leftBlend = _rightBlend = 0f;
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

        private void LateUpdate() { ApplyPoses(); }

        private void ApplyPoses()
        {
            if (!_hasBar) return;
            float dt = Time.deltaTime;
            float rate = snapSeconds > 0.001f ? dt / snapSeconds : 1f;
            _leftBlend = Mathf.MoveTowards(_leftBlend, LeftSnapped ? 1f : 0f, rate);
            _rightBlend = Mathf.MoveTowards(_rightBlend, RightSnapped ? 1f : 0f, rate);
            if (LeftSnapped) Pin(leftModel, LeftGrip, _leftBlend, _leftLocalPos);
            if (RightSnapped) Pin(rightModel, RightGrip, _rightBlend, _rightLocalPos);
        }

        private static void Pin(Transform model, Vector3 gripPoint, float blend, Vector3 restLocal)
        {
            if (model == null || model.parent == null) return;
            Vector3 rest = model.parent.TransformPoint(restLocal);
            model.position = Vector3.Lerp(rest, gripPoint, blend);
        }

        private static void RestoreModel(Transform model, bool cached, Vector3 pos, Quaternion rot)
        {
            if (model == null || !cached) return;
            model.localPosition = pos;
            model.localRotation = rot;
        }

        private void ResolveModels(PlayerRig rig)
        {
            if (leftModel == null) leftModel = FindModel(rig.LeftHand);
            if (rightModel == null) rightModel = FindModel(rig.RightHand);
            if (leftModel != null && !_leftCached) { _leftLocalPos = leftModel.localPosition; _leftLocalRot = leftModel.localRotation; _leftCached = true; }
            if (rightModel != null && !_rightCached) { _rightLocalPos = rightModel.localPosition; _rightLocalRot = rightModel.localRotation; _rightCached = true; }
        }

        /// <summary>The direct child of the controller that holds its visible mesh (controller or hand model).</summary>
        private static Transform FindModel(Transform hand)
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

#if UNITY_EDITOR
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
