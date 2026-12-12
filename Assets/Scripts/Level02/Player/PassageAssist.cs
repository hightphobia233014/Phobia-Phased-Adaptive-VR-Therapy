using UnityEngine;
using UnityEngine.InputSystem;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Safety net for the Section 4 tunnel passages (crawlspace, squeeze, descent, obstacle run, exit to the stairs).
    /// The passage is a line of floor waypoints (child GameObjects, saved in the scene). While the player is on that
    /// line and is clearly trying to move along it (left stick, or both grips held in a crawl) but the body has not
    /// moved for a moment, the body is glided smoothly along the line to the next clear spot, then walking returns.
    /// Same idea as the hatch fix: the player can never end up pinned on debris, a beam edge or a step.
    /// </summary>
    public class PassageAssist : MonoBehaviour
    {
        [Tooltip("Section in which this passage is active.")]
        [SerializeField] private SectionId section = SectionId.DamagedTunnel;
        [Tooltip("Floor points along the middle of the passage, in walking order.")]
        [SerializeField] private Transform[] waypoints;
        [Tooltip("How far (metres, sideways) from the line the player still counts as being in the passage.")]
        [SerializeField] private float laneRadius = 0.9f;
        [Tooltip("Seconds of trying to move without moving before the glide starts.")]
        [SerializeField] private float stuckSeconds = 0.6f;
        [Tooltip("Net progress (metres) below which the player counts as stuck.")]
        [SerializeField] private float stuckDistance = 0.12f;
        [SerializeField] private float glideDistance = 1.2f;
        [SerializeField] private float glideSpeed = 0.9f;
        [SerializeField] private InputAction move = new InputAction("PassageMove", InputActionType.Value);
        [SerializeField] private InputAction leftGrip = new InputAction("PassageLeftGrip", InputActionType.Button);
        [SerializeField] private InputAction rightGrip = new InputAction("PassageRightGrip", InputActionType.Button);

        /// <summary>True while any passage glide is moving the body.</summary>
        public static bool Gliding { get; private set; }

        private float _intentTime;
        private float _startS;
        private int _dirSign;
        private bool _glide;
        private float _glideTo;
        private float _glideS;
        private float[] _cum;
        private static readonly Collider[] s_Overlap = new Collider[24];

        private void Awake()
        {
            if (move.bindings.Count == 0)
            {
                move.AddBinding("<XRController>{LeftHand}/primary2DAxis");
                move.AddBinding("<XRController>{LeftHand}/thumbstick");
                move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            }
            if (leftGrip.bindings.Count == 0) { leftGrip.AddBinding("<XRController>{LeftHand}/gripPressed"); leftGrip.AddBinding("<Keyboard>/z"); }
            if (rightGrip.bindings.Count == 0) { rightGrip.AddBinding("<XRController>{RightHand}/gripPressed"); rightGrip.AddBinding("<Keyboard>/z"); }
            BuildLengths();
        }

        private void OnEnable() { move.Enable(); leftGrip.Enable(); rightGrip.Enable(); }
        private void OnDisable()
        {
            move.Disable(); leftGrip.Disable(); rightGrip.Disable();
            if (_glide) FinishGlide(PlayerRig.Instance);
        }

        private void BuildLengths()
        {
            if (waypoints == null || waypoints.Length < 2) { _cum = null; return; }
            _cum = new float[waypoints.Length];
            for (int i = 1; i < waypoints.Length; i++)
                _cum[i] = _cum[i - 1] + Flat(waypoints[i].position - waypoints[i - 1].position).magnitude;
        }

        private void Update()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || _cum == null) return;
            if (_glide) { StepGlide(rig); return; }

            ConfinedDirector d = ConfinedDirector.Current;
            bool allowed = d != null && d.Running && !d.Busy && !d.Paused && d.CurrentSection == section
                && !CrouchController.ExternalControl && !Gliding && !rig.IsAttached && !rig.InputLocked && !ParkourVault.AnyBusy
                && rig.Controller != null && rig.Controller.enabled;
            Vector3 feet = rig.FeetPosition;
            if (!allowed || !Nearest(feet, out float s, out Vector3 onLine, out Vector3 tangent)
                || Flat(feet - onLine).magnitude > laneRadius || Mathf.Abs(feet.y - onLine.y) > 1.2f)
            {
                _intentTime = 0f;
                return;
            }

            int sign = IntentSign(rig, tangent);
            if (sign == 0) { _intentTime = 0f; return; }
            if (_intentTime <= 0f || sign != _dirSign) { _intentTime = Time.deltaTime; _startS = s; _dirSign = sign; return; }
            _intentTime += Time.deltaTime;
            if ((s - _startS) * _dirSign > stuckDistance) { _intentTime = Time.deltaTime; _startS = s; return; }   // moving fine
            if (_intentTime < stuckSeconds) return;

            // Stuck: glide along the passage.
            float end = _dirSign > 0 ? _cum[_cum.Length - 1] : 0f;
            if (Mathf.Abs(end - s) < 0.15f) { _intentTime = 0f; return; }
            _glide = true;
            Gliding = true;
            _glideS = s;
            _glideTo = Mathf.Clamp(s + _dirSign * glideDistance, 0f, _cum[_cum.Length - 1]);
            CrouchController.ExternalControl = true;
            rig.SetMovementEnabled(false, true);
            rig.SetCharacterControllerEnabled(false);
            rig.Pulse(0.2f, 0.08f);
        }

        private void StepGlide(PlayerRig rig)
        {
            float total = _cum[_cum.Length - 1];
            _glideS = Mathf.MoveTowards(_glideS, _glideTo, glideSpeed * Time.deltaTime);
            Vector3 p = PointAt(_glideS);
            p.y = FloorAt(rig, p);
            Vector3 feet = rig.FeetPosition;
            // ease onto the line instead of snapping sideways
            Vector3 next = Vector3.MoveTowards(feet, p, glideSpeed * 1.8f * Time.deltaTime);
            rig.RigRoot.position += next - feet;
            if (!Mathf.Approximately(_glideS, _glideTo) || (next - p).sqrMagnitude > 0.0025f) return;

            // Arrived: only hand the body back where the capsule fits; otherwise keep going.
            if (IsClear(rig, rig.FeetPosition) || _glideTo <= 0f || _glideTo >= total)
            {
                FinishGlide(rig);
                return;
            }
            _glideTo = Mathf.Clamp(_glideTo + _dirSign * 0.3f, 0f, total);
        }

        private void FinishGlide(PlayerRig rig)
        {
            _glide = false;
            Gliding = false;
            _intentTime = 0f;
            if (rig == null) return;
            Physics.SyncTransforms();
            rig.SetCharacterControllerEnabled(true);
            CrouchController.ExternalControl = false;
            rig.SetMovementEnabled(true, true);
        }

        private int IntentSign(PlayerRig rig, Vector3 tangent)
        {
            Vector3 want = Vector3.zero;
            Vector2 stick = move.ReadValue<Vector2>();
            if (stick.magnitude > 0.5f)
            {
                Vector3 f = Flat(rig.Head.forward).normalized, r = Flat(rig.Head.right).normalized;
                want = f * stick.y + r * stick.x;
            }
            else if (leftGrip.IsPressed() && rightGrip.IsPressed() && CrouchControllerZoneIsCrawl())
                want = Flat(rig.Head.forward);
            if (want.sqrMagnitude < 0.01f) return 0;
            float dot = Vector3.Dot(want.normalized, tangent);
            if (dot > 0.35f) return 1;
            if (dot < -0.35f) return -1;
            return 0;
        }

        private static CrouchController s_Crouch;
        private static bool CrouchControllerZoneIsCrawl()
        {
            if (s_Crouch == null) s_Crouch = FindAnyObjectByType<CrouchController>();
            CrouchController cc = s_Crouch;
            return cc != null && cc.CurrentZone != null && cc.CurrentZone.Kind == TightSpaceKind.Crawl;
        }

        private float FloorAt(PlayerRig rig, Vector3 p)
        {
            // floor under the line point (ignores the player's own colliders); falls back to the line height
            // starts only 0.5 m up, so a crawlspace ceiling is never mistaken for the floor
            if (rig.RaycastGround(p + Vector3.up * 0.5f, 1.4f, out RaycastHit hit) && Mathf.Abs(hit.point.y - p.y) < 0.6f) return hit.point.y;
            return p.y;
        }

        // ------------------------------------------------------------ line maths

        private bool Nearest(Vector3 point, out float s, out Vector3 onLine, out Vector3 tangent)
        {
            s = 0f; onLine = Vector3.zero; tangent = Vector3.forward;
            float best = float.MaxValue;
            for (int i = 1; i < waypoints.Length; i++)
            {
                if (waypoints[i] == null || waypoints[i - 1] == null) return false;
                Vector3 a = waypoints[i - 1].position, b = waypoints[i].position;
                Vector3 ab = Flat(b - a);
                float len = ab.magnitude;
                if (len < 0.001f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(Flat(point - a), ab) / (len * len));
                Vector3 q = Vector3.Lerp(a, b, t);
                // height counts too, so stacked stair flights (same x/z, different floors) are never confused
                float dy = (point.y - q.y) * 2f;
                float dd = Flat(point - q).sqrMagnitude + dy * dy;
                if (dd < best) { best = dd; s = _cum[i - 1] + t * len; onLine = q; tangent = ab / len; }
            }
            return best < float.MaxValue;
        }

        private Vector3 PointAt(float s)
        {
            for (int i = 1; i < waypoints.Length; i++)
            {
                if (s <= _cum[i] || i == waypoints.Length - 1)
                {
                    float seg = _cum[i] - _cum[i - 1];
                    float t = seg > 0f ? Mathf.Clamp01((s - _cum[i - 1]) / seg) : 1f;
                    return Vector3.Lerp(waypoints[i - 1].position, waypoints[i].position, t);
                }
            }
            return waypoints[waypoints.Length - 1].position;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // ------------------------------------------------------------ shared helpers (also used by ParkourVault)

        /// <summary>True when the player's body capsule, standing at these feet, touches no solid collider.</summary>
        public static bool IsClear(PlayerRig rig, Vector3 feet)
        {
            CharacterController cc = rig != null ? rig.Controller : null;
            float r = cc != null ? cc.radius : 0.2f;
            float h = cc != null ? Mathf.Max(cc.height, r * 2f + 0.05f) : 1.6f;
            float skin = cc != null ? cc.skinWidth : 0.02f;
            Vector3 bottom = feet + Vector3.up * (r + skin + 0.03f);
            Vector3 top = feet + Vector3.up * Mathf.Max(r + skin + 0.03f, h - r);
            int n = Physics.OverlapCapsuleNonAlloc(bottom, top, r * 0.95f, s_Overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = s_Overlap[i];
                if (c == null || c is CharacterController) continue;
                if (rig != null && rig.RigRoot != null && c.transform.IsChildOf(rig.RigRoot)) continue;
                return false;
            }
            return true;
        }

        /// <summary>The nearest clear standing spot to 'feet', searched forward along 'dir' first, then back.</summary>
        public static Vector3 FindClearFeet(PlayerRig rig, Vector3 feet, Vector3 dir, float maxDistance = 1.2f)
        {
            if (IsClear(rig, feet)) return feet;
            dir = Flat(dir);
            if (dir.sqrMagnitude < 0.0001f) return feet;
            dir.Normalize();
            for (float d = 0.1f; d <= maxDistance + 0.001f; d += 0.1f)
            {
                if (IsClear(rig, feet + dir * d)) return feet + dir * d;
                if (IsClear(rig, feet - dir * d * 0.5f)) return feet - dir * d * 0.5f;
            }
            return feet;
        }

        private void OnDrawGizmosSelected()
        {
            if (waypoints == null) return;
            Gizmos.color = new Color(0.2f, 0.8f, 1f);
            for (int i = 0; i < waypoints.Length; i++)
            {
                if (waypoints[i] == null) continue;
                Gizmos.DrawWireSphere(waypoints[i].position + Vector3.up * 0.05f, 0.08f);
                if (i > 0 && waypoints[i - 1] != null) Gizmos.DrawLine(waypoints[i - 1].position + Vector3.up * 0.05f, waypoints[i].position + Vector3.up * 0.05f);
            }
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, Transform[] points, float lane)
        {
            section = s; waypoints = points; laneRadius = lane;
        }
#endif
    }
}
