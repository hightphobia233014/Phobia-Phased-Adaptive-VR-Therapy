using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using FearExposure.Level1;

namespace FearExposure.Level2
{
    /// <summary>
    /// Level 2 Shaft Elevator controller supporting G -> 25 -> 50 -> 75 -> Roof inside
    /// Lift_Shaft_Walls. Moves all unparented FBX car children together as a cohesive cab,
    /// scales Lift_HoistRopes from top (405.0 - carRoofHeight) / 401.14, and moves Lift_Counterweight
    /// + Lift_CounterweightRopes oppositely.
    /// </summary>
    public class ElevatorShaftSync : MonoBehaviour
    {
        public static readonly float[] FloorHeights = { 1.22f, 100.0f, 200.0f, 300.0f, 400.0f };
        public static readonly string[] FloorLabels = { "G", "25", "50", "75", "ROOF" };

        [Header("Shaft & Cab Objects (auto-resolved by name if empty)")]
        [SerializeField] private Transform cabCarShell;
        [SerializeField] private Transform[] extraCabParts;
        [SerializeField] private Transform hoistRopes;
        [SerializeField] private Transform counterweight;
        [SerializeField] private Transform counterweightRopes;

        [Header("Doors & Buttons")]
        [SerializeField] private Transform carDoorL;
        [SerializeField] private Transform carDoorR;
        [SerializeField] private Transform landingDoorGL;
        [SerializeField] private Transform landingDoorGR;
        [SerializeField] private Transform landingDoorRL;
        [SerializeField] private Transform landingDoorRR;
        [SerializeField] private Transform callButtonG;
        [SerializeField] private Transform liftButtonR;
        [SerializeField] private Transform spawnPointGround;
        [SerializeField] private Transform roofExitPoint;

        [Header("Ride Tuning")]
        [SerializeField] private float totalRideDuration = 28f;
        [SerializeField] private float intermediatePauseSeconds = 0.85f;
        [SerializeField] private float doorSlideDistance = 0.62f;
        [SerializeField] private float doorSlideDuration = 1.1f;

        private readonly List<Transform> _carFollowers = new List<Transform>(16);
        private readonly List<Vector3> _carOffsets = new List<Vector3>(16);

        private Vector3 _carShellStartPos;
        private float _carRoofHeightAtStart = 3.86f;
        private Vector3 _hoistBaseScale;
        private Vector3 _hoistBasePos;
        private float _hoistTopWorldY = 405.0f;
        private int _hoistVerticalAxis = 2; // Z in FBX (-90,0,0), Y if identity

        private Vector3 _cwBasePos;
        private Vector3 _cwRopesBaseScale;
        private Vector3 _cwRopesBasePos;
        private float _cwRopesTopWorldY = 405.0f;
        private int _cwRopesVerticalAxis = 2;
        private float _cwInitialLength = 201.3f;

        private Vector3 _carDoorLClosed, _carDoorRClosed;
        private Vector3 _landDoorGLClosed, _landDoorGRClosed;
        private Vector3 _landDoorRLClosed, _landDoorRRClosed;

        private bool _isRiding;
        private bool _arrivedAtRoof;
        private bool _groundDoorsOpened;
        private float _currentCarY;
        private int _currentFloorIndex;

        private AudioSource _rumbleSource;
        private AudioSource _dingSource;
        // Floor read-out and in-cab panel are real scene objects (UI > Build Panels Into Scenes); built here only if missing.
        [SerializeField] private TMP_Text _floorDisplay;
        [SerializeField] private Canvas _cabControlCanvas;
        [SerializeField] private TMP_Text _cabStatusText;
        [SerializeField] private Button _cabRideButton;
        [Tooltip("Ceiling lights inside the cab (built by UI > Build Panels Into Scenes). They ride with the cab.")]
        [SerializeField] private Light[] _cabLights;
        private MarkerVisual _cabGuideRing;

        public bool IsRiding => _isRiding;
        public bool HasArrivedAtRoof => _arrivedAtRoof;
        public bool GroundDoorsOpened => _groundDoorsOpened;
        public float CurrentAltitudeMeters => _currentCarY;
        public string CurrentFloorLabel => FloorLabels[Mathf.Clamp(_currentFloorIndex, 0, FloorLabels.Length - 1)];
        public float RideProgress01 => Mathf.InverseLerp(FloorHeights[0], FloorHeights[FloorHeights.Length - 1], _currentCarY);
        public bool PlayerIsInsideCab { get; private set; }
        public Vector3 RoofExitPosition => roofExitPoint != null ? roofExitPoint.position : new Vector3(11.5f, 400.02f, 0f);
        public float RoofExitYaw => roofExitPoint != null ? roofExitPoint.eulerAngles.y : -90f;

