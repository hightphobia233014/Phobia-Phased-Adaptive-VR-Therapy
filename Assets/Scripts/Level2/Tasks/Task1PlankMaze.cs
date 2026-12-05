using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using FearExposure.Level1;
using XRInputDevice = UnityEngine.XR.InputDevice;

namespace FearExposure.Level2
{
    /// <summary>
    /// Task 1: Rooftop Plank Maze across main roof (400m) -> B2 -> B3 -> B4.
    /// Implements:
    /// - Step 1: Wide plank with handrails (T1_C1_Plank_Wide)
    /// - Step 2: Narrow wooden plank with tunable sway & creak (T1_C2_Plank_Narrow)
    /// - Step 3: Narrow steel I-beam with middle flex, wind gusts & groans (T1_C3_SteelBeam)
    /// - No teleporting allowed while standing on any plank or beam
    /// - Fall detection checking both feet and head outside plank/beam bounds
    /// - Per-roof checkpoints (T1_Start, T1_Checkpoint_B2, T1_Checkpoint_B3)
    /// - Optional coins along the planks encouraging downward visual exposure
    /// - Grabbing T1_FinishFlag_Pole (both grips / interact) animates T1_FinishFlag_Cloth and finishes task,
    ///   with B4 stair-hut door (T1_B4_StairHut) fading cleanly back to the main roof.
    /// </summary>
    public class Task1PlankMaze : MonoBehaviour
    {
        private class CrossingRuntime
        {
            public string label;
            public Transform transform;
            public Vector3 basePosition;
            public Quaternion baseRotation;
            public Vector3 startCenterWorld;
            public Vector3 endCenterWorld;
            public Vector3 axisDir;
            public Vector3 rightDir;
            public float length;
            public float halfWidth;
            public float roofTopY;
            public bool isStep2;
            public bool isStep3;
        }

        private class CoinItem
        {
            public GameObject go;
            public Vector3 basePos;
            public bool collected;
        }

        [Header("Config & References")]
        [SerializeField] private HeightExposureConfig config;
        [SerializeField] private Transform step1Plank;
        [SerializeField] private Transform step2Plank;
        [SerializeField] private Transform step3Beam;
        [SerializeField] private Transform checkpointStart;
        [SerializeField] private Transform checkpointB2;
        [SerializeField] private Transform checkpointB3;
        [SerializeField] private Transform finishB4;
        [SerializeField] private Transform flagGrabPoint;
        [SerializeField] private Transform flagCloth;
        [SerializeField] private Transform b4StairHut;
        [SerializeField] private Transform returnToMainRoofSpawn;

        private readonly List<CrossingRuntime> _crossings = new List<CrossingRuntime>(3);
        private readonly List<CoinItem> _coins = new List<CoinItem>(16);
        private static readonly List<XRInputDevice> s_Left = new List<XRInputDevice>(2);
        private static readonly List<XRInputDevice> s_Right = new List<XRInputDevice>(2);

        private int _currentCheckpointIndex;
        private int _activeCrossingIndex = -1;
        private float _activeCrossingT;
        private float _elapsedSeconds;
        private bool _taskRunning;
        private bool _paused;
        private bool _flagGrabbed;
        private bool _waitingForStairHutDoor;
        private bool _teleportDisabledByTask;
        private float _creakTimer;
        private float _gustTimer;
        private Vector3 _flagClothBaseScale = Vector3.one;
        private Quaternion _flagClothBaseRot = Quaternion.identity;
        private XRGrabInteractable _flagGrabInteractable;
        private MarkerVisual _guideRing;

