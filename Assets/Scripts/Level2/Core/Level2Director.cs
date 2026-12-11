using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Master Level 2 Exposure Therapy Director orchestrating the full Spec sequence:
    /// Elevator Lift (G -> 25 -> 50 -> 75 -> Roof) -> Task 1 (Plank Maze)
    /// -> Task 2 (Crumbling Bridge) -> Task 3 (Zipline), including Fear Ratings before/after
    /// every task, Difficulty selection, Results screens, Rewards, Safe Room pauses, and JSON logging.
    /// </summary>
    public class Level2Director : MonoBehaviour
    {
        public enum Stage
        {
            None,
            LiftRide,
            Task1PreFear,
            Task1Active,
            Task1PostFear,
            Task1Results,
            Task2Difficulty,
            Task2PreFear,
            Task2Active,
            Task2PostFear,
            Task2Results,
            Task3PreFear,
            Task3Active,
            Task3PostFear,
            Task3Results,
            AllComplete
        }

        [Header("Config & Core Controllers")]
        [SerializeField] private HeightExposureConfig config;
        [SerializeField] private ElevatorShaftSync elevator;
        [SerializeField] private Task1PlankMaze task1;
        [SerializeField] private Task2CrumblingBridge task2;
        [SerializeField] private Task3Zipline task3;
        [Tooltip("End-of-mission celebration and the hand-off to Level02 (scene object).")]
        [SerializeField] private SkylineCompletionCelebration celebration;

        [Header("Flow Options")]
        [Tooltip("ON = spawn directly in Ground Lobby and ride lift G -> Roof (Spec flow). OFF = start directly on Roof for quick testing.")]
        [SerializeField] private bool startWithLiftRide = true;

        private SafetyHarnessSystem _harness;
        private SafeRoomButton _safeButton;
        private SessionDataLogger _logger;
        private TherapyAudioController _audio;
        private FearRatingPanel _fearPanel;
        private DifficultySelectorPanel _diffPanel;
        private TaskResultsPanel _resultsPanel;
        /// <summary>
        /// How to open the safe room, worded for the device in use: Quest controller buttons on a headset,
        /// the keyboard key in the Unity simulator.
        /// </summary>
        public static bool HeadsetActive => UnityEngine.XR.XRSettings.isDeviceActive; // false in the XR Device Simulator
        public static string SafeKeys => HeadsetActive ? "press B or Y" : "press F9";
        public static string SafeRoomLongHint => HeadsetActive
            ? "Need a break? Press B or Y (top button on either controller) for the safe room."
            : "Need a break? Press F9 for the safe room (B or Y on Quest).";

        private TaskHudPanel _hud;

        private Stage _stage = Stage.None;
        private int _fearBefore;
        private int _fearAfter;
        private BridgeDifficulty _chosenDifficulty = BridgeDifficulty.Easy;
        private int _totalCoinsEarned;
        private float _activeTaskFinalTime;
        private int _activeTaskFalls;
        private int _activeTaskStars;
        private int _activeTaskCoins;
        private string _activeTaskBadge;
        private bool _arrivedFromLevel1;
        private int _carriedCourage;

        public Stage CurrentStage => _stage;
        public int TotalCoins => _totalCoinsEarned;

        private void Awake()
        {
            if (config == null) config = ScriptableObject.CreateInstance<HeightExposureConfig>();

            if (elevator == null) elevator = FindAnyObjectByType<ElevatorShaftSync>();
            if (task1 == null) task1 = FindAnyObjectByType<Task1PlankMaze>();
            if (task2 == null) task2 = FindAnyObjectByType<Task2CrumblingBridge>();
            if (task3 == null) task3 = FindAnyObjectByType<Task3Zipline>();
            if (celebration == null) celebration = FindAnyObjectByType<SkylineCompletionCelebration>(FindObjectsInactive.Include);

            task1?.SetConfig(config);
            task2?.SetConfig(config);
            task3?.SetConfig(config);

            _logger = FindAnyObjectByType<SessionDataLogger>() ?? gameObject.AddComponent<SessionDataLogger>();
            _audio = TherapyAudioController.EnsureInScene(config);
            _harness = SafetyHarnessSystem.EnsureInScene(config);
            _safeButton = SafeRoomButton.EnsureInScene();
            _fearPanel = FearRatingPanel.EnsureInScene();
            _diffPanel = DifficultySelectorPanel.EnsureInScene();
            _resultsPanel = TaskResultsPanel.EnsureInScene();
            _hud = TaskHudPanel.EnsureInScene();

            DisableLegacyLevel1();
        }

        private void DisableLegacyLevel1()
        {
            // If Level-02 scene carried over [Level1], disable legacy Level1Director so Level2Director runs cleanly.
            Level1Director legacy = FindAnyObjectByType<Level1Director>();
            if (legacy != null) legacy.enabled = false;
        }

        private void OnEnable()
        {
            if (elevator != null) elevator.ArrivedAtRoof += OnLiftArrivedAtRoof;
            if (task1 != null)
            {
                task1.FlagGrabbed += OnTask1FlagGrabbed;
                task1.ReturnedToMainRoof += OnTask1ReturnedToRoof;
            }
            if (task2 != null) task2.BridgeCompleted += OnTask2Completed;
            if (task3 != null) task3.ZiplineCompleted += OnTask3Completed;

            if (_safeButton != null)
            {
                _safeButton.EnteredSafeRoom += OnEnteredSafeRoom;
                _safeButton.ExitedSafeRoom += OnExitedSafeRoom;
                _safeButton.RestartRequested += OnRestartCurrentTaskFromSafeRoom;
            }
        }

        private void OnDisable()
        {
            if (elevator != null) elevator.ArrivedAtRoof -= OnLiftArrivedAtRoof;
            if (task1 != null)
            {
                task1.FlagGrabbed -= OnTask1FlagGrabbed;
                task1.ReturnedToMainRoof -= OnTask1ReturnedToRoof;
            }
            if (task2 != null) task2.BridgeCompleted -= OnTask2Completed;
            if (task3 != null) task3.ZiplineCompleted -= OnTask3Completed;

            if (_safeButton != null)
            {
                _safeButton.EnteredSafeRoom -= OnEnteredSafeRoom;
                _safeButton.ExitedSafeRoom -= OnExitedSafeRoom;
                _safeButton.RestartRequested -= OnRestartCurrentTaskFromSafeRoom;
            }
        }

        private IEnumerator Start()
        {
            _arrivedFromLevel1 = LevelProgress.ConsumePendingLevel2Intro();
            _carriedCourage = LevelProgress.LastLevel1Courage > 0
                ? LevelProgress.LastLevel1Courage
                : LevelProgress.BestCourage;

            GameObject curtain = CreateFadeCurtain(out Material curtainMat);

            // Give PlayerRig a brief moment to settle XR Origin height under cover of the black curtain
            yield return new WaitForSeconds(0.25f);

            if (startWithLiftRide && elevator != null)
            {
                BeginLiftStage();
            }
            else
            {
                elevator?.InstantMoveToRoof();
                BeginTask1Flow();
            }

            if (curtain != null)
            {
                float elapsed = 0f;
                const float fadeDuration = 1.05f;
                while (elapsed < fadeDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / fadeDuration));
                    if (curtainMat != null) MaterialUtil.SetColor(curtainMat, new Color(0f, 0f, 0f, alpha));
                    yield return null;
                }
                Destroy(curtain);
                if (curtainMat != null) Destroy(curtainMat);
            }

            if (_arrivedFromLevel1)
            {
                _audio?.PlayUiClick();
            }
        }

        private static GameObject CreateFadeCurtain(out Material mat)
        {
            mat = null;
            Transform head = PlayerRig.Instance != null ? PlayerRig.Instance.Head : (Camera.main != null ? Camera.main.transform : null);
            if (head == null) return null;

            Shader s = Shader.Find("Universal Render Pipeline/Unlit")
                       ?? Shader.Find("Unlit/Color")
                       ?? Shader.Find("Standard");
            if (s == null) return null;

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Level2EntryFadeCurtain (runtime)";
            Collider col = quad.GetComponent<Collider>();
            if (col != null) Destroy(col);
            quad.transform.SetParent(head, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 0.25f);
            quad.transform.localRotation = Quaternion.identity;
            quad.transform.localScale = new Vector3(2.6f, 2.6f, 1f);

            Renderer r = quad.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            mat = new Material(s);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = 4000;
            MaterialUtil.SetColor(mat, Color.black);
            r.sharedMaterial = mat;
            return quad;
        }

        private void BeginLiftStage()
        {
            _stage = Stage.LiftRide;
            elevator.BeginLobbyPhase();
            PlayerRig.Instance?.TeleportFeetTo(elevator.GetGroundLobbySpawnWorld(), 90f);
            string introBody = _arrivedFromLevel1
                ? "Welcome to Skyline Mission Part 2! Step into the glowing lift ring and press Ride to roof (400 m)" + FearExposure.UI.InputHints.Pick(".", " or E.")
                : "Step into the glowing lift ring and press Ride to roof (400 m)" + FearExposure.UI.InputHints.Pick(".", " or E.");
            string footer = _carriedCourage > 0
                ? $"Level 1 courage: {_carriedCourage}  ·  Safe room: {SafeKeys}"
                : SafeRoomLongHint;
            _hud.SetText(
                "Part 2: Skyline Glass Lift",
                introBody,
                footer,
                0f,
                Level2WorldUIFactory.AccentCyan);
        }

        private void OnLiftArrivedAtRoof()
        {
            if (_stage != Stage.LiftRide) return;
            BeginTask1Flow();
        }

        // ------------------------------------------------------------------ TASK 1

        private void BeginTask1Flow()
        {
            _stage = Stage.Task1PreFear;
            task1?.PlacePlayerAtCheckpoint(0);
            _hud.SetVisible(false);

            _fearPanel.ShowPrompt("Before Task 1: Rooftop Plank Maze", 3, val =>
            {
                _fearBefore = val;
                StartTask1Active();
            });
        }

        private float _hudRefreshTimer;

        private void StartTask1Active()
        {
            _stage = Stage.Task1Active;
            _harness.ResetTaskFalls();
            _hudRefreshTimer = 0f;
            task1.BeginTask();
            _hud.SetText(
                "Task 1: Rooftop Plank Maze",
                task1.CurrentStepLabel,
                $"Checkpoints on every roof  ·  Safe room: {SafeKeys}",
                0f,
                Level2WorldUIFactory.AccentAmber);
        }

        private void Update()
        {
            _hudRefreshTimer -= Time.deltaTime;
            if (_hudRefreshTimer > 0f) return;
            _hudRefreshTimer = 0.1f;

            if (_stage == Stage.LiftRide && elevator != null && !elevator.HasArrivedAtRoof)
            {
                string inst = elevator.IsRiding
                    ? $"Ascending Floor {elevator.CurrentFloorLabel} ({Mathf.RoundToInt(elevator.CurrentAltitudeMeters)}m / 400m) — Look out over the skyline!"
                    : (elevator.PlayerIsInsideCab
                        ? FearExposure.UI.InputHints.Pick("You're in the lift. Point at Ride to roof (400 m) and pull the trigger, or touch it.", "You're in the lift. Click Ride to roof (400 m) or press E.")
                        : "Step inside the glass elevator cab (cyan ring) to begin your ascent.");
                string liftFooter = (!elevator.IsRiding && _carriedCourage > 0)
                    ? $"Level 1 courage: {_carriedCourage}  ·  Safe room: {SafeKeys}"
                    : $"Tip: keep your knees soft  ·  Safe room: {SafeKeys}";
                _hud.SetText(
                    $"Glass Skyline Lift • Floor {elevator.CurrentFloorLabel}",
                    inst,
                    liftFooter,
                    elevator.RideProgress01,
                    Level2WorldUIFactory.AccentCyan);
            }
            else if (_stage == Stage.Task1Active && task1 != null && task1.IsRunning && !task1.IsFlagGrabbed)
            {
                _hud.SetText(
                    $"Task 1: Plank Maze ({task1.ElapsedSeconds:F1}s)",
                    task1.CurrentStepLabel,
                    $"Falls {_harness.TaskFallCount}  ·  Coins {task1.CoinsCollected}/{task1.TotalCoins}  ·  Safe room: {SafeKeys}",
                    task1.NormalizedProgress,
                    Level2WorldUIFactory.AccentAmber);
            }
            else if (_stage == Stage.Task2Active && task2 != null && task2.IsRunning)
            {
                _hud.SetText(
                    $"Task 2: Crumbling Bridge ({task2.CurrentDifficulty})",
                    "Keep moving smoothly! Look ahead toward the far deck as slats drop behind you.",
                    $"Time: {task2.ElapsedSeconds:F1}s  |  Falls: {_harness.TaskFallCount}  |  Coins: {task2.CoinsCollected}",
                    task2.NormalizedProgress,
                    Level2WorldUIFactory.AccentEmerald);
            }
            else if (_stage == Stage.Task3Active && task3 != null)
            {
                string prompt = task3.State switch
                {
                    Task3Zipline.RideState.WaitingAtLaunch => FearExposure.UI.InputHints.Pick("Stand in the gold ring. Raise BOTH hands up to the bar above you, then squeeze and HOLD both grip buttons - your hands lock onto the bar.", "Stand in the gold ring. Raise both hands to the bar and hold both grip buttons (or press G)."),
                    Task3Zipline.RideState.HoldingCountdown => "Keep BOTH grip buttons held! Launching across the skyline...",
                    Task3Zipline.RideState.Riding => $"Keep BOTH grips held - letting go means falling. Only let go once you are above the landing roof.  {task3.CurrentSpeedMps * 3.6f:F0} km/h",
                    Task3Zipline.RideState.Braking => "Spring brake! Keep holding until you stop - or let go now, you are above the roof.",
                    Task3Zipline.RideState.LandedWaitFinish => "Awesome ride! Step forward onto the green FINISH ring.",
                    _ => ""
                };
                Color barColor = task3.State == Task3Zipline.RideState.Braking
                    ? Level2WorldUIFactory.AccentAmber
                    : Level2WorldUIFactory.AccentCyan;
                _hud.SetText(
                    $"Task 3: 375m Zipline ({task3.NormalizedProgress * 100f:F0}%)",
                    prompt,
                    $"Time {task3.ElapsedSeconds:F1} s  ·  Falls {_harness.TaskFallCount}  ·  Safe room: {SafeKeys}",
                    task3.NormalizedProgress,
                    barColor);
            }
        }

        private void OnTask1FlagGrabbed(Task1PlankMaze t1)
        {
            if (_stage != Stage.Task1Active) return;

            _activeTaskFinalTime = t1.ElapsedSeconds;
            _activeTaskFalls = _harness.TaskFallCount;
            _activeTaskStars = t1.CalculateStars(_activeTaskFalls);
            _activeTaskCoins = t1.CoinsCollected + _activeTaskStars * 10;
            _totalCoinsEarned += _activeTaskCoins;
            _activeTaskBadge = "Sky Walker";

            _hud.SetText(
                "Flag Captured!",
                "Walk into B4's green stair-hut ring (or complete the check-in panel) to return to the main roof!",
                "Badge Unlocked: Sky Walker",
                1f,
                Level2WorldUIFactory.AccentEmerald);

            _stage = Stage.Task1PostFear;
            _fearPanel.ShowPrompt("After Task 1: Rooftop Plank Maze", _fearBefore, val =>
            {
                _fearAfter = val;
                var rec = _logger.SaveTaskRecord("Task 1: Rooftop Plank Maze", "Standard", _activeTaskFinalTime, _activeTaskFalls, _fearBefore, _fearAfter, _activeTaskStars, _activeTaskCoins, _activeTaskBadge);
                _stage = Stage.Task1Results;
                _hud.SetVisible(false);
                _resultsPanel.Show(rec, "Return to Roof (Task 2)", () =>
                {
                    StartCoroutine(ReturnAndBeginTask2Routine());
                }, () =>
                {
                    task1.StopTask();
                    BeginTask1Flow();
                });
            });
        }

        private void OnTask1ReturnedToRoof(Task1PlankMaze t1)
        {
            // If player walked into the B4 stair hut right away while HUD shown, proceed cleanly if on results or transition
            if (_stage == Stage.Task1Active)
            {
                _stage = Stage.Task2Difficulty;
                BeginTask2Flow();
            }
        }

        private IEnumerator ReturnAndBeginTask2Routine()
        {
            if (task1 != null)
            {
                yield return task1.ReturnToMainRoofRoutine();
                task1.StopTask();
            }
            BeginTask2Flow();
        }

        // ------------------------------------------------------------------ TASK 2

        private void BeginTask2Flow()
        {
            _stage = Stage.Task2Difficulty;
            task2?.PlacePlayerAtRespawn();
            _hud.SetVisible(false);

            _diffPanel.Show(config != null ? config.defaultDifficulty : BridgeDifficulty.Easy, diff =>
            {
                _chosenDifficulty = diff;
                _stage = Stage.Task2PreFear;
                _fearPanel.ShowPrompt($"Before Task 2: Crumbling Bridge ({diff})", 4, val =>
                {
                    _fearBefore = val;
                    StartTask2Active();
                });
            });
        }

        private void StartTask2Active()
        {
            _stage = Stage.Task2Active;
            _harness.ResetTaskFalls();
            task2.BeginTask(_chosenDifficulty);
        }

        private void OnTask2Completed(Task2CrumblingBridge t2)
        {
            if (_stage != Stage.Task2Active) return;

            _activeTaskFinalTime = t2.ElapsedSeconds;
            _activeTaskFalls = _harness.TaskFallCount;
            _activeTaskStars = t2.CalculateStars(_activeTaskFalls);
            _activeTaskCoins = t2.CoinsCollected + _activeTaskStars * 15;
            _totalCoinsEarned += _activeTaskCoins;
            _activeTaskBadge = t2.GetBadgeEarned(_activeTaskFalls);

            _stage = Stage.Task2PostFear;
            _hud.SetVisible(false);
            _fearPanel.ShowPrompt($"After Task 2: Crumbling Bridge ({t2.CurrentDifficulty})", _fearBefore, val =>
            {
                _fearAfter = val;
                var rec = _logger.SaveTaskRecord("Task 2: Crumbling Bridge", t2.CurrentDifficulty.ToString(), _activeTaskFinalTime, _activeTaskFalls, _fearBefore, _fearAfter, _activeTaskStars, _activeTaskCoins, _activeTaskBadge);
                _stage = Stage.Task2Results;
                _resultsPanel.Show(rec, "Walk On to Task 3", () =>
                {
                    // Seamless walk-on transition right on Near_04 deck with zero scene reload!
                    BeginTask3Flow(false);
                }, () =>
                {
                    t2.StopTask();
                    BeginTask2Flow();
                });
            });
        }

        // ------------------------------------------------------------------ TASK 3

        private void BeginTask3Flow(bool teleportToStart)
        {
            _stage = Stage.Task3PreFear;
            _hud.SetVisible(false);
            if (teleportToStart) task3?.PlacePlayerAtLaunch();

            _fearPanel.ShowPrompt("Before Task 3: 375m Zipline", 5, val =>
            {
                _fearBefore = val;
                StartTask3Active(teleportToStart);
            });
        }

        private void StartTask3Active(bool teleportToStart)
        {
            _stage = Stage.Task3Active;
            _harness.ResetTaskFalls();
            task3.BeginTask(teleportToStart);
        }

        private void OnTask3Completed(Task3Zipline t3)
        {
            if (_stage != Stage.Task3Active) return;

            _activeTaskFinalTime = t3.ElapsedSeconds;
            _activeTaskFalls = _harness.TaskFallCount;
            _activeTaskStars = t3.CalculateStars(_activeTaskFalls);
            _activeTaskCoins = 30 + _activeTaskStars * 20;
            _totalCoinsEarned += _activeTaskCoins;
            _activeTaskBadge = "Zipline Hero";

            _stage = Stage.Task3PostFear;
            _hud.SetVisible(false);
            _fearPanel.ShowPrompt("After Task 3: Zipline Descent", _fearBefore, val =>
            {
                _fearAfter = val;
                var rec = _logger.SaveTaskRecord("Task 3: Zipline", "375m Ride", _activeTaskFinalTime, _activeTaskFalls, _fearBefore, _fearAfter, _activeTaskStars, _activeTaskCoins, _activeTaskBadge);
                _stage = Stage.Task3Results;
                _resultsPanel.Show(rec, "Finish Session", () =>
                {
                    _stage = Stage.AllComplete;
                    string summary = BuildSessionCompletionSummary();
                    if (celebration != null)
                    {
                        _hud.SetVisible(false);
                        celebration.Show(summary, BuildBadgeLine(), $"Skyline Mission: {_totalCoinsEarned} coins");
                    }
                    else
                    {
                        _hud.SetText(
                            "All 3 Skyline Tasks Complete!",
                            summary,
                            $"Logs saved: {_logger.LogFilePath}",
                            1f,
                            Level2WorldUIFactory.AccentEmerald);
                    }
                }, () =>
                {
                    t3.StopTask();
                    BeginTask3Flow(true);
                });
            });
        }

        // ------------------------------------------------------------------ SAFE ROOM HANDLERS

        private void OnEnteredSafeRoom()
        {
            if (_stage == Stage.Task1Active) task1?.PauseTask(true);
            else if (_stage == Stage.Task2Active) task2?.PauseTask(true);
            else if (_stage == Stage.Task3Active) task3?.PauseTask(true);
            _hud.SetVisible(false);
        }

        private void OnExitedSafeRoom()
        {
            if (_stage == Stage.Task1Active) { task1?.PauseTask(false); _hud.SetVisible(true); }
            else if (_stage == Stage.Task2Active) { task2?.PauseTask(false); _hud.SetVisible(true); }
            else if (_stage == Stage.Task3Active) { task3?.PauseTask(false); _hud.SetVisible(true); }
        }

        private void OnRestartCurrentTaskFromSafeRoom()
        {
            if (_stage == Stage.Task1Active || _stage == Stage.Task1PreFear || _stage == Stage.Task1PostFear)
            {
                task1?.StopTask();
                BeginTask1Flow();
            }
            else if (_stage == Stage.Task2Active || _stage == Stage.Task2Difficulty || _stage == Stage.Task2PreFear || _stage == Stage.Task2PostFear)
            {
                task2?.StopTask();
                BeginTask2Flow();
            }
            else if (_stage == Stage.Task3Active || _stage == Stage.Task3PreFear || _stage == Stage.Task3PostFear)
            {
                task3?.StopTask();
                BeginTask3Flow(true);
            }
            else
            {
                elevator?.InstantMoveToRoof();
                BeginTask1Flow();
            }
        }

        private string BuildBadgeLine()
        {
            var records = _logger != null ? _logger.Records : null;
            if (records == null || records.Count == 0) return "Badges: Sky Walker  •  Zipline Hero";
            System.Text.StringBuilder sb = new System.Text.StringBuilder("Badges: ");
            int count = Mathf.Min(3, records.Count);
            for (int i = records.Count - count; i < records.Count; i++)
            {
                if (string.IsNullOrEmpty(records[i].badge)) continue;
                if (sb.Length > 8) sb.Append("  •  ");
                sb.Append(records[i].badge);
            }
            return sb.ToString();
        }

        private string BuildSessionCompletionSummary()
        {
            var records = _logger != null ? _logger.Records : null;
            if (records == null || records.Count == 0)
                return $"Total Coins Earned: {_totalCoinsEarned}\nYou conquered the Rooftop Maze, Crumbling Bridge & 375m Zipline!";

            int count = Mathf.Min(3, records.Count);
            int stars = 0;
            int totalDrop = 0;
            for (int i = records.Count - count; i < records.Count; i++)
            {
                stars += records[i].stars;
                totalDrop += (records[i].fearBefore - records[i].fearAfter);
            }
            string avgDrop = totalDrop > 0 ? $"-{totalDrop / (float)count:F1}" : (totalDrop == 0 ? "0.0" : $"+{-totalDrop / (float)count:F1}");
            return $"Coins: {_totalCoinsEarned}  |  Stars: {stars}/{count * 3}  |  Avg Fear Change: {avgDrop}\nOutstanding courage across all 3 heights!";
        }
    }
}