        public event Action ArrivedAtRoof;

        private void Awake()
        {
            ResolveSceneObjects();
            InitializeGeometryBaselines();
            SetupAudioAndDisplay();
        }

        private static Transform FindNode(string objName)
        {
            GameObject go = GameObject.Find(objName);
            return go != null ? go.transform : null;
        }

        public void ResolveSceneObjects()
        {
            if (cabCarShell == null) cabCarShell = FindNode("Elevator_CarShell");
            if (hoistRopes == null) hoistRopes = FindNode("Lift_HoistRopes");
            if (counterweight == null) counterweight = FindNode("Lift_Counterweight");
            if (counterweightRopes == null) counterweightRopes = FindNode("Lift_CounterweightRopes");

            if (carDoorL == null) carDoorL = FindNode("CarDoor_L");
            if (carDoorR == null) carDoorR = FindNode("CarDoor_R");
            if (landingDoorGL == null) landingDoorGL = FindNode("LandingDoor_G_L");
            if (landingDoorGR == null) landingDoorGR = FindNode("LandingDoor_G_R");
            if (landingDoorRL == null) landingDoorRL = FindNode("LandingDoor_R_L");
            if (landingDoorRR == null) landingDoorRR = FindNode("LandingDoor_R_R");
            if (callButtonG == null) callButtonG = FindNode("CallButton_G");
            if (liftButtonR == null) liftButtonR = FindNode("LiftButton_R");
        }

        private void InitializeGeometryBaselines()
        {
            _carFollowers.Clear();
            _carOffsets.Clear();

            if (cabCarShell != null)
            {
                _carShellStartPos = cabCarShell.position;
                _currentCarY = _carShellStartPos.y;
                Bounds carBounds = GetRendererBounds(cabCarShell, new Bounds(_carShellStartPos + Vector3.up * 1.3f, new Vector3(2.4f, 2.66f, 2.2f)));
                _carRoofHeightAtStart = carBounds.max.y;
            }
            else
            {
                _carShellStartPos = new Vector3(12.65f, 1.22f, 0f);
                _currentCarY = 1.22f;
                _carRoofHeightAtStart = 3.86f;
            }

            // Collect all car interior sibling meshes in FBX that belong to the moving cabin.
            string[] siblingNames =
            {
                "Elevator_CarLights", "Elevator_CarButtonPanel", "Elevator_CarDisplayBezel",
                "Elevator_CarFloorGuide", "CarDoor_L", "CarDoor_R",
                "LiftButton_G", "LiftButton_25", "LiftButton_50", "LiftButton_75", "LiftButton_R"
            };
            for (int i = 0; i < siblingNames.Length; i++)
            {
                Transform t = FindNode(siblingNames[i]);
                if (t != null && t != cabCarShell && !_carFollowers.Contains(t))
                {
                    _carFollowers.Add(t);
                    _carOffsets.Add(t.position - _carShellStartPos);
                }
            }
            if (extraCabParts != null)
            {
                for (int i = 0; i < extraCabParts.Length; i++)
                {
                    Transform t = extraCabParts[i];
                    if (t != null && t != cabCarShell && !_carFollowers.Contains(t))
                    {
                        _carFollowers.Add(t);
                        _carOffsets.Add(t.position - _carShellStartPos);
                    }
                }
            }

            if (hoistRopes != null)
            {
                _hoistBaseScale = hoistRopes.localScale;
                _hoistBasePos = hoistRopes.position;
                _hoistVerticalAxis = DetectVerticalLocalAxis(hoistRopes);
                Bounds hb = GetRendererBounds(hoistRopes, new Bounds(new Vector3(_carShellStartPos.x, 204.4f, _carShellStartPos.z), new Vector3(0.3f, 401.14f, 0.3f)));
                _hoistTopWorldY = hb.max.y > 10f ? hb.max.y : 405.0f;
            }

            if (counterweight != null)
            {
                _cwBasePos = counterweight.position;
                // Wait: in FBX, Lift_Counterweight may have pivot at top (0,0,0) and mesh downward, or positioned at counterweight height.
                // Check renderer bounds Y to align starting counterweight cleanly toward upper shaft if near zero.
                Bounds cwBounds = GetRendererBounds(counterweight, new Bounds(_cwBasePos, Vector3.one));
                if (cwBounds.center.y < 10f)
                {
                    // Place counterweight near top (~398m) opposite the car on Ground floor.
                    Vector3 shift = Vector3.up * (398.0f - cwBounds.max.y);
                    counterweight.position += shift;
                    _cwBasePos = counterweight.position;
                }
            }

            if (counterweightRopes != null)
            {
                _cwRopesBaseScale = counterweightRopes.localScale;
                _cwRopesBasePos = counterweightRopes.position;
                _cwRopesVerticalAxis = DetectVerticalLocalAxis(counterweightRopes);
                Bounds cb = GetRendererBounds(counterweightRopes, new Bounds(Vector3.up * 304f, new Vector3(0.2f, 201.3f, 0.2f)));
                _cwRopesTopWorldY = cb.max.y > 10f ? cb.max.y : 405.0f;
                _cwInitialLength = Mathf.Max(2f, cb.size.y);
            }

            if (carDoorL != null) _carDoorLClosed = carDoorL.position;
            if (carDoorR != null) _carDoorRClosed = carDoorR.position;
            if (landingDoorGL != null) _landDoorGLClosed = landingDoorGL.position;
            if (landingDoorGR != null) _landDoorGRClosed = landingDoorGR.position;
            if (landingDoorRL != null) _landDoorRLClosed = landingDoorRL.position;
            if (landingDoorRR != null) _landDoorRRClosed = landingDoorRR.position;

            SyncShaftMechanics(_currentCarY);
        }

