using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// Start of Section 1: the player "wakes up" in the corridor. Eyes open slowly, close again, open -
    /// everything is blurry for a while (URP depth of field + vignette on a scene Volume, post-processing
    /// enabled on the camera only during this moment for Quest performance). Then "Look at your hands":
    /// the blur clears once the player has looked at a hand (or after a while). Runs once per session.
    /// </summary>
    public class WakeUpSequence : MonoBehaviour
    {
        [SerializeField] private Volume blurVolume;
        [SerializeField] private float lookAtHandsTimeout = 12f;
        [SerializeField] private string lookPrompt = "Your eyes won't focus... Look down at your hands.";
        [SerializeField] private string afterPrompt = "You can see again. Keep going down the corridor. Walk slowly.";

        private bool _done;
        private UniversalAdditionalCameraData _camData;
        private bool _hadPost;

        private void OnEnable()
        {
            if (ConfinedDirector.Current != null) ConfinedDirector.Current.SectionStarted += OnSection;
            else StartCoroutine(Hook());
        }

        private IEnumerator Hook()
        {
            while (ConfinedDirector.Current == null) yield return null;
            ConfinedDirector.Current.SectionStarted += OnSection;
        }

        private void OnDisable() { if (ConfinedDirector.Current != null) ConfinedDirector.Current.SectionStarted -= OnSection; }

        private void Awake() { if (blurVolume != null) blurVolume.weight = 0f; }

        private void OnSection(SectionId id)
        {
            if (_done || id != SectionId.NarrowingCorridor) return;
            _done = true;
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            HorrorFX fx = HorrorFX.Instance;
            PlayerRig rig = PlayerRig.Instance;
            ConfinedAudio a = ConfinedAudio.Instance;
            bool calm = fx != null && fx.Calm;
            fx?.Veil(1f, 0.01f);
            SetPost(true);
            SetBlur(1f);
            yield return null;
            rig?.SetMovementEnabled(false, true);
            if (a != null) a.Stress = 0.75f;
            yield return new WaitForSeconds(1.2f);
            rig?.SetMovementEnabled(false, true);   // the director re-enables movement right after the section starts

            // eyes open a little ... close ... open
            yield return Veil(0.45f, 1.4f);
            yield return new WaitForSeconds(0.5f);
            yield return Veil(1f, 0.25f);
            yield return new WaitForSeconds(0.6f);
            yield return Veil(0.2f, 1.1f);
            yield return new WaitForSeconds(0.35f);
            yield return Veil(0.85f, 0.18f);
            yield return Veil(0f, 1.3f);

            // look at your hands
            ConfinedDirector.Current?.Toast(lookPrompt, lookAtHandsTimeout);
            float t = 0f, seen = 0f;
            while (t < lookAtHandsTimeout && seen < 1f)
            {
                t += Time.deltaTime;
                SetBlur(Mathf.Lerp(1f, 0.7f, t / lookAtHandsTimeout) + Mathf.Sin(Time.time * 1.3f) * 0.08f);
                if (LookingAtHand(rig)) { seen += Time.deltaTime; if (Random.value < 0.08f) rig?.Pulse(0.15f, 0.05f); }
                yield return null;
            }

            // focus comes back
            for (float k = 0f; k < 1f; k += Time.deltaTime / 2.2f) { SetBlur(Mathf.Lerp(0.7f, 0f, k)); yield return null; }
            SetBlur(0f);
            SetPost(false);
            if (a != null) a.Stress = 0.35f;
            rig?.SetMovementEnabled(true, true);
            ConfinedDirector.Current?.Toast(afterPrompt, 5f);
            if (!calm) fx?.Shake(0.2f, 0.6f);
        }

        private static bool LookingAtHand(PlayerRig rig)
        {
            if (rig == null || rig.Head == null) return false;
            Transform[] hands = { rig.LeftHand, rig.RightHand };
            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i] == null) continue;
                if (Vector3.Distance(hands[i].position, rig.Head.position) < 0.9f && ConfinedUtil.AngleFromGaze(hands[i].position) < 30f) return true;
            }
            return false;
        }

        private IEnumerator Veil(float alpha, float seconds)
        {
            HorrorFX.Instance?.Veil(alpha, seconds);
            yield return new WaitForSeconds(seconds);
        }

        private void SetBlur(float w) { if (blurVolume != null) blurVolume.weight = Mathf.Clamp01(w); }

        private void SetPost(bool on)
        {
            PlayerRig rig = PlayerRig.Instance;
            if (_camData == null && rig != null && rig.Head != null) _camData = rig.Head.GetComponent<UniversalAdditionalCameraData>();
            if (_camData == null) return;
            if (on) { _hadPost = _camData.renderPostProcessing; _camData.renderPostProcessing = true; }
            else _camData.renderPostProcessing = _hadPost;
        }

#if UNITY_EDITOR
        public void EditorConfigure(Volume v) { blurVolume = v; }
#endif
    }
}
