using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Makes the mysterious man run along a path (laughing) and vanish, once per section attempt.
    /// Fired by entering its zone, or by an event (generator started) via Fire().
    /// </summary>
    public class NpcRunTrigger : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private SectionId section = SectionId.Bunker;
        [SerializeField] private StalkerNPC npc;
        [SerializeField] private ZoneVolume zone;
        [SerializeField] private Transform[] path;
        [SerializeField] private float delay = 0.2f;
        [SerializeField] private bool laugh = true;
        [Tooltip("Optional: stinger + shake when he bursts out.")]
        [SerializeField] private float shake = 0.25f;

        public SectionId Section => section;
        private bool _fired;

        private void OnEnable() { if (zone != null) zone.Entered += Fire; }
        private void OnDisable() { if (zone != null) zone.Entered -= Fire; }

        public void Fire()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            if (_fired || npc == null || path == null || path.Length < 2 || d == null || d.CurrentSection != section) return;
            _fired = true;
            StartCoroutine(Go());
        }

        private IEnumerator Go()
        {
            yield return new WaitForSeconds(delay);
            Vector3[] pts = new Vector3[path.Length];
            for (int i = 0; i < path.Length; i++) pts[i] = path[i].position;
            HorrorFX fx = HorrorFX.Instance;
            if (fx != null) { fx.Stinger(0.6f); if (shake > 0f) fx.Shake(shake, 0.5f); }
            npc.RunPath(pts, laugh);
        }

        public void CaptureSectionStart() { }
        public void RestoreSectionStart() { StopAllCoroutines(); _fired = false; }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, StalkerNPC n, ZoneVolume z, Transform[] p, float d)
        {
            section = s; npc = n; zone = z; path = p; delay = d;
        }
#endif
    }
}
