using System.Collections.Generic;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// The player's own full body (humanoid avatar) for Section 4: arms and hands follow the controllers with
    /// Animator IK, the legs walk with the player, and the head is hidden so the camera sits in the neck.
    /// While climbing, shimmying between walls or clearing obstacles, the hands are placed on the holds / wall /
    /// obstacle instead (SetHandTargets). The plain controller hands are hidden while the body is shown.
    /// Lives on the avatar object (same GameObject as its Animator, so OnAnimatorIK is called).
    /// </summary>
    [DefaultExecutionOrder(500)]
    [RequireComponent(typeof(Animator))]
    public class PlayerBody : MonoBehaviour
    {
        public static PlayerBody Instance { get; private set; }

        [SerializeField] private Transform bodyRoot;
        [SerializeField] private Renderer[] bodyRenderers;
        [SerializeField] private SectionId[] shownInSections = { SectionId.DamagedTunnel };
        [SerializeField] private Renderer[] controllerHands;
        [SerializeField] private float neckBack = 0.13f;
        [SerializeField] private float hideBelowEyeFraction = 0.72f;

        private Animator _anim;
        private Transform _head;
        private float _avatarEye = 1.6f;
        private float _yaw;
        private Vector3 _lastFeet;
        private bool _shown;
        private bool _init;
        private bool _override;
        private Vector3 _lPos, _rPos;
        private Quaternion _lRot, _rRot;
        private float _overrideWeight;
        private float? _floorOverride;
                private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int CrouchId = Animator.StringToHash("Crouch");
        private static readonly int JumpId = Animator.StringToHash("Jump");
        // humanoid IK goal rotation for "fingers along the controller, palm inward" (see class doc)
        private static readonly Quaternion LeftMap = Quaternion.LookRotation(Vector3.up, Vector3.left);
        private static readonly Quaternion RightMap = Quaternion.LookRotation(Vector3.up, Vector3.right);

        public bool Shown => _shown;
        /// <summary>Force the body on (parkour, shimmy) regardless of section / crouch.</summary>
        public bool ForceShow { get; set; }

        private void Awake()
        {
            Instance = this;
            _anim = GetComponent<Animator>();
            if (bodyRoot == null) bodyRoot = transform;
            _head = _anim.GetBoneTransform(HumanBodyBones.Head);
            if (_head != null)
            {
                _avatarEye = (_head.position.y - bodyRoot.position.y) / Mathf.Max(0.01f, bodyRoot.lossyScale.y) + 0.08f;
                _head.localScale = Vector3.one * 0.001f;   // the camera is the head
            }
            SetShown(false);
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void SetHandTargets(Vector3 left, Quaternion leftRot, Vector3 right, Quaternion rightRot)
        {
            _override = true;
            _lPos = left; _rPos = right; _lRot = leftRot; _rRot = rightRot;
        }

        public void ClearHandTargets() { _override = false; }

        /// <summary>Floor height for the body while the rig is moved by a parkour move (null = rig floor).</summary>
        public void SetFloorOverride(float? y) { _floorOverride = y; }

        public void SetPose(bool crouch, bool jump)
        {
            if (_anim == null) return;
            _anim.SetBool(CrouchId, crouch);
            _anim.SetBool(JumpId, jump);
        }

        private void Update()
        {
            PlayerRig rig = PlayerRig.Instance;
            ConfinedDirector d = ConfinedDirector.Current;
            if (rig == null || rig.Head == null || d == null) { SetShown(false); return; }

            bool sectionOk = false;
            if (d.Running && !d.InSafeRoom)
                for (int i = 0; i < shownInSections.Length; i++) if (shownInSections[i] == d.CurrentSection) sectionOk = true;
            float floor = _floorOverride ?? rig.RigRoot.position.y;
            float eye = rig.Head.position.y - floor;
            float standing = Mathf.Max(1.2f, rig.TargetEyeHeight);
            bool upright = eye > standing * hideBelowEyeFraction;
            SetShown(ForceShow || (sectionOk && upright));
            if (!_shown) return;

            // scale the avatar to the player, stand it under the head
            float scale = Mathf.Clamp(standing / _avatarEye, 0.7f, 1.3f);
            bodyRoot.localScale = Vector3.one * scale;
            Vector3 fwd = rig.Head.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = rig.Head.up; fwd.y = 0f;
            float headYaw = Quaternion.LookRotation(fwd.normalized).eulerAngles.y;
            Vector3 feet = new Vector3(rig.Head.position.x, floor, rig.Head.position.z);
            float moved = new Vector2(feet.x - _lastFeet.x, feet.z - _lastFeet.z).magnitude / Mathf.Max(0.0001f, Time.deltaTime);
            _lastFeet = feet;
            float diff = Mathf.DeltaAngle(_yaw, headYaw);
            if (Mathf.Abs(diff) > 40f || moved > 0.2f || _override) _yaw = Mathf.LerpAngle(_yaw, headYaw, Time.deltaTime * 6f);
            Quaternion yawQ = Quaternion.Euler(0f, _yaw, 0f);
            // when the view is lower than standing (leaning, ducking) the body sinks with it a little
            float sink = Mathf.Clamp(standing - eye, 0f, 0.35f);
            bodyRoot.SetPositionAndRotation(feet - yawQ * Vector3.forward * neckBack - Vector3.up * sink, yawQ);
            _anim.SetFloat(SpeedId, Mathf.MoveTowards(_anim.GetFloat(SpeedId), Mathf.Clamp(moved / 1.4f, 0f, 1f), Time.deltaTime * 4f));
            _overrideWeight = Mathf.MoveTowards(_overrideWeight, _override ? 1f : 0f, Time.deltaTime * 5f);
        }

        private void OnAnimatorIK(int layer)
        {
            PlayerRig rig = PlayerRig.Instance;
            if (!_shown || rig == null) return;
            Goal(AvatarIKGoal.LeftHand, rig.LeftHand, LeftMap, _lPos, _lRot);
            Goal(AvatarIKGoal.RightHand, rig.RightHand, RightMap, _rPos, _rRot);
            if (rig.Head != null)
            {
                _anim.SetLookAtWeight(1f, 0.15f, 0.6f, 0f, 0.5f);
                _anim.SetLookAtPosition(rig.Head.position + rig.Head.forward * 2f);
            }
        }

        private void Goal(AvatarIKGoal g, Transform ctrl, Quaternion map, Vector3 oPos, Quaternion oRot)
        {
            if (ctrl == null) return;
            Vector3 p = ctrl.position - ctrl.forward * 0.06f;   // grip pose sits in the palm
            Quaternion r = ctrl.rotation * map;
            if (_overrideWeight > 0f)
            {
                p = Vector3.Lerp(p, oPos, _overrideWeight);
                r = Quaternion.Slerp(r, oRot * map, _overrideWeight);
            }
            _anim.SetIKPositionWeight(g, 1f);
            _anim.SetIKRotationWeight(g, 1f);
            _anim.SetIKPosition(g, p);
            _anim.SetIKRotation(g, r);
        }

        private void SetShown(bool on)
        {
            if (_shown == on && _init) return;
            _init = true;
            _shown = on;
            if (bodyRenderers != null)
                for (int i = 0; i < bodyRenderers.Length; i++) if (bodyRenderers[i] != null) bodyRenderers[i].enabled = on;
            if (controllerHands != null)
                for (int i = 0; i < controllerHands.Length; i++) if (controllerHands[i] != null) controllerHands[i].enabled = !on;
        }

#if UNITY_EDITOR
        public void EditorConfigure(Transform root, Renderer[] body, Renderer[] hands)
        {
            bodyRoot = root; bodyRenderers = body; controllerHands = hands;
        }
#endif
    }
}
