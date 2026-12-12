using System;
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
    /// Task 3: 375m Zipline from Near_04 launch platform (403.9m) down to Near_46 landing deck (384.9m).
    /// Implements exact cable formula h(t) = 403.9 - 19*t - 30.0*t*(1-t), 80kg gravity + friction + drag
    /// physics (~40s ride, ~12 m/s top speed, ~5.4 m/s entering T3_SpringBrake, 6-8m brake stop),
    /// dual-grip handlebar grab, comfort vignette with ZERO camera roll, early-release safety harness
    /// catch & respawn at T3_Start, and completion at T3_Finish.
    /// </summary>
    public class Task3Zipline : MonoBehaviour
    {
        public enum RideState
        {
            Idle,
            WaitingAtLaunch,
            HoldingCountdown,
            Riding,
            Braking,
            LandedWaitFinish,
            Completed
        }

        [Header("Config & References (auto-resolved if empty)")]
        [SerializeField] private HeightExposureConfig config;
        [SerializeField] private Transform ziplineCable;
        [SerializeField] private Transform trolley;
        [SerializeField] private Transform handlebar;
        [SerializeField] private Transform launchPlatform;
        [SerializeField] private Transform launchEdgeMark;
        [SerializeField] private Transform springBrake;
        [SerializeField] private Transform landingDeck;

        [Header("Markers (empty GameObjects)")]
        [SerializeField] private Transform t3Start;
        [SerializeField] private Transform t3TrolleyStart;
        [SerializeField] private Transform t3BrakeStart;
        [SerializeField] private Transform t3Finish;
        [SerializeField] private Transform cableAnchorStart;
        [SerializeField] private Transform cableMid;
        [SerializeField] private Transform cableAnchorEnd;

        [Header("Grip & let-go")]
        [Tooltip("Magnetic grips on the bar (both hands must be snapped on to launch and ride).")]
        [SerializeField] private ZiplineMagneticHands magneticHands;
        [Tooltip("Letting go is allowed (you drop onto the roof) only when solid roof of the destination building is this close below your feet.")]
        [SerializeField] private float dismountMaxDrop = 9f;
        [Tooltip("...and you are within this horizontal distance of the landing deck finish point.")]
        [SerializeField] private float dismountRadius = 40f;
        [Tooltip("Seconds a hand may be off the bar before it counts as letting go (filters grip-button flicker).")]
        [SerializeField] private float letGoGraceSeconds = 0.2f;

        private static readonly List<XRInputDevice> s_Left = new List<XRInputDevice>(2);
        private static readonly List<XRInputDevice> s_Right = new List<XRInputDevice>(2);

        private Vector3 _cableStartWorldXZ;
        private Vector3 _cableHorizDir;
        private Vector3 _cableRightAxis = Vector3.right;
        private float _cableLength = 374.9f;
        private float _trolleyStartS = 7.0f;
        private float _brakeStartS = 362.9f;
        private float _brakeStopS = 370.2f;
        private float _trolleyStartSlopeDeg;
        private float _trolleyHeightOffsetFromCable;

        private Transform _hangPivot;
        private XRGrabInteractable _handlebarInteractable;
        private Vector3 _trolleyRestWorldPos;
        private Quaternion _trolleyRestWorldRot;
        private Vector3 _barOffsetFromTrolley = new Vector3(0f, -0.9f, 0f);
        private Quaternion _barRestWorldRot;
        private MarkerVisual _guideRing;

        private RideState _state = RideState.Idle;
        private float _currentS;
        private float _currentSpeed;
        private float _rideElapsedSeconds;
        private float _totalTaskSeconds;
        private float _countdownRemaining;
        private float _releaseGraceTimer;
        private float _brakeDecelRate;
        private float _windHapticTimer;
        private bool _brakeAudioPlayed;
        private bool _paused;
        private bool _simGrabLatched;

        public RideState State => _state;
        public float ElapsedSeconds => _totalTaskSeconds;
        public float CurrentSpeedMps => _currentSpeed;
        public float NormalizedProgress => _cableLength > 0.01f ? Mathf.Clamp01(_currentS / _cableLength) : 0f;

        public event Action<Task3Zipline> ZiplineCompleted;

        public void SetConfig(HeightExposureConfig cfg) => config = cfg;

        private void Awake()
        {
            ResolveSceneObjects();
            ComputeCableGeometry();
            SetupHandlebarInteractable();
            if (magneticHands == null) magneticHands = GetComponent<ZiplineMagneticHands>();
        }

        private static Transform FindNode(string name)
        {
            GameObject go = GameObject.Find(name);
            return go != null ? go.transform : null;
        }

        public void ResolveSceneObjects()
        {
            if (ziplineCable == null) ziplineCable = FindNode("T3_ZiplineCable");
            if (trolley == null) trolley = FindNode("T3_Trolley");
            if (handlebar == null) handlebar = FindNode("T3_Handlebar");
            if (launchPlatform == null) launchPlatform = FindNode("T3_LaunchPlatform");
            if (launchEdgeMark == null) launchEdgeMark = FindNode("T3_LaunchEdgeMark");
            if (springBrake == null) springBrake = FindNode("T3_SpringBrake");
            if (landingDeck == null) landingDeck = FindNode("T3_LandingDeck");

            if (t3Start == null) t3Start = FindNode("T3_Start");
            if (t3TrolleyStart == null) t3TrolleyStart = FindNode("T3_TrolleyStart");
            if (t3BrakeStart == null) t3BrakeStart = FindNode("T3_BrakeStart");
            if (t3Finish == null) t3Finish = FindNode("T3_Finish");
            if (cableAnchorStart == null) cableAnchorStart = FindNode("T3_CableAnchor_Start");
            if (cableMid == null) cableMid = FindNode("T3_CableMid");
            if (cableAnchorEnd == null) cableAnchorEnd = FindNode("T3_CableAnchor_End");

            if (_hangPivot == null)
            {
                GameObject pivotGo = new GameObject("T3_RiderHangPivot");
                pivotGo.transform.SetParent(transform, false);
                _hangPivot = pivotGo.transform;
            }
        }

        private void ComputeCableGeometry()
        {
            // Determine exact horizontal start and end endpoints directly from cable anchors or cable mesh vertices.
            Vector3 startPos = Vector3.zero;
            Vector3 endPos = Vector3.zero;
            bool foundEnds = false;

            if (cableAnchorStart != null && cableAnchorEnd != null)
            {
                startPos = cableAnchorStart.position;
                endPos = cableAnchorEnd.position;
                foundEnds = (endPos - startPos).sqrMagnitude > 100f;
            }

            if (!foundEnds && ziplineCable != null)
            {
                MeshFilter mf = ziplineCable.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Vector3[] verts = mf.sharedMesh.vertices;
                    Vector3 highPt = Vector3.zero;
                    float highestY = float.MinValue;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        Vector3 wp = ziplineCable.TransformPoint(verts[i]);
                        if (wp.y > highestY)
                        {
                            highestY = wp.y;
                            highPt = wp;
                        }
                    }

                    Vector3 farPt = highPt;
                    float maxDistSq = 0f;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        Vector3 wp = ziplineCable.TransformPoint(verts[i]);
                        float dx = wp.x - highPt.x;
                        float dz = wp.z - highPt.z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 > maxDistSq)
                        {
                            maxDistSq = d2;
                            farPt = wp;
                        }
                    }
                    startPos = highPt;
                    endPos = farPt;
                    foundEnds = maxDistSq > 100f;
                }
            }

            if (!foundEnds)
            {
                Vector3 deckCenter = landingDeck != null ? GetRendererBounds(landingDeck).center : new Vector3(220f, 382f, 216f);
                Vector3 platCenter = launchPlatform != null ? GetRendererBounds(launchPlatform).center : new Vector3(25f, 400f, 88f);
                startPos = platCenter + Vector3.up * 3.9f;
                endPos = deckCenter + Vector3.up * 3.9f;
            }

            Vector3 delta = endPos - startPos;
            delta.y = 0f;
            float measuredSpan = delta.magnitude;
            _cableHorizDir = measuredSpan > 0.1f ? delta / measuredSpan : Vector3.forward;
            _cableRightAxis = Vector3.Cross(Vector3.up, _cableHorizDir).normalized;
            if (_cableRightAxis.sqrMagnitude < 0.01f) _cableRightAxis = Vector3.right;
            _cableLength = config != null && measuredSpan > 50f ? measuredSpan : (config != null ? config.cableHorizontalSpan : 374.9f);
            _cableStartWorldXZ = new Vector3(startPos.x, 0f, startPos.z);

            if (trolley != null)
            {
                _trolleyRestWorldPos = trolley.position;
                _trolleyRestWorldRot = trolley.rotation;
                Bounds tb = GetRendererBounds(trolley);
                float projectedS = Vector3.Dot(new Vector3(tb.center.x, 0f, tb.center.z) - _cableStartWorldXZ, _cableHorizDir);
                if (projectedS > 1f && projectedS < 30f) _trolleyStartS = projectedS;

                Vector3 expectedAtStart = EvaluateCablePoint(_trolleyStartS);
                _trolleyHeightOffsetFromCable = Mathf.Clamp(_trolleyRestWorldPos.y - expectedAtStart.y, -0.35f, 0.35f);
                _trolleyStartSlopeDeg = -Mathf.Atan(EvaluateCableSlope(_trolleyStartS)) * Mathf.Rad2Deg;

                if (handlebar != null)
                {
                    _barOffsetFromTrolley = handlebar.position - trolley.position;
                    _barRestWorldRot = handlebar.rotation;
                }
            }

            if (t3BrakeStart != null)
            {
                float proj = Vector3.Dot(new Vector3(t3BrakeStart.position.x, 0f, t3BrakeStart.position.z) - _cableStartWorldXZ, _cableHorizDir);
                if (proj > _cableLength * 0.8f && proj < _cableLength - 4f) _brakeStartS = proj;
            }
            else if (springBrake != null)
            {
                Bounds sb = GetRendererBounds(springBrake);
                float proj = Vector3.Dot(new Vector3(sb.center.x, 0f, sb.center.z) - _cableStartWorldXZ, _cableHorizDir);
                if (proj > _cableLength * 0.8f) _brakeStartS = Mathf.Clamp(proj - 5.5f, _cableLength - 18f, _cableLength - 8f);
            }
            else
            {
                _brakeStartS = config != null ? _cableLength * config.brakeStartNormalizedT : _cableLength - 12f;
            }

            // Spec 1 p.5: brake zone over last 12m, stop 6-8m after brake before bumper
            _brakeStopS = Mathf.Min(_cableLength - 3.2f, _brakeStartS + 7.2f);
        }

        private void SetupHandlebarInteractable()
        {
            if (handlebar == null) return;

            Collider col = handlebar.GetComponent<Collider>();
            if (col == null)
            {
                BoxCollider bc = handlebar.gameObject.AddComponent<BoxCollider>();
                bc.isTrigger = true;
                bc.size = new Vector3(0.75f, 0.45f, 0.5f);
            }
            Rigidbody rb = handlebar.GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = handlebar.gameObject.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
            }

            _handlebarInteractable = handlebar.GetComponent<XRGrabInteractable>();
            if (_handlebarInteractable == null)
                _handlebarInteractable = handlebar.gameObject.AddComponent<XRGrabInteractable>();
            _handlebarInteractable.movementType = XRBaseInteractable.MovementType.Kinematic;
            _handlebarInteractable.trackPosition = false;
            _handlebarInteractable.trackRotation = false;
            _handlebarInteractable.selectMode = InteractableSelectMode.Multiple;
        }

        /// <summary>Spec 1 p.5 cable shape equation: h(t) = 403.9 - 19*t - 30.0*t*(1 - t).</summary>
        public Vector3 EvaluateCablePoint(float s)
        {
            float L = Mathf.Max(1f, _cableLength);
            float t = Mathf.Clamp01(s / L);
            float h0 = config != null ? config.cableStartHeight : 403.9f;
            float drop = config != null ? config.cableDropHeight : 19.0f;
            float sag = config != null ? config.cableSagFactor : 30.0f;
            float y = h0 - drop * t - sag * t * (1f - t);

            Vector3 xz = _cableStartWorldXZ + _cableHorizDir * Mathf.Clamp(s, 0f, L);
            return new Vector3(xz.x, y, xz.z);
        }

        public float EvaluateCableSlope(float s)
        {
            float L = Mathf.Max(1f, _cableLength);
            float t = Mathf.Clamp01(s / L);
            float drop = config != null ? config.cableDropHeight : 19.0f;
            float sag = config != null ? config.cableSagFactor : 30.0f;
            return (-drop - sag * (1f - 2f * t)) / L;
        }

        public void BeginTask(bool teleportToStart = false)
        {
            ResolveSceneObjects();
            ComputeCableGeometry();

            _state = RideState.WaitingAtLaunch;
            _paused = false;
            _totalTaskSeconds = 0f;
            _simGrabLatched = false;
            ResetTrolleyToStart();
            ConfigureLaunchHarness();
            ShowGuideRingAt(GetLaunchPosition(), new Color(1f, 0.78f, 0.16f, 0.7f));
            SafetyHarnessSystem.Instance?.SetMonitoring(true);

            if (teleportToStart) PlacePlayerAtLaunch();
        }

        public void PauseTask(bool pause)
        {
            _paused = pause;
            if (pause)
            {
                if (_state == RideState.Riding || _state == RideState.Braking)
                {
                    // Safe Button triggered mid-ride: detach safely and reset trolley back to launch for safe return!
                    DetachRiderFromTrolley(false);
                    ResetTrolleyToStart();
                    _state = RideState.WaitingAtLaunch;
                    SafeRoomButton.Instance?.SetReturnPose(GetLaunchPosition(), GetLaunchYaw());
                }
                magneticHands?.ReleaseAll();
                SafetyHarnessSystem.Instance?.SetMonitoring(false);
                TherapyAudioController.Instance?.SetZiplineIntensity(0f);
                TherapyAudioController.Instance?.SetVignetteTarget(0f);
            }
            else if (_state != RideState.Idle && _state != RideState.Completed)
            {
                SafetyHarnessSystem.Instance?.SetMonitoring(true);
            }
        }

        public void StopTask()
        {
            DetachRiderFromTrolley(false);
            ResetTrolleyToStart();
            _state = RideState.Idle;
            _paused = false;
            if (_guideRing != null) _guideRing.Hide();
            SafetyHarnessSystem.Instance?.SetMonitoring(false);
            TherapyAudioController.Instance?.SetZiplineIntensity(0f);
            TherapyAudioController.Instance?.SetExposureLevel(0f);
            TherapyAudioController.Instance?.SetVignetteTarget(0f);
        }

        public int CalculateStars(int fallCount)
        {
            if (fallCount == 0) return 3;
            if (fallCount == 1) return 2;
            return 1;
        }

        private void ConfigureLaunchHarness()
        {
            Vector3 rp = GetLaunchPosition();
            SafetyHarnessSystem.Instance?.ConfigureCheckpoint(rp, GetLaunchYaw(), 377.0f, () =>
            {
                DetachRiderFromTrolley(false);
                ResetTrolleyToStart();
                _state = RideState.WaitingAtLaunch;
                _simGrabLatched = false;
            });
        }

        public Vector3 GetLaunchPosition()
        {
            if (t3Start != null) return t3Start.position;
            if (launchPlatform != null)
            {
                Bounds b = GetRendererBounds(launchPlatform);
                return new Vector3(b.center.x, b.max.y + 0.04f, b.center.z);
            }
            return new Vector3(24.5f, 400.05f, 88f);
        }

        private float GetLaunchYaw()
        {
            if (_cableHorizDir.sqrMagnitude > 0.01f)
                return Mathf.Atan2(_cableHorizDir.x, _cableHorizDir.z) * Mathf.Rad2Deg;
            return t3Start != null ? t3Start.eulerAngles.y : 0f;
        }

        public void PlacePlayerAtLaunch()
        {
            PlayerRig.Instance?.TeleportFeetTo(GetLaunchPosition(), GetLaunchYaw());
        }

        private void ResetTrolleyToStart()
        {
            _currentS = _trolleyStartS;
            _currentSpeed = 0f;
            _rideElapsedSeconds = 0f;
            _brakeAudioPlayed = false;

            if (t3TrolleyStart != null && trolley != null)
            {
                trolley.position = t3TrolleyStart.position;
                trolley.rotation = _trolleyRestWorldRot;
            }
            else if (trolley != null && _trolleyRestWorldPos != Vector3.zero)
            {
                trolley.position = _trolleyRestWorldPos;
                trolley.rotation = _trolleyRestWorldRot;
            }
            if (handlebar != null && trolley != null)
            {
                handlebar.position = trolley.position + _barOffsetFromTrolley;
                handlebar.rotation = _barRestWorldRot;
            }
        }

        private void Update()
        {
            if (_state == RideState.Idle || _state == RideState.Completed || _paused) return;

            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            // While a fall / harness recovery plays out, the task waits (no re-grab mid-fall).
            if (SafetyHarnessSystem.Instance != null && SafetyHarnessSystem.Instance.IsRecovering) return;

            _totalTaskSeconds += Time.deltaTime;

            bool holdingBar = CheckHoldingHandlebar(rig);

            switch (_state)
            {
                case RideState.WaitingAtLaunch:
                    UpdateWaitingAtLaunch(rig, holdingBar);
                    break;
                case RideState.HoldingCountdown:
                    UpdateLaunchCountdown(rig, holdingBar);
                    break;
                case RideState.Riding:
                case RideState.Braking:
                    UpdateZiplinePhysics(rig, holdingBar);
                    break;
                case RideState.LandedWaitFinish:
                    UpdateWaitFinish(rig);
                    break;
            }
        }

        private bool CheckHoldingHandlebar(PlayerRig rig)
        {
            bool holding = ReadHoldingHandlebar(rig);

            // Visible grip: while riding, both hand models are shown closed round the bar whatever the input path
            // (magnetic grips already pin each snapped hand; this also covers the simulator latch and XR grab).
            if (magneticHands != null)
            {
                bool riding = _state == RideState.Riding || _state == RideState.Braking || _state == RideState.HoldingCountdown;
                Vector3 barCenter = handlebar != null ? GetRendererBounds(handlebar).center : EvaluateCablePoint(_currentS) + Vector3.down * 0.9f;
                magneticHands.SetBar(barCenter, _cableRightAxis, handlebar);
                magneticHands.SetForcedHold(rig, riding && holding);
            }
            return holding;
        }

        private bool ReadHoldingHandlebar(PlayerRig rig)
        {
            if (Keyboard.current != null && (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.gKey.wasPressedThisFrame))
            {
                // Clean simulator toggle so developer can ride ~40s hands-free OR tap again to test mid-ride release!
                _simGrabLatched = !_simGrabLatched;
            }

            bool twoControllers = HasTwoPhysicalControllers();
            if (twoControllers && magneticHands != null)
            {
                // Magnetic grips: each hand snaps onto the bar when it is close and its grip is squeezed,
                // and stays on (model glued to the bar) until that grip button is released.
                ReadGrips(out bool leftGrip, out bool rightGrip);
                Vector3 barCenter = handlebar != null ? GetRendererBounds(handlebar).center : EvaluateCablePoint(_currentS) + Vector3.down * 0.9f;
                magneticHands.SetBar(barCenter, _cableRightAxis, handlebar);
                magneticHands.Tick(rig, leftGrip, rightGrip);
                bool riding = _state == RideState.Riding || _state == RideState.Braking;
                return magneticHands.BothSnapped || (riding && _simGrabLatched);
            }
            if (twoControllers)
            {
                bool grips = AreBothGripsPressed();
                bool grabbedBoth = _handlebarInteractable != null && _handlebarInteractable.interactorsSelecting.Count >= 2;
                if (_state == RideState.WaitingAtLaunch || _state == RideState.HoldingCountdown)
                {
                    Vector3 barPos = handlebar != null ? GetRendererBounds(handlebar).center : EvaluateCablePoint(_trolleyStartS) + Vector3.down * 0.9f;
                    bool handsNearBar = rig.IsWithinReach(barPos, 1.85f, 1.1f);
                    return handsNearBar && (grips || grabbedBoth);
                }
                return grips || grabbedBoth || _simGrabLatched;
            }

            // Desktop / single-controller Simulator fallback
            if (_simGrabLatched)
            {
                if (_state == RideState.WaitingAtLaunch)
                {
                    Vector3 barPos = handlebar != null ? GetRendererBounds(handlebar).center : EvaluateCablePoint(_trolleyStartS) + Vector3.down * 0.9f;
                    if (!rig.IsWithinReach(barPos, 2.5f, 1.5f)) _simGrabLatched = false;
                }
                return _simGrabLatched;
            }

            bool anyGripOrSelect = _handlebarInteractable != null && _handlebarInteractable.isSelected;
            return anyGripOrSelect;
        }

        private void UpdateWaitingAtLaunch(PlayerRig rig, bool holdingBar)
        {
            if (holdingBar)
            {
                _countdownRemaining = config != null ? config.launchCountdownSeconds : 1.2f;
                _state = RideState.HoldingCountdown;
                rig.Pulse(0.25f, 0.1f);
            }
        }

        private void UpdateLaunchCountdown(PlayerRig rig, bool holdingBar)
        {
            if (!holdingBar)
            {
                _state = RideState.WaitingAtLaunch;
                return;
            }

            bool pastLaunchEdge = false;
            if (launchEdgeMark != null)
            {
                Vector3 edgePos = GetRendererBounds(launchEdgeMark).center;
                float past = Vector3.Dot(rig.FeetPosition - edgePos, _cableHorizDir);
                pastLaunchEdge = past > -0.2f;
            }

            _countdownRemaining -= Time.deltaTime;
            if (pastLaunchEdge || _countdownRemaining <= 0f)
            {
                BeginCableRide(rig);
            }
        }

        private void BeginCableRide(PlayerRig rig)
        {
            _state = RideState.Riding;
            _currentS = _trolleyStartS;
            _currentSpeed = 2.2f;
            _rideElapsedSeconds = 0f;
            _releaseGraceTimer = 0f;
            _windHapticTimer = 0.25f;
            _brakeAudioPlayed = false;
            if (_guideRing != null) _guideRing.Hide();

            // Attach player cleanly under T3_Handlebar (zero camera roll, light comfort vignette)
            SyncTrolleyVisuals(_currentS, EvaluateCableSlope(_currentS));
            rig.SetLocomotionEnabled(false);
            rig.SuppressHeightCalibration = true;
            rig.PlaceFeetAt(_hangPivot.position, GetLaunchYaw());
            rig.AttachTo(_hangPivot);

            SafetyHarnessSystem.Instance?.SetMonitoring(false);
            if (config != null && config.enableComfortVignette)
                TherapyAudioController.Instance?.SetVignetteTarget(config.ziplineVignetteIntensity);
            TherapyAudioController.Instance?.SetExposureLevel(0.95f);
        }

        private void UpdateZiplinePhysics(PlayerRig rig, bool holdingBar)
        {
            // Letting go of the bar (even ONE hand): over the destination building = drop onto its roof,
            // anywhere else = a real fall (camera falls with you, scream), then back to the launch platform.
            if (!holdingBar)
            {
                _releaseGraceTimer += Time.deltaTime;
                if (_releaseGraceTimer >= letGoGraceSeconds)
                {
                    _simGrabLatched = false;
                    OnRiderLetGo(rig);
                    return;
                }
            }
            else
            {
                _releaseGraceTimer = 0f;
            }

            float dt = Time.deltaTime;
            _rideElapsedSeconds += dt;

            float g = 9.81f;
            float mu = config != null ? config.wheelFriction : 0.02f;
            // Exact calibrated drag per unit mass (0.22 kg/m / 80 kg = 0.00275 m^-1) matching Spec 40s / 12 m/s / 5.4 m/s table
            float mass = config != null ? Mathf.Max(30f, config.riderMassKg) : 80f;
            float dragPerKg = config != null ? (config.airDragCoeff / mass) * 0.355f : 0.00275f;
            float minPreBrake = config != null ? config.minPreBrakeSpeed : 4.9f;

            float slope = EvaluateCableSlope(_currentS);
            float invLen = 1f / Mathf.Sqrt(1f + slope * slope);
            float sinDown = -slope * invLen;
            float cosSlope = invLen;

            if (_state == RideState.Riding)
            {
                float accel = g * sinDown - mu * g * cosSlope - dragPerKg * _currentSpeed * _currentSpeed;
                _currentSpeed = Mathf.Max(0.5f, _currentSpeed + accel * dt);

                // Near the slight upward curve (t > 0.78), keep realistic momentum above minPreBrake (~5.4 m/s into brake)
                if (_currentS > _cableLength * 0.72f && _currentSpeed < minPreBrake)
                    _currentSpeed = Mathf.MoveTowards(_currentSpeed, minPreBrake, dt * 1.5f);

                _currentS += _currentSpeed * cosSlope * dt;

                if (_currentS >= _brakeStartS)
                {
                    _state = RideState.Braking;
                    float stopSpan = Mathf.Clamp(_brakeStopS - _currentS, 6.0f, 8.0f);
                    _brakeDecelRate = (_currentSpeed * _currentSpeed) / (2f * stopSpan);
                    if (!_brakeAudioPlayed)
                    {
                        _brakeAudioPlayed = true;
                        TherapyAudioController.Instance?.PlayZipBrake(trolley != null ? trolley.position : EvaluateCablePoint(_currentS));
                    }
                    rig.Pulse(0.45f, 0.25f);
                }
            }
            else // RideState.Braking
            {
                _currentSpeed = Mathf.Max(0f, _currentSpeed - _brakeDecelRate * dt);
                _currentS = Mathf.Min(_brakeStopS, _currentS + _currentSpeed * dt);

                if (_currentSpeed <= 0.12f || _currentS >= _brakeStopS - 0.05f)
                {
                    ArriveOnLandingDeck(rig);
                    return;
                }
            }

            SyncTrolleyVisuals(_currentS, slope);
            TherapyAudioController.Instance?.SetZiplineIntensity(Mathf.Clamp01(_currentSpeed / 12.5f));

            // Gentle wind rush haptic flutter proportional to zipline velocity
            _windHapticTimer -= dt;
            if (_windHapticTimer <= 0f && _currentSpeed > 3.5f)
            {
                float amp = Mathf.Clamp01((_currentSpeed - 3f) / 11f) * 0.14f;
                rig.Pulse(amp, 0.08f);
                _windHapticTimer = 0.24f;
            }
        }

        private void SyncTrolleyVisuals(float s, float slope)
        {
            Vector3 cablePt = EvaluateCablePoint(s);
            float pitchDeg = -Mathf.Atan(slope) * Mathf.Rad2Deg;
            float deltaPitchDeg = pitchDeg - _trolleyStartSlopeDeg;

            Quaternion horizLook = Quaternion.LookRotation(_cableHorizDir, Vector3.up);

            if (trolley != null)
            {
                trolley.position = cablePt + Vector3.up * _trolleyHeightOffsetFromCable;
                // Preserve original FBX rest orientation (-90 X etc.) while pitching smoothly along cable sag
                trolley.rotation = Quaternion.AngleAxis(deltaPitchDeg, _cableRightAxis) * _trolleyRestWorldRot;
            }
            if (handlebar != null)
            {
                Vector3 barWorld = trolley != null
                    ? trolley.position + _barOffsetFromTrolley
                    : (cablePt + Vector3.up * (_trolleyHeightOffsetFromCable - 0.9f));
                handlebar.position = barWorld;
                handlebar.rotation = Quaternion.AngleAxis(deltaPitchDeg * 0.45f, _cableRightAxis) * _barRestWorldRot;
            }
            if (_hangPivot != null)
            {
                float footOffset = config != null ? config.hangFootOffsetBelowBar : 1.75f;
                Vector3 barPos = handlebar != null ? handlebar.position : (cablePt + Vector3.up * -0.9f);
                _hangPivot.position = barPos - Vector3.up * footOffset;
                // CRITICAL VR COMFORT RULE: ZERO camera roll/pitch on _hangPivot!
                _hangPivot.rotation = horizLook;
            }
        }

        private void OnRiderLetGo(PlayerRig rig)
        {
            bool overRoof = TryFindDismountPoint(rig, out Vector3 roofPoint);
            if (!overRoof && _state == RideState.Braking)
            {
                // In the spring brake you are always over the landing deck.
                roofPoint = GetLandingDeckFloorPosition();
                overRoof = true;
            }
            if (overRoof)
            {
                // Early dismount over the destination roof: land right there, never back at the launch.
                Debug.Log("[Task3Zipline] Let go above the destination building: dismounting onto the roof.");
                ArriveOnLandingDeck(rig, roofPoint);
                return;
            }

            Debug.Log("[Task3Zipline] Let go over open air: fall.");
            magneticHands?.ReleaseAll();
            TherapyAudioController.Instance?.SetZiplineIntensity(0f);
            TherapyAudioController.Instance?.SetVignetteTarget(0f);
            SafetyHarnessSystem harness = SafetyHarnessSystem.Instance;
            if (harness != null)
            {
                // Checkpoint is still the launch platform (ConfigureLaunchHarness): its callback resets the trolley.
                harness.TriggerFallDeath("Let go of the zipline bar mid-ride");
                _state = RideState.WaitingAtLaunch;
            }
            else
            {
                DetachRiderFromTrolley(true);
                ResetTrolleyToStart();
                PlacePlayerAtLaunch();
                _state = RideState.WaitingAtLaunch;
            }
        }

        /// <summary>
        /// True when the rider hangs above the DESTINATION building's roof: solid ground a short drop below the
        /// feet, near the landing deck, and in the second half of the cable (never the launch building).
        /// </summary>
        private bool TryFindDismountPoint(PlayerRig rig, out Vector3 roofPoint)
        {
            roofPoint = Vector3.zero;
            if (_currentS < _cableLength * 0.5f) return false;

            Vector3 finish = GetLandingDeckFloorPosition();
            Vector3 feet = rig.FeetPosition;
            float dx = feet.x - finish.x, dz = feet.z - finish.z;
            if (dx * dx + dz * dz > dismountRadius * dismountRadius) return false;

            RaycastHit[] hits = Physics.RaycastAll(feet + Vector3.up * 0.3f, Vector3.down, dismountMaxDrop + 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform t = hits[i].collider.transform;
                if (rig.RigRoot != null && t.IsChildOf(rig.RigRoot)) continue;
                if (IsZiplineHardware(t)) continue;
                if (hits[i].distance < best) { best = hits[i].distance; roofPoint = hits[i].point; found = true; }
            }
            return found;
        }

        private bool IsZiplineHardware(Transform t)
        {
            return (trolley != null && t.IsChildOf(trolley)) || (handlebar != null && t.IsChildOf(handlebar))
                || (ziplineCable != null && t.IsChildOf(ziplineCable)) || (springBrake != null && t.IsChildOf(springBrake));
        }

        private void ArriveOnLandingDeck(PlayerRig rig) => ArriveOnLandingDeck(rig, GetLandingDeckFloorPosition());

        private void ArriveOnLandingDeck(PlayerRig rig, Vector3 deckLand)
        {
            _state = RideState.LandedWaitFinish;
            _currentSpeed = 0f;
            _simGrabLatched = false;

            TherapyAudioController.Instance?.SetZiplineIntensity(0f);
            TherapyAudioController.Instance?.SetVignetteTarget(0f);
            TherapyAudioController.Instance?.SetExposureLevel(0.25f);

            DetachRiderFromTrolley(true);
            rig.TeleportFeetTo(deckLand, GetLaunchYaw());
            rig.Pulse(0.35f, 0.15f);
            ShowGuideRingAt(GetLandingDeckFloorPosition(), new Color(0.14f, 0.85f, 0.45f, 0.72f));
            SafetyHarnessSystem.Instance?.ConfigureCheckpoint(deckLand, GetLaunchYaw(), 377.0f);
            SafetyHarnessSystem.Instance?.SetMonitoring(true);
        }

        private void DetachRiderFromTrolley(bool restoreLocomotion)
        {
            magneticHands?.ReleaseAll();
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null) return;
            if (rig.IsAttached) rig.Detach();
            rig.SuppressHeightCalibration = false;
            if (restoreLocomotion) rig.SetLocomotionEnabled(true);
        }

        private Vector3 GetLandingDeckFloorPosition()
        {
            if (t3Finish != null) return t3Finish.position;
            if (landingDeck != null)
            {
                Bounds b = GetRendererBounds(landingDeck);
                return new Vector3(b.center.x, 380.74f, b.center.z);
            }
            Vector3 endCable = EvaluateCablePoint(_brakeStopS);
            return new Vector3(endCable.x, 380.74f, endCable.z);
        }

        private void UpdateWaitFinish(PlayerRig rig)
        {
            Vector3 finishPos = GetLandingDeckFloorPosition();
            Vector3 feet = rig.FeetPosition;
            float dx = feet.x - finishPos.x;
            float dz = feet.z - finishPos.z;
            if (dx * dx + dz * dz < 4.5f * 4.5f && Mathf.Abs(feet.y - finishPos.y) < 3.0f)
            {
                CompleteZipline();
            }
        }

        private void CompleteZipline()
        {
            if (_state == RideState.Completed) return;
            _state = RideState.Completed;
            if (_guideRing != null) _guideRing.Hide();
            SafetyHarnessSystem.Instance?.SetMonitoring(false);
            TherapyAudioController.Instance?.PlayFlagGrab(GetLandingDeckFloorPosition());
            PlayerRig.Instance?.Pulse(0.6f, 0.25f);
            ZiplineCompleted?.Invoke(this);
        }

        private void ShowGuideRingAt(Vector3 worldPos, Color c)
        {
            if (_guideRing == null)
            {
                GameObject ringGo = new GameObject("T3_GuideRing");
                ringGo.transform.SetParent(transform, false);
                _guideRing = ringGo.AddComponent<MarkerVisual>();
                _guideRing.Configure(MarkerVisual.MarkerStyle.FloorRing, c, 1.8f);
            }
            _guideRing.transform.position = worldPos + Vector3.up * 0.03f;
            _guideRing.SetColor(c);
            if (!_guideRing.IsVisible) _guideRing.Show();
        }

        private static bool HasTwoPhysicalControllers()
        {
            s_Left.Clear();
            s_Right.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, s_Left);
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, s_Right);
            return s_Left.Count > 0 && s_Right.Count > 0;
        }

        private static void ReadGrips(out bool left, out bool right)
        {
            s_Left.Clear();
            s_Right.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, s_Left);
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, s_Right);
            left = right = false;
            for (int i = 0; i < s_Left.Count; i++)
                if (s_Left[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool l) && l) left = true;
            for (int i = 0; i < s_Right.Count; i++)
                if (s_Right[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool r) && r) right = true;
        }

#if UNITY_EDITOR
        public void EditorSetMagneticHands(ZiplineMagneticHands hands) { magneticHands = hands; }
#endif

        private static bool AreBothGripsPressed()
        {
            s_Left.Clear();
            s_Right.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, s_Left);
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, s_Right);
            bool lg = false, rg = false;
            for (int i = 0; i < s_Left.Count; i++)
                if (s_Left[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool l) && l) lg = true;
            for (int i = 0; i < s_Right.Count; i++)
                if (s_Right[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool r) && r) rg = true;
            return lg && rg;
        }

        private static Bounds GetRendererBounds(Transform t)
        {
            Renderer r = t.GetComponentInChildren<Renderer>(true);
            return r != null ? r.bounds : new Bounds(t.position, Vector3.one);
        }
    }
}
