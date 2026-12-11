using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Content.Interaction;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 3 control room (design doc steps 4-8 and the fail-state table):
    ///  1. Entering the room slams the entrance shutter shut behind the player (red beacon, alarm).
    ///  2. Insert the MAIN FUSE -> PWR lamp lights, console screen wakes, the six buttons glow.
    ///  3. Type the code from the wall clues (3456) on the COMPUTER CONSOLE keypad. 3 wrong codes = mission failed.
    ///     The console then tells which colours to press: PURPLE, GREEN, ORANGE, BLUE.
    ///  4. Press the coloured buttons in that order. A wrong button flashes the lamps red, buzzes and resets the
    ///     sequence; 3 wrong buttons = mission failed.
    ///  5. Pull the MAIN SEAL lever (only works when the lamps are green): indicators go red -> green and the
    ///     SEALED moving wall slides open onto the cracked passage to Section 4.
    /// </summary>
    public class ControlRoomPuzzle : MonoBehaviour, ISectionResettable
    {
        [Header("Entry trap")]
        [SerializeField] private ZoneVolume roomZone;
        [SerializeField] private SlidingDoor entranceShutter;
        [SerializeField] private Light shutterBeacon;

        [Header("Power")]
        [SerializeField] private ItemSocket fuseSocket;
        [SerializeField] private Renderer powerLamp;

        [Header("Keypad console")]
        [SerializeField] private string code = "3456";
        [SerializeField] private int maxWrongCodes = 3;
        [SerializeField] private TMP_Text screenText;
        [SerializeField] private Button[] digitButtons = new Button[10];
        [SerializeField] private Button clearButton;
        [SerializeField] private Button enterButton;
        [SerializeField] private CanvasGroup keypadGroup;
        [SerializeField] private Image staticFace;
        [Tooltip("Extra screens (the computer monitor) that show the same text as the console.")]
        [SerializeField] private TMP_Text[] screenMirrors = new TMP_Text[0];
        [SerializeField] private string[] colourHex = { "#FF2A1F", "#2BE04A", "#2E7BFF", "#FFE11F", "#FF8A12", "#B23BFF" };

        [Header("Colour buttons")]
        [SerializeField] private WorldButton[] colourButtons = new WorldButton[6];
        [SerializeField] private string[] colourNames = { "RED", "GREEN", "BLUE", "YELLOW", "ORANGE", "PURPLE" };
        [Tooltip("Indexes into colourButtons, in the order they must be pressed (clues 3-6: PURPLE, GREEN, ORANGE, BLUE).")]
        [SerializeField] private int[] sequence = { 5, 1, 4, 2 };
        [SerializeField] private int maxWrongButtons = 3;
        [SerializeField] private Renderer[] feedbackLamps = new Renderer[6];

        [Header("Seal")]
        [SerializeField] private XRLever sealLever;
        [SerializeField] private Renderer[] indicators = new Renderer[3];
        [SerializeField] private SlidingDoor movingWall;
        [SerializeField] private AudioSource motorSource;

        public SectionId Section => SectionId.Bunker;

        private enum Stage { Locked, Powered, CodeOk, SequenceOk, Open }
        private Stage _stage;
        private bool _trapSprung;
        private int _wrongCodes, _wrongButtons, _seqIndex;
        private readonly StringBuilder _entry = new StringBuilder(8);
        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color LampOff = new Color(0.08f, 0.08f, 0.08f);
        private static readonly Color Red = new Color(1f, 0.08f, 0.05f);
        private static readonly Color Green = new Color(0.2f, 1f, 0.3f);
        private static readonly Color Amber = new Color(1f, 0.65f, 0.1f);

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < digitButtons.Length; i++)
            {
                int d = i;
                if (digitButtons[i] != null) digitButtons[i].onClick.AddListener(() => Digit(d));
            }
            if (clearButton != null) clearButton.onClick.AddListener(ClearEntry);
            if (enterButton != null) enterButton.onClick.AddListener(SubmitCode);
            for (int i = 0; i < colourButtons.Length; i++)
            {
                int idx = i;
                if (colourButtons[i] != null) colourButtons[i].Pressed += () => ColourPressed(idx);
            }
            if (fuseSocket != null) fuseSocket.onInserted.AddListener(PowerOn);
            if (roomZone != null) roomZone.Entered += OnEnteredRoom;
            if (sealLever != null) sealLever.onLeverActivate.AddListener(OnLever);
            ResetAll(false, false);
        }

        // ---------------------------------------------------------------- entry trap

        private void OnEnteredRoom()
        {
            if (_trapSprung || ConfinedDirector.Current == null || ConfinedDirector.Current.CurrentSection != SectionId.Bunker) return;
            _trapSprung = true;
            StartCoroutine(TrapRoutine());
        }

        private IEnumerator TrapRoutine()
        {
            ConfinedAudio a = ConfinedAudio.Instance;
            bool calm = ConfinedDirector.Current != null && ConfinedDirector.Current.Mode == IntensityMode.Calm;
            if (a != null) a.DuckMusic(true);
            yield return new WaitForSeconds(0.4f);
            if (entranceShutter != null) entranceShutter.Close();
            if (a != null && a.Bank != null)
            {
                a.PlayAt(a.Bank.metalSlam, entranceShutter != null ? entranceShutter.transform.position : transform.position, calm ? 0.6f : 1f, 3f);
                if (!calm) a.Play2D(a.Bank.stinger, 0.7f);
                a.PlayAt(a.Bank.alarm, transform.position, 0.5f, 3f);
            }
            if (shutterBeacon != null) shutterBeacon.enabled = true;
            PlayerRig.Instance?.Pulse(0.7f, 0.25f);
            ConfinedDirector.Current?.SetObjective(_stage == Stage.Locked
                ? "The shutter has sealed you in. Insert the MAIN FUSE into the INSERT FUSE socket on the console."
                : "The shutter has sealed you in. Enter the code on the COMPUTER CONSOLE.");
            yield return new WaitForSeconds(2.5f);
            if (a != null) a.DuckMusic(false);
        }

        // ---------------------------------------------------------------- power

        private void PowerOn()
        {
            if (_stage != Stage.Locked) return;
            _stage = Stage.Powered;
            SetLamp(powerLamp, Green, 3f);
            for (int i = 0; i < feedbackLamps.Length; i++) SetLamp(feedbackLamps[i], Amber, 0.6f);
            for (int i = 0; i < colourButtons.Length; i++)
                if (colourButtons[i] != null) { colourButtons[i].SetInteractable(true); colourButtons[i].SetAttention(false); }
            SetKeypad(true);
            Screen("POWER RESTORED\nENTER SEAL CODE:\n_ _ _ _");
            ConfinedDirector.Current?.SetObjective("Power is back. Read the clues on the walls (med bay, bunk room, storage) and type the code on the console.");
        }

        // ---------------------------------------------------------------- keypad

        private void Digit(int d)
        {
            if (_stage != Stage.Powered || _entry.Length >= code.Length) return;
            _entry.Append((char)('0' + d));
            Click();
            Screen("ENTER SEAL CODE:\n" + _entry.ToString().PadRight(code.Length, '_'));
        }

        private void ClearEntry()
        {
            if (_stage != Stage.Powered) return;
            _entry.Length = 0;
            Click();
            Screen("ENTER SEAL CODE:\n____");
        }

        private void SubmitCode()
        {
            if (_stage != Stage.Powered) return;
            ConfinedAudio a = ConfinedAudio.Instance;
            if (_entry.ToString() == code)
            {
                _stage = Stage.CodeOk;
                if (a != null && a.Bank != null) a.PlayAt(a.Bank.chime, transform.position, 1f, 2f);
                StringBuilder sb = new StringBuilder("CODE ACCEPTED\nPRESS IN ORDER:\n");
                for (int i = 0; i < sequence.Length; i++)
                {
                    if (i > 0) sb.Append("  ");
                    sb.Append(colourNames[sequence[i]]);
                }
                Screen(sb.ToString());
                SetKeypad(false);
                ConfinedDirector.Current?.MarkProgress();
                ConfinedDirector.Current?.SetObjective("The console shows the order. Press the coloured buttons: " + SequenceText() + ".");
                return;
            }
            _wrongCodes++;
            if (ConfinedDirector.Current != null) ConfinedDirector.Current.Stats.wrongCodes++;
            _entry.Length = 0;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.buzzerWrong, transform.position, 1f, 2f);
            StartCoroutine(FlashFace());
            int left = maxWrongCodes - _wrongCodes;
            if (left <= 0)
            {
                Screen("SEAL LOCKED\nTOO MANY ATTEMPTS");
                ConfinedDirector.Current?.FailSection("The console locked after " + maxWrongCodes + " wrong codes. The door will not open.");
                return;
            }
            Screen("WRONG CODE\n" + left + " ATTEMPT" + (left == 1 ? "" : "S") + " LEFT\nENTER SEAL CODE:\n____");
        }

        private IEnumerator FlashFace()
        {
            bool calm = ConfinedDirector.Current != null && ConfinedDirector.Current.Mode == IntensityMode.Calm;
            if (staticFace == null || calm) yield break;
            staticFace.enabled = true;   // a face-like shape in the static for one frame
            yield return null;
            yield return null;
            staticFace.enabled = false;
        }

        private string SequenceText()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < sequence.Length; i++) { if (i > 0) sb.Append(", "); sb.Append(colourNames[sequence[i]]); }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- colour buttons

        private void ColourPressed(int idx)
        {
            ConfinedAudio a = ConfinedAudio.Instance;
            if (_stage == Stage.Locked) return;                       // buttons do nothing until the fuse is in
            if (_stage == Stage.Powered)
            {
                ConfinedDirector.Current?.Toast("The buttons are armed but the console needs the code first.", 3f);
                return;
            }
            if (_stage != Stage.CodeOk) return;

            if (sequence[_seqIndex] == idx)
            {
                SetLamp(feedbackLamps[idx], Green, 2.5f);
                _seqIndex++;
                if (a != null && a.Bank != null) a.PlayAt(a.Bank.buttonClick, colourButtons[idx].transform.position, 1f, 1f);
                if (_seqIndex >= sequence.Length)
                {
                    _stage = Stage.SequenceOk;
                    for (int i = 0; i < feedbackLamps.Length; i++) SetLamp(feedbackLamps[i], Green, 2.5f);
                    if (a != null && a.Bank != null) a.PlayAt(a.Bank.chime, transform.position, 1f, 2f);
                    Screen("SEQUENCE ACCEPTED\nPULL THE MAIN SEAL LEVER");
                    ConfinedDirector.Current?.MarkProgress();
                    ConfinedDirector.Current?.SetObjective("All lamps are green. Grab the MAIN SEAL lever and pull it toward you.");
                }
                return;
            }

            _wrongButtons++;
            _seqIndex = 0;
            if (ConfinedDirector.Current != null) ConfinedDirector.Current.Stats.wrongButtons++;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.buzzerWrong, transform.position, 1f, 2f);
            StartCoroutine(FlashRed());
            int left = maxWrongButtons - _wrongButtons;
            if (left <= 0)
            {
                ConfinedDirector.Current?.FailSection("Three wrong buttons. The seal locked down.");
                return;
            }
            Screen("WRONG BUTTON - SEQUENCE RESET\n" + left + " MISTAKE" + (left == 1 ? "" : "S") + " LEFT\n" + SequenceText());
        }

        private IEnumerator FlashRed()
        {
            for (int k = 0; k < 3; k++)
            {
                for (int i = 0; i < feedbackLamps.Length; i++) SetLamp(feedbackLamps[i], Red, 3f);
                yield return new WaitForSeconds(0.18f);
                for (int i = 0; i < feedbackLamps.Length; i++) SetLamp(feedbackLamps[i], LampOff, 0f);
                yield return new WaitForSeconds(0.12f);
            }
            if (_stage == Stage.CodeOk) for (int i = 0; i < feedbackLamps.Length; i++) SetLamp(feedbackLamps[i], Amber, 0.6f);
        }

        // ---------------------------------------------------------------- lever + wall

        private void OnLever()
        {
            if (_stage != Stage.SequenceOk)
            {
                // the lever does nothing until all lamps are green: spring it back
                if (sealLever != null) sealLever.value = false;
                ConfinedDirector.Current?.Toast("The lever will not move. The console sequence is not complete.", 3f);
                return;
            }
            _stage = Stage.Open;
            StartCoroutine(OpenRoutine());
        }

        private IEnumerator OpenRoutine()
        {
            ConfinedAudio a = ConfinedAudio.Instance;
            for (int i = 0; i < indicators.Length; i++)
            {
                SetLamp(indicators[i], Green, 3f);
                if (a != null && a.Bank != null) a.PlayAt(a.Bank.relayClunk, indicators[i] != null ? indicators[i].transform.position : transform.position, 0.8f, 2f);
                yield return new WaitForSeconds(0.4f);
            }
            if (motorSource != null) motorSource.Play();
            if (movingWall != null) movingWall.Open();
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.airRush, movingWall != null ? movingWall.transform.position : transform.position, 0.8f, 3f);
            // the shutter behind the player stays shut: the only way is forward
            if (shutterBeacon != null) shutterBeacon.enabled = false;
            HorrorFX.Instance?.Shake(0.3f, 0.8f);
            ConfinedDirector.Current?.MarkProgress();
            ConfinedInventory inv = ConfinedInventory.Instance;
            string meds = inv != null && inv.Medicines < inv.MedicinesRecommended
                ? "  You only carry " + inv.Medicines + " health portions - use them wisely."
                : "";
            ConfinedDirector.Current?.SetObjective("The SEALED wall is open. Go through the cracked passage." + meds);
            yield return new WaitForSeconds(4f);
            if (motorSource != null) motorSource.Stop();
        }

        // ---------------------------------------------------------------- helpers

        private void SetKeypad(bool on)
        {
            if (keypadGroup == null) return;
            keypadGroup.interactable = on;
            keypadGroup.blocksRaycasts = on;
            keypadGroup.alpha = on ? 1f : 0.35f;
        }

        private void Screen(string s)
        {
            string shown = Colourise(s);
            if (_stage <= Stage.CodeOk && _stage != Stage.Open)
                shown += "\n<size=70%>CODE ATTEMPTS LEFT: " + Mathf.Max(0, maxWrongCodes - _wrongCodes) + "   BUTTON MISTAKES LEFT: " + Mathf.Max(0, maxWrongButtons - _wrongButtons) + "</size>";
            if (screenText != null) screenText.text = shown;
            if (screenMirrors != null) for (int i = 0; i < screenMirrors.Length; i++) if (screenMirrors[i] != null) screenMirrors[i].text = shown;
        }

        /// <summary>Colour names on the screens are drawn in their own colour with a block, so the order is obvious.</summary>
        private string Colourise(string s)
        {
            if (string.IsNullOrEmpty(s) || colourNames == null) return s;
            for (int i = 0; i < colourNames.Length && i < colourHex.Length; i++)
            {
                if (string.IsNullOrEmpty(colourNames[i])) continue;
                s = System.Text.RegularExpressions.Regex.Replace(s, @"\b" + colourNames[i] + @"\b",
                    "<color=" + colourHex[i] + "><b>" + colourNames[i] + "</b></color>");
            }
            return s;
        }

        private void Click()
        {
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.buttonClick, transform.position, 0.6f, 1f);
        }

        private void SetLamp(Renderer r, Color c, float emission)
        {
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColor, c);
            _mpb.SetColor(EmissionColor, c * emission);
            r.SetPropertyBlock(_mpb);
        }

        private void ResetAll(bool keepTrap, bool keepPower)
        {
            StopAllCoroutines();
            _stage = keepPower ? Stage.Powered : Stage.Locked;
            _wrongCodes = 0; _wrongButtons = 0; _seqIndex = 0;
            _entry.Length = 0;
            if (!keepTrap) _trapSprung = false;
            SetLamp(powerLamp, keepPower ? Green : Red, keepPower ? 3f : 1f);
            for (int i = 0; i < feedbackLamps.Length; i++) SetLamp(feedbackLamps[i], LampOff, 0f);
            for (int i = 0; i < indicators.Length; i++) SetLamp(indicators[i], Red, 2f);
            for (int i = 0; i < colourButtons.Length; i++) if (colourButtons[i] != null) colourButtons[i].SetInteractable(keepPower);
            SetKeypad(keepPower);
            Screen(keepPower ? "ENTER SEAL CODE:\n____" : "NO POWER\nINSERT FUSE");
            if (staticFace != null) staticFace.enabled = false;
            if (sealLever != null) sealLever.value = false;
            if (shutterBeacon != null) shutterBeacon.enabled = false;
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            // Restarting the section after a failure: everything back to the start, shutter open, wall shut.
            ResetAll(false, false);
            if (entranceShutter != null) entranceShutter.Open();
            if (movingWall != null) movingWall.Close();
        }

#if UNITY_EDITOR
        public void EditorSetMirrors(TMP_Text[] mirrors) { screenMirrors = mirrors; }

        public void EditorConfigure(ZoneVolume zone, SlidingDoor shutter, Light beacon, ItemSocket socket, Renderer pwr,
            TMP_Text screen, Button[] digits, Button clear, Button enter, CanvasGroup keypad, Image face,
            WorldButton[] colours, Renderer[] lamps, XRLever lever, Renderer[] inds, SlidingDoor wall, AudioSource motor)
        {
            roomZone = zone; entranceShutter = shutter; shutterBeacon = beacon; fuseSocket = socket; powerLamp = pwr;
            screenText = screen; digitButtons = digits; clearButton = clear; enterButton = enter; keypadGroup = keypad; staticFace = face;
            colourButtons = colours; feedbackLamps = lamps; sealLever = lever; indicators = inds; movingWall = wall; motorSource = motor;
        }
#endif
    }
}