        private static int DetectVerticalLocalAxis(Transform t)
        {
            float dx = Mathf.Abs(Vector3.Dot(t.right, Vector3.up));
            float dy = Mathf.Abs(Vector3.Dot(t.up, Vector3.up));
            float dz = Mathf.Abs(Vector3.Dot(t.forward, Vector3.up));
            if (dy >= dx && dy >= dz) return 1;
            if (dz >= dx && dz >= dy) return 2;
            return 0;
        }

        private static Vector3 ScaleAxis(Vector3 baseScale, int axis, float factor)
        {
            if (axis == 0) baseScale.x *= factor;
            else if (axis == 1) baseScale.y *= factor;
            else baseScale.z *= factor;
            return baseScale;
        }

        private static Bounds GetRendererBounds(Transform root, Bounds fallback)
        {
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends == null || rends.Length == 0) return fallback;
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return b;
        }

        private void SetupAudioAndDisplay()
        {
            _rumbleSource = gameObject.AddComponent<AudioSource>();
            _rumbleSource.loop = true;
            _rumbleSource.playOnAwake = false;
            _rumbleSource.spatialBlend = 0f;
            _rumbleSource.volume = 0.28f;
            _rumbleSource.clip = CreateRumbleClip();

            _dingSource = gameObject.AddComponent<AudioSource>();
            _dingSource.playOnAwake = false;
            _dingSource.spatialBlend = 0f;
            _dingSource.volume = 0.45f;
            _dingSource.clip = CreateDingClip();

            if (_floorDisplay == null) CreateFloorDisplay();

            SetupRayInteractableButton(callButtonG, "CallButtonG_Hitbox", OpenGroundDoors);
            SetupRayInteractableButton(liftButtonR, "LiftButtonR_Hitbox", StartLiftRideToRoof);
            BuildInCabControlPanel();
            BuildGuideRing();
        }

#if UNITY_EDITOR
        /// <summary>Editor only: (re)creates the floor read-out and the in-cab panel as scene objects.</summary>
        public void EditorBake()
        {
            ResolveSceneObjects();
            InitializeGeometryBaselines();
            if (_floorDisplay != null) DestroyImmediate(_floorDisplay.gameObject);
            if (_cabControlCanvas != null) DestroyImmediate(_cabControlCanvas.gameObject);
            _floorDisplay = null; _cabControlCanvas = null; _cabStatusText = null; _cabRideButton = null;
            CreateFloorDisplay();
            CreateCabPanelVisuals();
            CreateCabLights();
        }

