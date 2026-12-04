using UnityEngine;

namespace FearExposure.Confined
{
    /// <summary>
    /// Every sound Level02 uses, as real AudioClip assets (no runtime-generated audio).
    /// Asset: Assets/Audio/Confined/ConfinedAudioBank.asset. Swap any clip in the Inspector; empty slots are skipped.
    /// </summary>
    [CreateAssetMenu(menuName = "Fear Exposure/Confined Audio Bank", fileName = "ConfinedAudioBank")]
    public class ConfinedAudioBank : ScriptableObject
    {
        [Header("Music beds (one per section, looped, 2D)")]
        public AudioClip musicCorridor;      // S1 low drone
        public AudioClip musicTunnels;       // S2 unsettled drone
        public AudioClip musicBunker;        // S3 sparse tense bed
        public AudioClip musicDamaged;       // S4 close drone / pulse
        public AudioClip musicExitTheme;     // S5 the only full theme, when the exit door opens

        [Header("Ambience loops (3D, placed in the level)")]
        public AudioClip ventilationHum;
        public AudioClip fluorescentBuzz;
        public AudioClip waterDrip;
        public AudioClip pumpThrob;
        public AudioClip waterLapping;
        public AudioClip forestBirds;
        public AudioClip truckIdle;
        public AudioClip windOutside;

        [Header("Body (2D, louder in tight spaces)")]
        public AudioClip breathingLoop;
        public AudioClip heartbeatLoop;
        public AudioClip[] footsteps;

        [Header("Events")]
        public AudioClip figureHum;          // the figure's one signature sound
        public AudioClip stinger;
        public AudioClip lampPop;
        public AudioClip scrape;
        public AudioClip metalSlam;
        public AudioClip metalKnock;
        public AudioClip pipeGroan;
        public AudioClip splash;
        public AudioClip rubbleFall;
        public AudioClip alarm;
        public AudioClip buzzerWrong;
        public AudioClip chime;              // clue read / correct
        public AudioClip buttonClick;
        public AudioClip relayClunk;
        public AudioClip pickup;
        public AudioClip generatorStart;
        public AudioClip motorGrind;
        public AudioClip doorCreak;
        public AudioClip airRush;
        public AudioClip radioChatter;
        public AudioClip collapseRumble;
        public AudioClip drinkPotion;

        /// <summary>Look up an event clip by its field name (used by ScareEvent so a scene can name the sound).</summary>
        public AudioClip Find(string fieldName)
        {
            if (string.IsNullOrEmpty(fieldName)) return null;
            System.Reflection.FieldInfo f = typeof(ConfinedAudioBank).GetField(fieldName);
            return f != null && f.FieldType == typeof(AudioClip) ? (AudioClip)f.GetValue(this) : null;
        }
    }
}
