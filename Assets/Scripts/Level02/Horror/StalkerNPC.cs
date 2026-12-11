using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// The mysterious man: a tall, too-thin humanoid with a black skin and glowing eyes (animated avatar).
    /// Rules (all sections):
    ///  - he never touches, chases or blocks the player;
    ///  - he disappears the moment the player looks straight at him or comes close (torch flicker, a laugh);
    ///  - he laughs now and then while the player is standing in a dark part of the tunnel.
    /// Behaviours:
    ///  - Wander (Section 2 tunnels): appears at a random far tunnel point, walks slowly between points, vanishes
    ///    when seen / approached and comes back somewhere else a little later;
    ///  - Run (Section 3 generator room, Section 4 descent): bursts out laughing, runs along a path and vanishes;
    ///  - Watch (Section 4, when the player reads the wall): crouches in the dark crawlspace mouth, staring and
    ///    laughing, until he is looked at.
    /// </summary>
    public class StalkerNPC : MonoBehaviour, ISectionResettable
    {
        public enum Behaviour { Scripted = 0, Wander = 1 }

        [SerializeField] private SectionId section = SectionId.TunnelNetwork;
        [SerializeField] private Behaviour behaviour = Behaviour.Scripted;
        [SerializeField] private GameObject visual;
        [SerializeField] private Animator animator;
        [SerializeField] private Transform headBone;
        [SerializeField] private AudioSource stepsSource;

        [Header("Being seen")]
        [SerializeField] private float lookAngle = 14f;
        [SerializeField] private float lookSeconds = 0.35f;
        [SerializeField] private float nearDistance = 4.5f;
        [SerializeField] private float seenMaxDistance = 24f;

        [Header("Wander")]
        [SerializeField] private Transform[] waypoints;
        [SerializeField] private float walkSpeed = 0.9f;
        [SerializeField] private float linkMaxDistance = 13f;
        [SerializeField] private Vector2 respawnDelay = new Vector2(7f, 15f);
        [SerializeField] private Vector2 spawnDistance = new Vector2(9f, 24f);

        [Header("Laughing in the dark")]
        [SerializeField] private bool laughInDark = true;
        [Tooltip("Ambient light (light probe DC luminance) below which the player counts as 'in the dark'. 0 = automatic (70% of the tunnel average).")]
        [SerializeField] private float darkThreshold = 0f;
        [SerializeField] private Vector2 laughGap = new Vector2(22f, 45f);

        [Header("Run")]
        [SerializeField] private float runSpeed = 4.2f;

        public SectionId Section => section;
        public bool Visible => visual != null && visual.activeSelf;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int CrouchId = Animator.StringToHash("Crouch");
        private List<int>[] _graph;
        private Coroutine _act;
        private float _nextLaugh;
        private float _lookTimer;
        private float _speedTarget;
        private bool _vanishing;
        private bool _loggedDark;

        private void Awake()
        {
            if (visual != null) visual.SetActive(false);
            _nextLaugh = Time.time + Random.Range(laughGap.x, laughGap.y);
        }

        private void Start()
        {
            BuildGraph();
            if (behaviour == Behaviour.Wander) StartCoroutine(WanderLoop());
        }

        private bool SectionLive()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            return d != null && d.Running && !d.Paused && !d.InSafeRoom && d.CurrentSection == section;
        }

        // ------------------------------------------------------------------ public actions

        /// <summary>Appear at a point, laugh, run along the path and vanish at its end.</summary>
        public void RunPath(Vector3[] points, bool laughAtStart)
        {
            if (points == null || points.Length < 2) return;
            StopAct();
            _act = StartCoroutine(RunRoutine(points, laughAtStart));
        }

        /// <summary>Appear at a spot staring at the player (optionally crouched) and laugh until looked at.</summary>
        public void Watch(Transform spot, float maxSeconds, bool crouch)
        {
            if (spot == null) return;
            StopAct();
            _act = StartCoroutine(WatchRoutine(spot, maxSeconds, crouch));
        }

        public void Vanish(bool laugh)
        {
            if (!Visible || _vanishing) return;
            StartCoroutine(VanishRoutine(laugh));
        }

        // ------------------------------------------------------------------ behaviours

        private IEnumerator WanderLoop()
        {
            var wait = new WaitForSeconds(0.25f);
            while (true)
            {
                if (!SectionLive() || waypoints == null || waypoints.Length == 0) { if (Visible) HideNow(); yield return wait; continue; }
                if (!Visible && _act == null)
                {
                    yield return new WaitForSeconds(Random.Range(respawnDelay.x, respawnDelay.y));
                    if (!SectionLive()) continue;
                    int start = PickSpawn();
                    if (start >= 0) _act = StartCoroutine(WalkRoutine(start));
                }
                yield return wait;
            }
        }

        private int PickSpawn()
        {
            for (int tries = 0; tries < 12; tries++)
            {
                int i = Random.Range(0, waypoints.Length);
                if (waypoints[i] == null) continue;
                Vector3 p = waypoints[i].position + Vector3.up * 1.4f;
                float dist = ConfinedUtil.DistanceFromHead(p);
                if (dist < spawnDistance.x || dist > spawnDistance.y) continue;
                if (ConfinedUtil.AngleFromGaze(p) < 50f) continue;       // never pops in in plain sight
                return i;
            }
            return -1;
        }

        private IEnumerator WalkRoutine(int from)
        {
            int prev = -1, at = from;
            Show(waypoints[at].position, Random.Range(0f, 360f), false);
            float visibleFor = 0f, limit = Random.Range(18f, 30f);
            while (Visible && SectionLive())
            {
                int next = NextLink(at, prev);
                if (next < 0) { _speedTarget = 0f; yield return new WaitForSeconds(2f); break; }
                Vector3 a = waypoints[at].position, b = waypoints[next].position;
                Face(b - a);
                _speedTarget = 1f;
                float len = Vector3.Distance(a, b), t = 0f;
                while (t < 1f && Visible)
                {
                    t += Time.deltaTime * walkSpeed / Mathf.Max(0.1f, len);
                    transform.position = Vector3.Lerp(a, b, t);
                    visibleFor += Time.deltaTime;
                    if (CheckSeen()) yield break;
                    if (visibleFor > limit && ConfinedUtil.AngleFromGaze(Chest()) > 70f) { HideNow(); _act = null; yield break; }
                    yield return null;
                }
                // pause, turn the head toward the player
                _speedTarget = 0f;
                float pause = Random.Range(0.8f, 2.5f);
                while (pause > 0f && Visible) { pause -= Time.deltaTime; if (CheckSeen()) yield break; yield return null; }
                prev = at; at = next;
            }
            if (Visible) HideNow();
            _act = null;
        }

        private IEnumerator RunRoutine(Vector3[] pts, bool laughAtStart)
        {
            Show(pts[0], Yaw(pts[1] - pts[0]), false);
            HorrorFX fx = HorrorFX.Instance;
            if (laughAtStart && fx != null) fx.Laugh(Chest(), 1f);
            Flashlight.Instance?.Flicker(0.3f);
            yield return new WaitForSeconds(0.35f);
            _speedTarget = 2f;
            if (stepsSource != null && fx != null && fx.Bank != null) { stepsSource.clip = fx.Bank.runSteps; stepsSource.loop = true; stepsSource.Play(); }
            for (int i = 1; i < pts.Length && Visible; i++)
            {
                Vector3 a = pts[i - 1], b = pts[i];
                Face(b - a);
                float len = Vector3.Distance(a, b), t = 0f;
                while (t < 1f && Visible)
                {
                    t += Time.deltaTime * runSpeed / Mathf.Max(0.1f, len);
                    transform.position = Vector3.Lerp(a, b, t);
                    if (ConfinedUtil.DistanceFromHead(Chest()) < nearDistance * 0.7f) { Vanish(true); yield break; }
                    yield return null;
                }
            }
            if (stepsSource != null) stepsSource.Stop();
            if (Visible) Vanish(Random.value > 0.5f);
            _act = null;
        }

        private IEnumerator WatchRoutine(Transform spot, float maxSeconds, bool crouch)
        {
            Show(spot.position, spot.eulerAngles.y, crouch);
            HorrorFX fx = HorrorFX.Instance;
            Flashlight.Instance?.Flicker(0.4f);
            yield return new WaitForSeconds(0.6f);
            if (fx != null) fx.Laugh(Chest(), 1f);
            float t = 0f, nextLaugh = 4f;
            _lookTimer = 0f;
            while (Visible && t < maxSeconds)
            {
                t += Time.deltaTime;
                FacePlayer(2f);
                if (t > nextLaugh && fx != null) { fx.Laugh(Chest(), 0.8f); nextLaugh = t + Random.Range(4f, 6f); }
                // stays until he has been looked at for a moment (so the player really sees him)
                if (ConfinedUtil.AngleFromGaze(Chest()) < 20f) { _lookTimer += Time.deltaTime; if (_lookTimer > 1.4f) break; }
                if (ConfinedUtil.DistanceFromHead(Chest()) < nearDistance * 0.6f) break;
                yield return null;
            }
            if (Visible) Vanish(true);
            _act = null;
        }

        private IEnumerator VanishRoutine(bool laugh)
        {
            _vanishing = true;
            HorrorFX fx = HorrorFX.Instance;
            if (laugh && fx != null) fx.Laugh(Chest(), 0.9f);
            Flashlight.Instance?.Flicker(0.35f);
            yield return new WaitForSeconds(0.12f);
            HideNow();
            _vanishing = false;
        }

        // ------------------------------------------------------------------ frame

        private void Update()
        {
            if (animator != null && animator.isActiveAndEnabled)
            {
                float cur = animator.GetFloat(SpeedId);
                animator.SetFloat(SpeedId, Mathf.MoveTowards(cur, _speedTarget, Time.deltaTime * 4f));
            }
            if (laughInDark && section == CurrentSectionOrNone() && SectionLive() && Time.time > _nextLaugh) DarkLaugh();
        }

        private static SectionId CurrentSectionOrNone()
        {
            return ConfinedDirector.Current != null ? ConfinedDirector.Current.CurrentSection : (SectionId)(-1);
        }

        private void DarkLaugh()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            float lum = AmbientAt(rig.Head.position);
            if (!_loggedDark) { _loggedDark = true; Debug.Log("[Level02] StalkerNPC " + name + " ambient at player " + lum.ToString("F3") + " (dark below " + darkThreshold + ")"); }
            if (lum > darkThreshold) { _nextLaugh = Time.time + 2f; return; }
            _nextLaugh = Time.time + Random.Range(laughGap.x, laughGap.y);
            HorrorFX fx = HorrorFX.Instance;
            if (fx == null) return;
            if (Visible) fx.Laugh(Chest(), 1f);
            else fx.LaughBehindPlayer(Random.Range(6f, 11f));
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null) a.Stress = Mathf.Max(a.Stress, 0.6f);
        }

        /// <summary>Brightness of the baked light around a point (light probes), roughly 0 (black) .. 1.</summary>
        public static float AmbientAt(Vector3 p)
        {
            if (LightmapSettings.lightProbes == null || LightmapSettings.lightProbes.count == 0) return 0f;
            LightProbes.GetInterpolatedProbe(p, null, out SphericalHarmonicsL2 sh);
            return sh[0, 0] * 0.2126f + sh[1, 0] * 0.7152f + sh[2, 0] * 0.0722f;
        }

        private void LateUpdate()
        {
            if (!Visible || headBone == null) return;
            // stares at the player, head always tilted, with sudden twitches: wrong, not human
            float yawDelta = 0f;
            PlayerRig rig = PlayerRig.Instance;
            if (rig != null && rig.Head != null)
            {
                Vector3 to = rig.Head.position - headBone.position; to.y = 0f;
                Vector3 fwd = transform.forward; fwd.y = 0f;
                if (to.sqrMagnitude > 0.01f) yawDelta = Mathf.Clamp(Vector3.SignedAngle(fwd, to, Vector3.up), -65f, 65f);
            }
            float twitch = Mathf.PerlinNoise(Time.time * 3f, 1.7f);
            float tilt = 16f + (twitch > 0.72f ? (twitch - 0.72f) * 220f * (Mathf.Sin(Time.time * 40f) > 0f ? 1f : -1f) : 0f);
            headBone.rotation = Quaternion.AngleAxis(tilt, transform.forward) * Quaternion.AngleAxis(yawDelta, Vector3.up) * headBone.rotation;
        }

        // ------------------------------------------------------------------ helpers

        private bool CheckSeen()
        {
            Vector3 c = Chest();
            float dist = ConfinedUtil.DistanceFromHead(c);
            if (dist < nearDistance) { Vanish(true); _act = null; return true; }
            if (dist < seenMaxDistance && ConfinedUtil.AngleFromGaze(c) < lookAngle) _lookTimer += Time.deltaTime;
            else _lookTimer = Mathf.Max(0f, _lookTimer - Time.deltaTime);
            if (_lookTimer >= lookSeconds) { _lookTimer = 0f; Vanish(Random.value > 0.35f); _act = null; return true; }
            return false;
        }

        private void Show(Vector3 pos, float yaw, bool crouch)
        {
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            _speedTarget = 0f;
            _lookTimer = 0f;
            if (visual != null) visual.SetActive(true);
            if (animator != null) { animator.SetFloat(SpeedId, 0f); animator.SetBool(CrouchId, crouch); }
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.figureHum, Chest(), 0.5f, 3f);
        }

        private void HideNow()
        {
            if (stepsSource != null) stepsSource.Stop();
            if (visual != null) visual.SetActive(false);
            _speedTarget = 0f;
        }

        private void StopAct()
        {
            if (_act != null) StopCoroutine(_act);
            _act = null;
        }

        private Vector3 Chest() { return transform.position + Vector3.up * 1.35f; }

        private void Face(Vector3 dir) { dir.y = 0f; if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(dir); }

        private void FacePlayer(float speed)
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            Vector3 d = rig.Head.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * speed);
        }

        private static float Yaw(Vector3 d) { d.y = 0f; return d.sqrMagnitude > 0.001f ? Quaternion.LookRotation(d).eulerAngles.y : 0f; }

        private void BuildGraph()
        {
            if (waypoints == null || waypoints.Length == 0) { if (darkThreshold <= 0f) darkThreshold = 0.05f; return; }
            _graph = new List<int>[waypoints.Length];
            int links = 0;
            for (int i = 0; i < waypoints.Length; i++)
            {
                _graph[i] = new List<int>();
                if (waypoints[i] == null) continue;
                for (int j = 0; j < waypoints.Length; j++)
                {
                    if (i == j || waypoints[j] == null) continue;
                    Vector3 a = waypoints[i].position + Vector3.up, b = waypoints[j].position + Vector3.up;
                    if (Vector3.Distance(a, b) > linkMaxDistance) continue;
                    if (Physics.Linecast(a, b, out RaycastHit _, ~0, QueryTriggerInteraction.Ignore)) continue;
                    _graph[i].Add(j);
                    links++;
                }
            }
            if (darkThreshold <= 0f && waypoints.Length > 0)
            {
                float sum = 0f; int n = 0;
                for (int i = 0; i < waypoints.Length; i++) if (waypoints[i] != null) { sum += AmbientAt(waypoints[i].position + Vector3.up * 1.6f); n++; }
                darkThreshold = n > 0 ? Mathf.Max(0.0005f, sum / n * 0.7f) : 0.05f;
            }
            if (behaviour == Behaviour.Wander) Debug.Log("[Level02] StalkerNPC " + name + ": " + waypoints.Length + " wander points, " + links + " clear links");
        }

        private int NextLink(int at, int prev)
        {
            if (_graph == null || at < 0 || at >= _graph.Length || _graph[at].Count == 0) return -1;
            List<int> l = _graph[at];
            if (l.Count == 1) return l[0];
            for (int k = 0; k < 6; k++) { int n = l[Random.Range(0, l.Count)]; if (n != prev) return n; }
            return l[0];
        }

        // ------------------------------------------------------------------ reset

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAct();
            _vanishing = false;
            HideNow();
            if (behaviour == Behaviour.Wander) { StopAllCoroutines(); StartCoroutine(WanderLoop()); }
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, Behaviour b, GameObject vis, Animator anim, Transform head, AudioSource steps, Transform[] points)
        {
            section = s; behaviour = b; visual = vis; animator = anim; headBone = head; stepsSource = steps; waypoints = points;
        }
#endif
    }
}
