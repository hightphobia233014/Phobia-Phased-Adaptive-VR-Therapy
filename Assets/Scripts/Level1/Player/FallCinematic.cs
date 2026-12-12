using System.Collections;
using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// The fall itself, before the "You fell" menu / respawn. Four beats:
    ///  1. LURCH   - the ground goes: a gasp-scream starts, the body drops a little and tips forward.
    ///  2. FALL    - accelerating drop; the view tumbles forward towards the street, shakes harder with
    ///               speed, wind streaks rush up past the face, wind roars, heartbeat races, red vision
    ///               pulses with each beat. The scream is left behind where you fell from and bends down
    ///               in pitch as you drop away from it (Doppler), while a close copy stays in your ears.
    ///  3. IMPACT  - a heavy body thud, maximum rumble, white-red flash and an instant cut to black.
    ///  4. SILENCE - the black holds briefly with a fading heartbeat, then the caller respawns.
    /// The rig's tilt is undone while the screen is black, so respawn is always upright.
    ///
    /// Used by FallDeath (Level-01) and SafetyHarnessSystem.TriggerFallDeath (Level-01-pt2 zipline).
    /// Every source, the vision quad and the streak particles are real child objects in the scene
    /// (Level 1 > Skyline Audio > Apply ...). This script only drives them.
    /// </summary>
    public class FallCinematic : MonoBehaviour
    {
        [Header("Scene audio")]
        [Tooltip("3D source with the scream clip and Doppler Level > 0. It stays where the player fell from.")]
        [SerializeField] private AudioSource scream;
        [Tooltip("2D copy of the scream, close in the ears (your own voice).")]
        [SerializeField] private AudioSource screamClose;
        [Tooltip("2D looping wind-rush source.")]
        [SerializeField] private AudioSource windRush;
        [Tooltip("2D looping heartbeat.")]
        [SerializeField] private AudioSource heartbeat;
        [Tooltip("2D body-impact thud.")]
        [SerializeField] private AudioSource impact;

        [Header("Scene visuals")]
        [Tooltip("Quad with the red vignette material; parented to the camera while falling.")]
        [SerializeField] private Renderer visionQuad;
        [Tooltip("World-space streak particles placed under the falling player (stretched by camera speed).")]
        [SerializeField] private ParticleSystem streaks;

        [Header("Timing")]
        [SerializeField] private float lurchSeconds = 0.4f;
        [SerializeField] private float fallSeconds = 2.8f;
        [Tooltip("Black hold after the impact, before the respawn starts.")]
        [SerializeField] private float blackHoldSeconds = 0.7f;
        [Tooltip("Play(rig, fade, true): seconds for the whole drop to the street, however high the player was.")]
        [SerializeField] private float groundFallSeconds = 4.5f;
        [Tooltip("Play(rig, fade, true): hits closer than this below the feet (bridge cables, hangers) are ignored.")]
        [SerializeField] private float groundSearchSkip = 6f;

        [Header("Motion")]
        [SerializeField] private float gravity = 9.81f;
        [Tooltip("Downward speed when the cinematic takes over (the player is already falling).")]
        [SerializeField] private float startSpeed = 3f;
        [Tooltip("How far the view tips forward towards the ground by the end (degrees). 0 = stay level.")]
        [Range(0f, 60f)] [SerializeField] private float tumblePitch = 38f;
        [Tooltip("Head shake at full speed (metres).")]
        [SerializeField] private float maxShake = 0.035f;

        [Header("Mix")]
        [SerializeField] private float screamPitchEnd = 0.68f;
        [Range(0f, 1f)] [SerializeField] private float screamVolume = 1f;
        [Range(0f, 1f)] [SerializeField] private float screamCloseVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float windVolume = 1f;
        [Range(0f, 1f)] [SerializeField] private float heartVolume = 0.85f;
        [Range(0f, 1f)] [SerializeField] private float maxRedAlpha = 0.7f;

        public bool IsPlaying { get; private set; }

        private Material _visionMat;
        private Transform _visionHome;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            Prep(scream, false); Prep(screamClose, false); Prep(impact, false);
            Prep(windRush, true); Prep(heartbeat, true);
            if (visionQuad != null)
            {
                _visionMat = visionQuad.material;      // per-instance copy, so the asset is never changed
                _visionHome = visionQuad.transform.parent;
                visionQuad.enabled = false;
            }
            if (streaks != null) streaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void OnDestroy()
        {
            if (_visionMat != null) Destroy(_visionMat);
        }

        private static void Prep(AudioSource s, bool loop)
        {
            if (s == null) return;
            s.playOnAwake = false;
            s.loop = loop;
        }

        /// <summary>
        /// Plays the whole fall and returns when the screen is black. The caller then parks/respawns the
        /// player and fades back in. Movement must already be locked by the caller.
        /// </summary>
        public IEnumerator Play(PlayerRig rig, FadeOverlay fade) => Play(rig, fade, false);

        /// <summary>
        /// toGround = true: the player falls all the way down to the solid ground under them (the street 400 m
        /// below the Task 2 bridge) in groundFallSeconds, and the impact happens on that ground.
        /// </summary>
        public IEnumerator Play(PlayerRig rig, FadeOverlay fade, bool toGround)
        {
            if (rig == null || rig.RigRoot == null) yield break;
            IsPlaying = true;

            if (rig.IsAttached) rig.Detach();
            rig.SetCharacterControllerEnabled(false);
            Transform root = rig.RigRoot;
            Transform head = rig.Head;
            Quaternion uprightRot = root.rotation;

            // Direction to tip towards: where the player faces (flat).
            Vector3 fwd = head != null ? head.forward : root.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 tipAxis = Vector3.Cross(Vector3.up, fwd);

            Vector3 startHead = head != null ? head.position : rig.FeetPosition + Vector3.up * 1.6f;
            StartSource(scream, screamVolume, 1f, startHead);
            StartSource(screamClose, screamCloseVolume, 1f, null);
            StartSource(windRush, 0f, 0.8f, null);
            StartSource(heartbeat, 0f, 1f, null);
            ShowVision(head);
            if (streaks != null) streaks.Play(true);
            rig.Pulse(0.9f, 0.25f);

            // Ground mode: how far down the real ground is (skipping the bridge's own cables right below the feet).
            float groundDrop = toGround ? FindGroundDrop(rig) : -1f;
            float dropPhase = groundDrop > 0f ? Mathf.Max(1f, groundFallSeconds) : fallSeconds;
            float lurchDrop = 0f, fallen = 0f;

            float speed = startSpeed;
            float pitchApplied = 0f;
            Vector3 shakeApplied = Vector3.zero;
            float total = lurchSeconds + dropPhase;
            float e = 0f, nextBuzz = 0f, beatClock = 0f;
            bool hitGround = false;

            while (e < total && !hitGround)
            {
                float dt = Time.deltaTime;
                e += dt;
                float k = Mathf.Clamp01(e / total);
                bool lurching = e < lurchSeconds;

                // ---- remove last frame's shake, then move
                root.position -= shakeApplied;
                shakeApplied = Vector3.zero;

                float drop;
                if (lurching)
                {
                    // A sick little drop: the floor is gone.
                    float lk = e / lurchSeconds;
                    speed = Mathf.Lerp(startSpeed * 0.5f, startSpeed, lk);
                    drop = speed * dt;
                    lurchDrop += drop;
                }
                else if (groundDrop > 0f)
                {
                    // Accelerating (s^2) drop that lands exactly on the ground at the end of groundFallSeconds.
                    float s01 = Mathf.Clamp01((e - lurchSeconds) / dropPhase);
                    float target = lurchDrop + Mathf.Max(0f, groundDrop - lurchDrop) * s01 * s01;
                    drop = Mathf.Max(0f, target - fallen);
                    speed = dt > 0f ? drop / dt : speed;
                    if (s01 >= 1f) hitGround = true;
                }
                else
                {
                    speed += gravity * dt;
                    drop = speed * dt;
                }
                fallen += drop;

                if (groundDrop > 0f) root.position += Vector3.down * drop;
                else if (rig.RaycastGround(rig.FeetPosition + Vector3.up * 0.3f, drop + 0.35f, out RaycastHit hit))
                {
                    root.position += Vector3.down * Mathf.Max(0f, hit.distance - 0.3f);
                    hitGround = true;
                }
                else root.position += Vector3.down * drop;

                // ---- forward tumble towards the street (pivot at the head: no swinging)
                float targetPitch = tumblePitch * (lurching ? 0.3f * (e / lurchSeconds) : Mathf.Lerp(0.3f, 1f, Mathf.SmoothStep(0f, 1f, (e - lurchSeconds) / dropPhase)));
                float dp = targetPitch - pitchApplied;
                if (Mathf.Abs(dp) > 0.001f && head != null)
                {
                    root.RotateAround(head.position, tipAxis, dp);
                    pitchApplied = targetPitch;
                }

                // ---- speed shake (smooth noise, grows with speed)
                float shakeK = Mathf.Clamp01(speed / 25f);
                float t = Time.time * 22f;
                shakeApplied = new Vector3(Mathf.PerlinNoise(t, 0.1f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, Mathf.PerlinNoise(t, 3.3f) - 0.5f) * (2f * maxShake * shakeK);
                root.position += shakeApplied;

                // ---- streaks stay just below the falling head so the player plunges through them
                if (streaks != null && head != null) streaks.transform.position = head.position + Vector3.down * 9f + fwd * 1.5f;

                // ---- audio
                if (scream != null) scream.pitch = Mathf.Lerp(1f, screamPitchEnd, k * k);
                if (screamClose != null) screamClose.pitch = Mathf.Lerp(1f, 0.92f, k);
                if (windRush != null)
                {
                    windRush.volume = windVolume * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 2f));
                    windRush.pitch = Mathf.Lerp(0.8f, 1.4f, k);
                }
                float bpm = Mathf.Lerp(110f, 190f, k);
                if (heartbeat != null)
                {
                    heartbeat.volume = heartVolume * Mathf.Clamp01(k * 3f);
                    heartbeat.pitch = bpm / 110f;
                }

                // ---- red vision pulsing with the heartbeat
                beatClock += dt * bpm / 60f;
                float beat = Mathf.Pow(1f - Mathf.Repeat(beatClock, 1f), 4f);
                SetVision(new Color(0.55f, 0f, 0f, maxRedAlpha * Mathf.Clamp01(0.25f + 0.75f * k) * (0.6f + 0.4f * beat)));

                // ---- haptics: heartbeat thumps on top of a rising buzz
                if (e >= nextBuzz)
                {
                    nextBuzz = e + 0.07f;
                    rig.Pulse(Mathf.Lerp(0.2f, 0.75f, k) + 0.25f * beat, 0.06f);
                }
                yield return null;
            }

            // ---- IMPACT
            root.position -= shakeApplied;
            if (impact != null && impact.clip != null) { impact.volume = 1f; impact.Play(); }
            rig.Pulse(1f, 0.45f);
            if (scream != null) scream.Stop();
            if (screamClose != null) screamClose.Stop();
            if (windRush != null) windRush.Stop();
            SetVision(new Color(1f, 0.85f, 0.8f, 0.95f));   // one-frame white-red flash
            yield return null;
            if (fade != null) fade.SetAlpha(1f);
            HideVision();
            if (streaks != null) streaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            // Upright again while black, so the respawn view is level.
            root.rotation = uprightRot;

            // ---- SILENCE: heartbeat slows and fades
            float h = 0f;
            float v0 = heartbeat != null ? heartbeat.volume : 0f;
            while (h < blackHoldSeconds)
            {
                h += Time.deltaTime;
                if (heartbeat != null)
                {
                    heartbeat.volume = Mathf.Lerp(v0, 0f, h / blackHoldSeconds);
                    heartbeat.pitch = Mathf.Lerp(heartbeat.pitch, 0.7f, Time.deltaTime * 3f);
                }
                yield return null;
            }
            if (heartbeat != null) heartbeat.Stop();
            IsPlaying = false;
        }

        private static readonly RaycastHit[] s_GroundHits = new RaycastHit[32];

        /// <summary>Distance from the feet down to the nearest solid ground further than groundSearchSkip away; -1 if none.</summary>
        private float FindGroundDrop(PlayerRig rig)
        {
            Vector3 feet = rig.FeetPosition;
            int n = Physics.RaycastNonAlloc(feet + Vector3.up * 0.3f, Vector3.down, s_GroundHits, 2000f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = s_GroundHits[i].collider;
                if (c == null || (rig.RigRoot != null && c.transform.IsChildOf(rig.RigRoot))) continue;
                float d = s_GroundHits[i].distance - 0.3f;
                if (d < groundSearchSkip) continue;
                if (d < best) best = d;
            }
            return best < float.MaxValue ? best : -1f;
        }

        private static void StartSource(AudioSource s, float volume, float pitch, Vector3? at)
        {
            if (s == null || s.clip == null) return;
            if (at.HasValue) s.transform.position = at.Value;
            s.volume = volume;
            s.pitch = pitch;
            s.Play();
        }

        private void ShowVision(Transform head)
        {
            if (visionQuad == null || head == null) return;
            Transform t = visionQuad.transform;
            t.SetParent(head, false);
            t.localPosition = new Vector3(0f, 0f, 0.18f);   // just behind the fade quad (0.2 m), drawn before it
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(0.55f, 0.55f, 1f);
            SetVision(new Color(0.55f, 0f, 0f, 0f));
            visionQuad.enabled = true;
        }

        private void HideVision()
        {
            if (visionQuad == null) return;
            visionQuad.enabled = false;
            visionQuad.transform.SetParent(_visionHome, false);
        }

        private void SetVision(Color c)
        {
            if (_visionMat == null) return;
            if (_visionMat.HasProperty(BaseColor)) _visionMat.SetColor(BaseColor, c);
            else if (_visionMat.HasProperty(ColorId)) _visionMat.SetColor(ColorId, c);
        }

#if UNITY_EDITOR
        public void EditorSetSources(AudioSource screamSource, AudioSource windSource)
        {
            scream = screamSource;
            windRush = windSource;
        }

        public void EditorSetExtras(AudioSource screamCloseSource, AudioSource heartSource, AudioSource impactSource, Renderer vision, ParticleSystem streakFx)
        {
            screamClose = screamCloseSource;
            heartbeat = heartSource;
            impact = impactSource;
            visionQuad = vision;
            streaks = streakFx;
        }
#endif
    }
}