        public bool IsRunning => _taskRunning;
        public bool IsFlagGrabbed => _flagGrabbed;
        public float ElapsedSeconds => _elapsedSeconds;
        public int CoinsCollected { get; private set; }
        public int TotalCoins => _coins.Count;
        public float NormalizedProgress => _flagGrabbed
            ? 1f
            : Mathf.Clamp01((_currentCheckpointIndex + (_activeCrossingIndex == _currentCheckpointIndex ? _activeCrossingT : 0f)) / 3f);
        public string CurrentStepLabel
        {
            get
            {
                if (_waitingForStairHutDoor) return "Flag captured! Walk to the green ring at B4's stair-hut door to finish.";
                if (_flagGrabbed) return "Flag captured!";
                return _currentCheckpointIndex switch
                {
                    0 => "Step 1: Walk across the Wide Plank to Building 2.",
                    1 => "Step 2: Balance across the swaying Narrow Plank to Building 3.",
                    _ => "Step 3: Cross the steel beam to Building 4, then touch the flag (or press grip next to it)."
                };
            }
        }

        public event Action<Task1PlankMaze> FlagGrabbed;
        public event Action<Task1PlankMaze> ReturnedToMainRoof;

        public void SetConfig(HeightExposureConfig cfg) => config = cfg;

        private void Awake()
        {
            ResolveSceneObjects();
            BuildCrossingsData();
            SetupFlagInteractable();
        }

        private static Transform FindNode(string name)
        {
            GameObject go = GameObject.Find(name);
            return go != null ? go.transform : null;
        }

        public void ResolveSceneObjects()
        {
            if (step1Plank == null) step1Plank = FindNode("T1_C1_Plank_Wide");
            if (step2Plank == null) step2Plank = FindNode("T1_C2_Plank_Narrow");
            if (step3Beam == null) step3Beam = FindNode("T1_C3_SteelBeam");
            if (checkpointStart == null) checkpointStart = FindNode("T1_Start");
            if (checkpointB2 == null) checkpointB2 = FindNode("T1_Checkpoint_B2");
            if (checkpointB3 == null) checkpointB3 = FindNode("T1_Checkpoint_B3");
            if (finishB4 == null) finishB4 = FindNode("T1_Finish_B4");
            if (flagGrabPoint == null) flagGrabPoint = FindNode("T1_FlagGrab") ?? FindNode("T1_FinishFlag_Pole");
            if (flagCloth == null) flagCloth = FindNode("T1_FinishFlag_Cloth");
            if (b4StairHut == null) b4StairHut = FindNode("T1_B4_StairHut");
            if (returnToMainRoofSpawn == null) returnToMainRoofSpawn = FindNode("T2_Start");

            if (flagCloth != null)
            {
                _flagClothBaseScale = flagCloth.localScale;
                _flagClothBaseRot = flagCloth.localRotation;
            }
        }

        private void BuildCrossingsData()
        {
            _crossings.Clear();
            AddCrossing("Step 1 (Wide Plank)", step1Plank, false, false, 0.52f);
            AddCrossing("Step 2 (Narrow Plank)", step2Plank, true, false, 0.31f);
            AddCrossing("Step 3 (Steel I-Beam)", step3Beam, false, true, 0.22f);
        }

        private void AddCrossing(string label, Transform t, bool step2, bool step3, float fallbackHalfW)
        {
            if (t == null) return;
            Renderer r = t.GetComponentInChildren<Renderer>(true);
            Bounds b = r != null ? r.bounds : new Bounds(t.position, new Vector3(1f, 0.2f, 10f));

            Vector3 dir;
            float len, halfW;
            if (b.size.x >= b.size.z)
            {
                len = b.size.x;
                halfW = Mathf.Max(0.18f, b.size.z * 0.5f);
                dir = Vector3.right;
            }
            else
            {
                len = b.size.z;
                halfW = Mathf.Max(0.18f, b.size.x * 0.5f);
                dir = Vector3.forward;
            }
            if (r == null) halfW = fallbackHalfW;

            // Orient direction from Main Roof -> B2 -> B3 -> B4 cleanly using StartMark/Checkpoints if available
            Vector3 refOrigin = GetPreviousCheckpointPos(_crossings.Count);
            if (Vector3.Dot(dir, b.center - refOrigin) < 0f) dir = -dir;

            Vector3 startPos = b.center - dir * (len * 0.5f);
            Vector3 endPos = b.center + dir * (len * 0.5f);
            startPos.y = b.max.y;
            endPos.y = b.max.y;

            _crossings.Add(new CrossingRuntime
            {
                label = label,
                transform = t,
                basePosition = t.position,
                baseRotation = t.rotation,
                startCenterWorld = startPos,
                endCenterWorld = endPos,
                axisDir = dir.normalized,
                rightDir = Vector3.Cross(Vector3.up, dir).normalized,
                length = len,
                halfWidth = halfW,
                roofTopY = b.max.y,
                isStep2 = step2,
                isStep3 = step3
            });
        }

