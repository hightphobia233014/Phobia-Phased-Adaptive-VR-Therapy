using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// Fast-moving 3D sounds (helicopter, siren far below) that sweep past the player so Unity's Doppler
    /// effect bends their pitch: high while approaching, dropping as they pass. Each pass is fired once
    /// when the player's feet first reach its height (e.g. floor 75 on the lift, the floor-100 rooftop),
    /// and can repeat every few seconds while the player stays up there.
    ///
    /// The AudioSources are real child objects in the scene (Level 1 > Skyline Audio > Apply ...),
    /// with Doppler Level, roll-off and clip set there. This script only moves them.
    /// </summary>
    public class DopplerFlyby : MonoBehaviour
    {
        [Serializable]
        public class Pass
        {
            public string label = "Floor 75";
            [Tooltip("Scene AudioSource to fly (3D, Doppler Level > 0, clip assigned).")]
            public AudioSource source;
            [Tooltip("Fires once when the player's feet first reach this world height.")]
            public float triggerFeetY = 300f;
            [Tooltip("Delay after the trigger before the pass starts.")]
            public float delaySeconds = 1.5f;
            [Tooltip("Sideways distance from the player at the closest point.")]
            public float passDistance = 28f;
            [Tooltip("Height of the flight path relative to the player's head (negative = below, e.g. street sirens).")]
            public float heightOffset = 10f;
            [Tooltip("Metres per second. Higher = stronger Doppler pitch drop.")]
            public float speed = 55f;
            [Tooltip("Half length of the straight flight path.")]
            public float halfLength = 260f;
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("0 = once. Otherwise repeat every X..Y seconds while the player is still above the trigger height.")]
            public Vector2 repeatEverySeconds = Vector2.zero;

            [NonSerialized] public bool fired;
            [NonSerialized] public float nextRepeat;
            [NonSerialized] public bool flying;
        }

        [SerializeField] private List<Pass> passes = new List<Pass>();

        private void Start()
        {
            for (int i = 0; i < passes.Count; i++)
            {
                AudioSource s = passes[i].source;
                if (s == null) continue;
                s.playOnAwake = false;
                s.loop = true;
                s.Stop();
            }
        }

        private void Update()
        {
            PlayerRig rig = PlayerRig.Instance;
            if (rig == null || rig.Head == null) return;
            float feetY = rig.FeetPosition.y;

            for (int i = 0; i < passes.Count; i++)
            {
                Pass p = passes[i];
                if (p.source == null || p.flying) continue;
                bool above = feetY >= p.triggerFeetY;
                if (!p.fired)
                {
                    if (!above) continue;
                    p.fired = true;
                    StartCoroutine(Fly(p, rig, p.delaySeconds));
                }
                else if (above && p.repeatEverySeconds.y > 0f && Time.time >= p.nextRepeat)
                {
                    StartCoroutine(Fly(p, rig, 0f));
                }
            }
        }

        /// <summary>Fire a pass now (testing, or from a step).</summary>
        public void FireNow(int index)
        {
            if (index < 0 || index >= passes.Count || passes[index].flying || PlayerRig.Instance == null) return;
            StartCoroutine(Fly(passes[index], PlayerRig.Instance, 0f));
        }

        private IEnumerator Fly(Pass p, PlayerRig rig, float delay)
        {
            p.flying = true;
            if (delay > 0f) yield return new WaitForSeconds(delay);

            Transform head = rig.Head;
            Vector3 fwd = head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            // Cross in front of where the player looks, at a slight random angle.
            fwd = Quaternion.AngleAxis(UnityEngine.Random.Range(-30f, 30f), Vector3.up) * fwd;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            float side = UnityEngine.Random.value > 0.5f ? 1f : -1f;

            Vector3 mid = head.position + fwd * p.passDistance + Vector3.up * p.heightOffset;
            Vector3 from = mid - right * side * p.halfLength;
            Vector3 to = mid + right * side * p.halfLength;

            Transform t = p.source.transform;
            t.position = from;
            p.source.volume = 0f;
            p.source.time = p.source.clip != null ? UnityEngine.Random.Range(0f, p.source.clip.length * 0.8f) : 0f;
            p.source.Play();

            float total = (to - from).magnitude / Mathf.Max(1f, p.speed);
            float e = 0f;
            while (e < total)
            {
                e += Time.deltaTime;
                float k = Mathf.Clamp01(e / total);
                t.position = Vector3.Lerp(from, to, k);
                // Soft in/out so the loop never clicks on or off; distance roll-off does the rest.
                float edge = Mathf.Min(k, 1f - k);
                p.source.volume = p.volume * Mathf.Clamp01(edge / 0.12f);
                yield return null;
            }

            p.source.Stop();
            p.flying = false;
            if (p.repeatEverySeconds.y > 0f)
                p.nextRepeat = Time.time + UnityEngine.Random.Range(p.repeatEverySeconds.x, p.repeatEverySeconds.y);
        }

#if UNITY_EDITOR
        public void EditorSetPasses(List<Pass> newPasses) { passes = newPasses; }
#endif
    }
}
