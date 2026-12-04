using System;
using UnityEngine;

namespace FearExposure.Level1
{
    /// <summary>
    /// Builds every sound the height experience needs IN CODE - no audio files required.
    /// (The scene had no clips at all: elevator rumble, ding, city bed and room tone were silent.)
    /// Loops are crossfaded so they repeat without clicks. All clips are made once and cached.
    /// </summary>
    public static class ProceduralAudio
    {
        private const int Rate = 44100;
        private static readonly System.Random Rng = new System.Random(4242);

        private static AudioClip _windLow, _windHigh, _city, _room, _elevatorHum, _ding, _door, _click, _whoosh, _chirp, _creak, _heart, _horn, _carPass, _birdCall, _calmPad, _levelComplete;

        private static AudioClip GetOrCreate(ref AudioClip cache, Func<AudioClip> factory)
        {
            if (cache == null) cache = factory();
            return cache;
        }

        public static AudioClip WindLow { get { return GetOrCreate(ref _windLow, MakeWindLow); } }
        public static AudioClip WindHigh { get { return GetOrCreate(ref _windHigh, MakeWindHigh); } }
        public static AudioClip City { get { return GetOrCreate(ref _city, MakeCity); } }
        public static AudioClip RoomTone { get { return GetOrCreate(ref _room, MakeRoom); } }
        public static AudioClip ElevatorHum { get { return GetOrCreate(ref _elevatorHum, MakeElevatorHum); } }
        public static AudioClip Ding { get { return GetOrCreate(ref _ding, MakeDing); } }
        public static AudioClip DoorSlide { get { return GetOrCreate(ref _door, MakeDoor); } }
        public static AudioClip Click { get { return GetOrCreate(ref _click, MakeClick); } }
        public static AudioClip Whoosh { get { return GetOrCreate(ref _whoosh, MakeWhoosh); } }
        public static AudioClip Chirp { get { return GetOrCreate(ref _chirp, MakeChirp); } }
        public static AudioClip Creak { get { return GetOrCreate(ref _creak, MakeCreak); } }
        public static AudioClip Heartbeat { get { return GetOrCreate(ref _heart, MakeHeart); } }
        public static AudioClip Horn { get { return GetOrCreate(ref _horn, MakeHorn); } }
        public static AudioClip CarPass { get { return GetOrCreate(ref _carPass, MakeCarPass); } }
        public static AudioClip BirdCall { get { return GetOrCreate(ref _birdCall, MakeBirdCall); } }
        public static AudioClip CalmPad { get { return GetOrCreate(ref _calmPad, MakeCalmPad); } }
        public static AudioClip LevelComplete { get { return GetOrCreate(ref _levelComplete, MakeLevelComplete); } }

        // ------------------------------------------------------------------ building blocks

        private static float White() { return (float)(Rng.NextDouble() * 2.0 - 1.0); }

        /// <summary>Paul Kellet's pink-noise filter state.</summary>
        private struct Pink
        {
            float b0, b1, b2, b3, b4, b5, b6;
            public float Next()
            {
                float w = White();
                b0 = 0.99886f * b0 + w * 0.0555179f; b1 = 0.99332f * b1 + w * 0.0750759f;
                b2 = 0.96900f * b2 + w * 0.1538520f; b3 = 0.86650f * b3 + w * 0.3104856f;
                b4 = 0.55000f * b4 + w * 0.5329522f; b5 = -0.7616f * b5 - w * 0.0168980f;
                float o = b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362f;
                b6 = w * 0.115926f;
                return o * 0.11f;
            }
        }

        private struct Brown
        {
            float last;
            public float Next() { last = (last + 0.02f * White()) / 1.02f; return last * 3.5f; }
        }