        private Vector3 GetPreviousCheckpointPos(int crossingIdx)
        {
            if (crossingIdx == 0) return GetCheckpointPosition(0);
            if (crossingIdx == 1) return GetCheckpointPosition(1);
            return GetCheckpointPosition(2);
        }

        private void SetupFlagInteractable()
        {
            if (flagGrabPoint == null) return;

            Collider col = flagGrabPoint.GetComponent<Collider>();
            if (col == null)
            {
                SphereCollider sc = flagGrabPoint.gameObject.AddComponent<SphereCollider>();
                sc.isTrigger = true;
                sc.radius = 0.65f;
                Bounds pb = flagGrabPoint.GetComponentInChildren<Renderer>()?.bounds ?? new Bounds(flagGrabPoint.position, Vector3.one);
                sc.center = flagGrabPoint.InverseTransformPoint(pb.center + Vector3.up * 0.35f);
            }

            Rigidbody rb = flagGrabPoint.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = flagGrabPoint.gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
            }

            _flagGrabInteractable = flagGrabPoint.GetComponent<XRGrabInteractable>();
            if (_flagGrabInteractable == null)
                _flagGrabInteractable = flagGrabPoint.gameObject.AddComponent<XRGrabInteractable>();

            _flagGrabInteractable.movementType = XRBaseInteractable.MovementType.Kinematic;
            _flagGrabInteractable.trackPosition = false;
            _flagGrabInteractable.trackRotation = false;
            _flagGrabInteractable.selectMode = InteractableSelectMode.Multiple;
            _flagGrabInteractable.selectEntered.AddListener(OnFlagSelected);
        }

        private void OnFlagSelected(SelectEnterEventArgs args)
        {
            if (!_taskRunning || _flagGrabbed) return;
            // If 2 controllers are active, prefer both grips OR quick hold; in simulator 1 select completes seamlessly.
            CompleteFlagGrab(); // one hand is enough
        }

        public void BeginTask()
        {
            StopAllCoroutines();
            ResolveSceneObjects();
            if (_crossings.Count == 0) BuildCrossingsData();

            _currentCheckpointIndex = 0;
            _activeCrossingIndex = -1;
            _activeCrossingT = 0f;
            _elapsedSeconds = 0f;
            _flagGrabbed = false;
            _waitingForStairHutDoor = false;
            _paused = false;
            _taskRunning = true;
            _creakTimer = 1.5f;
            _gustTimer = 2.0f;

            SpawnPlankCoins();
            PlacePlayerAtCheckpoint(0);
            UpdateSafetyHarnessCheckpoint();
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
            _waitingForStairHutDoor = false;
            SetTeleportBlocked(false);
            ResetCrossingTransforms();
            if (_guideRing != null) _guideRing.Hide();
            SafetyHarnessSystem.Instance?.SetMonitoring(false);
            TherapyAudioController.Instance?.SetExposureLevel(0f);
            TherapyAudioController.Instance?.SetVignetteTarget(0f);
        }

        public int CalculateStars(int fallCount)
        {
            if (!_flagGrabbed) return 1;
            if (fallCount == 0 && CoinsCollected >= TotalCoins && TotalCoins > 0) return 3;
            if (fallCount == 0) return 2;
            return 1;
        }

