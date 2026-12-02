using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// Multi-floor elevator (G, 25, 50, 75, R ... any list of stops).
    ///
    /// - Every call button (outside, on each landing) and every cab button (inside) works ALL the time,
    ///   not only when a tutorial step asks for it. Requests are queued and served in order.
    /// - The cab physically travels with the player inside. The player keeps head look and snap/smooth
    ///   TURN while riding (only walking/teleport/gravity are paused), so free look works in the cab.
    /// - Doors: the landing door of the floor AND the cab's own doors open on arrival at every floor.
    ///   Open / Close buttons in the cab, and doors re-open if the player stands in the doorway.
    /// - View: renderers listed in "Hide While Riding" (walls, slabs and core between the cab's glass
    ///   back wall and the outside) are hidden only while the player rides, so the glass shows the city.
    ///
    /// Set it up with:  Level 1 > Skyline Fixes > 3. Elevator (multi-floor).
    /// The public API used by HallwayStep / ElevatorRideStep (OpenCabDoor, CabDoorOpen, StartRide,
    /// RideStarted, RideFinished, IsRiding, Validate) is unchanged.
    /// </summary>
    public class ElevatorController : MonoBehaviour
    {
        public enum RideMode { TeleportWithFade, PhysicalRise }

        [Serializable]
        public class Floor
        {
            [Tooltip("Text shown on the floor counter when the cab is here (G, 25, 50, 75, R).")]
            public string label = "50";
            [Tooltip("Floor number used for the counter between stops (G = 0, R = 100).")]
            public int number = 50;
            [Tooltip("World Y of Cab Root when the cab is stopped at this floor.")]
            public float cabY;
            [Tooltip("The sliding doors on this landing (outside the cab).")]
            public SlidingDoor landingDoor;
            [Tooltip("Call button on this landing (outside).")]
            public WorldButton callButton;
            [Tooltip("This floor's button on the panel inside the cab.")]
            public WorldButton cabButton;
            [Tooltip("Where the player re-appears on this floor after a fall (optional).")]
            public Transform respawnPoint;
        }

        [Header("Floors (bottom to top)")]
        [SerializeField] private List<Floor> floors = new List<Floor>();
        [Tooltip("-1 = the floor nearest to where the cab sits in the scene.")]
        [SerializeField] private int startFloorIndex = -1;

        [Header("Cab")]
        [Tooltip("The moving cab. The player is parented to it during the ride.")]
        [SerializeField] private Transform cabRoot;
        [Tooltip("Renderer of the cab shell. Used to know whether the player is inside.")]
        [SerializeField] private Renderer cabShell;
        [Tooltip("The cab's own doors (children of Cab Root, they travel with it).")]
        [SerializeField] private SlidingDoor cabDoors;
        [SerializeField] private WorldButton openButton;
        [SerializeField] private WorldButton closeButton;

        [Header("Ride")]
        [SerializeField] private float metersPerSecond = 8f;
        [SerializeField] private float minRideSeconds = 6f;
        [SerializeField] private float maxRideSeconds = 40f;
        [SerializeField] private float pauseAfterDoorsClose = 1f;
        [Tooltip("0 = doors stay open until someone presses a button (calmest for therapy).")]
        [SerializeField] private float autoCloseSeconds = 0f;
        [Tooltip("ON = the player can still snap/smooth turn and look around while riding.")]
        [SerializeField] private bool keepTurningWhileRiding = true;
        [Tooltip("Renderers between the cab's glass wall and the outside. Hidden only while the player rides.")]
        [SerializeField] private Renderer[] hideWhileRiding = new Renderer[0];

        [Header("Floor counter")]
        [Tooltip("Every display that should show the current floor (inside the cab, beside the doors).")]
        [SerializeField] private TMP_Text[] floorCounters;

        [Header("Sound and feel")]
        [SerializeField] private AudioSource rumbleLoop;
        [SerializeField] private AudioSource dingSource;
        [SerializeField] private float rumbleVolume = 0.35f;
        [SerializeField] private float hapticEverySeconds = 2.5f;

#pragma warning disable 0414
        [Header("Legacy single-ride settings (only used when the Floors list is empty)")]
        [SerializeField] private SlidingDoor cabDoor;
        [SerializeField] private SlidingDoor arrivalDoor;
        [SerializeField] private RideMode mode = RideMode.PhysicalRise;
        [SerializeField] private float rideSeconds = 24f;
        [SerializeField] private float fadeSeconds = 0.7f;
        [SerializeField] private Transform arrivalStandPoint;
        [SerializeField] private FadeOverlay fade;
        [SerializeField] private Transform topAnchor;
        [SerializeField] private int startFloor = 50;
        [SerializeField] private int endFloor = 100;
#pragma warning restore 0414

        /// <summary>Raised when the cab leaves WITH the player inside.</summary>
        public event Action RideStarted;
        /// <summary>Raised when the cab arrives WITH the player inside.</summary>
        public event Action RideFinished;
        /// <summary>Floor the cab is leaving, and whether the player is riding.</summary>
        public event Action<Floor, bool> Departed;
        /// <summary>Floor the cab arrived at, and whether the player rode along.</summary>
        public event Action<Floor, bool> Arrived;

        public bool IsRiding { get { return _moving; } }
        public bool IsMoving { get { return _moving; } }
        public bool PlayerIsRiding { get { return _riderAttached; } }
        public bool DoorsOpen { get { return _doorsOpen; } }
        public int CurrentFloorIndex { get { return _current; } }
        public IList<Floor> Floors { get { return floors; } }
        public Floor CurrentFloor { get { return (_current >= 0 && _current < floors.Count) ? floors[_current] : null; } }
        public Transform CabRoot { get { return cabRoot; } }

        /// <summary>True when the doors are open at the floor the player is standing on.</summary>
        public bool CabDoorOpen { get { return !_moving && _doorsOpen && _current == PlayerFloorIndex(); } }

        private readonly List<int> _queue = new List<int>();
        private readonly List<Action> _unhook = new List<Action>();
        private int _current = -1;
        private bool _moving;
        private bool _doorsOpen;
        private bool _riderAttached;
        private float _holdUntil;
        private float _openedAt;
        private float _cabFloorOffset = 1.2f;
        private string _lastCounter;
        private Coroutine _loop;

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            BuildLegacyFloorsIfNeeded();
            if (cabRoot != null && cabShell != null)
                _cabFloorOffset = cabShell.bounds.min.y - cabRoot.position.y;
            UnblockDoorFrames();
        }

        /// <summary>
        /// Ensures rooftop/stairway U-frames (Elevator_DoorFrame, StairDoor_Frame) use a hollow concave MeshCollider
        /// instead of a solid BoxCollider that would seal the elevator doorway when doors slide open.
        /// </summary>
        private static void UnblockDoorFrames()
        {
            BoxCollider[] boxes = FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < boxes.Length; i++)
            {
                BoxCollider bc = boxes[i];
                if (bc == null || bc.isTrigger) continue;
                string n = bc.gameObject.name;
                if (n != "Elevator_DoorFrame" && n != "StairDoor_Frame") continue;

                GameObject go = bc.gameObject;
                Destroy(bc);
                MeshFilter mf = go.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && go.GetComponent<MeshCollider>() == null)
                {
                    MeshCollider mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = false;
                }
                Physics.SyncTransforms();
                Debug.Log("[Elevator] Replaced doorway-blocking BoxCollider on '" + n + "' with hollow MeshCollider.", go);
            }
        }

        private void OnEnable()
        {
            HookButtons();
            _loop = StartCoroutine(ServeLoop());
        }

        private void OnDisable()
        {
            for (int i = 0; i < _unhook.Count; i++) _unhook[i]();
            _unhook.Clear();
            if (_loop != null) StopCoroutine(_loop);
            _loop = null;

            // Never leave the player stuck if this object is switched off mid-ride.
            if (_riderAttached) ReleaseRider();
            if (rumbleLoop != null) rumbleLoop.Stop();
            _moving = false;
        }

        private void Start()
        {
            if (floors.Count == 0 || cabRoot == null) return;
            _current = (startFloorIndex >= 0 && startFloorIndex < floors.Count) ? startFloorIndex : NearestFloorToCab();
            Vector3 p = cabRoot.position;
            cabRoot.position = new Vector3(p.x, floors[_current].cabY, p.z);
            ShowCounter(floors[_current].label);
        }

        private void BuildLegacyFloorsIfNeeded()
        {
            if (floors.Count > 0 || cabRoot == null) return;
            floors.Add(new Floor { label = startFloor.ToString(), number = startFloor, cabY = cabRoot.position.y, landingDoor = cabDoor });
            if (topAnchor != null)
            {
                string label = endFloor >= 100 ? "R" : endFloor.ToString();
                floors.Add(new Floor { label = label, number = endFloor, cabY = topAnchor.position.y, landingDoor = arrivalDoor });
            }
            Debug.LogWarning("[Elevator] Floors list was empty - running in 2-stop legacy mode. Run 'Level 1 > Skyline Fixes > 3. Elevator (multi-floor)' for all floors.", this);
        }

        private void HookButtons()
        {
            for (int i = 0; i < floors.Count; i++)
            {
                int index = i;
                Floor f = floors[i];
                if (f.callButton != null)
                {
                    WorldButton b = f.callButton;
                    Action a = () => Request(index);
                    b.Pressed += a;
                    _unhook.Add(() => { if (b != null) b.Pressed -= a; });
                }
                if (f.cabButton != null)
                {
                    WorldButton b = f.cabButton;
                    Action a = () => Request(index);
                    b.Pressed += a;
                    _unhook.Add(() => { if (b != null) b.Pressed -= a; });
                }
            }
            if (openButton != null)
            {
                WorldButton b = openButton;
                Action a = PressOpen;
                b.Pressed += a;
                _unhook.Add(() => { if (b != null) b.Pressed -= a; });
            }
            if (closeButton != null)
            {
                WorldButton b = closeButton;
                Action a = PressClose;
                b.Pressed += a;
                _unhook.Add(() => { if (b != null) b.Pressed -= a; });
            }
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Ask the cab to stop at a floor (by list index).</summary>
        public void Request(int floorIndex)
        {
            if (floorIndex < 0 || floorIndex >= floors.Count) return;
            if (!_moving && floorIndex == _current)
            {
                // Already here: (re)open and hold the doors for a moment.
                _holdUntil = Time.time + 3f;
                OpenDoors();
                return;
            }
            if (!_queue.Contains(floorIndex)) _queue.Add(floorIndex);
            SetRequestedLight(floorIndex, true);
        }

        /// <summary>Ask the cab to stop at a floor by its label (G, 25, 50, 75, R).</summary>
        public void RequestFloor(string label)
        {
            Request(IndexOf(label));
        }

        public int IndexOf(string label)
        {
            for (int i = 0; i < floors.Count; i++)
                if (string.Equals(floors[i].label, label, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>Hallway step: bring the cab to the player's floor and open it.</summary>
        public void OpenCabDoor()
        {
            int f = PlayerFloorIndex();
            Request(f >= 0 ? f : _current);
        }

        /// <summary>Legacy: travel to End Floor.</summary>
        public void StartRide()
        {
            int idx = -1;
            for (int i = 0; i < floors.Count; i++) if (floors[i].number == endFloor) idx = i;
            Request(idx >= 0 ? idx : floors.Count - 1);
        }

        public void PressOpen()
        {
            if (_moving) return;
            _holdUntil = Time.time + 4f;
            OpenDoors();
        }

        public void PressClose()
        {
            if (_moving) return;
            _holdUntil = 0f;
            CloseDoors();
        }

        /// <summary>Respawn point configured for a floor number (25, 50, 75...), or null.</summary>
        public Transform GetRespawnPoint(int floorNumber)
        {
            for (int i = 0; i < floors.Count; i++)
                if (floors[i].number == floorNumber) return floors[i].respawnPoint;
            return null;
        }

        /// <summary>World Y of the walkable floor surface at a stop.</summary>
        public float FloorSurfaceY(int index)
        {
            return floors[index].cabY + _cabFloorOffset;
        }

        /// <summary>Index of the floor the player is standing on (nearest by height).</summary>
        public int PlayerFloorIndex()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || floors.Count == 0) return _current;
            float y = rig.FeetPosition.y;
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < floors.Count; i++)
            {
                float d = Mathf.Abs(FloorSurfaceY(i) - y);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public bool IsPlayerInsideCab()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return false;
            Bounds b = CabBounds();
            Vector3 f = rig.FeetPosition;
            return f.x > b.min.x + 0.05f && f.x < b.max.x - 0.05f
                && f.z > b.min.z + 0.05f && f.z < b.max.z - 0.05f
                && f.y > b.min.y - 0.6f && f.y < b.min.y + 1.0f;
        }

        // ------------------------------------------------------------------ state machine

        private IEnumerator ServeLoop()
        {
            while (true)
            {
                if (autoCloseSeconds > 0f && _doorsOpen && !_moving && _queue.Count == 0
                    && Time.time - _openedAt > autoCloseSeconds && Time.time >= _holdUntil && !PlayerInDoorway())
                {
                    CloseDoors();
                }

                if (_queue.Count == 0 || floors.Count == 0 || cabRoot == null)
                {
                    yield return null;
                    continue;
                }

                int target = _queue[0];
                if (target == _current)
                {
                    _queue.RemoveAt(0);
                    SetRequestedLight(target, false);
                    OpenDoors();
                    yield return null;
                    continue;
                }

                // Let the player finish stepping in/out.
                while (Time.time < _holdUntil) yield return null;

                CloseDoors();
                float waited = 0f;
                bool interrupted = false;
                while (!DoorsFullyClosed() && waited < 8f)
                {
                    if (Time.time < _holdUntil) { interrupted = true; break; }
                    if (PlayerInDoorway())
                    {
                        // Safety edge: never close on the player.
                        _holdUntil = Time.time + 2f;
                        interrupted = true;
                        break;
                    }
                    waited += Time.deltaTime;
                    yield return null;
                }
                if (interrupted)
                {
                    OpenDoors();
                    yield return null;
                    continue;
                }

                yield return new WaitForSeconds(pauseAfterDoorsClose);
                if (_queue.Count == 0) continue;
                target = _queue[0];
                if (target == _current) continue;
                yield return StartCoroutine(RideTo(target));
            }
        }

        private IEnumerator RideTo(int target)
        {
            PlayerRig rig = PlayerRig.Instance;
            bool rider = rig != null && IsPlayerInsideCab();
            Floor from = floors[_current];

            _moving = true;
            if (Departed != null) Departed(from, rider);
            if (rider)
            {
                _riderAttached = true;
                rig.AttachTo(cabRoot);
                rig.SetMovementEnabled(false, keepTurningWhileRiding);
                SetViewHidden(true);
                if (RideStarted != null) RideStarted();
            }

            // The rumble is only for the rider (it is not positioned on the cab).
            if (rumbleLoop != null && rider)
            {
                rumbleLoop.volume = 0f;
                rumbleLoop.loop = true;
                rumbleLoop.Play();
            }

            Vector3 start = cabRoot.position;
            float endY = floors[target].cabY;
            float dist = Mathf.Abs(endY - start.y);
            float duration = Mathf.Clamp(dist / Mathf.Max(0.1f, metersPerSecond), minRideSeconds, maxRideSeconds);
            float t = 0f;
            float hapticTimer = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / duration;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                float y = Mathf.Lerp(start.y, endY, k);
                cabRoot.position = new Vector3(start.x, y, start.z);
                ShowCounter(LabelForCabY(y));

                if (rumbleLoop != null && rider)
                    rumbleLoop.volume = rumbleVolume * Mathf.Clamp01(Mathf.Min(t * 6f, (1f - t) * 6f));

                hapticTimer += Time.deltaTime;
                if (rider && hapticTimer >= hapticEverySeconds)
                {
                    hapticTimer = 0f;
                    rig.Pulse(0.08f, 0.25f);
                }
                yield return null;
            }

            cabRoot.position = new Vector3(start.x, endY, start.z);
            _current = target;
            _queue.Remove(target);
            SetRequestedLight(target, false);
            ShowCounter(floors[target].label);

            if (rumbleLoop != null) rumbleLoop.Stop();
            // Ding for the rider, or for a player waiting on that landing.
            if (dingSource != null && (rider || PlayerFloorIndex() == target)) dingSource.Play();

            if (rider) ReleaseRider();
            _moving = false;

            OpenDoors();
            _holdUntil = Time.time + 2.5f;
            if (Arrived != null) Arrived(floors[target], rider);
            if (rider && RideFinished != null) RideFinished();
        }

        private void ReleaseRider()
        {
            _riderAttached = false;
            SetViewHidden(false);
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null) return;
            rig.Detach();
            rig.SetMovementEnabled(true, keepTurningWhileRiding);
        }

        // ------------------------------------------------------------------ doors

        private void OpenDoors()
        {
            if (cabDoors != null) cabDoors.Open();
            Floor f = CurrentFloor;
            if (f != null && f.landingDoor != null) f.landingDoor.Open();
            if (!_doorsOpen) _openedAt = Time.time;
            _doorsOpen = true;
        }

        private void CloseDoors()
        {
            if (cabDoors != null) cabDoors.Close();
            Floor f = CurrentFloor;
            if (f != null && f.landingDoor != null) f.landingDoor.Close();
            _doorsOpen = false;
        }

        private bool DoorsFullyClosed()
        {
            Floor f = CurrentFloor;
            bool landing = f == null || f.landingDoor == null || f.landingDoor.IsClosed;
            bool cab = cabDoors == null || cabDoors.IsClosed;
            return landing && cab;
        }

        private bool PlayerInDoorway()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || cabShell == null) return false;
            Bounds b = CabBounds();
            Vector3 feet = rig.FeetPosition;
            if (Mathf.Abs(feet.y - b.min.y) > 1.2f) return false;

            // The door side of the cab is the side facing the landing door.
            float frontX = b.min.x;
            Floor f = CurrentFloor;
            if (f != null && f.landingDoor != null)
            {
                Vector3 doorPos = f.landingDoor.transform.position;
                Renderer r = f.landingDoor.GetComponentInChildren<Renderer>();
                if (r != null) doorPos = r.bounds.center;
                if (Mathf.Abs(doorPos.x - b.max.x) < Mathf.Abs(doorPos.x - b.min.x)) frontX = b.max.x;
            }
            return Mathf.Abs(feet.x - frontX) < 0.4f && Mathf.Abs(feet.z - b.center.z) < 0.65f;
        }

        // ------------------------------------------------------------------ helpers

        private Bounds CabBounds()
        {
            if (cabShell != null) return cabShell.bounds;
            Vector3 c = cabRoot != null ? cabRoot.position : transform.position;
            return new Bounds(c + new Vector3(0f, 1.3f, 0f), new Vector3(2.4f, 2.6f, 2.2f));
        }

        private int NearestFloorToCab()
        {
            int best = 0;
            float bestD = float.MaxValue;
            float y = cabRoot.position.y;
            for (int i = 0; i < floors.Count; i++)
            {
                float d = Mathf.Abs(floors[i].cabY - y);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private string LabelForCabY(float y)
        {
            for (int i = 0; i < floors.Count; i++)
                if (Mathf.Abs(floors[i].cabY - y) < 0.5f) return floors[i].label;

            for (int i = 0; i < floors.Count - 1; i++)
            {
                float a = floors[i].cabY, b = floors[i + 1].cabY;
                float lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                if (y >= lo && y <= hi && hi - lo > 0.01f)
                {
                    float k = (y - a) / (b - a);
                    int n = Mathf.RoundToInt(Mathf.Lerp(floors[i].number, floors[i + 1].number, k));
                    if (n <= 0) return "G";
                    return n.ToString();
                }
            }
            return floors.Count > 0 ? floors[NearestFloorToCab()].label : "";
        }

        private void ShowCounter(string text)
        {
            if (text == _lastCounter || floorCounters == null) return;
            _lastCounter = text;
            for (int i = 0; i < floorCounters.Length; i++)
                if (floorCounters[i] != null) floorCounters[i].text = text;
        }

        private void SetViewHidden(bool hidden)
        {
            if (hideWhileRiding == null) return;
            for (int i = 0; i < hideWhileRiding.Length; i++)
                if (hideWhileRiding[i] != null) hideWhileRiding[i].forceRenderingOff = hidden;
        }

        private void SetRequestedLight(int index, bool on)
        {
            if (index < 0 || index >= floors.Count) return;
            if (floors[index].cabButton != null) floors[index].cabButton.SetAttention(on);
            if (floors[index].callButton != null) floors[index].callButton.SetAttention(on);
        }

#if UNITY_EDITOR
        /// <summary>Used by the Skyline Fixes editor tool.</summary>
        public void EditorConfigure(Transform root, Renderer shell, List<Floor> newFloors, SlidingDoor doors,
                                    WorldButton open, WorldButton close, Renderer[] hide, int startIndex)
        {
            cabRoot = root;
            cabShell = shell;
            floors = newFloors;
            cabDoors = doors;
            openButton = open;
            closeButton = close;
            hideWhileRiding = hide;
            startFloorIndex = startIndex;
            mode = RideMode.PhysicalRise;
        }
#endif

        private void OnDrawGizmosSelected()
        {
            if (cabRoot == null) return;
            Gizmos.color = Color.yellow;
            for (int i = 0; i < floors.Count; i++)
            {
                Vector3 p = new Vector3(cabRoot.position.x, floors[i].cabY, cabRoot.position.z);
                Gizmos.DrawWireCube(p + Vector3.up * 1.3f, new Vector3(2.4f, 2.6f, 2.2f));
            }
        }

        public void Validate(ValidationReport report)
        {
            report.Require(cabRoot, "Cab Root", this);
            if (floors.Count < 2 && topAnchor == null)
                report.Error("Elevator needs at least 2 floors. Run 'Level 1 > Skyline Fixes > 3. Elevator (multi-floor)'.", this);
            for (int i = 0; i < floors.Count; i++)
            {
                Floor f = floors[i];
                if (f.landingDoor == null) report.Warn("Floor " + f.label + " has no Landing Door - nothing will open there.", this);
                else f.landingDoor.Validate(report);
                if (f.cabButton == null) report.Warn("Floor " + f.label + " has no Cab Button.", this);
            }
            if (cabShell == null) report.Warn("Cab Shell is empty - the elevator cannot tell whether the player is inside.", this);
            if (cabDoors == null) report.Warn("Cab Doors are empty - the cab will ride with an open front.", this);
            if (floorCounters == null || floorCounters.Length == 0)
                report.Warn("No Floor Counters assigned - the ride will have no number display.", this);
        }
    }
}