        /// <summary>Two warm ceiling lights inside the cab, children of the cab's light fitting so they move with it.</summary>
        private void CreateCabLights()
        {
            if (_cabLights != null)
                foreach (Light l in _cabLights) if (l != null) DestroyImmediate(l.gameObject);
            Transform parent = FindNode("Elevator_CarLights");
            if (parent == null) parent = cabCarShell;
            if (parent == null || cabCarShell == null) { _cabLights = new Light[0]; return; }
            Transform old;
            while ((old = parent.Find("CabCeilingLight")) != null) DestroyImmediate(old.gameObject);

            Bounds cab = GetRendererBounds(cabCarShell, new Bounds(cabCarShell.position, new Vector3(2f, 2.6f, 2f)));
            float y = cab.max.y - 0.35f;
            bool alongX = cab.size.x >= cab.size.z;
            float half = (alongX ? cab.size.x : cab.size.z) * 0.22f;
            Vector3 axis = alongX ? Vector3.right : Vector3.forward;
            Vector3 centre = new Vector3(cab.center.x, y, cab.center.z);

            _cabLights = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject go = new GameObject("CabCeilingLight");
                go.transform.SetParent(parent, false);
                go.transform.position = centre + axis * (i == 0 ? -half : half);
                Light l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.93f, 0.82f);
                l.intensity = 1.6f;
                l.range = 3.6f;
                l.shadows = LightShadows.None;
                l.lightmapBakeType = LightmapBakeType.Realtime;
                l.renderMode = LightRenderMode.ForcePixel;
                _cabLights[i] = l;
            }
        }
