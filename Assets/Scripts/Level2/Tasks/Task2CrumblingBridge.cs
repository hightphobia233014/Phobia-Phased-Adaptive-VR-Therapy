using System;
using System.Collections.Generic;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Task 2: Crumbling Bridge across T2_Slat_001 .. T2_Slat_199 (65m, 400m high).
    /// Supports Easy (4s, 0 gaps), Medium (2.5s, a few gaps), Hard (1.5s, more gaps).
    /// Slats shake ~1s with cracking wood SFX, turn on Rigidbody gravity, fall, and deactivate.
    /// Falling off the bridge (a slat drops away under you, or you step off the side) is lethal: no rope catch,
    /// the player falls all the way down to the street (FallCinematic), "dies", and Task 2 restarts from
    /// T2_Respawn with every slat and coin rebuilt and the timer back at zero.
    /// Reaching T2_Finish completes the task and lets the player walk seamlessly onto Task 3.
    /// </summary>
    public class Task2CrumblingBridge : MonoBehaviour
    {
        [Header("Config & Markers")]
        [SerializeField] private HeightExposureConfig config;
        [SerializeField] private Transform t2Start;
        [SerializeField] private Transform t2BridgeEntry;
        [SerializeField] private Transform t2Respawn;
        [SerializeField] private Transform t2Finish;

        [Header("Falling off the bridge")]
        [Tooltip("On: a fall drops the player all the way to the street and restarts Task 2 from the start. Off: old rope catch.")]
        [SerializeField] private bool fallToGroundAndRestart = true;
        [Tooltip("Metres below the lowest slat (the bridge sags ~1 m in the middle) at which a fall becomes lethal.")]
        [SerializeField] private float lethalDropBelowBridge = 1.6f;
        [Tooltip("Not standing on a slat and this far below the last slat stood on = fell. Starts the death fall at once, " +
                 "even if the player lands on the support cables or hangers under the deck.")]
        [SerializeField] private float lethalDropBelowLastSlat = 0.6f;
        [Tooltip("Seconds the player may be off the slats (on cables, ropes or hangers) in the middle of the bridge before it counts as a fall.")]
        [SerializeField] private float offWalkwayGraceSeconds = 0.6f;
        [SerializeField] private string fellHeadline = "You fell!";
        [SerializeField] private string fellDetail = "Bridge restarted from the start";

        private readonly List<CrumblingSlat> _slats = new List<CrumblingSlat>(200);
        private readonly HashSet<int> _gapIndices = new HashSet<int>();
        private readonly List<GameObject> _coins = new List<GameObject>(8);
        private readonly List<Vector3> _coinBasePositions = new List<Vector3>(8);

        private BridgeDifficulty _difficulty = BridgeDifficulty.Easy;
        private bool _taskRunning;
        private bool _paused;
        private bool _bridgeArmed;
        private bool _finished;
        private bool _teleportDisabledByTask;
        private float _elapsedSeconds;
        private float _ropeCreakTimer;
        private int _furthestSlatIndex;
        private MarkerVisual _guideRing;
        private float _lastSlatTopY = float.NaN;
        private float _offWalkwayTimer;

        public bool IsRunning => _taskRunning;
        public bool IsFinished => _finished;
        public BridgeDifficulty CurrentDifficulty => _difficulty;
        public float ElapsedSeconds => _elapsedSeconds;
        public int CoinsCollected { get; private set; }
        public float NormalizedProgress => _finished
            ? 1f
            : (_slats.Count > 1 ? Mathf.Clamp01((float)_furthestSlatIndex / (_slats.Count - 1)) : 0f);

        public event Action<Task2CrumblingBridge> BridgeCompleted;

        public void SetConfig(HeightExposureConfig cfg) => config = cfg;

        private void Awake()
        {
            ResolveSceneObjects();
            CollectSlats();
        }

        private static Transform FindNode(string name)
        {
            GameObject go = GameObject.Find(name);
            return go != null ? go.transform : null;
        }

        public void ResolveSceneObjects()
        {
            if (t2Start == null) t2Start = FindNode("T2_Start");
            if (t2BridgeEntry == null) t2BridgeEntry = FindNode("T2_BridgeEntry") ?? FindNode("T2_StartMark");
            if (t2Respawn == null) t2Respawn = FindNode("T2_Respawn") ?? t2Start ?? FindNode("T2_StartMark");
            if (t2Finish == null) t2Finish = FindNode("T2_Finish") ?? FindNode("T2_EndMark") ?? FindNode("T2_LandingDeck");
        }

        public void CollectSlats()
        {
            _slats.Clear();
            for (int i = 1; i <= 199; i++)
            {
                string slatName = $"T2_Slat_{i:000}";
                GameObject go = GameObject.Find(slatName);
                if (go == null) continue;
                CrumblingSlat slat = go.GetComponent<CrumblingSlat>();
                if (slat == null) slat = go.AddComponent<CrumblingSlat>();
                slat.InitializeSlat(i);
                _slats.Add(slat);
            }
        }

        public void BeginTask(BridgeDifficulty difficulty)
        {
            ResolveSceneObjects();
            if (_slats.Count == 0) CollectSlats();

            _difficulty = difficulty;
            _taskRunning = true;
            _paused = false;
            _bridgeArmed = false;
            _finished = false;
            _elapsedSeconds = 0f;
            _ropeCreakTimer = 2.0f;
            _furthestSlatIndex = 0;

            RebuildGapPattern();
            ResetAllSlats();
            SpawnBridgeCoins();
            PlacePlayerAtRespawn();
            ConfigureHarness();
            UpdateGuideRing();
            SafetyHarnessSystem.Instance?.SetMonitoring(true);
            SetTeleportBlocked(false);
        }

        public void PauseTask(bool pause)
        {
            _paused = pause;
            if (pause)
            {
                SafetyHarnessSystem.Instance?.SetMonitoring(false);
                SetTeleportBlocked(false);
            }
            else if (_taskRunning)
            {
                SafetyHarnessSystem.Instance?.SetMonitoring(true);
            }
        }

        public void StopTask()
        {
            _taskRunning = false;
            _paused = false;
            _bridgeArmed = false;
            SetTeleportBlocked(false);
            if (_guideRing != null) _guideRing.Hide();
            SafetyHarnessSystem.Instance?.SetMonitoring(false);
            TherapyAudioController.Instance?.SetExposureLevel(0f);
            TherapyAudioController.Instance?.SetVignetteTarget(0f);
        }

        public int CalculateStars(int fallCount)
        {
            if (fallCount == 0 && _difficulty == BridgeDifficulty.Hard) return 3;
            if (fallCount == 0) return 2;
            return 1;
        }

        public string GetBadgeEarned(int fallCount)
        {
            if (_finished && _difficulty == BridgeDifficulty.Hard) return "No Turning Back";
            return string.Empty;
        }

        private void RebuildGapPattern()
        {
            _gapIndices.Clear();
            int gapCount = 0;
            if (_difficulty == BridgeDifficulty.Medium)
                gapCount = config != null ? config.mediumMissingGaps : 5;
            else if (_difficulty == BridgeDifficulty.Hard)
                gapCount = config != null ? config.hardMissingGaps : 12;

            if (gapCount <= 0 || _slats.Count < 20) return;

            // Deterministic, even single-slat gaps (never two adjacent slats missing so step-over is always safe).
            int usableStart = 10;
            int usableEnd = _slats.Count - 10;
            float stride = (float)(usableEnd - usableStart) / gapCount;
            for (int g = 0; g < gapCount; g++)
            {
                int candidate = Mathf.RoundToInt(usableStart + stride * (g + 0.45f));
                candidate = Mathf.Clamp(candidate, 8, _slats.Count - 8);
                if (!_gapIndices.Contains(candidate - 1) && !_gapIndices.Contains(candidate + 1))
                    _gapIndices.Add(candidate);
            }
        }

        public void ResetAllSlats()
        {
            float delay = config != null ? config.GetSlatDelay(_difficulty) : 4.0f;
            float shake = config != null ? config.slatShakeDuration : 1.0f;
            float amp = config != null ? config.slatShakeAmplitude : 0.028f;
            float destroyDelay = config != null ? config.slatDeactivateAfterFall : 4.5f;

            for (int i = 0; i < _slats.Count; i++)
            {
                if (_slats[i] == null) continue;
                bool isGap = _gapIndices.Contains(_slats[i].SlatIndex);
                _slats[i].ConfigureDifficulty(delay, shake, amp, destroyDelay, isGap);
                _slats[i].SetArmingEnabled(_bridgeArmed);
            }
        }

        private void SpawnBridgeCoins()
        {
            for (int i = 0; i < _coins.Count; i++)
                if (_coins[i] != null) Destroy(_coins[i]);
            _coins.Clear();
            _coinBasePositions.Clear();
            CoinsCollected = 0;

            int count = config != null ? config.bridgeCoinCount : 5;
            if (count <= 0 || _slats.Count < 10) return;

            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material coinMat = s != null ? new Material(s) : null;
            if (coinMat != null) MaterialUtil.SetColor(coinMat, new Color(1f, 0.84f, 0.15f, 1f));

            for (int c = 0; c < count; c++)
            {
                int idx = Mathf.RoundToInt(((c + 1f) / (count + 1f)) * (_slats.Count - 1));
                CrumblingSlat target = _slats[idx];
                while (target.IsPreGap && idx + 1 < _slats.Count) target = _slats[++idx];

                Vector3 coinPos = target.RestWorldCenter + Vector3.up * 0.55f;
                GameObject coinGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coinGo.name = $"T2_Coin_{c + 1}";
                coinGo.transform.position = coinPos;
                coinGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                coinGo.transform.localScale = new Vector3(0.3f, 0.03f, 0.3f);
                Destroy(coinGo.GetComponent<Collider>());
                Renderer r = coinGo.GetComponent<Renderer>();
                if (r != null && coinMat != null) r.sharedMaterial = coinMat;
                _coins.Add(coinGo);
                _coinBasePositions.Add(coinPos);
            }
        }

        public Vector3 GetRespawnPosition()
        {
            if (t2Respawn != null) return t2Respawn.position;
            if (t2Start != null) return t2Start.position;
            if (_slats.Count > 0) return _slats[0].RestWorldCenter - Vector3.forward * 2.5f;
            return new Vector3(17f, 400.05f, 16.5f);
        }

        private float GetRespawnYaw()
        {
            if (_slats.Count >= 2)
            {
                Vector3 fwd = _slats[_slats.Count - 1].RestWorldCenter - _slats[0].RestWorldCenter;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.01f)
                    return Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            }
            return t2Respawn != null ? t2Respawn.eulerAngles.y : 0f;
        }

        public void PlacePlayerAtRespawn()
        {
            _bridgeArmed = false;
            ResetFallWatch();
            for (int i = 0; i < _slats.Count; i++)
                _slats[i]?.SetArmingEnabled(false);

            PlayerRig.Instance?.TeleportFeetTo(GetRespawnPosition(), GetRespawnYaw());
        }

        private void ConfigureHarness()
        {
            Vector3 rp = GetRespawnPosition();
            if (fallToGroundAndRestart)
            {
                float lowest = rp.y;
                for (int i = 0; i < _slats.Count; i++)
                    if (_slats[i] != null) lowest = Mathf.Min(lowest, _slats[i].RestWorldCenter.y);
                SafetyHarnessSystem.Instance?.ConfigureCheckpoint(rp, GetRespawnYaw(), lowest - lethalDropBelowBridge, RestartAfterLethalFall, true);
                return;
            }

            float catchY = rp.y - (config != null ? config.fallCatchDropDistance : 3.2f);
            SafetyHarnessSystem.Instance?.ConfigureCheckpoint(rp, GetRespawnYaw(), catchY, () =>
            {
                _bridgeArmed = false;
                _furthestSlatIndex = 0;
                ResetAllSlats();
                UpdateGuideRing();
            });
        }

        /// <summary>
        /// Runs while the screen is black after the fall to the street: the whole task starts over
        /// (same difficulty), and the player is then put back at T2_Respawn by the harness.
        /// </summary>
        private void RestartAfterLethalFall()
        {
            if (!_taskRunning || _finished) return;
            _bridgeArmed = false;
            ResetFallWatch();
            _furthestSlatIndex = 0;
            _elapsedSeconds = 0f;
            _ropeCreakTimer = 2.0f;
            RebuildGapPattern();
            ResetAllSlats();
            SpawnBridgeCoins();
            SetTeleportBlocked(false);
            UpdateGuideRing();
            TherapyAudioController.Instance?.SetExposureLevel(0.25f);
            TherapyAudioController.Instance?.SetVignetteTarget(0f);
            TaskHudPanel.Instance?.ShowReward(fellHeadline, fellDetail);
        }

        private void UpdateGuideRing()
        {
            if (!_taskRunning || _finished)
            {
                if (_guideRing != null) _guideRing.Hide();
                return;
            }

            if (_guideRing == null)
            {
                GameObject ringGo = new GameObject("T2_GuideRing");
                ringGo.transform.SetParent(transform, false);
                _guideRing = ringGo.AddComponent<MarkerVisual>();
                _guideRing.Configure(MarkerVisual.MarkerStyle.FloorRing, new Color(0.18f, 0.85f, 0.96f, 0.65f), 1.6f);
            }

            if (!_bridgeArmed)
            {
                Vector3 entry = t2BridgeEntry != null ? t2BridgeEntry.position : (_slats.Count > 0 ? _slats[0].RestWorldCenter : GetRespawnPosition());
                _guideRing.transform.position = new Vector3(entry.x, 400.05f, entry.z);
                _guideRing.SetColor(new Color(0.18f, 0.85f, 0.96f, 0.65f));
            }
            else
            {
                Vector3 fin = GetFinishPosition();
                _guideRing.transform.position = new Vector3(fin.x, 400.05f, fin.z);
                _guideRing.SetColor(new Color(0.14f, 0.85f, 0.45f, 0.72f));
            }
            if (!_guideRing.IsVisible) _guideRing.Show();
        }

        private void Update()
        {
            float t = Time.time;
            float spin = Time.deltaTime * 115f;
            for (int i = 0; i < _coins.Count; i++)
            {
                if (_coins[i] != null && _coins[i].activeSelf)
                {
                    _coins[i].transform.Rotate(Vector3.up, spin, Space.World);
                    if (i < _coinBasePositions.Count)
                        _coins[i].transform.position = _coinBasePositions[i] + Vector3.up * (Mathf.Sin(t * 2.6f + i * 0.9f) * 0.055f);
                }
            }

            if (!_taskRunning || _paused || _finished) return;

            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;

            _elapsedSeconds += Time.deltaTime;
            Vector3 feet = rig.FeetPosition;

            // Check T2_BridgeEntry activation
            if (!_bridgeArmed && _slats.Count > 0)
            {
                Vector3 entryPos = t2BridgeEntry != null ? t2BridgeEntry.position : _slats[0].RestWorldCenter;
                float distToFirst = HorizontalDist(feet, entryPos);
                if (distToFirst < 2.2f || (feet - _slats[0].RestWorldCenter).sqrMagnitude < 3.2f * 3.2f)
                {
                    _bridgeArmed = true;
                    for (int i = 0; i < _slats.Count; i++)
                        _slats[i]?.SetArmingEnabled(true);
                    UpdateGuideRing();
                }
            }

            // Detect player feet standing above slats reliably even while stationary
            bool onBridge = false;
            if (_bridgeArmed)
            {
                for (int i = 0; i < _slats.Count; i++)
                {
                    CrumblingSlat s = _slats[i];
                    if (s == null || s.IsPreGap || !s.gameObject.activeInHierarchy) continue;

                    Vector3 d = feet - s.RestWorldCenter;
                    if (Mathf.Abs(d.y) < 1.35f && (d.x * d.x + d.z * d.z) <= 0.62f * 0.62f)
                    {
                        onBridge = true;
                        if (i > _furthestSlatIndex) _furthestSlatIndex = i;
                        s.NotifySteppedOn();
                    }
                }
            }

            SetTeleportBlocked(onBridge);

            // Every way off the bridge ends in the death fall, not only a long drop under the deck.
            if (CheckLethalFall(rig, feet, onBridge)) return;

            if (onBridge)
            {
                TherapyAudioController.Instance?.SetExposureLevel(0.85f);
                if (config != null && config.enableComfortVignette)
                    TherapyAudioController.Instance?.SetVignetteTarget(config.locomotionVignetteIntensity * 0.55f);

                _ropeCreakTimer -= Time.deltaTime;
                if (_ropeCreakTimer <= 0f)
                {
                    TherapyAudioController.Instance?.PlayRopeCreak(feet + Vector3.up * 0.9f);
                    _ropeCreakTimer = UnityEngine.Random.Range(1.4f, 2.8f);
                }
            }
            else
            {
                TherapyAudioController.Instance?.SetExposureLevel(0.25f);
                TherapyAudioController.Instance?.SetVignetteTarget(0f);
            }

            // Coins check
            for (int i = 0; i < _coins.Count; i++)
            {
                GameObject c = _coins[i];
                if (c == null || !c.activeSelf) continue;
                if (rig.TouchesBody(c.transform.position, 0.6f, 0.45f))
                {
                    c.SetActive(false);
                    CoinsCollected++;
                    TaskHudPanel.Instance?.ShowReward("+1 coin", CoinsCollected + " of " + _coins.Count);
                    TherapyAudioController.Instance?.PlayCoinPickup(c.transform.position);
                    rig.Pulse(0.2f, 0.06f);
                }
            }

            // Finish deck check
            Vector3 finishPos = GetFinishPosition();
            if (HorizontalDist(feet, finishPos) < 2.8f && Mathf.Abs(feet.y - finishPos.y) < 2.2f)
            {
                CompleteBridge();
            }
        }

        private void ResetFallWatch()
        {
            _lastSlatTopY = float.NaN;
            _offWalkwayTimer = 0f;
        }

        /// <summary>
        /// The harness only fires once the feet are lethalDropBelowBridge under the LOWEST slat. A player who
        /// slips through a gap or steps off the side can land on T2_SupportCables / T2_Hangers / T2_HandRopes
        /// (they have mesh colliders) and stand there, never reaching that height, so no death fall played.
        /// Here: in the middle span of the bridge, being off the slats and clearly below the last slat stood on,
        /// or off the slats for more than offWalkwayGraceSeconds, starts the lethal fall straight away
        /// (FallCinematic to the street, then Task 2 restarts from T2_Respawn).
        /// </summary>
        private bool CheckLethalFall(PlayerRig rig, Vector3 feet, bool onBridge)
        {
            if (!fallToGroundAndRestart || !_bridgeArmed || _slats.Count < 2) return false;
            SafetyHarnessSystem harness = SafetyHarnessSystem.Instance;
            if (harness == null || harness.IsRecovering || !harness.IsMonitoring) return false;
            if (rig.IsAttached) return false;

            // Only the span between the first and last slat; the start and landing decks are safe ground.
            Vector3 a = _slats[0].RestWorldCenter;
            Vector3 b = _slats[_slats.Count - 1].RestWorldCenter;
            Vector3 axis = b - a;
            axis.y = 0f;
            float length = axis.magnitude;
            if (length < 1f) return false;
            Vector3 rel = feet - a;
            rel.y = 0f;
            float along = Vector3.Dot(rel, axis / length);
            if (along < 0.4f || along > length - 0.4f) return false;

            // What is right under the feet?
            bool onSlat = false;
            if (rig.RaycastGround(feet + Vector3.up * 0.3f, 0.75f, out RaycastHit hit))
            {
                CrumblingSlat slat = hit.collider.GetComponentInParent<CrumblingSlat>();
                if (slat != null)
                {
                    onSlat = true;
                    _lastSlatTopY = hit.point.y;
                }
            }

            if (onSlat || onBridge)
            {
                // onBridge also covers standing across a single missing slat (feet over the gap, body on its neighbours).
                _offWalkwayTimer = 0f;
                if (!onSlat && float.IsNaN(_lastSlatTopY)) _lastSlatTopY = feet.y;
                if (onSlat || feet.y > _lastSlatTopY - lethalDropBelowLastSlat)
                    return false;
            }
            else
            {
                _offWalkwayTimer += Time.deltaTime;
            }

            bool dropped = !onSlat && !float.IsNaN(_lastSlatTopY) && feet.y < _lastSlatTopY - lethalDropBelowLastSlat;
            bool stranded = !onSlat && !onBridge && _offWalkwayTimer >= offWalkwayGraceSeconds;
            if (!dropped && !stranded) return false;

            ResetFallWatch();
            harness.TriggerFallDeath(dropped ? "Fell through the bridge" : "Stepped off the bridge", true);
            return true;
        }

        private Vector3 GetFinishPosition()
        {
            if (t2Finish != null) return t2Finish.position;
            if (_slats.Count > 0) return _slats[_slats.Count - 1].RestWorldCenter + Vector3.forward * 2.5f;
            return new Vector3(17f, 400.05f, 86.0f);
        }

        private void CompleteBridge()
        {
            if (_finished) return;
            _finished = true;
            _taskRunning = false;
            _bridgeArmed = false;
            for (int i = 0; i < _slats.Count; i++)
                _slats[i]?.SetArmingEnabled(false);

            if (_guideRing != null) _guideRing.Hide();
            SetTeleportBlocked(false);
            SafetyHarnessSystem.Instance?.SetMonitoring(false);
            TherapyAudioController.Instance?.SetExposureLevel(0.2f);
            TherapyAudioController.Instance?.SetVignetteTarget(0f);
            TherapyAudioController.Instance?.PlayFlagGrab(GetFinishPosition());
            PlayerRig.Instance?.Pulse(0.45f, 0.2f);

            BridgeCompleted?.Invoke(this);
        }

        private void SetTeleportBlocked(bool blocked)
        {
            if (_teleportDisabledByTask == blocked) return;
            _teleportDisabledByTask = blocked;
            PlayerRig.Instance?.SetTeleportEnabled(!blocked);
        }

        private static float HorizontalDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
