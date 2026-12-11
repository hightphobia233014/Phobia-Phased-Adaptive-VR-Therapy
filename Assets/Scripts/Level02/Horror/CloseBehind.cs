using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Closes the door the player just came through once they are well past it, so there is no way back
    /// (bunker door behind Section 3, the sealed wall behind Section 4).
    /// </summary>
    public class CloseBehind : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private SectionId section = SectionId.Bunker;
        [SerializeField] private SlidingDoor slidingDoor;
        [SerializeField] private HingedDoor hingedDoor;
        [Tooltip("The player must be past this plane (along its forward) by this many metres.")]
        [SerializeField] private Transform plane;
        [SerializeField] private float pastMetres = 1.6f;
        [SerializeField] private string toast = "";

        public SectionId Section => section;
        private bool _closed;

        private void Update()
        {
            if (_closed || plane == null) return;
            ConfinedDirector d = ConfinedDirector.Current;
            PlayerRig rig = PlayerRig.Instance;
            if (d == null || !d.Running || d.CurrentSection != section || rig == null) return;
            float along = Vector3.Dot(rig.FeetPosition - plane.position, plane.forward);
            if (along < pastMetres) return;
            _closed = true;
            if (slidingDoor != null) slidingDoor.Close();
            if (hingedDoor != null) hingedDoor.Close();
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.metalSlam, plane.position, 1f, 3f);
            HorrorFX.Instance?.Shake(0.35f, 0.4f);
            if (!string.IsNullOrEmpty(toast)) d.Toast(toast, 3.5f);
        }

        public void CaptureSectionStart() { }
        public void RestoreSectionStart()
        {
            // a restart puts the player back at this section's checkpoint, already past the door: keep it shut
            if (_closed) return;
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, SlidingDoor sd, HingedDoor hd, Transform p, string msg)
        {
            section = s; slidingDoor = sd; hingedDoor = hd; plane = p; toast = msg;
        }
#endif
    }
}
