using System.Collections;
using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// When the player reads something (looks at it from close by for a moment), the mysterious man shows up
    /// watching them from the dark and laughs. Section 4: the "DON'T LOOK DOWN" wall.
    /// </summary>
    public class NpcGazeTrigger : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private SectionId section = SectionId.DamagedTunnel;
        [SerializeField] private StalkerNPC npc;
        [SerializeField] private Transform readTarget;
        [SerializeField] private float maxDistance = 4f;
        [SerializeField] private float maxAngle = 22f;
        [SerializeField] private float readSeconds = 0.8f;
        [SerializeField] private Transform watchSpot;
        [SerializeField] private float watchSeconds = 14f;
        [SerializeField] private bool crouch = true;

        public SectionId Section => section;
        private bool _fired;
        private float _t;

        private void Update()
        {
            if (_fired || npc == null || readTarget == null) return;
            ConfinedDirector d = ConfinedDirector.Current;
            if (d == null || !d.Running || d.CurrentSection != section) return;
            bool reading = ConfinedUtil.DistanceFromHead(readTarget.position) < maxDistance && ConfinedUtil.AngleFromGaze(readTarget.position) < maxAngle;
            _t = reading ? _t + Time.deltaTime : 0f;
            if (_t < readSeconds) return;
            _fired = true;
            HorrorFX.Instance?.Stinger(0.5f);
            npc.Watch(watchSpot, watchSeconds, crouch);
        }

        public void CaptureSectionStart() { }
        public void RestoreSectionStart() { _fired = false; _t = 0f; }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId s, StalkerNPC n, Transform target, Transform spot)
        {
            section = s; npc = n; readTarget = target; watchSpot = spot;
        }
#endif
    }
}
