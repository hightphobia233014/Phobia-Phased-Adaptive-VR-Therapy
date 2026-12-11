using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 4 crawl pipe: water flows toward the player (scrolling water surface + floating debris drifting
    /// from the far end to the pipe mouth), the rushing water is heard inside, and while the player crawls
    /// through, the pipe cracks and groans around them (random metal cracks, a jolt in the controllers).
    /// </summary>
    public class PipeFlow : MonoBehaviour
    {
        [SerializeField] private Renderer water;
        [SerializeField] private Vector2 scroll = new Vector2(0.18f, 0.12f);
        [Tooltip("Path of the water, from the far end to the mouth where the player enters.")]
        [SerializeField] private Transform[] path;
        [SerializeField] private Transform[] floaters;
        [SerializeField] private float flowSpeed = 0.55f;
        [SerializeField] private AudioSource rush;
        [SerializeField] private CrouchZone[] pipeZones;
        [SerializeField] private Vector2 crackGap = new Vector2(2.5f, 6f);

        private MaterialPropertyBlock _mpb;
        private Vector4 _st = new Vector4(1f, 1f, 0f, 0f);
        private float[] _progress;
        private float _length;
        private float _nextCrack;
        private static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (water != null && water.sharedMaterial != null && water.sharedMaterial.HasProperty(BaseMapST))
                _st = water.sharedMaterial.GetVector(BaseMapST);
            if (path != null) for (int i = 1; i < path.Length; i++) _length += Vector3.Distance(path[i - 1].position, path[i].position);
            if (floaters != null)
            {
                _progress = new float[floaters.Length];
                for (int i = 0; i < floaters.Length; i++) _progress[i] = (float)i / Mathf.Max(1, floaters.Length);
            }
        }

        private void Update()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            bool here = d != null && d.CurrentSection == SectionId.DamagedTunnel && !d.InSafeRoom;
            if (rush != null && here != rush.isPlaying) { if (here) rush.Play(); else rush.Stop(); }
            if (!here) return;

            if (water != null)
            {
                water.GetPropertyBlock(_mpb);
                _mpb.SetVector(BaseMapST, new Vector4(_st.x, _st.y, _st.z + Time.time * scroll.x, _st.w + Time.time * scroll.y));
                water.SetPropertyBlock(_mpb);
            }
            MoveFloaters();
            Cracks();
        }

        private void MoveFloaters()
        {
            if (floaters == null || path == null || path.Length < 2 || _length <= 0f) return;
            for (int i = 0; i < floaters.Length; i++)
            {
                if (floaters[i] == null) continue;
                _progress[i] += Time.deltaTime * flowSpeed / _length;
                if (_progress[i] > 1f) _progress[i] -= 1f;
                float along = _progress[i] * _length;
                Vector3 p = path[path.Length - 1].position, dir = Vector3.forward;
                for (int k = 1; k < path.Length; k++)
                {
                    float seg = Vector3.Distance(path[k - 1].position, path[k].position);
                    if (along <= seg) { dir = (path[k].position - path[k - 1].position).normalized; p = path[k - 1].position + dir * along; break; }
                    along -= seg;
                }
                float bob = Mathf.Sin(Time.time * 2.3f + i * 1.7f) * 0.012f;
                floaters[i].position = p + Vector3.up * bob + Vector3.Cross(Vector3.up, dir) * Mathf.Sin(i * 2.1f) * 0.12f;
                floaters[i].rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.7f + i) * 25f, Mathf.Sin(Time.time * 1.9f + i) * 6f);
            }
        }

        private void Cracks()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null || pipeZones == null || Time.time < _nextCrack) return;
            bool inPipe = false;
            for (int i = 0; i < pipeZones.Length; i++) if (pipeZones[i] != null && pipeZones[i].Contains(rig.Head.position)) { inPipe = true; break; }
            if (!inPipe) return;
            _nextCrack = Time.time + Random.Range(crackGap.x, crackGap.y);
            HorrorFX fx = HorrorFX.Instance;
            if (fx == null || fx.Bank == null) return;
            Vector3 at = rig.Head.position + rig.Head.forward * Random.Range(0.6f, 2.2f) + Random.insideUnitSphere * 0.4f;
            fx.At(HorrorAudioBank.Pick(fx.Bank.pipeCracks), at, 1f, 1.2f);
            fx.Shake(Random.Range(0.15f, 0.35f), 0.35f);
        }

#if UNITY_EDITOR
        public void EditorConfigure(Renderer w, Transform[] p, Transform[] f, AudioSource r, CrouchZone[] zones)
        {
            water = w; path = p; floaters = f; rush = r; pipeZones = zones;
        }
#endif
    }
}
