using UnityEngine;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>Reaching the evacuation truck ends the level (whiteout, scores, therapy title).</summary>
    [RequireComponent(typeof(ZoneVolume))]
    public class CompletionZone : MonoBehaviour
    {
        private ZoneVolume _zone;
        private bool _done;

        private void Awake() { _zone = GetComponent<ZoneVolume>(); }
        private void OnEnable() { _zone.Entered += OnEnter; }
        private void OnDisable() { _zone.Entered -= OnEnter; }

        private void OnEnter()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            if (_done || d == null || d.CurrentSection != SectionId.Exit) return;
            _done = true;
            d.CompleteLevel();
        }
    }
}
