using System.Collections;
using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// One strong gust of wind hitting the player: a loud recorded gust, a pounding heartbeat-style
    /// controller rumble (the same kind of pulses felt on the zipline, but stronger) and a short shove
    /// of about a foot (0.3 m) away from the open side. Used on floor 50 when the player steps up to
    /// spot the first building (WindowObservationStep calls Play).
    ///
    /// The AudioSource is a real child object in the scene (Level 1 > Skyline Audio > Apply ...).
    /// The push goes through the CharacterController, so it can never shove the player through a wall.
    /// </summary>
    public class WindGustBlast : MonoBehaviour
    {
        [Header("Sound")]
        [SerializeField] private AudioSource gustSource;
        [Range(0f, 1f)] [SerializeField] private float volume = 1f;

        [Header("Push back")]
        [Tooltip("How far the player is shoved away from the wind (0.3 m = about a foot).")]
        [SerializeField] private float pushMeters = 0.3f;
        [Tooltip("Seconds after the gust starts that the shove lands (the gust needs a moment to swell).")]
        [SerializeField] private float pushDelay = 0.45f;
        [SerializeField] private float pushSeconds = 0.5f;

        [Header("Haptics")]
        [SerializeField] private float rumbleSeconds = 3.4f;
        [Range(0f, 1f)] [SerializeField] private float peakAmplitude = 0.85f;

        [Header("Mix")]
        [Tooltip("Also swell the ambient wind beds (ImmersionDirector) with the gust.")]
        [SerializeField] private bool swellAmbientWind = true;

        public bool IsPlaying { get; private set; }

        private void Awake()
        {
            if (gustSource != null)
            {
                gustSource.playOnAwake = false;
                gustSource.loop = false;
            }
        }

        /// <summary>Hit the player with the gust. windDirection = the way the wind blows (player is pushed along it).</summary>
        public void Play(Vector3 windDirection)
        {
            if (IsPlaying) return;
            StartCoroutine(Run(windDirection));
        }

        [ContextMenu("Play (test, pushes backwards)")]
        private void PlayTest()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig != null && rig.Head != null) Play(-rig.Head.forward);
        }

        private IEnumerator Run(Vector3 windDirection)
        {
            IsPlaying = true;
            PlayerRig rig = PlayerRig.Instance;

            if (gustSource != null && gustSource.clip != null)
            {
                if (rig != null && rig.Head != null)
                    gustSource.transform.position = rig.Head.position - windDirection.normalized * 3f; // comes from the open side
                gustSource.volume = volume;
                gustSource.Play();
            }

            if (swellAmbientWind)
            {
                ImmersionDirector imm = FindAnyObjectByType<ImmersionDirector>();
                if (imm != null) imm.ForceGust(1f, 5f);
            }

            StartCoroutine(Rumble(rig));

            yield return new WaitForSeconds(pushDelay);
            if (rig != null) yield return Push(rig, windDirection);

            float left = rumbleSeconds - pushDelay - pushSeconds;
            if (left > 0f) yield return new WaitForSeconds(left);
            IsPlaying = false;
        }

        /// <summary>Heartbeat-like double pulses ("lub-dub") that hit hard with the gust and fade with it.</summary>
        private IEnumerator Rumble(PlayerRig rig)
        {
            if (rig == null) yield break;
            float start = Time.time;
            while (Time.time - start < rumbleSeconds)
            {
                float k = (Time.time - start) / rumbleSeconds;
                // Fast swell to full in the first 15 %, then a long fade.
                float env = k < 0.15f ? k / 0.15f : 1f - (k - 0.15f) / 0.85f;
                float amp = Mathf.Clamp01(peakAmplitude * env);
                rig.Pulse(amp, 0.09f);
                yield return new WaitForSeconds(0.13f);
                rig.Pulse(amp * 0.7f, 0.07f);
                // Between beats, a light wind flutter like the zipline's.
                yield return new WaitForSeconds(0.12f);
                rig.Pulse(amp * 0.25f, 0.06f);
                yield return new WaitForSeconds(Mathf.Lerp(0.12f, 0.3f, k));
            }
        }

        private IEnumerator Push(PlayerRig rig, Vector3 windDirection)
        {
            Vector3 dir = windDirection;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) yield break;
            dir.Normalize();

            float done = 0f;
            float e = 0f;
            while (e < pushSeconds)
            {
                e += Time.deltaTime;
                // Ease-out: a sharp shove that settles, never a slide.
                float k = Mathf.Clamp01(e / pushSeconds);
                float target = pushMeters * (1f - (1f - k) * (1f - k));
                Vector3 step = dir * (target - done);
                done = target;

                CharacterController cc = rig.Controller;
                if (cc != null && cc.enabled) cc.Move(step);
                else if (rig.RigRoot != null && !rig.IsAttached) rig.RigRoot.position += step;
                yield return null;
            }
        }

#if UNITY_EDITOR
        public void EditorSetSource(AudioSource source) { gustSource = source; }
#endif
    }
}
