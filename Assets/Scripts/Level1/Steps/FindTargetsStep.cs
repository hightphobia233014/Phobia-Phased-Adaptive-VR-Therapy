using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FearExposure.Level1
{
    /// <summary>
    /// STEP 6 - Main Task: Find the Target (6-8 min).
    /// A mission marker floats over a distant building. The player collects the bonus pickup on the way,
    /// then looks out from the observation area to find three colored rooftop objects.
    /// Looking at an object only gets it ready; the player must press the trigger (or A/X) while
    /// looking at it to identify it. Nothing is identified by time alone or by a glance, and a
    /// press that is not on a target is rejected. The step ends only when all three are identified.
    /// </summary>
    public class FindTargetsStep : LevelStep
    {
        [Serializable]
        public class TargetEntry
        {
            public string label = "object";
            public Color color = Color.white;
            [Tooltip("LookTarget on the colored rooftop object. Set its Gate Zone to the observation area zone.")]
            public LookTarget look;
            [Tooltip("Optional marker that lights up as a hint when the player is stuck.")]
            public MarkerVisual hintMarker;
        }

        [Header("Scene references")]
        [Tooltip("DiamondMarker floating above the distant mission building (optional).")]
        [SerializeField] private MarkerVisual missionMarker;
        [SerializeField] private ObjectiveListPanel objectivePanel;
        [Tooltip("Optional bonus pickup placed on the way to the observation area.")]
        [SerializeField] private Collectible bonusCollectible;

        [Header("Targets (exactly as many as the objective panel has rows)")]
        [SerializeField]
        private TargetEntry[] targets = new TargetEntry[]
        {
            new TargetEntry { label = "red object", color = new Color(1f, 0.25f, 0.2f, 1f) },
            new TargetEntry { label = "green object", color = new Color(0.25f, 0.9f, 0.3f, 1f) },
            new TargetEntry { label = "blue object", color = new Color(0.3f, 0.5f, 1f, 1f) }
        };

        [Header("Reward and hints")]
        [SerializeField] private int rewardPerTarget = 15;
        [SerializeField] private float hintAfterSeconds = 45f;

        [Header("Messages")]
        [SerializeField, TextArea] private string missionMessage = "Mission: find three colored objects on the rooftops across the city. The floating marker shows the area to search. Use the observation area to look out.";
        [SerializeField, TextArea] private string allFoundMessage = "All three found. Excellent work.";
        [SerializeField, TextArea] private string howToIdentifyMessage = "Look at an object until the ring fills, then press the TRIGGER to identify it.";
        [SerializeField, TextArea] private string wrongPickMessage = "That is not one of the colored objects. Keep scanning the rooftops.";
        [SerializeField, TextArea] private string notReadyMessage = "Keep looking at it until the ring fills, then press the trigger.";
        [SerializeField, TextArea] private string outsideZoneMessage = "Step onto the observation area first, then look out and press the trigger on an object.";

        [Header("Identify input")]
        [Tooltip("Ignore further presses for this long after one, so one press counts once.")]
        [SerializeField] private float pressCooldown = 0.35f;
        [Tooltip("Minimum time between repeated 'wrong pick' messages.")]
        [SerializeField] private float wrongMessageCooldown = 2.5f;

        private bool[] _done;
        private bool[] _hinted;
        private int _found;
        private float _lastProgressTime;
        private ZoneVolume _obsZone;
        private MarkerVisual _skydeckGuide;
        private MarkerVisual[] _targetBeams;
        private Color[] _beamBaseColors;
        private Color[] _beamGazedColors;
        private bool[] _beamGazedState;
        private bool[] _readyAnnounced;
        private bool _confirmHeld;
        private float _nextPressTime;
        private float _nextWrongMessageTime;
        private static readonly List<UnityEngine.XR.InputDevice> s_Controllers = new List<UnityEngine.XR.InputDevice>(4);

        protected override void OnBegin()
        {
            _found = 0;
            _done = new bool[targets.Length];
            _hinted = new bool[targets.Length];
            _readyAnnounced = new bool[targets.Length];
            _confirmHeld = true; // ignore a button that is already held when the step starts
            _nextPressTime = 0f;
            _nextWrongMessageTime = 0f;
            _lastProgressTime = Time.time;

            ConfigureObservationZone();
            PrepareBeamState();

            if (missionMarker != null) missionMarker.Show();
            objectivePanel.gameObject.SetActive(true);
            objectivePanel.HideAllRows();
            objectivePanel.SetHeader("Find the colored objects");

            for (int i = 0; i < targets.Length; i++)
            {
                TargetEntry t = targets[i];
                objectivePanel.Configure(i, "Find the " + t.label, t.color);
                if (t.hintMarker != null) t.hintMarker.Hide();
                if (t.look == null) continue;

                // Relocate sunken/occluded rooftop targets (e.g. Target_Red at Y=205) onto an unoccluded high skyline tower.
                if (t.look.transform.position.y < 260f)
                {
                    t.look.transform.position = ResolveRelocatedRedPosition();
                    if (t.hintMarker != null)
                        t.hintMarker.transform.position = t.look.transform.position + Vector3.up * 6f;
                }

                if (_obsZone != null && t.look.GateZone == null)
                    t.look.SetGateZone(_obsZone);
                t.look.ConfigureGaze(13.5f, 1.35f, 75f);

                t.look.ResetTarget();
                t.look.SetRequireConfirm(true);
                t.look.Completed -= OnTargetFound;
                t.look.Completed += OnTargetFound;
                t.look.Arm();

                EnsureTargetBeam(i, t);
            }

            EnsureSkydeckGuide();

            if (bonusCollectible != null) bonusCollectible.ResetCollectible();
            Say(missionMessage + " " + howToIdentifyMessage);
        }

        private void OnTargetFound(LookTarget look)
        {
            int index = IndexOf(look);
            if (index < 0 || _done[index]) return;

            _done[index] = true;
            _found++;
            _lastProgressTime = Time.time;

            objectivePanel.MarkDone(index);
            if (targets[index].hintMarker != null) targets[index].hintMarker.Hide();
            if (_targetBeams != null && index < _targetBeams.Length && _targetBeams[index] != null)
                _targetBeams[index].Hide();
            Award(rewardPerTarget, "Found the " + targets[index].label);
            if (PlayerRig.Instance != null) PlayerRig.Instance.Pulse(0.3f, 0.12f);

            if (_found >= targets.Length)
            {
                if (_skydeckGuide != null) _skydeckGuide.Hide();
                Say(allFoundMessage, 6f);
                StartCoroutine(FinishAfter(3f));
            }
            else
            {
                int remaining = targets.Length - _found;
                Say("Found the " + targets[index].label + ". " + remaining + " to go.", 6f);
            }
        }

        private void Update()
        {
            if (!IsRunning || _found >= targets.Length) return;

            UpdateSkydeckGuide();
            UpdateTargetBeams();
            UpdateReadyPrompts();
            HandleIdentifyInput();

            if (Time.time - _lastProgressTime < hintAfterSeconds) return;

            for (int i = 0; i < targets.Length; i++)
            {
                if (_done[i] || _hinted[i]) continue;
                _hinted[i] = true;
                _lastProgressTime = Time.time;
                if (targets[i].hintMarker != null)
                {
                    targets[i].hintMarker.Show();
                    Say("Hint: the " + targets[i].label + " is near the glowing marker I just lit.", 8f);
                }
                else
                {
                    Say("Hint: keep scanning the rooftops. The " + targets[i].label + " is somewhere across the city.", 8f);
                }
                return;
            }
        }

        // ---------------------------------------------------------------- identify by press

        private void UpdateReadyPrompts()
        {
            for (int i = 0; i < targets.Length; i++)
            {
                if (_done[i] || targets[i].look == null) continue;
                bool ready = targets[i].look.IsReadyToConfirm;
                if (ready && !_readyAnnounced[i])
                {
                    _readyAnnounced[i] = true;
                    if (PlayerRig.Instance != null) PlayerRig.Instance.Pulse(0.15f, 0.05f);
                    Say("That looks like the " + targets[i].label + ". Press the trigger to identify it.", 4f);
                }
                else if (!ready && _readyAnnounced[i] && !targets[i].look.IsCurrentlyGazed)
                {
                    _readyAnnounced[i] = false;
                }
            }
        }

        private void HandleIdentifyInput()
        {
            bool held = IsConfirmHeld();
            bool pressed = held && !_confirmHeld;
            _confirmHeld = held;
            if (!pressed || Time.time < _nextPressTime) return;
            _nextPressTime = Time.time + pressCooldown;

            // 1. A ready target under the gaze: identify it.
            for (int i = 0; i < targets.Length; i++)
            {
                if (_done[i] || targets[i].look == null) continue;
                if (targets[i].look.Confirm()) return; // OnTargetFound runs from the Completed event
            }

            if (Time.time < _nextWrongMessageTime) return;
            _nextWrongMessageTime = Time.time + wrongMessageCooldown;

            // 2. Looking at a target but not long enough yet.
            for (int i = 0; i < targets.Length; i++)
            {
                if (_done[i] || targets[i].look == null) continue;
                if (targets[i].look.IsCurrentlyGazed)
                {
                    Say(notReadyMessage, 3f);
                    return;
                }
            }

            // 3. Not in the observation area, or pressing on nothing: no progress.
            if (_obsZone != null && !_obsZone.PlayerInside)
            {
                Say(outsideZoneMessage, 4f);
                return;
            }
            Say(wrongPickMessage, 3f);
        }

        /// <summary>True while the trigger or the A/X button is held on either controller (Space / left mouse in the editor).</summary>
        private static bool IsConfirmHeld()
        {
            s_Controllers.Clear();
            UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(UnityEngine.XR.InputDeviceCharacteristics.Controller, s_Controllers);
            for (int i = 0; i < s_Controllers.Count; i++)
            {
                UnityEngine.XR.InputDevice d = s_Controllers[i];
                if (d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool trig) && trig) return true;
                if (d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool prim) && prim) return true;
            }
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.spaceKey.isPressed) return true;
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed) return true;
#endif
            return false;
        }

        private IEnumerator FinishAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            Finish();
        }

        private int IndexOf(LookTarget look)
        {
            for (int i = 0; i < targets.Length; i++)
                if (targets[i].look == look) return i;
            return -1;
        }

        protected override void OnFinished()
        {
            if (targets != null)
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    if (targets[i] == null) continue;
                    if (targets[i].look != null)
                    {
                        targets[i].look.Completed -= OnTargetFound;
                        targets[i].look.Disarm();
                    }
                    if (targets[i].hintMarker != null) targets[i].hintMarker.Hide();
                    if (_targetBeams != null && i < _targetBeams.Length && _targetBeams[i] != null)
                        _targetBeams[i].Hide();
                }
            }
            if (_skydeckGuide != null) _skydeckGuide.Hide();
            if (missionMarker != null) missionMarker.Hide();
            if (objectivePanel != null) objectivePanel.gameObject.SetActive(false);
        }

        private void ConfigureObservationZone()
        {
            _obsZone = null;
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i]?.look != null && targets[i].look.GateZone != null)
                {
                    _obsZone = targets[i].look.GateZone;
                    break;
                }
            }
            if (_obsZone == null)
            {
                Transform obsT = transform.Find("Zone_Observation");
                if (obsT != null) _obsZone = obsT.GetComponent<ZoneVolume>();
            }
            if (_obsZone != null)
            {
                // Cover full Skydeck terrace width (X:-24..+24) right up to/past the Z=22.375 glass balustrade.
                _obsZone.ConfigureZone(new Vector3(6f, 1.8f, -1f), new Vector3(48f, 6f, 22f));
            }
        }

        private void PrepareBeamState()
        {
            int count = targets != null ? targets.Length : 0;
            if (_targetBeams == null || _targetBeams.Length != count)
                _targetBeams = new MarkerVisual[count];
            if (_beamBaseColors == null || _beamBaseColors.Length != count)
                _beamBaseColors = new Color[count];
            if (_beamGazedColors == null || _beamGazedColors.Length != count)
                _beamGazedColors = new Color[count];
            _beamGazedState = new bool[count];
        }

        private void EnsureTargetBeam(int index, TargetEntry entry)
        {
            if (entry.look == null) return;
            MarkerVisual beam = _targetBeams[index];
            if (beam == null)
            {
                GameObject beamGo = new GameObject("Beam_" + entry.label.Replace(' ', '_'));
                beamGo.transform.SetParent(transform, false);
                beam = beamGo.AddComponent<MarkerVisual>();
                _targetBeams[index] = beam;
            }
            beam.transform.position = entry.look.transform.position;

            Color baseColor = new Color(entry.color.r, entry.color.g, entry.color.b, 0.42f);
            Color gazedColor = Color.Lerp(entry.color, Color.white, 0.48f);
            gazedColor.a = 0.92f;
            _beamBaseColors[index] = baseColor;
            _beamGazedColors[index] = gazedColor;
            _beamGazedState[index] = false;

            beam.Configure(MarkerVisual.MarkerStyle.Beam, baseColor, 2.0f, 80f);
            beam.Show();
        }

        private void EnsureSkydeckGuide()
        {
            if (_obsZone == null) return;
            if (_skydeckGuide == null)
            {
                GameObject guideGo = new GameObject("Guide_SkydeckObservation");
                guideGo.transform.SetParent(transform, false);
                guideGo.transform.position = new Vector3(-6f, 400.05f, 19.5f);
                _skydeckGuide = guideGo.AddComponent<MarkerVisual>();
                _skydeckGuide.Configure(MarkerVisual.MarkerStyle.FloorRing, new Color(0.2f, 0.9f, 1f, 0.72f), 3.5f);
            }
            UpdateSkydeckGuide();
        }

        private void UpdateSkydeckGuide()
        {
            if (_skydeckGuide == null || _obsZone == null) return;
            bool showGuide = !_obsZone.PlayerInside;
            if (showGuide && !_skydeckGuide.IsVisible) _skydeckGuide.Show();
            else if (!showGuide && _skydeckGuide.IsVisible) _skydeckGuide.Hide();
        }

        private void UpdateTargetBeams()
        {
            if (_targetBeams == null) return;
            for (int i = 0; i < targets.Length && i < _targetBeams.Length; i++)
            {
                MarkerVisual beam = _targetBeams[i];
                if (beam == null || _done == null || _done[i]) continue;
                bool gazed = targets[i].look != null && targets[i].look.IsCurrentlyGazed;
                if (gazed == _beamGazedState[i]) continue;
                _beamGazedState[i] = gazed;
                beam.SetColor(gazed ? _beamGazedColors[i] : _beamBaseColors[i]);
            }
        }

        private static Vector3 ResolveRelocatedRedPosition()
        {
            GameObject neTower = GameObject.Find("Bldg_Near_38");
            if (neTower != null)
            {
                Renderer[] rends = neTower.GetComponentsInChildren<Renderer>(true);
                if (rends != null && rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                    return new Vector3(b.center.x, b.max.y + 3f, b.center.z);
                }
            }
            return new Vector3(142f, 326f, 142f);
        }

        public override void Validate(ValidationReport report)
        {
            report.Require(objectivePanel, "Objective Panel", this);
            if (missionMarker != null) missionMarker.Validate(report);
            else report.Warn("Mission Marker is empty - the player gets no marker over the distant building.", this);
            if (bonusCollectible == null) report.Warn("Bonus Collectible is empty - there is no pickup on the way.", this);

            if (targets == null || targets.Length == 0)
            {
                report.Error("Targets is empty.", this);
                return;
            }
            if (objectivePanel != null) objectivePanel.Validate(report, targets.Length);
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == null) { report.Error("Targets[" + i + "] is empty.", this); continue; }
                report.Require(targets[i].look, "Targets[" + i + "].Look", this);
                if (targets[i].hintMarker != null) targets[i].hintMarker.Validate(report);
            }
        }
    }
}
