using UnityEngine;

namespace FearExposure.Level2
{
    public enum BridgeDifficulty
    {
        Easy = 0,
        Medium = 1,
        Hard = 2
    }

    /// <summary>
    /// Central ScriptableObject holding every tuning parameter for Tasks 1-3,
    /// comfort vignette, wind/audio, and lift animation so difficulty changes
    /// cleanly without code edits.
    /// </summary>
    [CreateAssetMenu(fileName = "HeightExposureConfig", menuName = "FearExposure/Level 2 Config")]
    public class HeightExposureConfig : ScriptableObject
    {
        [Header("Comfort & Locomotion")]
        [Tooltip("Smooth movement speed cap (m/s) when using continuous locomotion.")]
        public float maxWalkSpeed = 3.0f;
        [Tooltip("Enable gentle peripheral vignette during continuous locomotion and zipline.")]
        public bool enableComfortVignette = true;
        [Range(0f, 0.55f)] public float locomotionVignetteIntensity = 0.24f;
        [Range(0f, 0.65f)] public float ziplineVignetteIntensity = 0.36f;

        [Header("Audio & Danger Feel")]
        [Range(0f, 2f)] public float windStrength = 1.0f;
        [Range(0f, 2f)] public float heartbeatSensitivity = 1.0f;
        public float roofBaseAltitude = 400f;

        [Header("Task 1: Rooftop Plank Maze")]
        [Tooltip("Horizontal sway amplitude (m) on Step 2 narrow wooden plank.")]
        public float plankStep2SwayAmplitude = 0.045f;
        [Tooltip("Sway frequency (Hz) on Step 2 narrow wooden plank.")]
        public float plankStep2SwayFrequency = 1.35f;
        [Tooltip("Rotational roll sway (degrees) visually applied ONLY to the plank mesh (never the VR camera).")]
        public float plankStep2VisualRollDeg = 2.2f;
        [Tooltip("Middle vertical flex bend (m) on Step 3 narrow steel I-beam.")]
        public float beamStep3MidBend = 0.08f;
        [Tooltip("Lateral wind-gust micro-sway amplitude (m) on Step 3 steel I-beam.")]
        public float beamStep3WindSway = 0.032f;
        [Tooltip("Step 3 wind gust strength factor affecting audio and beam tremor.")]
        [Range(0f, 2f)] public float beamStep3WindGustStrength = 1.0f;
        [Tooltip("Extra lateral forgiveness (m) outside plank/beam collider edges before triggering safety harness fall.")]
        public float plankEdgeFallMargin = 0.28f;
        [Tooltip("Vertical drop (m) below roof surface (400m) to catch player immediately.")]
        public float fallCatchDropDistance = 3.2f;
        [Tooltip("Optional coin pickups along each Task 1 crossing (0 = disabled).")]
        public int coinsPerPlankCrossing = 3;

        [Header("Task 2: Crumbling Bridge")]
        public BridgeDifficulty defaultDifficulty = BridgeDifficulty.Easy;
        public float easySlatDelay = 4.0f;
        public float mediumSlatDelay = 2.5f;
        public float hardSlatDelay = 1.5f;
        [Tooltip("Duration (s) the slat shakes & cracks just before dropping.")]
        public float slatShakeDuration = 1.0f;
        [Tooltip("Visual shake amplitude (m) during warning shake.")]
        public float slatShakeAmplitude = 0.028f;
        [Tooltip("Seconds after detaching before fallen slat deactivates (for clean pooling & Quest FPS).")]
        public float slatDeactivateAfterFall = 4.5f;
        [Tooltip("Number of pre-missing single slat gaps on Medium difficulty.")]
        public int mediumMissingGaps = 5;
        [Tooltip("Number of pre-missing single slat gaps on Hard difficulty.")]
        public int hardMissingGaps = 12;
        [Tooltip("Optional coin pickups spaced along Task 2 bridge.")]
        public int bridgeCoinCount = 5;

        [Header("Task 3: Zipline (Cable Equation & Physics)")]
        [Tooltip("Cable formula start height h(0). Spec: 403.9 m.")]
        public float cableStartHeight = 403.9f;
        [Tooltip("Cable vertical drop over 374.9m span. Spec: 19.0 m.")]
        public float cableDropHeight = 19.0f;
        [Tooltip("Parabolic sag multiplier -30.0*t*(1-t). Spec: 30.0 m (7.5m midpoint sag).")]
        public float cableSagFactor = 30.0f;
        [Tooltip("Horizontal span (m) from Start anchor to End anchor. Spec: 374.9 m.")]
        public float cableHorizontalSpan = 374.9f;
        [Tooltip("Rider mass in kg for gravity/drag simulation. Spec: 80 kg.")]
        public float riderMassKg = 80f;
        [Tooltip("Slope rolling friction coefficient. Spec: 0.02 (2%).")]
        public float wheelFriction = 0.02f;
        [Tooltip("Aerodynamic drag coefficient c_d*A*rho*0.5 calibrated so top speed ~12 m/s, brake entry ~5.4 m/s, ~40s ride.")]
        public float airDragCoeff = 0.62f;
        [Tooltip("Minimum downhill crawl speed (m/s) before brake so uphill segment near end reaches Near_46 smoothly.")]
        public float minPreBrakeSpeed = 4.9f;
        [Tooltip("Vertical offset (m) of player feet below handlebar center while hanging.")]
        public float hangFootOffsetBelowBar = 1.75f;
        [Tooltip("Delay (s) after grabbing handlebar at launch edge before trolley releases.")]
        public float launchCountdownSeconds = 1.2f;
        [Tooltip("Fraction along horizontal span [0..1] where T3_SpringBrake begins (~12m from 374.9m end).")]
        public float brakeStartNormalizedT = 0.945f;
        [Tooltip("Stop fraction along horizontal span (6-8m after brake before end bumper).")]
        public float brakeStopNormalizedT = 0.985f;
        [Tooltip("Extra deceleration (m/s^2) in the spring brake zone.")]
        public float springBrakeDeceleration = 2.6f;

        public float GetSlatDelay(BridgeDifficulty diff)
        {
            switch (diff)
            {
                case BridgeDifficulty.Medium: return mediumSlatDelay;
                case BridgeDifficulty.Hard: return hardSlatDelay;
                default: return easySlatDelay;
            }
        }
    }
}
