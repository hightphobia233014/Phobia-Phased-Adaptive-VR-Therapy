using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Level02 "Fear Of Confined Spaces" game flow: start screen (claustrophobia warning + Calm/Full),
    /// Narrowing Corridor -> Tunnel Network -> The Bunker -> Damaged Tunnel -> Exit, section timers,
    /// failure + restart from the section checkpoint, pause / leave-to-safe-room, lost-player hints,
    /// and the final results with therapy titles. Lives on the [Level02] root.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class ConfinedDirector : MonoBehaviour
    {
        public static ConfinedDirector Current { get; private set; }

        [Header("Sections (in play order)")]
        [SerializeField] private ConfinedSection[] sections = new ConfinedSection[0];

        [Header("Systems")]
        [SerializeField] private InstructionPanel instructions;
        [SerializeField] private FadeOverlay fade;
        [SerializeField] private ConfinedDialog dialog;
        [SerializeField] private ConfinedWristHud wristHud;
        [SerializeField] private ScreenTint whiteout;
        [SerializeField] private ConfinedInventory inventory;
        [SerializeField] private Transform safeRoomPoint;
        [SerializeField] private string menuSceneName = "1 Start Scene";
        [Tooltip("Briefing room: greeting, controls practice and how-to-pass. Empty = start straight in Section 1.")]
        [SerializeField] private ConfinedTutorial tutorial;

        [Header("Comfort / pacing")]
        [SerializeField] private float lostHintSeconds = 180f;
        [SerializeField] private float fadeSeconds = 0.6f;

        [Header("Input (pause + keyboard testing)")]
        [SerializeField] private InputAction pauseAction = new InputAction("Pause", InputActionType.Button);
        [SerializeField] private InputAction skipSectionAction = new InputAction("SkipSection (editor F6)", InputActionType.Button);

        public IntensityMode Mode { get; private set; } = IntensityMode.Full;
        public SectionId CurrentSection { get; private set; } = SectionId.NarrowingCorridor;
        public bool Running { get; private set; }
        public bool Paused { get; private set; }
        public bool Busy { get; private set; }
        public float SectionTimeLeft { get; private set; }
        public bool SectionTimed { get; private set; }
        public ConfinedSessionStats Stats { get; } = new ConfinedSessionStats();
        public InstructionPanel Instructions => instructions;
        public FadeOverlay Fade => fade;
        public string CurrentObjective { get; private set; } = "";
        /// <summary>True while the player rests in the safe room: section timers, oxygen and failures are on hold.</summary>
        public bool InSafeRoom => _inSafeRoom;

        public event Action<SectionId> SectionStarted;
        public event Action<SectionId> SectionRestarted;
        public event Action<IntensityMode> ModeChosen;

        private float _sectionStart;
        private float _sessionStart;
        private float _lastProgress;
        private bool _hintShown;
        private bool _inSafeRoom;
        private Vector3 _returnPos;
        private float _returnYaw;
        private readonly List<ISectionResettable> _resettables = new List<ISectionResettable>();

        private void Awake()
        {
            Current = this;
            if (pauseAction.bindings.Count == 0)
            {
                pauseAction.AddBinding("<XRController>{LeftHand}/menuButton");
                pauseAction.AddBinding("<Keyboard>/escape");
            }
            if (skipSectionAction.bindings.Count == 0) skipSectionAction.AddBinding("<Keyboard>/f6");
        }

        private void OnEnable() { pauseAction.Enable(); skipSectionAction.Enable(); }
        private void OnDisable() { pauseAction.Disable(); skipSectionAction.Disable(); }
        private void OnDestroy() { if (Current == this) Current = null; Time.timeScale = 1f; }

        private IEnumerator Start()
        {
            Time.timeScale = 1f;
            MonoBehaviour[] all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);
            for (int i = 0; i < all.Length; i++)
                if (all[i] is ISectionResettable r) _resettables.Add(r);

            if (fade != null) fade.SetAlpha(1f);
            yield return null; // let PlayerRig settle the XR Origin height
            bool briefing = tutorial != null && tutorial.SpawnPoint != null && PlayerRig.Instance != null;
            if (briefing)
            {
                // Start in the briefing room; Section 1 stays hidden until the player walks out of the door.
                PlayerRig.Instance.TeleportFeetTo(tutorial.SpawnPoint.position, tutorial.SpawnPoint.eulerAngles.y);
                for (int i = 0; i < sections.Length; i++) if (sections[i] != null) sections[i].SetNearby(false);
            }
            else
            {
                ConfinedSection s1 = GetSection(SectionId.NarrowingCorridor);
                if (s1 != null && s1.Checkpoint != null && PlayerRig.Instance != null)
                    PlayerRig.Instance.TeleportFeetTo(s1.Checkpoint.position, s1.Checkpoint.eulerAngles.y);
                UpdateCulling(SectionId.NarrowingCorridor);
            }

            for (int i = 0; i < sections.Length; i++)
            {
                ConfinedSection s = sections[i];
                if (s != null && s.EntryZone != null)
                {
                    SectionId sid = s.Id;
                    s.EntryZone.Entered += () => OnEntryZone(sid);
                }
            }

            PlayerRig.Instance?.SetMovementEnabled(false, true);
            if (briefing && FallDeath.Instance != null) MoveFallRespawnTo(tutorial.SpawnPoint);
            bool fromSkyline = LevelProgress.ConsumePendingConfinedIntro(out string skylineSummary);
            if (fade != null) yield return fade.StartFade(0f, 1f);
            if (briefing) tutorial.Run(fromSkyline, skylineSummary, ShowStartScreen);
            else ShowStartScreen();
        }

        // ------------------------------------------------------------------ start screen

        private void ShowStartScreen()
        {
            if (dialog == null) { BeginGame(IntensityMode.Full); return; }
            dialog.Show("Fear Of Confined Spaces",
                "<b>Claustrophobia warning.</b> This level puts you in narrow corridors, pipes and cracks in the dark.\n" +
                "You can pause at any time (the Menu button on your left controller) and leave to the safe room. Nothing will touch you.\n\n" +
                "<b>Calm</b>: no jump scares, softer music, more time.   <b>Full</b>: the experience as designed.",
                new[] { "Calm", "Full" },
                new Action[] { () => BeginGame(IntensityMode.Calm), () => BeginGame(IntensityMode.Full) });
        }

        private void BeginGame(IntensityMode mode)
        {
            Mode = mode;
            Stats.intensity = mode.ToString();
            ModeChosen?.Invoke(mode);
            if (tutorial != null && tutorial.SpawnPoint != null && !Running) { StartCoroutine(LeaveBriefingRoutine()); return; }
            _sessionStart = Time.time;
            Running = true;
            SectionId first = ResumeSection();
            if (first != SectionId.NarrowingCorridor) TeleportToCheckpoint(first);
            RestoreResumeInventory(first);
            PlayerRig.Instance?.SetMovementEnabled(true, true);
            StartSection(first);
        }

        /// <summary>The section saved by the last session (Continue), or Section 1.</summary>
        private SectionId ResumeSection()
        {
            int saved = LevelProgress.SavedConfinedSection;
            if (saved <= 0 || saved >= sections.Length || GetSection((SectionId)saved) == null) return SectionId.NarrowingCorridor;
            return (SectionId)saved;
        }

        /// <summary>Continue: items carried into the saved section come back; from the bunker on, enough batteries.</summary>
        private void RestoreResumeInventory(SectionId first)
        {
            if (inventory == null || first == SectionId.NarrowingCorridor) return;
            inventory.LoadSaved();
            if ((int)first >= (int)SectionId.Bunker) inventory.TopUpBatteries();
        }

        private void TeleportToCheckpoint(SectionId id)
        {
            UpdateCulling(id);
            ConfinedSection s = GetSection(id);
            if (s != null && s.Checkpoint != null) PlayerRig.Instance?.TeleportFeetTo(s.Checkpoint.position, s.Checkpoint.eulerAngles.y);
        }

        /// <summary>Mode chosen in the briefing room: the door opens, the player walks out, and Section 1 begins.</summary>
        private IEnumerator LeaveBriefingRoutine()
        {
            Busy = true;
            // After the practice the player stands by the door and walks out; after "Skip" they are still at the
            // spawn behind the beam and the tunnel, so they go straight through.
            SectionId first = ResumeSection();
            if (tutorial.Practised && first == SectionId.NarrowingCorridor) yield return tutorial.OpenExitAndWait();
            else if (instructions != null)
                instructions.Show(first == SectionId.NarrowingCorridor ? "Heading to Section 1..." : "Continuing at Section " + ((int)first + 1) + "...", 2.5f);
            PlayerRig.Instance?.SetMovementEnabled(false, true);
            if (fade != null) yield return fade.StartFade(1f, fadeSeconds);
            TeleportToCheckpoint(first);   // section colliders on before the player arrives
            tutorial.ResetRoom();
            RestoreResumeInventory(first);
            _sessionStart = Time.time;
            Running = true;
            Busy = false;
            StartSection(first);
            PlayerRig.Instance?.SetMovementEnabled(true, true);
            if (fade != null) yield return fade.StartFade(0f, 1f);
        }

        // ------------------------------------------------------------------ sections

        public ConfinedSection GetSection(SectionId id)
        {
            for (int i = 0; i < sections.Length; i++)
                if (sections[i] != null && sections[i].Id == id) return sections[i];
            return null;
        }

        private void OnEntryZone(SectionId id)
        {
            if (!Running || Busy) return;
            if ((int)id == (int)CurrentSection + 1) StartSection(id);
        }

        private void StartSection(SectionId id)
        {
            if (Running && id != CurrentSection && (int)id > 0)
                Stats.sectionSeconds[(int)CurrentSection] = Time.time - _sectionStart;

            CurrentSection = id;
            LevelProgress.SavedConfinedSection = (int)id;   // Continue on the start menu resumes here
            ConfinedSection s = GetSection(id);
            _sectionStart = Time.time;
            MarkProgress();
            UpdateCulling(id);
            if (inventory != null) inventory.Snapshot();
            for (int i = 0; i < _resettables.Count; i++)
                if (_resettables[i] != null && _resettables[i].Section == id) _resettables[i].CaptureSectionStart();

            float limit = s != null ? s.TimeLimit(Mode) : 0f;
            SectionTimed = limit > 0f;
            SectionTimeLeft = limit;
            if (s != null)
            {
                ConfinedAudio.Instance?.PlayMusic(s.Music);
                SetObjective(s.StartObjective);
                if (s.onSectionStarted != null) s.onSectionStarted.Invoke();
            }
            if (FallDeath.Instance != null && s != null && s.Checkpoint != null) MoveFallRespawnTo(s.Checkpoint);
            SectionStarted?.Invoke(id);
            Debug.Log("[Level02] Section started: " + id + (SectionTimed ? " (time limit " + limit + " s)" : ""));
        }

        private void UpdateCulling(SectionId current)
        {
            for (int i = 0; i < sections.Length; i++)
            {
                if (sections[i] == null) continue;
                int d = Mathf.Abs((int)sections[i].Id - (int)current);
                sections[i].SetNearby(d <= 1);
            }
        }

        private void MoveFallRespawnTo(Transform checkpoint)
        {
            // FallDeath (shared with Level 1) respawns at its option points: we keep one option, "Checkpoint",
            // whose transform follows the current section checkpoint.
            Transform p = FallDeath.Instance.RespawnPointNear(checkpoint.position.y);
            if (p != null && p != checkpoint) { p.position = checkpoint.position; p.rotation = checkpoint.rotation; }
        }

        /// <summary>Called by puzzles / pickups whenever the player achieves something (resets the lost timer).</summary>
        public void MarkProgress()
        {
            _lastProgress = Time.time;
            if (_hintShown)
            {
                _hintShown = false;
                GetSection(CurrentSection)?.ShowLostHint(false);
            }
        }

        public void SetObjective(string text, float seconds = 0f)
        {
            CurrentObjective = text;
            if (instructions != null && !string.IsNullOrEmpty(text)) instructions.Show(text, seconds);
            if (wristHud != null) wristHud.SetObjective(text);
        }

        public void Toast(string text, float seconds = 4f)
        {
            if (instructions != null) instructions.Show(text, seconds);
        }

        // ------------------------------------------------------------------ fail / restart

        /// <summary>Section failed (timer, 3 wrong codes, collapse, out of oxygen). Shows the fail panel.</summary>
        public void FailSection(string reason)
        {
            if (!Running || Busy || _inSafeRoom) return;
            StartCoroutine(FailRoutine(reason));
        }

        private IEnumerator FailRoutine(string reason)
        {
            Busy = true;
            Stats.sectionFails[(int)CurrentSection]++;
            PlayerRig.Instance?.SetMovementEnabled(false, true);
            ConfinedAudio.Instance?.DuckMusic(true);
            if (fade != null) yield return fade.StartFade(0.85f, fadeSeconds);
            bool chosen = false;
            if (dialog != null)
            {
                dialog.Show("Mission failed", reason + "\n\nTake a slow breath. You will restart this section from its checkpoint.",
                    new[] { "Try again" }, new Action[] { () => chosen = true });
                while (!chosen) yield return null;
            }
            yield return RestartRoutine();
        }

        private IEnumerator RestartRoutine()
        {
            if (fade != null) yield return fade.StartFade(1f, 0.25f);
            ConfinedSection s = GetSection(CurrentSection);
            if (inventory != null) inventory.RestoreSnapshot();
            for (int i = 0; i < _resettables.Count; i++)
                if (_resettables[i] != null && _resettables[i].Section == CurrentSection) _resettables[i].RestoreSectionStart();
            if (s != null && s.Checkpoint != null) PlayerRig.Instance?.TeleportFeetTo(s.Checkpoint.position, s.Checkpoint.eulerAngles.y);
            SectionTimeLeft = s != null ? s.TimeLimit(Mode) : 0f;
            _sectionStart = Time.time;
            MarkProgress();
            if (s != null)
            {
                SetObjective(s.StartObjective);
                if (s.onSectionRestarted != null) s.onSectionRestarted.Invoke();
            }
            SectionRestarted?.Invoke(CurrentSection);
            ConfinedAudio.Instance?.DuckMusic(false);
            PlayerRig.Instance?.SetMovementEnabled(true, true);
            if (fade != null) yield return fade.StartFade(0f, fadeSeconds);
            Busy = false;
        }

        public void RestartCurrentSection()
        {
            if (Busy) return;
            StartCoroutine(RestartWrapped());
        }

        private IEnumerator RestartWrapped()
        {
            Busy = true;
            yield return RestartRoutine();
        }

        // ------------------------------------------------------------------ pause / safe room

        private void Update()
        {
            if (pauseAction.WasPressedThisFrame()) TogglePause();
#if UNITY_EDITOR
            if (skipSectionAction.WasPressedThisFrame()) DebugSkipSection();
#endif
            if (!Running || Paused || Busy || _inSafeRoom) return;

            if (SectionTimed)
            {
                SectionTimeLeft -= Time.deltaTime;
                if (ConfinedAudio.Instance != null)
                    ConfinedAudio.Instance.Stress = Mathf.Max(ConfinedAudio.Instance.Stress * 0.98f, SectionTimeLeft < 60f ? 0.6f : 0f);
                if (SectionTimeLeft <= 0f)
                {
                    SectionTimeLeft = 0f;
                    FailSection(CurrentSection == SectionId.DamagedTunnel
                        ? "The tunnel collapsed before you got out."
                        : "Time ran out. The route was lost in the dark.");
                }
            }

            if (!_hintShown && Time.time - _lastProgress > lostHintSeconds)
            {
                _hintShown = true;
                GetSection(CurrentSection)?.ShowLostHint(true);
                Toast("Stuck? A light has come on where you need to go next. Walk toward it.", 6f);
            }
        }

        public void TogglePause()
        {
            if (!Running || Busy) return;
            if (Paused) { Resume(); return; }
            Paused = true;
            Time.timeScale = 0f;
            if (dialog == null) return;
            if (_inSafeRoom)
                dialog.Show("Paused", "You are in the safe room.", new[] { "Go back", "Stay" },
                    new Action[] { () => { Resume(); ReturnFromSafeRoom(); }, Resume });
            else
                dialog.Show("Paused", "Take your time. Nothing moves while you are paused.",
                    new[] { "Resume", "Restart section", "Leave to safe room", "Exit to menu" },
                    new Action[] { Resume, () => { Resume(); RestartCurrentSection(); }, () => { Resume(); GoToSafeRoom(); }, ExitToMenu });
        }

        public void Resume()
        {
            Paused = false;
            Time.timeScale = 1f;
            if (dialog != null) dialog.Hide();
        }

        public void GoToSafeRoom()
        {
            if (_inSafeRoom || safeRoomPoint == null || PlayerRig.Instance == null) return;
            StartCoroutine(SafeRoomRoutine(true));
        }

        public void ReturnFromSafeRoom()
        {
            if (!_inSafeRoom) return;
            StartCoroutine(SafeRoomRoutine(false));
        }

        private IEnumerator SafeRoomRoutine(bool enter)
        {
            Busy = true;
            PlayerRig rig = PlayerRig.Instance;
            if (fade != null) yield return fade.StartFade(1f, 0.5f);
            if (enter)
            {
                Stats.safeRoomVisits++;
                _returnPos = rig.FeetPosition;
                _returnYaw = rig.HeadYaw;
                UpdateCulling(SectionId.NarrowingCorridor);
                rig.TeleportFeetTo(safeRoomPoint.position, safeRoomPoint.eulerAngles.y);
                ConfinedAudio.Instance?.DuckMusic(true);
                _inSafeRoom = true;
                Toast("Safe room. Breathe slowly. Press the Menu button on your left controller when you want to go back.", 0f);
            }
            else
            {
                UpdateCulling(CurrentSection);
                rig.TeleportFeetTo(_returnPos, _returnYaw);
                ConfinedAudio.Instance?.DuckMusic(false);
                _inSafeRoom = false;
                SetObjective(CurrentObjective);
            }
            if (fade != null) yield return fade.StartFade(0f, 0.6f);
            Busy = false;
        }

        private void ExitToMenu()
        {
            Time.timeScale = 1f;
            if (Application.CanStreamedLevelBeLoaded(menuSceneName)) SceneManager.LoadScene(menuSceneName);
        }

        // ------------------------------------------------------------------ completion

        public void CompleteLevel()
        {
            if (!Running || Busy) return;
            StartCoroutine(CompleteRoutine());
        }

        private IEnumerator CompleteRoutine()
        {
            Busy = true;
            Running = false;
            Stats.sectionSeconds[(int)CurrentSection] = Time.time - _sectionStart;
            Stats.totalSeconds = Time.time - _sessionStart;
            if (inventory != null) Stats.medicinesUsed = inventory.MedicinesUsed;
            if (FallDeath.Instance != null) Stats.falls = FallDeath.Instance.Slips;
            Stats.ComputeScore();
            Stats.ComputeTitle();
            string log = Stats.Save();
            LevelProgress.UnlockLevel(3);
            LevelProgress.SavedConfinedSection = 0;   // finished: Continue starts the level from the top

            PlayerRig.Instance?.SetMovementEnabled(false, true);
            if (instructions != null) instructions.Hide();
            if (whiteout != null) yield return whiteout.FadeTo(1f, 2.5f);
            if (dialog != null)
            {
                dialog.Show("You made it out",
                    "<b>" + Stats.title + "</b>\nScore " + Stats.score + " / 1000\n\n" + Stats.BuildSummary() +
                    (log != null ? "\n<size=60%>Saved to " + log + "</size>" : ""),
                    new[] { "Play again", "Main menu" },
                    new Action[] { () => SceneManager.LoadScene(gameObject.scene.name), ExitToMenu });
            }
            if (whiteout != null) yield return whiteout.FadeTo(0.55f, 1.5f);
            Busy = false;
        }