        private void SpawnPlankCoins()
        {
            for (int i = 0; i < _coins.Count; i++)
                if (_coins[i].go != null) Destroy(_coins[i].go);
            _coins.Clear();
            CoinsCollected = 0;

            int perCrossing = config != null ? config.coinsPerPlankCrossing : 3;
            if (perCrossing <= 0) return;

            Material coinMat = CreateCoinMaterial();

            for (int c = 0; c < _crossings.Count; c++)
            {
                CrossingRuntime cr = _crossings[c];
                for (int i = 0; i < perCrossing; i++)
                {
                    float frac = (i + 1f) / (perCrossing + 1f);
                    Vector3 pos = Vector3.Lerp(cr.startCenterWorld, cr.endCenterWorld, frac) + Vector3.up * 0.48f;
                    GameObject coinGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    coinGo.name = $"T1_Coin_{c + 1}_{i + 1}";
                    coinGo.transform.position = pos;
                    coinGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    coinGo.transform.localScale = new Vector3(0.28f, 0.03f, 0.28f);

                    Collider col = coinGo.GetComponent<Collider>();
                    if (col != null) Destroy(col);

                    Renderer rend = coinGo.GetComponent<Renderer>();
                    if (rend != null && coinMat != null) rend.sharedMaterial = coinMat;

                    _coins.Add(new CoinItem { go = coinGo, basePos = pos, collected = false });
                }
            }
        }

