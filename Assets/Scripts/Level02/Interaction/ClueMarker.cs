using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// A wall clue in the bunker ("3 PURPLE", "4 GREEN" ...). When the player stands near it and looks at it,
    /// a soft chime plays once and the clue is echoed on the wrist panel, so it is easy to remember.
    /// </summary>
    [RequireComponent(typeof(ZoneVolume))]
    public class ClueMarker : MonoBehaviour
    {
        [SerializeField] private Transform clueSurface;
        [SerializeField] private string clueText = "Clue: 3 = PURPLE";
        [SerializeField] private float lookAngle = 30f;

        private ZoneVolume _zone;
        private bool _read;

        private void Awake() { _zone = GetComponent<ZoneVolume>(); }

        private void Update()
        {
            if (_read || !_zone.PlayerInside) return;
            Vector3 p = clueSurface != null ? clueSurface.position : transform.position;
            if (ConfinedUtil.AngleFromGaze(p) > lookAngle) return;
            _read = true;
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.chime, p, 0.5f, 1.5f);
            ConfinedDirector.Current?.Toast(clueText, 5f);
        }

#if UNITY_EDITOR
        public void EditorConfigure(Transform surface, string text) { clueSurface = surface; clueText = text; }
#endif
    }
}
