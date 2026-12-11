using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Rocks breaking off the ceiling. The rocks are real scene objects hidden up in the ceiling; when the
    /// player walks into the zone (or a quake hits) they drop with gravity, crash and settle. Once they lie
    /// still their colliders switch off so they can never block the way. Reset with the section.
    /// </summary>
    public class RockFall : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private ZoneVolume zone;
        [SerializeField] private Rigidbody[] rocks;
        [SerializeField] private float spread = 0.35f;
        [SerializeField] private float shake = 0.5f;
        [SerializeField] private bool onlyOnce = true;

        public SectionId Section => SectionId.DamagedTunnel;
        public bool Used => _used;

        private Vector3[] _pos;
        private Quaternion[] _rot;
        private bool _used;

        private void Awake()
        {
            if (rocks == null) return;
            _pos = new Vector3[rocks.Length];
            _rot = new Quaternion[rocks.Length];
            for (int i = 0; i < rocks.Length; i++)
            {
                if (rocks[i] == null) continue;
                _pos[i] = rocks[i].transform.position;
                _rot[i] = rocks[i].transform.rotation;
                rocks[i].isKinematic = true;
                rocks[i].gameObject.SetActive(false);
            }
        }

        private void OnEnable() { if (zone != null) zone.Entered += Fire; }
        private void OnDisable() { if (zone != null) zone.Entered -= Fire; }

        public void Fire()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            if ((_used && onlyOnce) || d == null || d.CurrentSection != SectionId.DamagedTunnel || rocks == null) return;
            _used = true;
            StartCoroutine(Drop());
        }

        private IEnumerator Drop()
        {
            HorrorFX fx = HorrorFX.Instance;
            if (fx != null && fx.Bank != null) fx.At(fx.Bank.caveIn, transform.position, 1f, 3f);
            fx?.Shake(shake, 0.9f);
            for (int i = 0; i < rocks.Length; i++)
            {
                Rigidbody r = rocks[i];
                if (r == null) continue;
                r.transform.SetPositionAndRotation(_pos[i], _rot[i]);
                r.gameObject.SetActive(true);
                Collider c = r.GetComponent<Collider>();
                if (c != null) c.enabled = true;
                r.isKinematic = false;
                r.linearVelocity = new Vector3(Random.Range(-spread, spread), -1.5f, Random.Range(-spread, spread));
                r.angularVelocity = Random.insideUnitSphere * 6f;
                if (fx != null && fx.Bank != null && i % 2 == 0) fx.At(HorrorAudioBank.Pick(fx.Bank.rockFalls), r.position, 0.9f, 2f);
                yield return new WaitForSeconds(Random.Range(0.05f, 0.25f));
            }
            yield return new WaitForSeconds(2.5f);
            for (int i = 0; i < rocks.Length; i++)
            {
                if (rocks[i] == null) continue;
                rocks[i].isKinematic = true;
                Collider c = rocks[i].GetComponent<Collider>();
                if (c != null) c.enabled = false;   // lying rubble never blocks the route
            }
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            _used = false;
            if (rocks == null) return;
            for (int i = 0; i < rocks.Length; i++)
            {
                if (rocks[i] == null) continue;
                rocks[i].isKinematic = true;
                rocks[i].transform.SetPositionAndRotation(_pos[i], _rot[i]);
                rocks[i].gameObject.SetActive(false);
            }
        }

#if UNITY_EDITOR
        public void EditorConfigure(ZoneVolume z, Rigidbody[] r) { zone = z; rocks = r; }
#endif
    }
}
