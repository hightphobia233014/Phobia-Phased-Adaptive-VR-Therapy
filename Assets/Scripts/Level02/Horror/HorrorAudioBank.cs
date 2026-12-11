using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// The real recorded horror sounds (OpenGameArt, CC0 / CC-BY, see Assets/Audio/Confined/Horror/SOUNDS.md):
    /// the mysterious man's laughs, whispers, stingers, the ticking clock, blackout music, quakes, falling rock,
    /// pipe cracks, water rush and the lever. Asset: Assets/Audio/Confined/Horror/HorrorAudioBank.asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Fear Exposure/Horror Audio Bank", fileName = "HorrorAudioBank")]
    public class HorrorAudioBank : ScriptableObject
    {
        [Header("The mysterious man")]
        public AudioClip[] laughs;
        public AudioClip[] whispers;
        public AudioClip runSteps;

        [Header("Horror music and stingers")]
        public AudioClip blackoutMusic;
        public AudioClip[] stingers;
        public AudioClip horrorDrone;
        public AudioClip anybodyHome;
        public AudioClip heartbeatFast;

        [Header("Timer")]
        public AudioClip clockTick;

        [Header("Power")]
        public AudioClip powerDown;
        public AudioClip powerUp;

        [Header("Collapse")]
        public AudioClip quakeShake;
        public AudioClip quakeRumbleLoop;
        public AudioClip caveIn;
        public AudioClip[] rockFalls;
        public AudioClip ladderFall;

        [Header("Pipe")]
        public AudioClip[] pipeCracks;
        public AudioClip waterRushLoop;

        [Header("Lever")]
        public AudioClip leverPull;
        public AudioClip leverClank;

        public static AudioClip Pick(AudioClip[] set)
        {
            if (set == null || set.Length == 0) return null;
            return set[Random.Range(0, set.Length)];
        }
    }
}
