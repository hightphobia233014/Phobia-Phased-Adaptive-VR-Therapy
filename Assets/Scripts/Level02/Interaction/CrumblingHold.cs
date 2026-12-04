using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Climbing;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 4 climb wall trap: the right-hand ladder looks easier but one hold is rotten. Grab it and after a
    /// short moment it cracks, slips out of the hand and drops; the player slides back down into the shallow
    /// water (no damage beyond a little oxygen time). A hint points to the yellow holds on the left.
    /// </summary>
    [RequireComponent(typeof(ClimbInteractable))]
    public class CrumblingHold : MonoBehaviour, ISectionResettable
    {
        [SerializeField] private float holdSeconds = 0.7f;
        [SerializeField] private Transform visual;
        [SerializeField] private string hint = "That rung was rotten. Use the YELLOW holds on the left wall.";

        public SectionId Section => SectionId.DamagedTunnel;

        private ClimbInteractable _climb;
        private Vector3 _home;
        private Quaternion _homeRot;
        private bool _broken;

        private void Awake()
        {
            _climb = GetComponent<ClimbInteractable>();
            if (visual == null) visual = transform;
            _home = visual.localPosition;
            _homeRot = visual.localRotation;
        }

        private void OnEnable() { _climb.selectEntered.AddListener(OnGrab); }
        private void OnDisable() { _climb.selectEntered.RemoveListener(OnGrab); }

        private void OnGrab(SelectEnterEventArgs args)
        {
            if (_broken) return;
            StartCoroutine(Crumble());
        }

        private IEnumerator Crumble()
        {
            _broken = true;
            ConfinedAudio a = ConfinedAudio.Instance;
            float t = 0f;
            while (t < holdSeconds)
            {
                t += Time.deltaTime;
                visual.localPosition = _home + Random.insideUnitSphere * 0.006f;
                yield return null;
            }
            if (a != null && a.Bank != null) a.PlayAt(a.Bank.rubbleFall, transform.position, 1f, 2f);
            FearExposure.Level1.PlayerRig.Instance?.Pulse(0.8f, 0.2f);
            if (_climb.isSelected && _climb.interactionManager != null)
            {
                for (int i = _climb.interactorsSelecting.Count - 1; i >= 0; i--)
                    _climb.interactionManager.SelectExit(_climb.interactorsSelecting[i], _climb);
            }
            _climb.enabled = false;
            // the broken piece drops and tilts
            Vector3 start = visual.localPosition;
            Vector3 end = _home + Vector3.down * 0.25f;
            Quaternion tilt = _homeRot * Quaternion.Euler(35f, 0f, 20f);
            for (float k = 0f; k < 1f; k += Time.deltaTime / 0.35f)
            {
                visual.localPosition = Vector3.Lerp(start, end, k * k);
                visual.localRotation = Quaternion.Slerp(_homeRot, tilt, k);
                yield return null;
            }
            ConfinedDirector.Current?.Toast(hint, 5f);
        }

        public void CaptureSectionStart() { }

        public void RestoreSectionStart()
        {
            StopAllCoroutines();
            _broken = false;
            _climb.enabled = true;
            visual.localPosition = _home;
            visual.localRotation = _homeRot;
        }

#if UNITY_EDITOR
        public void EditorConfigure(Transform v, float seconds) { visual = v; holdSeconds = seconds; }
#endif
    }
}