        private static Material CreateCoinMaterial()
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (s == null) return null;
            Material m = new Material(s);
            MaterialUtil.SetColor(m, new Color(1f, 0.84f, 0.15f, 1f));
            return m;
        }

        public Vector3 GetCheckpointPosition(int cpIndex)
        {
            Transform t = cpIndex switch
            {
                1 => checkpointB2,
                2 => checkpointB3,
                _ => checkpointStart
            };
            if (t != null) return t.position;

            // Safe geometric fallback based on step planks/buildings
            if (cpIndex == 1 && step2Plank != null)
            {
                Vector3 p = GetRendererCenterTop(step2Plank);
                return p + Vector3.back * 6.5f;
            }
            if (cpIndex == 2 && step3Beam != null)
            {
                Vector3 p = GetRendererCenterTop(step3Beam);
                return p - Vector3.right * 9f;
            }
            return new Vector3(18f, 400.05f, -12f);
        }

        private float GetCheckpointYaw(int cpIndex)
        {
            Transform t = cpIndex switch
            {
                1 => checkpointB2,
                2 => checkpointB3,
                _ => checkpointStart
            };
            if (t != null) return t.eulerAngles.y;
            if (cpIndex == 0) return -90f;
            if (cpIndex == 1) return 180f;
            return 90f;
        }

        public void PlacePlayerAtCheckpoint(int cpIndex)
        {
            _currentCheckpointIndex = Mathf.Clamp(cpIndex, 0, 2);
            PlayerRig.Instance?.TeleportFeetTo(GetCheckpointPosition(_currentCheckpointIndex), GetCheckpointYaw(_currentCheckpointIndex));
        }

        private void UpdateSafetyHarnessCheckpoint()
        {
            Vector3 rp = GetCheckpointPosition(_currentCheckpointIndex);
            float yaw = GetCheckpointYaw(_currentCheckpointIndex);
            float catchY = rp.y - (config != null ? config.fallCatchDropDistance : 3.2f);
            SafetyHarnessSystem.Instance?.ConfigureCheckpoint(rp, yaw, catchY, ResetCrossingTransforms);
        }

        private void Update()
        {
            AnimateFlagCloth();
            RotateCoins();

            if (!_taskRunning || _paused) return;

            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;

            if (!_flagGrabbed)
                _elapsedSeconds += Time.deltaTime;

            UpdateCheckpoints(rig);
            UpdateCoins(rig);
            UpdateCrossingsAndFallCheck(rig);
            UpdateFlagProximityFallback(rig);
            UpdateGuideRing();

            if (_waitingForStairHutDoor)
                CheckB4StairHutDoor(rig);
        }

        private void UpdateCheckpoints(PlayerRig rig)
        {
            if (_currentCheckpointIndex < 1 && checkpointB2 != null && HorizontalDist(rig.FeetPosition, checkpointB2.position) < 4.5f)
            {
                _currentCheckpointIndex = 1;
                UpdateSafetyHarnessCheckpoint();
                rig.Pulse(0.2f, 0.08f);
            }
            if (_currentCheckpointIndex < 2 && checkpointB3 != null && HorizontalDist(rig.FeetPosition, checkpointB3.position) < 4.5f)
            {
                _currentCheckpointIndex = 2;
                UpdateSafetyHarnessCheckpoint();
                rig.Pulse(0.2f, 0.08f);
            }
        }

        private void UpdateCoins(PlayerRig rig)
        {
            for (int i = 0; i < _coins.Count; i++)
            {
                CoinItem c = _coins[i];
                if (c.collected || c.go == null) continue;
                if (rig.TouchesBody(c.go.transform.position, 0.6f, 0.45f))
                {
                    c.collected = true;
                    c.go.SetActive(false);
                    CoinsCollected++;
                    TaskHudPanel.Instance?.ShowReward("+1 coin", CoinsCollected + " of " + TotalCoins);
                    TherapyAudioController.Instance?.PlayCoinPickup(c.go.transform.position);
                    rig.Pulse(0.22f, 0.06f);
                }
            }
        }

        private void RotateCoins()
        {
            float spin = Time.deltaTime * 115f;
            float t = Time.time;
            for (int i = 0; i < _coins.Count; i++)
            {
                if (_coins[i].go != null && !_coins[i].collected)
                {
                    _coins[i].go.transform.Rotate(Vector3.up, spin, Space.World);
                    _coins[i].go.transform.position = _coins[i].basePos + Vector3.up * (Mathf.Sin(t * 2.6f + i * 0.75f) * 0.055f);
                }
            }
        }

        private void UpdateGuideRing()
        {
            if (!_taskRunning)
            {
                if (_guideRing != null) _guideRing.Hide();
                return;
            }

            if (_guideRing == null)
            {
                GameObject ringGo = new GameObject("T1_GuideRing");
                ringGo.transform.SetParent(transform, false);
                _guideRing = ringGo.AddComponent<MarkerVisual>();
                _guideRing.Configure(MarkerVisual.MarkerStyle.FloorRing, new Color(1f, 0.78f, 0.18f, 0.65f), 1.5f);
            }

            Vector3 targetPos;
            Color ringColor;
            if (_waitingForStairHutDoor && b4StairHut != null)
            {
                Bounds hb = b4StairHut.GetComponentInChildren<Renderer>()?.bounds ?? new Bounds(b4StairHut.position, Vector3.one);
                targetPos = new Vector3(hb.center.x, 400.04f, hb.center.z);
                ringColor = new Color(0.14f, 0.85f, 0.45f, 0.7f);
            }
            else if (_currentCheckpointIndex >= 2)
            {
                targetPos = flagGrabPoint != null ? new Vector3(flagGrabPoint.position.x, 400.04f, flagGrabPoint.position.z) : GetCheckpointPosition(2);
                ringColor = new Color(1f, 0.84f, 0.16f, 0.75f);
            }
            else if (_currentCheckpointIndex == 1)
            {
                targetPos = GetCheckpointPosition(2);
                ringColor = new Color(0.18f, 0.82f, 0.96f, 0.65f);
            }
            else
            {
                targetPos = GetCheckpointPosition(1);
                ringColor = new Color(0.18f, 0.82f, 0.96f, 0.65f);
            }

            _guideRing.transform.position = targetPos + Vector3.up * 0.02f;
            _guideRing.SetColor(ringColor);
            if (!_guideRing.IsVisible) _guideRing.Show();
        }

        private void UpdateCrossingsAndFallCheck(PlayerRig rig)
        {
            Vector3 feet = rig.FeetPosition;
            Vector3 head = rig.Head.position;
            float margin = config != null ? config.plankEdgeFallMargin : 0.28f;

            int activeIdx = -1;
            float activeT = 0f;
            float exposure = 0.15f;

            for (int i = 0; i < _crossings.Count; i++)
            {
                CrossingRuntime cr = _crossings[i];

                // Update checkpoint automatically once reaching far roof beyond Step 1 or Step 2
                float along = Vector3.Dot(feet - cr.startCenterWorld, cr.axisDir);
                float tNorm = along / Mathf.Max(0.5f, cr.length);

                float lateralFeet = Mathf.Abs(Vector3.Dot(feet - cr.startCenterWorld, cr.rightDir));
                float lateralHead = Mathf.Abs(Vector3.Dot(head - cr.startCenterWorld, cr.rightDir));

                // Inside crossing longitudinal corridor above empty abyss (ignore first/last 10% anchored on roof concrete)
                bool onPlankZone = tNorm >= -0.02f && tNorm <= 1.02f && Mathf.Abs(feet.y - cr.roofTopY) < 1.35f;
                bool overAbyss = tNorm >= 0.10f && tNorm <= 0.90f && Mathf.Abs(feet.y - cr.roofTopY) < 2.2f;

                if (onPlankZone && (lateralFeet <= cr.halfWidth + margin + 0.55f))
                {
                    activeIdx = i;
                    activeT = Mathf.Clamp01(tNorm);

                    if (i >= 1 && _currentCheckpointIndex < 1)
                    {
                        _currentCheckpointIndex = 1;
                        UpdateSafetyHarnessCheckpoint();
                    }
                    if (i >= 2 && _currentCheckpointIndex < 2)
                    {
                        _currentCheckpointIndex = 2;
                        UpdateSafetyHarnessCheckpoint();
                    }

                    // Advance checkpoint when player cleanly reaches the end of crossing 0 or 1 onto the next roof
                    if (tNorm >= 0.96f && _currentCheckpointIndex <= i)
                    {
                        _currentCheckpointIndex = Mathf.Min(2, i + 1);
                        UpdateSafetyHarnessCheckpoint();
                    }

                    float centerTension = 1f - Mathf.Abs(tNorm * 2f - 1f);
                    exposure = Mathf.Max(exposure, 0.35f + 0.22f * i + 0.35f * centerTension);

                    // Animate plank sway / beam flex & sound
                    ApplyPlankPhysicsFeel(cr, centerTension);

                    // Spec 1 p.2: "the player falls when their head or feet leave the plank or beam."
                    if (overAbyss && (lateralFeet > cr.halfWidth + margin || lateralHead > cr.halfWidth + margin + 0.18f))
                    {
                        SafetyHarnessSystem.Instance?.TriggerCatch($"Stepped/leaned off {cr.label}");
                        return;
                    }
                }
                else
                {
                    // Return non-active planks smoothly to neutral
                    ResetSingleCrossingTransform(cr);
                }
            }

            _activeCrossingIndex = activeIdx;
            _activeCrossingT = activeIdx >= 0 ? activeT : 0f;
            SetTeleportBlocked(activeIdx >= 0);

            if (activeIdx >= 0 && config != null && config.enableComfortVignette)
                TherapyAudioController.Instance?.SetVignetteTarget(config.locomotionVignetteIntensity * 0.55f);
            else
                TherapyAudioController.Instance?.SetVignetteTarget(0f);

            TherapyAudioController.Instance?.SetExposureLevel(exposure);
        }

        private void ApplyPlankPhysicsFeel(CrossingRuntime cr, float midFactor)
        {
            if (cr.transform == null || config == null) return;

            if (cr.isStep2)
            {
                float sway = Mathf.Sin(Time.time * Mathf.PI * 2f * config.plankStep2SwayFrequency) * config.plankStep2SwayAmplitude * (0.3f + 0.7f * midFactor);
                float roll = Mathf.Sin(Time.time * Mathf.PI * 2f * config.plankStep2SwayFrequency + 0.4f) * config.plankStep2VisualRollDeg * (0.25f + 0.75f * midFactor);

                cr.transform.position = cr.basePosition + cr.rightDir * sway;
                cr.transform.rotation = cr.baseRotation * Quaternion.AngleAxis(roll, cr.axisDir);

                _creakTimer -= Time.deltaTime;
                if (_creakTimer <= 0f)
                {
                    TherapyAudioController.Instance?.PlayPlankCreak(PlayerRig.Instance.FeetPosition);
                    _creakTimer = UnityEngine.Random.Range(1.8f, 3.6f);
                }
            }
            else if (cr.isStep3)
            {
                float flex = -config.beamStep3MidBend * Mathf.Clamp01(midFactor * 1.15f);
                float gustWave = (Mathf.Sin(Time.time * 4.3f) * 0.6f + Mathf.Sin(Time.time * 9.1f) * 0.4f) * config.beamStep3WindSway * config.beamStep3WindGustStrength * midFactor;

                cr.transform.position = cr.basePosition + Vector3.up * flex + cr.rightDir * gustWave;
                cr.transform.rotation = cr.baseRotation;

                _creakTimer -= Time.deltaTime;
                if (_creakTimer <= 0f)
                {
                    TherapyAudioController.Instance?.PlayBeamGroan(PlayerRig.Instance.FeetPosition);
                    _creakTimer = UnityEngine.Random.Range(1.6f, 3.0f);
                }

                _gustTimer -= Time.deltaTime;
                if (_gustTimer <= 0f)
                {
                    TherapyAudioController.Instance?.PlayWindGust(PlayerRig.Instance.Head.position + cr.rightDir * 2f);
                    PlayerRig.Instance?.Pulse(0.14f, 0.14f);
                    _gustTimer = UnityEngine.Random.Range(2.4f, 4.5f);
                }
            }
        }

        private void ResetCrossingTransforms()
        {
            for (int i = 0; i < _crossings.Count; i++)
                ResetSingleCrossingTransform(_crossings[i]);
        }

        private static void ResetSingleCrossingTransform(CrossingRuntime cr)
        {
            if (cr.transform == null) return;
            cr.transform.position = Vector3.Lerp(cr.transform.position, cr.basePosition, Time.deltaTime * 8f);
            cr.transform.rotation = Quaternion.Slerp(cr.transform.rotation, cr.baseRotation, Time.deltaTime * 8f);
        }

        private void UpdateFlagProximityFallback(PlayerRig rig)
        {
            if (_flagGrabbed || flagGrabPoint == null) return;
            Bounds flag = FlagBounds();

            // Close enough: standing next to the pole (within 1.6 m) on B4's roof.
            Vector3 feet = rig.FeetPosition;
            bool nearFlag = HorizontalDist(feet, flag.center) < 1.6f + flag.extents.x && feet.y > flag.min.y - 1.5f;
            if (!nearFlag) return;

            // Any of these captures it: touching the pole or cloth with a hand, one grip or trigger, or E / G in the simulator.
            bool touched = rig.HandTouches(flag, 0.35f);
            bool button = AnyGripOrTriggerPressed();
            bool simGrab = Keyboard.current != null && (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.gKey.wasPressedThisFrame);
            if (touched || button || simGrab) CompleteFlagGrab();
        }

        /// <summary>Pole + cloth + grab point together, so a hand anywhere on the flag counts.</summary>
        private Bounds FlagBounds()
        {
            Bounds b = new Bounds(flagGrabPoint.position, Vector3.one * 0.2f);
            foreach (Transform t in new[] { flagGrabPoint, FindNode("T1_FinishFlag_Pole"), flagCloth })
            {
                if (t == null) continue;
                foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true)) b.Encapsulate(r.bounds);
            }
            return b;
        }

        private static bool AnyGripOrTriggerPressed()
        {
            s_Left.Clear();
            s_Right.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, s_Left);
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, s_Right);
            s_Left.AddRange(s_Right);
            for (int i = 0; i < s_Left.Count; i++)
            {
                if (s_Left[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool g) && g) return true;
                if (s_Left[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool t) && t) return true;
            }
            return false;
        }

        private void CompleteFlagGrab()
        {
            if (_flagGrabbed) return;
            _flagGrabbed = true;
            _waitingForStairHutDoor = true;
            TherapyAudioController.Instance?.PlayFlagGrab(flagGrabPoint != null ? flagGrabPoint.position : PlayerRig.Instance.Head.position);
            PlayerRig.Instance?.Pulse(0.55f, 0.25f);
            SetTeleportBlocked(false);
            FlagGrabbed?.Invoke(this);
        }

        private void AnimateFlagCloth()
        {
            if (flagCloth == null) return;
            float amp = _flagGrabbed ? 14f : 5f;
            float spd = _flagGrabbed ? 9f : 3.5f;
            float wave = Mathf.Sin(Time.time * spd) * amp;
            flagCloth.localRotation = _flagClothBaseRot * Quaternion.Euler(0f, wave, 0f);
            if (_flagGrabbed)
                flagCloth.localScale = _flagClothBaseScale * (1f + Mathf.Sin(Time.time * 6f) * 0.06f);
        }

        private void CheckB4StairHutDoor(PlayerRig rig)
        {
            if (b4StairHut == null) return;
            Bounds hb = b4StairHut.GetComponentInChildren<Renderer>()?.bounds ?? new Bounds(b4StairHut.position, Vector3.one * 3f);
            if (HorizontalDist(rig.FeetPosition, hb.center) < 2.2f)
            {
                _waitingForStairHutDoor = false;
                StartCoroutine(ReturnToMainRoofRoutine());
            }
        }

        public IEnumerator ReturnToMainRoofRoutine()
        {
            FadeOverlay fade = FindAnyObjectByType<FadeOverlay>();
            if (fade != null) yield return fade.StartFade(1f, 0.45f);

            Vector3 dst = returnToMainRoofSpawn != null ? returnToMainRoofSpawn.position : new Vector3(11f, 400.05f, -5f);
            float yaw = returnToMainRoofSpawn != null ? returnToMainRoofSpawn.eulerAngles.y : 180f;
            PlayerRig.Instance?.TeleportFeetTo(dst, yaw);

            if (fade != null) yield return fade.StartFade(0f, 0.45f);
            ReturnedToMainRoof?.Invoke(this);
        }

        private void SetTeleportBlocked(bool blocked)
        {
            if (_teleportDisabledByTask == blocked) return;
            _teleportDisabledByTask = blocked;
            PlayerRig.Instance?.SetTeleportEnabled(!blocked);
        }

        private static bool HasTwoPhysicalControllers()
        {
            s_Left.Clear();
            s_Right.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, s_Left);
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, s_Right);
            return s_Left.Count > 0 && s_Right.Count > 0;
        }

        private static bool AreBothGripsPressed()
        {
            s_Left.Clear();
            s_Right.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, s_Left);
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, s_Right);
            bool lGrip = false, rGrip = false;
            for (int i = 0; i < s_Left.Count; i++)
                if (s_Left[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool lg) && lg) lGrip = true;
            for (int i = 0; i < s_Right.Count; i++)
                if (s_Right[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool rg) && rg) rGrip = true;
            return lGrip && rGrip;
        }

        private static Vector3 GetRendererCenterTop(Transform t)
        {
            Renderer r = t.GetComponentInChildren<Renderer>(true);
            if (r == null) return t.position;
            return new Vector3(r.bounds.center.x, r.bounds.max.y, r.bounds.center.z);
        }

        private static float HorizontalDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
