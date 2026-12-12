using System;
using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Shared non-lethal fall & safety harness system across all Level 2 tasks.
    /// Never restarts the whole level or kills the player: catches mid-fall with a rope tether,
    /// fades out cleanly, rebuilds/resets current task hazards via callback, increments fall counter,
    /// and places the player safely back at the active checkpoint or respawn marker.
    /// </summary>
    public class SafetyHarnessSystem : MonoBehaviour
    {
        public static SafetyHarnessSystem Instance { get; private set; }

        [Header("Harness Behaviour")]
        [SerializeField] private HeightExposureConfig config;
        [SerializeField] private float fadeOutSeconds = 0.35f;
        [SerializeField] private float holdCaughtSeconds = 0.45f;
        [SerializeField] private float fadeInSeconds = 0.45f;
        [SerializeField] private Color ropeColor = new Color(0.95f, 0.65f, 0.15f, 1f);
        [Tooltip("Fall cinematic (camera drops with the player, Doppler scream) used by TriggerFallDeath, e.g. letting go of the zipline.")]
        [SerializeField] private FallCinematic fallCinematic;

        [Header("Between-task guard")]
        [Tooltip("Also catch falls while no task is running (fear ratings, results, walking between tasks). " +
                 "The player is put back where they last stood safely, a few seconds before the fall.")]
        [SerializeField] private bool guardBetweenTasks = true;
        [Tooltip("A drop this far below the last solid ground counts as a fall.")]
        [SerializeField] private float guardDropMeters = 5f;

        private Vector3 _respawnPosition = new Vector3(0f, 400f, 0f);
        private float _respawnYaw;
        private float _fallThresholdY = 396.5f;
        private Action _onBeforeRespawn;
        private bool _lethalFall;
        private FadeOverlay _fade;
        private LineRenderer _ropeLine;
        private Material _ropeMat;
        private bool _monitoring;
        private bool _isRecovering;
        private bool _wasAttachedBeforeFall;

        public int TaskFallCount { get; private set; }
        public int TotalFallCount { get; private set; }
        public bool IsRecovering => _isRecovering;
        public bool IsMonitoring => _monitoring;

        public event Action<int> FallCaught;
        /// <summary>Raised (with the reason) when a lethal checkpoint fall drops the player to the ground.</summary>
        public event Action<string> FellToDeath;

        public static SafetyHarnessSystem EnsureInScene(HeightExposureConfig cfg = null)
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<SafetyHarnessSystem>();
            if (existing != null)
            {
                if (cfg != null && existing.config == null) existing.config = cfg;
                return existing;
            }
            GameObject go = new GameObject("SafetyHarnessSystem");
            var sys = go.AddComponent<SafetyHarnessSystem>();
            sys.config = cfg;
            return sys;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DisableLegacyFallDeath();
            EnsureRopeRenderer();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_ropeMat != null) Destroy(_ropeMat);
        }

        public void SetConfig(HeightExposureConfig cfg)
        {
            config = cfg;
        }

#if UNITY_EDITOR
        public void EditorSetFallCinematic(FallCinematic cinematic) { fallCinematic = cinematic; }