#if UNITY_EDITOR
        private void DebugSkipSection()
        {
            if (!Running)
            {
                if (tutorial != null && tutorial.SpawnPoint != null)
                {
                    // F6 in the briefing room: skip the rest of the briefing and start Section 1 now.
                    StopAllCoroutines();
                    tutorial.Abort();
                    if (dialog != null) dialog.Hide();
                    Busy = false;
                    Mode = IntensityMode.Full;
                    Stats.intensity = Mode.ToString();
                    UpdateCulling(SectionId.NarrowingCorridor);
                    ConfinedSection first = GetSection(SectionId.NarrowingCorridor);
                    if (first != null && first.Checkpoint != null) PlayerRig.Instance?.TeleportFeetTo(first.Checkpoint.position, first.Checkpoint.eulerAngles.y);
                    if (fade != null) fade.SetAlpha(0f);
                    _sessionStart = Time.time;
                    Running = true;
                    PlayerRig.Instance?.SetMovementEnabled(true, true);
                    StartSection(SectionId.NarrowingCorridor);
                    return;
                }
                BeginGame(IntensityMode.Full); return;
            }
            int next = (int)CurrentSection + 1;
            if (next >= sections.Length) { CompleteLevel(); return; }
            ConfinedSection s = GetSection((SectionId)next);
            if (s != null && s.Checkpoint != null) PlayerRig.Instance?.TeleportFeetTo(s.Checkpoint.position, s.Checkpoint.eulerAngles.y);
            StartSection((SectionId)next);
        }

        public void EditorConfigure(ConfinedSection[] newSections, InstructionPanel ip, FadeOverlay f, ConfinedDialog d,
            ConfinedWristHud hud, ScreenTint white, ConfinedInventory inv, Transform safeRoom)
        {
            sections = newSections; instructions = ip; fade = f; dialog = d; wristHud = hud; whiteout = white;
            inventory = inv; safeRoomPoint = safeRoom;
        }

        public void EditorSetTutorial(ConfinedTutorial t) { tutorial = t; }
#endif
    }
}
