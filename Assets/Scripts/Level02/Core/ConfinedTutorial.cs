using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// The Level02 briefing room: a warm, safe room where the player is greeted, learns every control by doing it
    /// once (walk, turn, duck, crawl, flashlight, grab, press, wrist HUD, pause), is told how to pass the level,
    /// picks Calm/Full, and walks out through the door into Section 1.
    /// Teach-by-doing, one action per station, success feedback after each, and a skip for returning players.
    /// All stations are scene objects built by Level 02 > Build Scene.
    /// </summary>
    public class ConfinedTutorial : MonoBehaviour
    {
        [Header("Room")]
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private ZoneVolume moveRing;
        [SerializeField] private Transform turnTarget;
        [SerializeField] private ZoneVolume duckDone;
        [SerializeField] private ZoneVolume crawlDone;
        [SerializeField] private Transform flashlightTarget;
        [SerializeField] private Renderer flashlightTargetRenderer;
        [SerializeField] private XRGrabInteractable grabItem;
        [SerializeField] private WorldButton pressButton;
        [SerializeField] private ZoneVolume exitZone;
        [SerializeField] private Transform exitDoorLeaf;
        [SerializeField] private Vector3 exitDoorOpenOffset = new Vector3(0f, 0f, 1.1f);
        [Tooltip("One highlight object per station, in step order (move, turn, duck, crawl, light, grab, press). Shown while that step is active.")]
        [SerializeField] private GameObject[] stationHighlights = new GameObject[0];

        [Header("Shared systems")]
        [SerializeField] private ConfinedDialog dialog;
        [SerializeField] private InstructionPanel instructions;
        [SerializeField] private ConfinedWristHud wristHud;
        [SerializeField] private Flashlight flashlight;
        [SerializeField] private AudioSource sfx;
        [SerializeField] private AudioClip successClip;
        [SerializeField] private AudioClip doorClip;

        [Header("Pacing")]
        [Tooltip("After this many seconds on one step, offer to skip it.")]
        [SerializeField] private float offerSkipAfter = 40f;

        public Transform SpawnPoint => spawnPoint;
        public bool PlayerAtDoor { get; private set; }
        public bool Running { get; private set; }
        /// <summary>True when the player did the practice this visit (they are then standing by the exit door).</summary>
        public bool Practised { get; private set; }

        private enum Step { Move, Turn, Duck, Crawl, Light, Grab, Press, Wrist }
        private const int StepCount = 8;

        private bool _stepDone;
        private bool _skipStep;
        private bool _grabbed;
        private bool _pressed;
        private float _holdTimer;
        private Vector3 _doorClosedPos;
        private Color _targetBase;
        private Material _targetMat;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (exitDoorLeaf != null) _doorClosedPos = exitDoorLeaf.localPosition;
            if (flashlightTargetRenderer != null)
            {
                _targetMat = flashlightTargetRenderer.material;
                _targetBase = _targetMat.HasProperty(EmissionId) ? _targetMat.GetColor(EmissionId) : Color.black;
            }
            SetHighlight(-1);
        }

        private void OnEnable()
        {
            if (grabItem != null) grabItem.selectEntered.AddListener(OnGrab);
            if (pressButton != null) pressButton.Pressed += OnPress;
        }

        private void OnDisable()
        {
            if (grabItem != null) grabItem.selectEntered.RemoveListener(OnGrab);
            if (pressButton != null) pressButton.Pressed -= OnPress;
        }

        private void OnDestroy()
        {
            if (_targetMat != null) Destroy(_targetMat);
        }

        private void OnGrab(UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs _) { _grabbed = true; }
        private void OnPress() { _pressed = true; }

        // ------------------------------------------------------------------ flow

        /// <summary>
        /// Greets the player and runs the briefing. onReadyForMode is called when the player should pick
        /// Calm/Full (the director shows that choice). Returns immediately; the flow runs as a coroutine.
        /// </summary>
        public void Run(bool arrivedFromSkyline, string skylineSummary, Action onReadyForMode)
        {
            StopAllCoroutines();
            StartCoroutine(Flow(arrivedFromSkyline, skylineSummary, onReadyForMode));
        }

        private IEnumerator Flow(bool arrived, string summary, Action onReadyForMode)
        {
            Running = true;
            PlayerAtDoor = false;
            Practised = false;
            bool returning = LevelProgress.ConfinedTutorialDone;

            string hello = arrived
                ? "<b>Well done on the Skyline Mission!</b>" + (string.IsNullOrEmpty(summary) ? "" : "  <size=80%>(" + summary + ")</size>") + "\n\n"
                : "";
            bool? doTutorial = null;
            dialog.Show("Welcome to Level 2",
                hello +
                "<b>Fear Of Confined Spaces.</b> After a tunnel collapse, you have to find your own way out: through a narrowing " +
                "corridor, flooded tunnels, an old bunker and a damaged tunnel, up to the exit and the evacuation truck.\n\n" +
                "This room is safe. Let's practise the controls first (about 2 minutes).",
                returning ? new[] { "Start practice", "Skip, I know the controls" } : new[] { "Start practice", "Skip" },
                new Action[] { () => doTutorial = true, () => doTutorial = false });
            while (doTutorial == null) yield return null;

            if (doTutorial.Value)
            {
                yield return Practice();
                Practised = true;
                LevelProgress.ConfinedTutorialDone = true;
            }

            yield return HowToPass();
            SetHighlight(-1);
            onReadyForMode?.Invoke();
            Running = false;
        }

        private IEnumerator Practice()
        {
            PlayerRig.Instance?.SetMovementEnabled(true, true);
            for (int i = 0; i < StepCount; i++)
            {
                Step step = (Step)i;
                _stepDone = false; _skipStep = false; _grabbed = false; _pressed = false; _holdTimer = 0f;
                SetHighlight(i);
                string text = Instruction(step);
                Say(text, (i + 1) + "/" + StepCount);
                float start = Time.time;
                bool offered = false;
                while (!_stepDone && !_skipStep)
                {
                    _stepDone = Check(step);
#if UNITY_EDITOR
                    // XR Device Simulator testing: N skips a practice step.
                    if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.nKey.wasPressedThisFrame) _skipStep = true;
#endif
                    if (!offered && Time.time - start > offerSkipAfter && !dialog.Visible)
                    {
                        offered = true;
                        dialog.Show("Need a hand?", text + "\n\nYou can keep trying, or skip this one.",
                            new[] { "Keep trying", "Skip this step" },
                            new Action[] { () => { }, () => _skipStep = true });
                    }
                    yield return null;
                }
                if (dialog.Visible) dialog.Hide();
                if (_stepDone) Success(step);
                yield return new WaitForSeconds(_stepDone ? 1.2f : 0.2f);
            }
            SetHighlight(-1);

            bool ok = false;
            dialog.Show("Pause and safe room",
                FearExposure.UI.InputHints.Pick("Press the <b>MENU</b> button on your left controller at any time.\n", "Press the <b>MENU</b> button on your left controller at any time (Esc in the simulator).\n") +
                "You can resume, restart the section, or go to the <b>safe room</b>, a quiet room like this one.\n\n" +
                "Nothing in this level can hurt you, and pausing is never a failure.",
                new[] { "Got it" }, new Action[] { () => ok = true });
            while (!ok) yield return null;
        }

        private IEnumerator HowToPass()
        {
            bool ok = false;
            dialog.Show("How to get out",
                "<b>1 Corridor</b>: follow the amber floor strip, crawl the duct.   <b>2 Tunnels</b>: find 5 batteries for the bunker door (timer).\n" +
                "<b>3 Bunker</b>: power the generator, take the fuse, crack the code from the clues, pull the lever.\n" +
                "<b>4 Damaged tunnel</b>: crawl, climb the <b>yellow</b> holds, watch your oxygen (timer).   <b>5 Exit</b>: green EXIT signs, push the bar.\n\n" +
                "If a timer runs out you restart that section, never the whole level. Lost for a while? A light will show the way.",
                new[] { "I'm ready" }, new Action[] { () => ok = true });
            while (!ok) yield return null;
        }

        /// <summary>After the mode is chosen: open the door and wait until the player walks into the doorway.</summary>
        public IEnumerator OpenExitAndWait()
        {
            PlayerRig.Instance?.SetMovementEnabled(true, true);
            if (sfx != null && doorClip != null) sfx.PlayOneShot(doorClip, 0.8f);
            Say("The door is open. Walk through it when you are ready.", "Go");
            if (exitDoorLeaf != null)
            {
                Vector3 to = _doorClosedPos + exitDoorOpenOffset;
                float t = 0f;
                while (t < 1.4f)
                {
                    t += Time.deltaTime;
                    exitDoorLeaf.localPosition = Vector3.Lerp(_doorClosedPos, to, Mathf.SmoothStep(0f, 1f, t / 1.4f));
                    yield return null;
                }
            }
            while (exitZone != null && !exitZone.PlayerInside) yield return null;
            PlayerAtDoor = true;
            if (instructions != null) instructions.Hide();
        }

        /// <summary>Puts the room back as it was (door shut, item on the table) for the next visit.</summary>
        public void ResetRoom()
        {
            if (exitDoorLeaf != null) exitDoorLeaf.localPosition = _doorClosedPos;
            SetHighlight(-1);
        }

        /// <summary>Stops the briefing at once (editor F6 skip).</summary>
        public void Abort()
        {
            StopAllCoroutines();
            Running = false;
            ResetRoom();
            if (instructions != null) instructions.Hide();
        }

        // ------------------------------------------------------------------ steps

        private static string Instruction(Step s)
        {
            switch (s)
            {
                case Step.Move: return "<b>Walk</b>: push the LEFT thumbstick to walk to the glowing ring.";
                case Step.Turn: return "<b>Turn</b>: turn around with the RIGHT thumbstick (or just turn your body) and look at the sign on the back wall.";
                case Step.Duck: return "<b>Duck</b>: go under the yellow beam. Crouch for real, or click the RIGHT thumbstick. In low places your view also lowers by itself.";
                case Step.Crawl: return "<b>Crawl</b>: go through the small tunnel. Push the thumbstick, or hold BOTH grip buttons and pull your hands back.";
                case Step.Light: return "<b>Flashlight</b>: your LEFT hand holds a torch that never runs out. Point it at the mark in the dark corner.";
                case Step.Grab: return "<b>Grab</b>: pick up the battery on the table. Reach for it and hold the GRIP button (or point at it and grip).";
                case Step.Press: return "<b>Press</b>: press the green button. Point at it and pull the TRIGGER, or push it with your hand.";
                default: return "<b>Wrist</b>: turn your LEFT wrist toward your face, like a watch. Your goal, timer and oxygen are shown there.";
            }
        }

        private bool Check(Step s)
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null) return false;
            switch (s)
            {
                case Step.Move: return moveRing != null && moveRing.PlayerInside;
                case Step.Turn: return Held(LookingAt(rig.Head, turnTarget, 0.93f), 0.5f);
                case Step.Duck: return duckDone != null && duckDone.PlayerInside;
                case Step.Crawl: return crawlDone != null && crawlDone.PlayerInside;
                case Step.Light:
                {
                    Transform beam = flashlight != null ? flashlight.transform : rig.LeftHand;
                    bool on = LookingAt(beam, flashlightTarget, 0.97f);
                    if (_targetMat != null && _targetMat.HasProperty(EmissionId))
                        _targetMat.SetColor(EmissionId, on ? new Color(1f, 0.8f, 0.3f) * 2.5f : _targetBase);
                    return Held(on, 0.6f);
                }
                case Step.Grab: return _grabbed;
                case Step.Press: return _pressed;
                default:
                {
                    if (wristHud == null || rig.Head == null) return Held(true, 1.5f);
                    Transform w = wristHud.transform;
                    Vector3 toWrist = w.position - rig.Head.position;
                    bool facing = toWrist.magnitude < 0.75f && Vector3.Dot(w.forward, toWrist.normalized) > 0.55f;
                    return Held(facing, 0.8f);
                }
            }
        }

        private static bool LookingAt(Transform from, Transform target, float minDot)
        {
            if (from == null || target == null) return false;
            Vector3 d = target.position - from.position;
            return d.sqrMagnitude > 0.0001f && Vector3.Dot(from.forward, d.normalized) >= minDot;
        }

        private bool Held(bool condition, float seconds)
        {
            _holdTimer = condition ? _holdTimer + Time.deltaTime : 0f;
            return _holdTimer >= seconds;
        }

        private void Success(Step s)
        {
            if (sfx != null && successClip != null) sfx.PlayOneShot(successClip, 0.7f);
            PlayerRig.Instance?.Pulse(0.3f, 0.12f);
            string[] praise = { "Nice!", "Good.", "That's it.", "Well done.", "Perfect." };
            if (instructions != null) instructions.Show(praise[(int)s % praise.Length], 1.2f);
        }

        private void Say(string text, string progress)
        {
            if (instructions != null) instructions.Show(text);
            if (wristHud != null) wristHud.SetObjective("Practice " + progress);
        }

        private void SetHighlight(int index)
        {
            if (stationHighlights == null) return;
            for (int i = 0; i < stationHighlights.Length; i++)
                if (stationHighlights[i] != null) stationHighlights[i].SetActive(i == index);
        }

#if UNITY_EDITOR
        public void EditorConfigure(Transform spawn, ZoneVolume move, Transform turn, ZoneVolume duck, ZoneVolume crawl,
            Transform lightTarget, Renderer lightTargetRenderer, XRGrabInteractable grab, WorldButton press, ZoneVolume exit,
            Transform doorLeaf, Vector3 doorOffset, GameObject[] highlights, ConfinedDialog d, InstructionPanel ip,
            ConfinedWristHud hud, Flashlight fl, AudioSource src, AudioClip success, AudioClip door)
        {
            spawnPoint = spawn; moveRing = move; turnTarget = turn; duckDone = duck; crawlDone = crawl;
            flashlightTarget = lightTarget; flashlightTargetRenderer = lightTargetRenderer; grabItem = grab; pressButton = press;
            exitZone = exit; exitDoorLeaf = doorLeaf; exitDoorOpenOffset = doorOffset; stationHighlights = highlights;
            dialog = d; instructions = ip; wristHud = hud; flashlight = fl; sfx = src; successClip = success; doorClip = door;
        }
#endif
    }
}