#endif

        private void DisableLegacyFallDeath()
        {
            FallDeath legacy = FindAnyObjectByType<FallDeath>();
            if (legacy != null)
            {
                // Disable Level 1's scene-reload death handler so Level 2's non-lethal harness owns all falls.
                legacy.enabled = false;
            }
        }

        private void EnsureRopeRenderer()
        {
            if (_ropeLine != null) return;
            GameObject go = new GameObject("HarnessRopeVisual");
            go.transform.SetParent(transform, false);
            _ropeLine = go.AddComponent<LineRenderer>();
            _ropeLine.positionCount = 2;
            _ropeLine.startWidth = 0.035f;
            _ropeLine.endWidth = 0.025f;
            _ropeLine.useWorldSpace = true;
            _ropeLine.enabled = false;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _ropeMat = new Material(shader);
                MaterialUtil.SetColor(_ropeMat, ropeColor);
                _ropeLine.sharedMaterial = _ropeMat;
            }
        }

        private FadeOverlay EnsureFade()
        {
            if (_fade == null) _fade = FindAnyObjectByType<FadeOverlay>();
            if (_fade == null && PlayerRig.Instance != null && PlayerRig.Instance.Head != null)
            {
                GameObject fadeGo = new GameObject("Level2_FadeOverlay");
                fadeGo.transform.SetParent(PlayerRig.Instance.Head, false);
                _fade = fadeGo.AddComponent<FadeOverlay>();
            }
            return _fade;
        }

        public void ResetTaskFalls()
        {
            TaskFallCount = 0;
        }

        /// <param name="lethal">
        /// false (default): rope catch a few metres down, then back to the checkpoint.
        /// true: no rope. Falling below fallCatchY plays the fall cinematic all the way down to the ground
        /// (the player "dies"), then beforeRespawn runs while the screen is black (restart the task there)
        /// and the player is put back at respawnPos. Used by the Task 2 wooden bridge.
        /// </param>
        public void ConfigureCheckpoint(Vector3 respawnPos, float yawDegrees, float fallCatchY, Action beforeRespawn = null, bool lethal = false)
        {
            _respawnPosition = respawnPos;
            _respawnYaw = yawDegrees;
            _fallThresholdY = fallCatchY;
            _onBeforeRespawn = beforeRespawn;
            _lethalFall = lethal;
        }

        public void SetMonitoring(bool active)
        {
            _monitoring = active;
        }

        private void Update()
        {
            if (_isRecovering) return;
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.RigRoot == null) return;

            if (_monitoring)
            {
                _guardHasGround = false;
                if (rig.FeetPosition.y < _fallThresholdY)
                {
                    if (_lethalFall) TriggerFallDeath("Fell off the bridge to the ground", true);
                    else TriggerCatch("Fell below safety altitude");
                }
                return;
            }
            if (guardBetweenTasks) GuardTick(rig);
        }

        // ------------------------------------------------------------------ between-task guard

        private const int GuardSlots = 8;            // one safe spot every 0.5 s -> about 4 s of history
        private readonly Vector3[] _guardSpots = new Vector3[GuardSlots];
        private readonly float[] _guardYaws = new float[GuardSlots];
        private int _guardCount;
        private int _guardHead;
        private float _guardSampleTimer;
        private bool _guardHasGround;
        private float _guardGroundY;
        private Vector3 _guardLastFeet;

        private void GuardTick(PlayerRig rig)
        {
            Vector3 feet = rig.FeetPosition;
            bool jumped = (feet - _guardLastFeet).sqrMagnitude > 9f;   // teleport, lift, scene start
            _guardLastFeet = feet;
            if (rig.IsAttached || jumped)
            {
                _guardHasGround = false;
                _guardCount = 0;
                return;
            }

            if (rig.RaycastGround(feet + Vector3.up * 0.4f, 0.75f, out RaycastHit hit))
            {
                _guardHasGround = true;
                _guardGroundY = hit.point.y;
                _guardSampleTimer -= Time.deltaTime;
                if (_guardSampleTimer <= 0f)
                {
                    _guardSampleTimer = 0.5f;
                    _guardSpots[_guardHead] = hit.point;
                    _guardYaws[_guardHead] = rig.HeadYaw;
                    _guardHead = (_guardHead + 1) % GuardSlots;
                    _guardCount = Mathf.Min(_guardCount + 1, GuardSlots);
                }
                return;
            }

            if (_guardHasGround && _guardCount > 0 && feet.y < _guardGroundY - guardDropMeters)
            {
                // Oldest remembered spot = a few seconds before the player stepped off.
                int oldest = (_guardHead - _guardCount + GuardSlots) % GuardSlots;
                _respawnPosition = _guardSpots[oldest];
                _respawnYaw = _guardYaws[oldest];
                _onBeforeRespawn = null;
                _lethalFall = false;
                _guardHasGround = false;
                _guardCount = 0;
                TriggerCatch("Fell between tasks");
            }
        }

        public void TriggerCatch(string reason = "Safety harness catch")
        {
            if (_isRecovering) return;
            StartCoroutine(CatchRoutine(reason));
        }

        /// <summary>
        /// A real fall with no rope catch (letting go of the zipline over open air): the fall cinematic plays,
        /// then the player is put back at the active checkpoint like a harness catch.
        /// </summary>
        public void TriggerFallDeath(string reason = "Fell") => TriggerFallDeath(reason, false);

        /// <param name="toGround">true: the cinematic drops the player all the way to the ground below.</param>
        public void TriggerFallDeath(string reason, bool toGround)
        {
            if (_isRecovering) return;
            StartCoroutine(FallDeathRoutine(reason, toGround));
        }

        private IEnumerator FallDeathRoutine(string reason, bool toGround)
        {
            _isRecovering = true;
            TaskFallCount++;
            TotalFallCount++;
            Debug.Log($"[SafetyHarness] FALL: {reason} (Task falls: {TaskFallCount}, Total: {TotalFallCount})");

            PlayerRig rig = PlayerRig.Instance;
            FadeOverlay fade = EnsureFade();
            if (rig != null)
            {
                rig.SuppressHeightCalibration = false;
                rig.SetLocomotionEnabled(false);
                if (fallCinematic != null) yield return fallCinematic.Play(rig, fade, toGround);
                else
                {
                    if (rig.IsAttached) rig.Detach();
                    rig.SetCharacterControllerEnabled(false);
                    if (fade != null) yield return fade.StartFade(1f, fadeOutSeconds);
                }
            }

            yield return new WaitForSeconds(0.35f);
            _onBeforeRespawn?.Invoke();

            if (rig != null)
            {
                rig.PlaceFeetAt(_respawnPosition, _respawnYaw);
                rig.SetCharacterControllerEnabled(true);
                rig.SetLocomotionEnabled(true);
            }

            FallCaught?.Invoke(TaskFallCount);
            if (toGround) FellToDeath?.Invoke(reason);
            if (fade != null) yield return fade.StartFade(0f, 0.8f);
            _isRecovering = false;
        }

        private IEnumerator CatchRoutine(string reason)
        {
            _isRecovering = true;
            TaskFallCount++;
            TotalFallCount++;

            PlayerRig rig = PlayerRig.Instance;
            if (rig != null)
            {
                _wasAttachedBeforeFall = rig.IsAttached;
                if (rig.IsAttached) rig.Detach();
                rig.SuppressHeightCalibration = false;
                rig.SetLocomotionEnabled(false);
                rig.SetCharacterControllerEnabled(false);
                rig.Pulse(0.65f, 0.25f);

                if (_ropeLine != null)
                {
                    Vector3 waist = rig.BodyPosition;
                    _ropeLine.SetPosition(0, waist);
                    _ropeLine.SetPosition(1, waist + Vector3.up * 18f);
                    _ropeLine.enabled = true;
                }
            }

            TherapyAudioController.Instance?.PlayHarnessCatch();
            Debug.Log($"[SafetyHarness] {reason} (Task falls: {TaskFallCount}, Total: {TotalFallCount})");

            // Brief rope catch arrest
            Vector3 freezePos = rig != null && rig.RigRoot != null ? rig.RigRoot.position : Vector3.zero;
            float arrestTimer = 0f;
            while (arrestTimer < holdCaughtSeconds)
            {
                if (rig != null && rig.RigRoot != null)
                {
                    rig.RigRoot.position = freezePos;
                    if (_ropeLine != null)
                        _ropeLine.SetPosition(0, rig.BodyPosition);
                }
                arrestTimer += Time.deltaTime;
                yield return null;
            }

            FadeOverlay fade = EnsureFade();
            if (fade != null)
                yield return fade.StartFade(1f, fadeOutSeconds);

            if (_ropeLine != null) _ropeLine.enabled = false;

            // Rebuild bridge / reset task state while faded out
            _onBeforeRespawn?.Invoke();

            if (rig != null)
            {
                rig.PlaceFeetAt(_respawnPosition, _respawnYaw);
                rig.SetCharacterControllerEnabled(true);
                rig.SetLocomotionEnabled(true);
            }

            FallCaught?.Invoke(TaskFallCount);

            if (fade != null)
                yield return fade.StartFade(0f, fadeInSeconds);

            _isRecovering = false;
        }
    }
}