        /// <summary>RBJ biquad (band-pass / low-pass), coefficients updatable per sample.</summary>
        private struct Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public void BandPass(float f, float q)
            {
                float w = 2f * Mathf.PI * Mathf.Clamp(f, 20f, Rate * 0.45f) / Rate, al = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w), a0 = 1f + al;
                b0 = al / a0; b1 = 0f; b2 = -al / a0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
            }
            public void LowPass(float f, float q)
            {
                float w = 2f * Mathf.PI * Mathf.Clamp(f, 20f, Rate * 0.45f) / Rate, al = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w), a0 = 1f + al;
                b0 = (1f - c) * 0.5f / a0; b1 = (1f - c) / a0; b2 = b0; a1 = -2f * c / a0; a2 = (1f - al) / a0;
            }
            public float Run(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        private static void Normalize(float[] d, float peak)
        {
            float m = 0.0001f;
            for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
            float k = peak / m;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        /// <summary>Crossfade the tail into the head so the clip loops seamlessly. Returns the shortened data.</summary>
        private static float[] MakeLoop(float[] d, int channels, float fadeSeconds)
        {
            int fade = (int)(fadeSeconds * Rate) * channels;
            int len = d.Length - fade;
            float[] o = new float[len];
            Array.Copy(d, o, len);
            for (int i = 0; i < fade; i++)
            {
                float t = (float)i / fade;
                o[i] = d[i] * Mathf.Sqrt(t) + d[len + i] * Mathf.Sqrt(1f - t);
            }
            return o;
        }

        private static AudioClip Clip(string name, float[] data, int channels)
        {
            AudioClip c = AudioClip.Create(name, data.Length / channels, channels, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        private static float Env(float t, float attack, float decay)
        {
            return t < attack ? t / attack : Mathf.Exp(-(t - attack) / decay);
        }

        // ------------------------------------------------------------------ clips

        private static AudioClip MakeWindLow()
        {
            float secs = 10f;
            int n = (int)((secs + 1f) * Rate);
            float[] d = new float[n * 2];
            for (int ch = 0; ch < 2; ch++)
            {
                Pink p = new Pink(); Biquad bp = new Biquad(); Biquad bpAir = new Biquad();
                float phase = ch * 1.4f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate;
                    // Smooth breathing gusts across audible 180-1100 Hz wind air band (without sub-20Hz DC wander).
                    float sweep = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 6.5f + phase) * Mathf.Sin(2f * Mathf.PI * t / 2.7f + phase * 1.7f);
                    if ((i & 15) == 0)
                    {
                        bp.BandPass(Mathf.Lerp(210f, 680f, sweep), 0.75f);
                        bpAir.BandPass(Mathf.Lerp(650f, 1350f, sweep), 0.9f);
                    }
                    float pn = p.Next();
                    d[i * 2 + ch] = bp.Run(pn) * (0.75f + 0.65f * sweep) + bpAir.Run(pn) * (0.28f + 0.45f * sweep);
                }
            }
            Normalize(d, 0.85f);
            return Clip("Wind_Low", MakeLoop(d, 2, 1f), 2);
        }

        private static AudioClip MakeWindHigh()
        {
            float secs = 9f;
            int n = (int)((secs + 1f) * Rate);
            float[] d = new float[n * 2];
            for (int ch = 0; ch < 2; ch++)
            {
                Biquad bp = new Biquad();
                float phase = ch * 2.1f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate;
                    float s = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 3.1f + phase);
                    if ((i & 15) == 0) bp.BandPass(Mathf.Lerp(900f, 2100f, s), 6f); // whistle round edges
                    d[i * 2 + ch] = bp.Run(White()) * (0.4f + 0.6f * s);
                }
            }
            Normalize(d, 0.7f);
            return Clip("Wind_Whistle", MakeLoop(d, 2, 1f), 2);
        }

        private static AudioClip MakeCity()
        {
            int n = (int)(11f * Rate);
            float[] d = new float[n * 2];
            for (int ch = 0; ch < 2; ch++)
            {
                Pink p = new Pink(); Biquad lp = new Biquad(); Biquad bpTraffic = new Biquad(); Biquad bpTires = new Biquad();
                lp.BandPass(160f, 0.7f);
                bpTraffic.BandPass(520f, 0.75f);
                float phase = ch * 1.8f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate;
                    float laneA = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * t / 4.2f + phase);
                    float laneB = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * t / 2.3f - phase * 0.7f);
                    if ((i & 15) == 0) bpTires.BandPass(Mathf.Lerp(700f, 1250f, laneB), 0.9f);
                    float pn = p.Next();
                    d[i * 2 + ch] = lp.Run(pn) * 0.8f + bpTraffic.Run(pn) * (0.65f * laneA) + bpTires.Run(pn) * (0.42f * laneB);
                }
            }
            Normalize(d, 0.8f);
            return Clip("City_Bed", MakeLoop(d, 2, 1f), 2);
        }

        private static AudioClip MakeRoom()
        {
            int n = (int)(7f * Rate);
            float[] d = new float[n];
            Brown b = new Brown(); Biquad lp = new Biquad();
            lp.LowPass(160f, 0.7f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                d[i] = lp.Run(b.Next()) + 0.05f * Mathf.Sin(2f * Mathf.PI * 50f * t) + 0.025f * Mathf.Sin(2f * Mathf.PI * 100f * t) + White() * 0.004f;
            }
            Normalize(d, 0.6f);
            return Clip("Room_Tone", MakeLoop(d, 1, 1f), 1);
        }

        private static AudioClip MakeElevatorHum()
        {
            int n = (int)(5f * Rate);
            float[] d = new float[n];
            Brown b = new Brown(); Biquad lp = new Biquad();
            lp.LowPass(300f, 0.8f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float wob = 1f + 0.08f * Mathf.Sin(2f * Mathf.PI * 0.8f * t);
                d[i] = 0.45f * Mathf.Sin(2f * Mathf.PI * 55f * t) * wob + 0.25f * Mathf.Sin(2f * Mathf.PI * 110f * t)
                     + 0.06f * Mathf.Sin(2f * Mathf.PI * 330f * t) + lp.Run(b.Next()) * 0.8f;
            }
            Normalize(d, 0.8f);
            return Clip("Elevator_Hum", MakeLoop(d, 1, 0.5f), 1);
        }

        private static AudioClip MakeDing()
        {
            int n = (int)(1.8f * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float a = t < 0.45f ? Env(t, 0.004f, 0.35f) * (Mathf.Sin(2f * Mathf.PI * 1318.5f * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * 2637f * t)) : 0f;
                float t2 = t - 0.4f;
                float c = t2 > 0f ? Env(t2, 0.004f, 0.55f) * (Mathf.Sin(2f * Mathf.PI * 1046.5f * t2) + 0.3f * Mathf.Sin(2f * Mathf.PI * 2093f * t2)) : 0f;
                d[i] = a + c;
            }
            Normalize(d, 0.6f);
            return Clip("Elevator_Ding", d, 1);
        }

        private static AudioClip MakeDoor()
        {
            int n = (int)(1.7f * Rate);
            float[] d = new float[n];
            Biquad bp = new Biquad(); Brown b = new Brown();
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                if ((i & 15) == 0) bp.BandPass(Mathf.Lerp(350f, 550f, t / 1.7f), 1.2f);
                float slide = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 1.5f)) * 0.5f;
                float thunk = t > 1.5f ? Env(t - 1.5f, 0.002f, 0.05f) * Mathf.Sin(2f * Mathf.PI * 70f * t) : 0f;
                d[i] = bp.Run(White()) * slide + b.Next() * slide * 0.3f + thunk;
            }
            Normalize(d, 0.5f);
            return Clip("Door_Slide", d, 1);
        }

        private static AudioClip MakeClick()
        {
            int n = (int)(0.08f * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                d[i] = Env(t, 0.0005f, 0.012f) * (Mathf.Sin(2f * Mathf.PI * 2200f * t) * 0.7f + White() * 0.3f);
            }
            Normalize(d, 0.5f);
            return Clip("Button_Click", d, 1);
        }

        private static AudioClip MakeWhoosh()
        {
            int n = (int)(1.4f * Rate);
            float[] d = new float[n];
            Biquad bp = new Biquad(); Pink p = new Pink();
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate, k = t / 1.4f;
                if ((i & 7) == 0) bp.BandPass(Mathf.Lerp(400f, 2600f, Mathf.Sin(Mathf.PI * k)), 1.4f);
                d[i] = bp.Run(p.Next()) * Mathf.Pow(Mathf.Sin(Mathf.PI * k), 2f);
            }
            Normalize(d, 0.8f);
            return Clip("Bird_Whoosh", d, 1);
        }

        private static AudioClip MakeChirp()
        {
            int n = (int)(0.55f * Rate);
            float[] d = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                int note = (int)(t / 0.13f);
                float lt = t - note * 0.13f;
                float f = 3600f + 900f * Mathf.Sin(lt * 60f) - note * 250f;
                phase += 2f * Mathf.PI * f / Rate;
                d[i] = (lt < 0.09f ? Mathf.Sin(Mathf.PI * lt / 0.09f) : 0f) * Mathf.Sin(phase);
            }
            Normalize(d, 0.4f);
            return Clip("Bird_Chirp", d, 1);
        }

        private static AudioClip MakeCreak()
        {
            int n = (int)(0.9f * Rate);
            float[] d = new float[n];
            Biquad bp = new Biquad();
            bp.BandPass(520f, 2.5f);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float f = 85f + 30f * Mathf.Sin(t * 9f) + 8f * White();
                phase += f / Rate;
                float saw = 2f * (phase - Mathf.Floor(phase)) - 1f;
                float env = Mathf.Sin(Mathf.PI * t / 0.9f);
                d[i] = bp.Run(saw) * env * (0.6f + 0.4f * Mathf.Abs(Mathf.Sin(t * 23f)));
            }
            Normalize(d, 0.5f);
            return Clip("Wood_Creak", d, 1);
        }

        private static AudioClip MakeHeart()
        {
            int n = (int)(0.7f * Rate);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float lub = Env(t, 0.008f, 0.07f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(60f, 40f, t * 5f) * t);
                float t2 = t - 0.24f;
                float dub = t2 > 0 ? 0.7f * Env(t2, 0.008f, 0.06f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(70f, 45f, t2 * 5f) * t2) : 0f;
                d[i] = lub + dub;
            }
            Normalize(d, 0.8f);
            return Clip("Heartbeat", d, 1);
        }

        private static AudioClip MakeHorn()
        {
            int n = (int)(0.95f * Rate);
            float[] d = new float[n];
            Biquad bp = new Biquad();
            bp.BandPass(620f, 0.85f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                // Natural double-beep city horn: short tap then slightly longer beep.
                float envA = (t < 0.22f) ? Mathf.Clamp01(t / 0.02f) * Mathf.Clamp01((0.22f - t) / 0.04f) : 0f;
                float tB = t - 0.32f;
                float envB = (tB > 0f && tB < 0.50f) ? Mathf.Clamp01(tB / 0.025f) * Mathf.Clamp01((0.50f - tB) / 0.08f) : 0f;
                float env = envA * 0.75f + envB;
                float tone = Mathf.Sin(2f * Mathf.PI * 392f * t) + 0.85f * Mathf.Sin(2f * Mathf.PI * 493.88f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * 784f * t);
                d[i] = bp.Run(tone) * env;
            }
            Normalize(d, 0.72f);
            return Clip("Car_Horn", d, 1);
        }

        private static AudioClip MakeCarPass()
        {
            int n = (int)(2.4f * Rate);
            float[] d = new float[n];
            Pink p = new Pink(); Biquad bp = new Biquad();
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float k = t / 2.4f;
                // Smooth doppler pitch drop as car drives past on street below
                float doppler = Mathf.Lerp(560f, 240f, k);
                if ((i & 15) == 0) bp.BandPass(doppler, 1.35f);
                float env = Mathf.Sin(Mathf.PI * k);
                env = env * env;
                float eng = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(115f, 78f, k) * t) * 0.22f;
                d[i] = (bp.Run(p.Next()) + eng) * env;
            }
            Normalize(d, 0.75f);
            return Clip("City_CarPass", d, 1);
        }

        private static AudioClip MakeBirdCall()
        {
            int n = (int)(1.25f * Rate);
            float[] d = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float s = 0f;
                if (t < 0.32f)
                {
                    float u = t / 0.32f;
                    float freq = Mathf.Lerp(2600f, 3400f, u) - 450f * u * u;
                    phase += 2f * Mathf.PI * freq / Rate;
                    s = Mathf.Sin(Mathf.PI * u) * (Mathf.Sin(phase) + 0.25f * Mathf.Sin(phase * 2f));
                }
                else if (t > 0.45f && t < 0.85f)
                {
                    float u = (t - 0.45f) / 0.40f;
                    float freq = 3100f + 500f * Mathf.Sin(u * Mathf.PI * 1.4f);
                    phase += 2f * Mathf.PI * freq / Rate;
                    s = Mathf.Sin(Mathf.PI * u) * (Mathf.Sin(phase) + 0.2f * Mathf.Sin(phase * 2f));
                }
                d[i] = s;
            }
            Normalize(d, 0.65f);
            return Clip("Bird_Call", d, 1);
        }

        private static AudioClip MakeCalmPad()
        {
            float secs = 8f;
            int n = (int)((secs + 1f) * Rate);
            float[] d = new float[n * 2];
            float[] freqs = { 174.61f, 261.63f, 329.63f, 392.00f }; // Soft warm Fmaj7/9 ambient pad
            for (int ch = 0; ch < 2; ch++)
            {
                float detune = ch == 0 ? 1.0f : 1.003f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate;
                    float breathe = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * t / 4.5f + ch * 0.9f);
                    float sum = 0f;
                    for (int f = 0; f < freqs.Length; f++)
                        sum += Mathf.Sin(2f * Mathf.PI * freqs[f] * detune * t) * (f == 0 ? 0.45f : 0.22f);
                    d[i * 2 + ch] = sum * breathe;
                }
            }
            Normalize(d, 0.35f);
            return Clip("Calm_Pad", MakeLoop(d, 2, 1.5f), 2);
        }

        private static AudioClip MakeLevelComplete()
        {
            float secs = 1.85f;
            int n = (int)(secs * Rate);
            float[] d = new float[n];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5 - E5 - G5 - C6 ascending chime
            float[] offsets = { 0.00f, 0.13f, 0.26f, 0.42f };

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float s = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float nt = t - offsets[k];
                    if (nt <= 0f) continue;
                    float env = Env(nt, 0.008f, k == 3 ? 0.85f : 0.55f);
                    float f = notes[k];
                    s += env * (0.75f * Mathf.Sin(2f * Mathf.PI * f * nt) + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 2f * nt));
                }
                d[i] = s;
            }
            Normalize(d, 0.55f);
            return Clip("Level_Complete", d, 1);
        }
    }
}