#endif

        private void CreateFloorDisplay()
        {
            Transform bezel = FindNode("Elevator_CarDisplayBezel");
            if (bezel != null)
            {
                GameObject txtGo = new GameObject("ShaftFloorText");
                txtGo.transform.SetParent(bezel, false);
                _floorDisplay = txtGo.AddComponent<TextMeshPro>();
                _floorDisplay.fontSize = 90f;
                _floorDisplay.alignment = TextAlignmentOptions.Center;
                _floorDisplay.color = FearExposure.UI.VRTheme.Accent;
                _floorDisplay.text = "G";
                FearExposure.UI.VRTheme.SetFont(_floorDisplay, true);
                PlaceFloorDisplay();
            }
        }

        /// <summary>
        /// Sits the floor number on the bezel's inner face, readable from inside the cab, about 18 cm tall.
        /// The bezel comes from an FBX scaled x100, so the scale is set in world terms, not copied locally.
        /// </summary>
        public void PlaceFloorDisplay()
        {
            if (_floorDisplay == null) return;
            Transform t = _floorDisplay.transform, bezel = t.parent;
            if (bezel == null) return;
            Renderer own = bezel.GetComponent<Renderer>();
            Bounds bb = own != null ? own.bounds : new Bounds(bezel.position, Vector3.one * 0.1f);
            Vector3 cab = cabCarShell != null ? GetRendererBounds(cabCarShell, new Bounds(cabCarShell.position, Vector3.one)).center : bb.center + Vector3.right;
            Vector3 inward = cab - bb.center; inward.y = 0f;
            inward = Mathf.Abs(inward.x) >= Mathf.Abs(inward.z) ? new Vector3(Mathf.Sign(inward.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(inward.z));
            float half = Mathf.Abs(Vector3.Dot(bb.extents, inward));
            t.position = bb.center + inward * (half + 0.01f);
            t.rotation = Quaternion.LookRotation(-inward, Vector3.up);   // TMP reads from behind its forward: viewer inside the cab
            Vector3 ps = bezel.lossyScale;
            const float worldScale = 0.025f;
            t.localScale = new Vector3(worldScale / Mathf.Abs(ps.x), worldScale / Mathf.Abs(ps.y), worldScale / Mathf.Abs(ps.z));
            if (_floorDisplay is TextMeshPro tmp) { tmp.rectTransform.sizeDelta = new Vector2(20f, 12f); tmp.enableWordWrapping = false; }
        }

        private static void SetupRayInteractableButton(Transform buttonNode, string hitboxName, Action onClicked)
        {
            if (buttonNode == null || onClicked == null) return;
            Transform existing = buttonNode.Find(hitboxName);
            GameObject hitGo = existing != null ? existing.gameObject : new GameObject(hitboxName);
            if (existing == null) hitGo.transform.SetParent(buttonNode, false);

            Bounds b = GetRendererBounds(buttonNode, new Bounds(buttonNode.position, Vector3.one * 0.08f));
            hitGo.transform.position = b.center;

            // Scale-independent ~16cm touch/ray hitbox radius so FBX 100x scaling never inflates or shrinks it
            float maxScale = Mathf.Max(0.001f, Mathf.Max(buttonNode.lossyScale.x, Mathf.Max(buttonNode.lossyScale.y, buttonNode.lossyScale.z)));
            SphereCollider sc = hitGo.GetComponent<SphereCollider>();
            if (sc == null) sc = hitGo.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.16f / maxScale;

            XRSimpleInteractable interactable = hitGo.GetComponent<XRSimpleInteractable>();
            if (interactable == null) interactable = hitGo.AddComponent<XRSimpleInteractable>();
            interactable.selectEntered.AddListener(_ => onClicked());
            interactable.activated.AddListener(_ => onClicked());
        }

        private void BuildInCabControlPanel()
        {
            if (_cabControlCanvas == null) CreateCabPanelVisuals();
            if (_cabRideButton != null) _cabRideButton.onClick.AddListener(StartLiftRideToRoof);

            // Register inside cab followers so the panel moves smoothly with the glass elevator car!
            Transform panelT = _cabControlCanvas.transform;
            if (cabCarShell != null && !_carFollowers.Contains(panelT))
            {
                _carFollowers.Add(panelT);
                _carOffsets.Add(panelT.position - _carShellStartPos);
            }
        }

        private void CreateCabPanelVisuals()
        {
            Vector3 cabCenter = GetCabStandPointWorld();
            Vector3 panelPos = cabCenter + new Vector3(0.86f, 1.38f, 0.48f);
            Vector3 viewerEye = cabCenter + Vector3.up * 1.48f;

            _cabControlCanvas = Level2WorldUIFactory.CreateWorldCanvas("CabLiftControl_Canvas", transform, new Vector2(560f, 340f), true);
            _cabControlCanvas.transform.localScale = Vector3.one * 0.00085f;
            _cabControlCanvas.transform.position = panelPos;
            _cabControlCanvas.transform.rotation = Quaternion.LookRotation(panelPos - viewerEye, Vector3.up);

            Level2WorldUIFactory.CreateLabel(
                _cabControlCanvas.transform, "CabTitle", "Skyline lift",
                new Vector2(0f, 108f), new Vector2(500f, 52f), 36f, TextAlignmentOptions.Center, FearExposure.UI.VRTheme.TextHigh, FontStyles.Bold);

            _cabStatusText = Level2WorldUIFactory.CreateLabel(
                _cabControlCanvas.transform, "CabAlt", "Lobby (G) · 1 m",
                new Vector2(0f, 44f), new Vector2(500f, 48f), 30f, TextAlignmentOptions.Center, FearExposure.UI.VRTheme.TextMid);

            _cabRideButton = Level2WorldUIFactory.CreateButton(
                _cabControlCanvas.transform, "BtnRideRoof", "Ride to roof (400 m)",
                new Vector2(0f, -68f), new Vector2(440f, 118f), Level2WorldUIFactory.AccentEmerald, 32f);
        }

        private void BuildGuideRing()
        {
            GameObject ringGo = new GameObject("Lift_GuideRing");
            ringGo.transform.SetParent(transform, false);
            _cabGuideRing = ringGo.AddComponent<MarkerVisual>();
            _cabGuideRing.Configure(MarkerVisual.MarkerStyle.FloorRing, new Color(0.18f, 0.88f, 1f, 0.55f), 1.3f);
            ringGo.transform.position = GetCabStandPointWorld() + Vector3.up * 0.02f;
        }

        public Vector3 GetCabStandPointWorld()
        {
            Bounds cb = cabCarShell != null
                ? GetRendererBounds(cabCarShell, new Bounds(new Vector3(12.65f, _currentCarY, 0f), new Vector3(2.4f, 2.66f, 2.2f)))
                : new Bounds(new Vector3(12.65f, _currentCarY, 0f), new Vector3(2.4f, 2.66f, 2.2f));
            return new Vector3(cb.center.x, _currentCarY + 0.04f, cb.center.z);
        }

        public Vector3 GetGroundLobbySpawnWorld()
        {
            if (spawnPointGround != null) return spawnPointGround.position;
            Bounds lb = landingDoorGL != null
                ? GetRendererBounds(landingDoorGL, new Bounds(new Vector3(11.35f, 1.22f, 0f), Vector3.one))
                : new Bounds(new Vector3(11.35f, 1.22f, 0f), Vector3.one);
            return new Vector3(lb.center.x - 2.6f, 1.22f, 0f);
        }

        /// <summary>Begins the Ground Lobby -> Roof elevator experience.</summary>
        public void BeginLobbyPhase()
        {
            _arrivedAtRoof = false;
            _isRiding = false;
            _currentFloorIndex = 0;
            SetCarHeight(FloorHeights[0]);
            if (_cabControlCanvas != null) _cabControlCanvas.gameObject.SetActive(true);
            if (_cabRideButton != null) _cabRideButton.gameObject.SetActive(true);
            if (_cabGuideRing != null)
            {
                _cabGuideRing.transform.position = GetCabStandPointWorld() + Vector3.up * 0.02f;
                _cabGuideRing.SetColor(new Color(0.18f, 0.88f, 1f, 0.55f));
                _cabGuideRing.Show();
            }
            OpenGroundDoors();
        }

        public void OpenGroundDoors()
        {
            if (_groundDoorsOpened) return;
            _groundDoorsOpened = true;
            _dingSource?.Play();
            StartCoroutine(SlideDoorsRoutine(1f, true, false));
        }

        /// <summary>Starts riding the lift G -> 25 -> 50 -> 75 -> Roof automatically.</summary>
        public void StartLiftRideToRoof()
        {
            if (_isRiding || _arrivedAtRoof) return;
            StartCoroutine(RideToRoofRoutine());
        }

        private void Update()
        {
            if (_arrivedAtRoof) return;

            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;

            // Allow touching CallButton_G / LiftButton_R by hand proximity, controller button, OR pressing E/Enter in simulator.
            bool actionPressed = Keyboard.current != null && (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame);

            if (!_groundDoorsOpened && callButtonG != null)
            {
                Bounds b = GetRendererBounds(callButtonG, new Bounds(callButtonG.position, Vector3.one * 0.25f));
                if (rig.IsWithinReach(b.center, 1.3f, 0.35f) || (actionPressed && Vector3.Distance(rig.Head.position, b.center) < 3.5f))
                {
                    OpenGroundDoors();
                }
            }

            if (!_isRiding)
            {
                Vector3 cabCenter = GetCabStandPointWorld();
                Vector2 xz = new Vector2(rig.FeetPosition.x - cabCenter.x, rig.FeetPosition.z - cabCenter.z);
                bool playerInsideCab = xz.sqrMagnitude <= 1.1f * 1.1f && Mathf.Abs(rig.FeetPosition.y - _currentCarY) < 1.2f;
                PlayerIsInsideCab = playerInsideCab;

                if (playerInsideCab)
                {
                    bool roofBtnTouched = liftButtonR != null &&
                        rig.IsWithinReach(GetRendererBounds(liftButtonR, new Bounds(cabCenter, Vector3.one)).center, 0.65f, 0.32f);

                    if (roofBtnTouched || actionPressed)
                    {
                        StartLiftRideToRoof();
                    }
                }
            }
            else
            {
                PlayerIsInsideCab = true;
            }

            if (_cabStatusText != null)
            {
                _cabStatusText.text = _isRiding
                    ? $"Floor {CurrentFloorLabel} • {Mathf.RoundToInt(_currentCarY)}m"
                    : (PlayerIsInsideCab ? FearExposure.UI.InputHints.Pick("Ready · press Ride to roof", "Ready · click the button or press E") : "Step Inside Glass Lift");
            }
        }

        private IEnumerator RideToRoofRoutine()
        {
            _isRiding = true;
            if (_cabGuideRing != null) _cabGuideRing.Hide();
            if (_cabRideButton != null) _cabRideButton.gameObject.SetActive(false);

            // Prevent doors sliding into a player standing right on the doorway sill
            PlayerRig rig = PlayerRig.Instance;
            if (rig != null)
            {
                Vector3 cabCenter = GetCabStandPointWorld();
                if (rig.FeetPosition.x < cabCenter.x - 0.65f)
                {
                    Vector3 safeInside = new Vector3(cabCenter.x - 0.15f, cabCenter.y, Mathf.Clamp(rig.FeetPosition.z, cabCenter.z - 0.45f, cabCenter.z + 0.45f));
                    rig.TeleportFeetTo(safeInside, rig.HeadYaw);
                }
            }

            // Close ground + car doors cleanly
            yield return SlideDoorsRoutine(0f, true, false);

            if (rig != null)
            {
                rig.SetLocomotionEnabled(false);
                if (cabCarShell != null) rig.AttachTo(cabCarShell);
            }

            _rumbleSource?.Play();

            // Ride segment by segment: G (0) -> 25 (1) -> 50 (2) -> 75 (3) -> Roof (4)
            float segmentTravelSeconds = Mathf.Max(3.5f, (totalRideDuration - intermediatePauseSeconds * 3f) / 4f);
            for (int seg = 0; seg < FloorHeights.Length - 1; seg++)
            {
                float startY = FloorHeights[seg];
                float endY = FloorHeights[seg + 1];
                float t = 0f;

                while (t < 1f)
                {
                    t += Time.deltaTime / segmentTravelSeconds;
                    float smooth = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                    float y = Mathf.Lerp(startY, endY, smooth);
                    SetCarHeight(y);

                    int displayIdx = smooth < 0.5f ? seg : seg + 1;
                    if (displayIdx != _currentFloorIndex)
                    {
                        _currentFloorIndex = displayIdx;
                        if (_floorDisplay != null) _floorDisplay.text = FloorLabels[_currentFloorIndex];
                    }
                    yield return null;
                }

                SetCarHeight(endY);
                _currentFloorIndex = seg + 1;
                if (_floorDisplay != null) _floorDisplay.text = FloorLabels[_currentFloorIndex];
                _dingSource?.Play();

                if (seg < FloorHeights.Length - 2 && intermediatePauseSeconds > 0.05f)
                {
                    yield return new WaitForSeconds(intermediatePauseSeconds);
                }
            }

            _rumbleSource?.Stop();

            if (rig != null)
            {
                if (rig.IsAttached) rig.Detach();
                rig.SetLocomotionEnabled(true);
            }

            // Open Roof landing + car doors
            yield return SlideDoorsRoutine(1f, false, true);

            if (_cabControlCanvas != null) _cabControlCanvas.gameObject.SetActive(false);
            _isRiding = false;
            _arrivedAtRoof = true;
            ArrivedAtRoof?.Invoke();
        }

        /// <summary>Teleports lift and player immediately to the Roof exit (e.g., if user skips intro ride).</summary>
        public void InstantMoveToRoof()
        {
            StopAllCoroutines();
            if (_cabGuideRing != null) _cabGuideRing.Hide();
            if (_cabControlCanvas != null) _cabControlCanvas.gameObject.SetActive(false);
            SetCarHeight(FloorHeights[FloorHeights.Length - 1]);
            _currentFloorIndex = FloorHeights.Length - 1;
            if (_floorDisplay != null) _floorDisplay.text = FloorLabels[_currentFloorIndex];
            ApplyDoorFactor(1f, false, true);
            _isRiding = false;
            _arrivedAtRoof = true;
            PlayerRig.Instance?.TeleportFeetTo(RoofExitPosition, RoofExitYaw);
            ArrivedAtRoof?.Invoke();
        }

        private void SetCarHeight(float carFloorY)
        {
            float deltaY = carFloorY - _carShellStartPos.y;
            Vector3 oldCarPos = cabCarShell != null ? cabCarShell.position : Vector3.zero;
            Vector3 newCarPos = _carShellStartPos + Vector3.up * deltaY;

            if (cabCarShell != null) cabCarShell.position = newCarPos;

            for (int i = 0; i < _carFollowers.Count; i++)
            {
                if (_carFollowers[i] != null)
                    _carFollowers[i].position = newCarPos + _carOffsets[i];
            }

            // Keep door closed reference positions synced with car height
            Vector3 carMoveStep = newCarPos - oldCarPos;
            _carDoorLClosed += carMoveStep;
            _carDoorRClosed += carMoveStep;

            _currentCarY = carFloorY;
            SyncShaftMechanics(carFloorY);
        }

        private void SyncShaftMechanics(float carFloorY)
        {
            float deltaFromStart = carFloorY - _carShellStartPos.y;
            float carRoofHeight = _carRoofHeightAtStart + deltaFromStart;

            // Spec 1 p.7 exact formula: scale Y = (405.0 - car roof height) / 401.14
            if (hoistRopes != null)
            {
                float ropeFactor = Mathf.Clamp((405.0f - carRoofHeight) / 401.14f, 0.01f, 1.05f);
                hoistRopes.localScale = ScaleAxis(_hoistBaseScale, _hoistVerticalAxis, ropeFactor);

                // Keep the top anchored cleanly at _hoistTopWorldY (Lift_Machine) regardless of local origin
                Bounds b = GetRendererBounds(hoistRopes, new Bounds(_hoistBasePos, Vector3.one));
                float drift = _hoistTopWorldY - b.max.y;
                if (Mathf.Abs(drift) > 0.005f) hoistRopes.position += Vector3.up * drift;
            }

            // Move counterweight oppositely to car
            if (counterweight != null)
            {
                counterweight.position = _cwBasePos + Vector3.up * (-deltaFromStart);
            }

            if (counterweightRopes != null && counterweight != null)
            {
                Bounds cwB = GetRendererBounds(counterweight, new Bounds(counterweight.position, Vector3.one));
                float neededLength = Mathf.Max(1.5f, _cwRopesTopWorldY - cwB.max.y);
                float cwFactor = Mathf.Clamp(neededLength / Mathf.Max(1f, _cwInitialLength), 0.01f, 2.2f);
                counterweightRopes.localScale = ScaleAxis(_cwRopesBaseScale, _cwRopesVerticalAxis, cwFactor);

                Bounds crb = GetRendererBounds(counterweightRopes, new Bounds(_cwRopesBasePos, Vector3.one));
                float drift = _cwRopesTopWorldY - crb.max.y;
                if (Mathf.Abs(drift) > 0.005f) counterweightRopes.position += Vector3.up * drift;
            }
        }

        private IEnumerator SlideDoorsRoutine(float openFactor, bool includeGroundDoors, bool includeRoofDoors)
        {
            float startFactor = 1f - openFactor;
            float elapsed = 0f;
            while (elapsed < doorSlideDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / doorSlideDuration));
                float f = Mathf.Lerp(startFactor, openFactor, t);
                ApplyDoorFactor(f, includeGroundDoors, includeRoofDoors);
                yield return null;
            }
            ApplyDoorFactor(openFactor, includeGroundDoors, includeRoofDoors);
        }

        private void ApplyDoorFactor(float open01, bool groundDoors, bool roofDoors)
        {
            float shift = open01 * doorSlideDistance;
            if (carDoorL != null) carDoorL.position = _carDoorLClosed - Vector3.forward * shift;
            if (carDoorR != null) carDoorR.position = _carDoorRClosed + Vector3.forward * shift;

            // Note: maintain follower offset if doors slide while car is parked
            UpdateDoorFollowerOffset(carDoorL);
            UpdateDoorFollowerOffset(carDoorR);

            if (groundDoors)
            {
                if (landingDoorGL != null) landingDoorGL.position = _landDoorGLClosed - Vector3.forward * shift;
                if (landingDoorGR != null) landingDoorGR.position = _landDoorGRClosed + Vector3.forward * shift;
            }
            if (roofDoors)
            {
                if (landingDoorRL != null) landingDoorRL.position = _landDoorRLClosed - Vector3.forward * shift;
                if (landingDoorRR != null) landingDoorRR.position = _landDoorRRClosed + Vector3.forward * shift;
            }
        }

        private void UpdateDoorFollowerOffset(Transform door)
        {
            if (door == null || cabCarShell == null) return;
            int idx = _carFollowers.IndexOf(door);
            if (idx >= 0) _carOffsets[idx] = door.position - cabCarShell.position;
        }

        private static AudioClip CreateRumbleClip()
        {
            int sr = 16000;
            int len = sr * 2;
            float[] data = new float[len];
            System.Random rng = new System.Random(101);
            float prev = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                prev = Mathf.Lerp(prev, (float)(rng.NextDouble() * 2.0 - 1.0), 0.04f);
                data[i] = Mathf.Clamp(prev * 2f + Mathf.Sin(2f * Mathf.PI * 48f * t) * 0.25f, -0.75f, 0.75f);
            }
            AudioClip clip = AudioClip.Create("LiftRumble", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateDingClip()
        {
            int sr = 22050;
            int len = Mathf.CeilToInt(sr * 0.7f);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t * 5.5f);
                data[i] = Mathf.Clamp((Mathf.Sin(2f * Mathf.PI * 880f * t) + 0.45f * Mathf.Sin(2f * Mathf.PI * 1760f * t)) * env * 0.45f, -0.9f, 0.9f);
            }
            AudioClip clip = AudioClip.Create("LiftDing", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
