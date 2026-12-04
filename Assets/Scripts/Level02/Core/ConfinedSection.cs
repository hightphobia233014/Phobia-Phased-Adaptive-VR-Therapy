using UnityEngine;
using UnityEngine.Events;
using FearExposure.Level1;

namespace FearExposure.Confined
{
    /// <summary>
    /// One section of Bunker 7. Lives on [Level02]/Sections/S#_Name. Holds the checkpoint, the entry zone that
    /// starts the section, its time limit, its music, its realtime "event" lights (only on while the section is
    /// near the player) and the environment root that is culled when the player is two sections away.
    /// </summary>
    public class ConfinedSection : MonoBehaviour
    {
        [SerializeField] private SectionId id;
        [SerializeField] private string title = "Section";
        [TextArea] [SerializeField] private string startObjective = "";
        [Tooltip("Where the player stands when the section starts or restarts.")]
        [SerializeField] private Transform checkpoint;
        [Tooltip("Entering this zone starts the section (not used for Section 1, which starts at spawn).")]
        [SerializeField] private ZoneVolume entryZone;
        [Tooltip("0 = no time limit. Section 2 = 360 s (design doc), Section 4 = 390 s.")]
        [SerializeField] private float timeLimitSeconds;
        [SerializeField] private float calmTimeMultiplier = 1.5f;
        [SerializeField] private AudioClip music;
        [Tooltip("Imported environment for this section; switched off when the player is two or more sections away.")]
        [SerializeField] private GameObject environmentRoot;
        [Tooltip("Realtime lights (flicker / beacon / scare) that only run while this section is current or adjacent.")]
        [SerializeField] private Light[] realtimeLights;
        [Tooltip("Faint extra hint (a light coming on ahead) if the player is lost for 3 minutes.")]
        [SerializeField] private GameObject lostHint;
        [Tooltip("Route cue text for the wrist HUD (amber strip, red stripe, yellow conduit...).")]
        [SerializeField] private string routeCue = "";

        public UnityEvent onSectionStarted;
        public UnityEvent onSectionRestarted;

        public SectionId Id => id;
        public string Title => title;
        public string StartObjective => startObjective;
        public Transform Checkpoint => checkpoint;
        public ZoneVolume EntryZone => entryZone;
        public AudioClip Music => music;
        public string RouteCue => routeCue;

        public float TimeLimit(IntensityMode mode)
        {
            if (timeLimitSeconds <= 0f) return 0f;
            return mode == IntensityMode.Calm ? timeLimitSeconds * calmTimeMultiplier : timeLimitSeconds;
        }

        public void SetNearby(bool near)
        {
            if (environmentRoot != null && environmentRoot.activeSelf != near) environmentRoot.SetActive(near);
            if (realtimeLights != null)
                for (int i = 0; i < realtimeLights.Length; i++)
                    if (realtimeLights[i] != null) realtimeLights[i].gameObject.SetActive(near);
        }

        public void ShowLostHint(bool on)
        {
            if (lostHint != null) lostHint.SetActive(on);
        }

#if UNITY_EDITOR
        public void EditorConfigure(SectionId newId, string newTitle, string objective, Transform cp, ZoneVolume entry,
            float limit, AudioClip clip, GameObject env, Light[] lights, GameObject hint, string cue)
        {
            id = newId; title = newTitle; startObjective = objective; checkpoint = cp; entryZone = entry;
            timeLimitSeconds = limit; music = clip; environmentRoot = env; realtimeLights = lights; lostHint = hint; routeCue = cue;
        }
#endif
    }
}
