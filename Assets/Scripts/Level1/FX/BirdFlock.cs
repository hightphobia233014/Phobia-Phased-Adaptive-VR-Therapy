using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FearExposure.Level1
{
    /// <summary>
    /// Birds circling the towers at many heights, and every so often a large bird (the "eagle moment"
    /// of the reference video) glides past the player close, at eye level, with a whoosh.
    /// Seeing something alive move through the empty air - above AND below you - is one of the
    /// strongest scale cues there is. Birds are built from 3 tiny meshes (no assets, no colliders,
    /// Ignore Raycast layer). Fly-by paths are checked with a line cast so birds never cross walls.
    /// </summary>
    public class BirdFlock : MonoBehaviour
    {
        [SerializeField] private int birdCount = 16;
        [SerializeField] private Vector3 orbitCenter = Vector3.zero;
        [SerializeField] private Vector2 orbitRadius = new Vector2(35f, 170f);
        [SerializeField] private Vector2 orbitHeight = new Vector2(120f, 430f);
        [SerializeField] private Vector2 speed = new Vector2(7f, 13f);
        [SerializeField] private Color birdColor = new Color(0.12f, 0.11f, 0.1f, 1f);

        [Header("Close fly-by")]
        [SerializeField] private bool flyBys = true;
        [SerializeField] private Vector2 flyByEverySeconds = new Vector2(18f, 40f);
        [SerializeField] private float flyByDistance = 9f;
        [SerializeField] private float eagleWingspan = 2.1f;
        [SerializeField] private Color eagleColor = new Color(0.33f, 0.22f, 0.13f, 1f);
        [Header("Ambient bird calls")]
        [SerializeField] private bool ambientChirps = true;
        [SerializeField] private Vector2 chirpEverySeconds = new Vector2(3.5f, 8.5f);
        [Tooltip("Recorded bird calls (songbirds, pigeons, gulls). Picked at random, never the same one twice in a row. Empty = built-in synth chirps.")]
        [SerializeField] private AudioClip[] birdCalls;
        [Tooltip("Cry played when the big bird flies past. Empty = built-in synth call.")]
        [SerializeField] private AudioClip flyByCall;
        [Tooltip("Off = the big bird passes with only a whoosh (no cry). The skyline is a city: no gull/owl calls.")]
        [SerializeField] private bool flyByCry = true;

        private class Bird
        {
            public Transform root, left, right;
            public float radius, height, angle, angSpeed, flapPhase, flapRate, bob;
            public bool clockwise;
        }

        private readonly List<Bird> _birds = new List<Bird>();
        private Bird _eagle;
        private Vector3 _flyFrom, _flyTo;
        private float _flyT = -1f, _flyDuration, _nextFlyBy, _nextChirp;
        private bool _whooshed;
        private Material _mat, _eagleMat;
        private Mesh _bodyMesh, _wingMesh;
        private ImmersionDirector _immersion;

        private void Start()
        {
            _immersion = FindAnyObjectByType<ImmersionDirector>();
            _mat = MakeMat(birdColor);
            _eagleMat = MakeMat(eagleColor);
            _bodyMesh = BodyMesh();
            _wingMesh = WingMesh();

            for (int i = 0; i < birdCount; i++)
            {
                Bird b = Build("Bird_" + i, Random.Range(0.6f, 1.0f), _mat);
                b.radius = Random.Range(orbitRadius.x, orbitRadius.y);
                b.height = Random.Range(orbitHeight.x, orbitHeight.y);
                b.angle = Random.Range(0f, Mathf.PI * 2f);
                b.clockwise = Random.value > 0.5f;
                b.angSpeed = Random.Range(speed.x, speed.y) / b.radius;
                b.flapRate = Random.Range(5f, 8f);
                b.flapPhase = Random.Range(0f, 10f);
                _birds.Add(b);
            }

            _eagle = Build("Eagle", eagleWingspan, _eagleMat);
            _eagle.flapRate = 2.2f;
            _eagle.root.gameObject.SetActive(false);
            _nextFlyBy = Time.time + Random.Range(8f, 16f);
            _nextChirp = Time.time + Random.Range(1.5f, 3.8f);
        }

        private static Material MakeMat(Color c)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
            Material m = new Material(s);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.enableInstancing = true;
            return m;
        }

        private Bird Build(string name, float span, Material mat)
        {
            Bird b = new Bird();
            b.root = new GameObject(name).transform;
            b.root.SetParent(transform, false);
            b.root.gameObject.layer = 2;
            b.root.localScale = Vector3.one * span;
            Part(b.root, _bodyMesh, mat, Vector3.zero);
            b.left = new GameObject("L").transform; b.left.SetParent(b.root, false); b.left.gameObject.layer = 2;
            b.right = new GameObject("R").transform; b.right.SetParent(b.root, false); b.right.gameObject.layer = 2;
            b.right.localScale = new Vector3(-1f, 1f, 1f);
            Part(b.left, _wingMesh, mat, Vector3.zero);
            Part(b.right, _wingMesh, mat, Vector3.zero);
            return b;
        }

        private static void Part(Transform parent, Mesh mesh, Material mat, Vector3 pos)
        {
            GameObject go = new GameObject("Mesh");
            go.layer = 2;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static Mesh BodyMesh()
        {
            Mesh m = new Mesh { name = "BirdBody" };
            m.vertices = new[] { new Vector3(0, 0, 0.32f), new Vector3(0.04f, 0, 0), new Vector3(-0.04f, 0, 0), new Vector3(0, 0.035f, 0), new Vector3(0, -0.03f, 0), new Vector3(0, 0, -0.3f), new Vector3(0.07f, 0, -0.38f), new Vector3(-0.07f, 0, -0.38f) };
            m.triangles = new[] { 0, 1, 3, 0, 3, 2, 0, 4, 1, 0, 2, 4, 5, 3, 1, 5, 2, 3, 5, 1, 4, 5, 4, 2, 5, 6, 7, 5, 7, 6 };
            m.RecalculateNormals();
            return m;
        }

        private static Mesh WingMesh()
        {
            // Swept wing from the shoulder (x = 0) to the tip (x = 0.5); double-sided by duplicate faces.
            Mesh m = new Mesh { name = "BirdWing" };
            m.vertices = new[] { new Vector3(0.02f, 0, 0.1f), new Vector3(0.02f, 0, -0.12f), new Vector3(0.28f, 0.01f, 0.04f), new Vector3(0.5f, 0.02f, -0.12f), new Vector3(0.26f, 0, -0.16f) };
            m.triangles = new[] { 0, 2, 1, 1, 2, 4, 2, 3, 4, 0, 1, 2, 1, 4, 2, 2, 4, 3 };
            m.RecalculateNormals();
            return m;
        }

        private void Update()
        {
            float t = Time.time;
            for (int i = 0; i < _birds.Count; i++)
            {
                Bird b = _birds[i];
                float dir = b.clockwise ? -1f : 1f;
                b.angle += dir * b.angSpeed * Time.deltaTime;
                float y = b.height + Mathf.Sin(t * 0.3f + i) * 6f;
                Vector3 p = orbitCenter + new Vector3(Mathf.Cos(b.angle) * b.radius, y, Mathf.Sin(b.angle) * b.radius);
                Vector3 tangent = new Vector3(-Mathf.Sin(b.angle), 0f, Mathf.Cos(b.angle)) * dir;
                b.root.position = p;
                b.root.rotation = Quaternion.LookRotation(tangent, Vector3.up) * Quaternion.Euler(0f, 0f, -dir * 20f); // bank
                Flap(b, t, Mathf.PerlinNoise(i, t * 0.15f) > 0.55f); // glide sometimes
            }
            UpdateAmbientChirps();
            FlyBy();
        }

        private void UpdateAmbientChirps()
        {
            if (!ambientChirps || _birds.Count == 0 || Time.time < _nextChirp) return;
            _nextChirp = Time.time + Random.Range(chirpEverySeconds.x, chirpEverySeconds.y);

            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;

            if (_immersion == null) _immersion = FindAnyObjectByType<ImmersionDirector>();
            float openness = _immersion != null ? _immersion.Openness : 0.6f;
            float vol = Mathf.Lerp(0.28f, 0.72f, openness);

            Bird pick = _birds[Random.Range(0, _birds.Count)];
            Vector3 dir = pick.root.position - rig.Head.position;
            if (dir.sqrMagnitude < 1f) dir = rig.Head.forward;
            Vector3 callPos = rig.Head.position + dir.normalized * Random.Range(16f, 26f);

            AudioClip clip = PickBirdCall();
            float pitch = HasRecordedCalls ? Random.Range(0.94f, 1.06f) : 1f;
            ImmersionDirector.PlayAt(clip, callPos, vol, 26f, pitch);
        }

        private int _lastCall = -1;
        private bool HasRecordedCalls => birdCalls != null && birdCalls.Length > 0;

        private AudioClip PickBirdCall()
        {
            if (!HasRecordedCalls) return Random.value > 0.45f ? ProceduralAudio.BirdCall : ProceduralAudio.Chirp;
            int i = Random.Range(0, birdCalls.Length);
            if (birdCalls.Length > 1 && i == _lastCall) i = (i + 1) % birdCalls.Length;
            _lastCall = i;
            return birdCalls[i];
        }

#if UNITY_EDITOR
        /// <summary>Editor: no bird calls at all (city ambience instead).</summary>
        public void EditorSilenceCalls()
        {
            ambientChirps = false;
            birdCalls = new AudioClip[0];
            flyByCall = null;
            flyByCry = false;
        }

        public void EditorSetCalls(AudioClip[] calls, AudioClip flyBy)
        {
            birdCalls = calls;
            flyByCall = flyBy;
        }
#endif

        private static void Flap(Bird b, float t, bool glide)
        {
            float a = glide ? 4f : Mathf.Sin((t + b.flapPhase) * b.flapRate) * 35f;
            b.left.localRotation = Quaternion.Euler(0f, 0f, a);
            b.right.localRotation = Quaternion.Euler(0f, 0f, -a);
        }

        private void FlyBy()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (!flyBys || rig == null || rig.Head == null || rig.IsAttached) return;

            if (_flyT < 0f)
            {
                if (Time.time < _nextFlyBy) return;
                _nextFlyBy = Time.time + Random.Range(flyByEverySeconds.x, flyByEverySeconds.y);
                TryStartFlyBy(rig);
                return;
            }

            _flyT += Time.deltaTime / _flyDuration;
            if (_flyT >= 1f)
            {
                _flyT = -1f;
                _eagle.root.gameObject.SetActive(false);
                return;
            }
            Vector3 p = Vector3.Lerp(_flyFrom, _flyTo, _flyT) + Vector3.up * Mathf.Sin(_flyT * Mathf.PI) * 1.5f;
            _eagle.root.position = p;
            _eagle.root.rotation = Quaternion.LookRotation(_flyTo - _flyFrom, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(_flyT * 6f) * 8f);
            Flap(_eagle, Time.time, Mathf.Repeat(_flyT, 0.35f) > 0.12f);

            if (!_whooshed && _flyT > 0.42f)
            {
                _whooshed = true;
                ImmersionDirector.PlayAt(ProceduralAudio.Whoosh, p, 0.95f, 14f);
                if (flyByCry) ImmersionDirector.PlayAt(flyByCall != null ? flyByCall : ProceduralAudio.BirdCall, p + Vector3.up, 0.65f, 18f);
            }
        }

        private void TryStartFlyBy(PlayerRig rig)
        {
            Vector3 head = rig.Head.position;
            Vector3 fwd = rig.Head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);

            // Try a few paths that cross in front of the player's view; keep the first one with open air.
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float dist = flyByDistance * Random.Range(0.8f, 1.6f);
                Vector3 mid = head + Quaternion.AngleAxis(Random.Range(-35f, 35f), Vector3.up) * fwd * dist + Vector3.up * Random.Range(-2f, 3f);
                float side = Random.value > 0.5f ? 1f : -1f;
                Vector3 from = mid - right * side * 70f + fwd * Random.Range(-15f, 15f);
                Vector3 to = mid + right * side * 70f + fwd * Random.Range(-15f, 15f);
                if (Physics.Linecast(from, mid, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Linecast(mid, to, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Linecast(head, mid, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    // Behind glass is fine (seen through the window), behind a wall is not.
                    RaycastHit h;
                    if (Physics.Linecast(head, mid, out h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        && !h.collider.name.Contains("Glass")) continue;
                }
                _flyFrom = from;
                _flyTo = to;
                _flyDuration = 140f / Random.Range(11f, 15f);
                _flyT = 0f;
                _whooshed = false;
                _eagle.root.gameObject.SetActive(true);
                return;
            }
        }
    }
}
