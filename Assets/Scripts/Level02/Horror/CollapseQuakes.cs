using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// Section 4, the collapsing tunnel: a constant tremor (view + controllers), a rumble bed, and heavy quakes
    /// every few seconds - more often as the clock runs down - each one shaking hard and dropping a rock fall
    /// that has not fallen yet.
    /// </summary>
    public class CollapseQuakes : MonoBehaviour
    {
        [SerializeField] private AudioSource rumbleLoop;
        [SerializeField] private RockFall[] randomFalls;
        [SerializeField] private Vector2 gap = new Vector2(9f, 16f);
        [SerializeField] private float tremor = 0.35f;
        [SerializeField] private float quakeStrength = 0.85f;

        private float _next;
        private bool _active;

        private void Update()
        {
            ConfinedDirector d = ConfinedDirector.Current;
            HorrorFX fx = HorrorFX.Instance;
            bool on = d != null && d.Running && !d.Paused && !d.InSafeRoom && d.CurrentSection == SectionId.DamagedTunnel;
            if (on != _active)
            {
                _active = on;
                fx?.SetRumble(on ? tremor : 0f);
                if (rumbleLoop != null) { if (on) rumbleLoop.Play(); else rumbleLoop.Stop(); }
                _next = Time.time + 4f;
            }
            if (!on || fx == null) return;

            float urgency = d.SectionTimed ? Mathf.Clamp01(1f - d.SectionTimeLeft / 120f) : 0f;   // last two minutes: worse
            fx.SetRumble(tremor + urgency * 0.35f);
            if (rumbleLoop != null) rumbleLoop.volume = 0.35f + urgency * 0.4f;
            if (Time.time < _next) return;
            _next = Time.time + Mathf.Lerp(gap.y, gap.x, urgency) * Random.Range(0.8f, 1.1f) * (1f - urgency * 0.4f);

            fx.Shake(quakeStrength, 1.8f);
            if (fx.Bank != null) fx.Play2D(fx.Bank.quakeShake, 0.85f);
            ConfinedAudio a = ConfinedAudio.Instance;
            if (a != null) a.Stress = Mathf.Max(a.Stress, 0.7f);
            Flashlight.Instance?.Flicker(0.5f);
            if (randomFalls == null || randomFalls.Length == 0) return;
            // the nearest unused rock fall ahead of the player comes down
            RockFall best = null;
            float bestD = 14f;
            Vector3 head = FearExposure.Level1.PlayerRig.Instance != null && FearExposure.Level1.PlayerRig.Instance.Head != null
                ? FearExposure.Level1.PlayerRig.Instance.Head.position : transform.position;
            for (int i = 0; i < randomFalls.Length; i++)
            {
                RockFall r = randomFalls[i];
                if (r == null || r.Used) continue;
                float dist = Vector3.Distance(head, r.transform.position);
                if (dist < 2.5f || dist > bestD) continue;
                bestD = dist; best = r;
            }
            if (best != null) best.Fire();
        }

        private void OnDisable() { HorrorFX.Instance?.SetRumble(0f); }

#if UNITY_EDITOR
        public void EditorConfigure(AudioSource loop, RockFall[] falls) { rumbleLoop = loop; randomFalls = falls; }
#endif
    }
}
