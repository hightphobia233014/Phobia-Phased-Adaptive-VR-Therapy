using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// The section clock: a small analog clock + digits that floats low in the view (lazy head-follow) while a
    /// section is timed, with a ticking clock sound that speeds up as time runs out (and in every later section).
    /// The canvas is a real scene object (built by Tools/Level02/Horror Pass); this only drives it.
    /// </summary>
    public class ClockHud : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image remainingFill;
        [SerializeField] private RectTransform hand;
        [SerializeField] private TMP_Text digits;
        [SerializeField] private TMP_Text label;
        [SerializeField] private AudioSource tick;
        [SerializeField] private float distance = 1.05f;
        [SerializeField] private float yawOffset = -18f;
        [SerializeField] private float pitchOffset = 24f;
        [SerializeField] private float followSpeed = 3f;
        [SerializeField] private Color calmColor = new Color(0.95f, 0.8f, 0.35f);
        [SerializeField] private Color dangerColor = new Color(1f, 0.15f, 0.1f);

        private float _full = 1f;
        private SectionId _section = (SectionId)(-1);
        private bool _placed;

        private void LateUpdate()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            bool show = d != null && d.Running && d.SectionTimed && !d.InSafeRoom;
            if (group != null) group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 3f);
            if (!show)
            {
                if (tick != null && tick.isPlaying) tick.Stop();
                _placed = false;
                return;
            }

            if (d.CurrentSection != _section || d.SectionTimeLeft > _full)
            {
                _section = d.CurrentSection;
                _full = Mathf.Max(1f, d.SectionTimeLeft);
                if (label != null) label.text = "SECTION " + ((int)_section + 1);
            }
            float left = d.SectionTimeLeft;
            float frac = Mathf.Clamp01(left / _full);
            bool danger = left < 30f;
            Color c = danger ? Color.Lerp(dangerColor, Color.white, Mathf.PingPong(Time.time * 2f, 1f) * 0.4f) : Color.Lerp(dangerColor, calmColor, frac * 1.5f);
            if (remainingFill != null) { remainingFill.fillAmount = frac; remainingFill.color = c * new Color(1f, 1f, 1f, 0.85f); }
            if (hand != null) hand.localRotation = Quaternion.Euler(0f, 0f, -360f * (1f - frac));
            if (digits != null) { digits.text = ConfinedUtil.FormatTime(left); digits.color = c; }

            if (tick != null)
            {
                if (!tick.isPlaying && !d.Paused) tick.Play();
                if (d.Paused && tick.isPlaying) tick.Pause();
                float sectionUrgency = 1f + 0.08f * (int)_section;
                tick.pitch = sectionUrgency * (danger ? 1.55f : Mathf.Lerp(1.25f, 0.95f, frac));
                tick.volume = danger ? 0.55f : 0.28f;
            }
            Follow();
        }

        private void Follow()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            Transform h = rig.Head;
            Vector3 fwd = h.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            Quaternion yaw = Quaternion.LookRotation(fwd.normalized) * Quaternion.Euler(pitchOffset, yawOffset, 0f);
            Vector3 target = h.position + yaw * Vector3.forward * distance;
            float k = _placed ? 1f - Mathf.Exp(-followSpeed * Time.unscaledDeltaTime) : 1f;
            transform.position = Vector3.Lerp(transform.position, target, k);
            Quaternion look = Quaternion.LookRotation(transform.position - h.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, k);
            _placed = true;
        }

#if UNITY_EDITOR
        public void EditorConfigure(CanvasGroup g, Image fill, RectTransform h, TMP_Text d, TMP_Text l, AudioSource t)
        {
            group = g; remainingFill = fill; hand = h; digits = d; label = l; tick = t;
        }
#endif
    }
}
