using System;

namespace K8sAR.Audio
{
    /// <summary>Every sound effect the app can play.</summary>
    public enum Sfx
    {
        Click,        // node/pod clicked
        ViewSwitch,   // cluster / nodes / pods view changed
        AROn,         // webcam AR mode entered
        AROff,        // back to the 3D desktop view
        CardFound,    // a printed card was recognised
        CardLost,     // the card left the webcam image
        PodAdded,     // a pod appeared in the cluster
        PodRemoved,   // a pod disappeared
        Warning,      // a node went NotReady or a pod Failed
        Recovered,    // a node/pod became healthy again
        Offline,      // backend unreachable
        Online,       // backend reachable (again)
    }

    /// <summary>
    /// Generates all sound effects procedurally (no audio files, no third-party assets):
    /// short sine/triangle/square tones with pitch glides and exponential envelopes.
    /// Pure C#, so it can be unit-tested and exported to WAV.
    /// </summary>
    public static class SfxSynth
    {
        public const int DefaultSampleRate = 44100;
        public const float TargetPeak = 0.6f;

        enum Wave { Sine, Triangle, Square }

        /// <summary>Mono samples in [-1, 1] for <paramref name="kind"/>.</summary>
        public static float[] Render(Sfx kind, int sampleRate = DefaultSampleRate)
        {
            var b = new float[(int)(Length(kind) * sampleRate)];
            switch (kind)
            {
                case Sfx.Click:
                    Tone(b, sampleRate, 0f, 0.045f, 2400f, 1800f, Wave.Sine, 1f, 0.002f, 70f);
                    Tone(b, sampleRate, 0f, 0.03f, 4800f, 3600f, Wave.Sine, 0.25f, 0.001f, 120f);
                    break;
                case Sfx.ViewSwitch:
                    Tone(b, sampleRate, 0f, 0.16f, 520f, 980f, Wave.Triangle, 1f, 0.01f, 14f);
                    Tone(b, sampleRate, 0.05f, 0.14f, 1040f, 1960f, Wave.Sine, 0.3f, 0.01f, 18f);
                    break;
                case Sfx.AROn:
                    Note(b, sampleRate, 0.00f, 523.25f, 0.18f, 1f);   // C5
                    Note(b, sampleRate, 0.08f, 783.99f, 0.20f, 1f);   // G5
                    Note(b, sampleRate, 0.16f, 1046.5f, 0.30f, 0.9f); // C6
                    break;
                case Sfx.AROff:
                    Note(b, sampleRate, 0.00f, 1046.5f, 0.18f, 0.9f);
                    Note(b, sampleRate, 0.08f, 783.99f, 0.20f, 1f);
                    Note(b, sampleRate, 0.16f, 523.25f, 0.30f, 1f);
                    break;
                case Sfx.CardFound:
                    Note(b, sampleRate, 0.00f, 1318.5f, 0.45f, 1f);   // E6
                    Note(b, sampleRate, 0.07f, 1975.5f, 0.50f, 0.7f); // B6
                    break;
                case Sfx.CardLost:
                    Tone(b, sampleRate, 0f, 0.16f, 440f, 300f, Wave.Triangle, 1f, 0.005f, 18f);
                    break;
                case Sfx.PodAdded:
                    Tone(b, sampleRate, 0f, 0.09f, 300f, 950f, Wave.Sine, 1f, 0.003f, 10f);
                    Note(b, sampleRate, 0.07f, 1244.5f, 0.30f, 0.6f);
                    break;
                case Sfx.PodRemoved:
                    Tone(b, sampleRate, 0f, 0.22f, 780f, 220f, Wave.Triangle, 1f, 0.005f, 9f);
                    break;
                case Sfx.Warning:
                    for (int i = 0; i < 2; i++)
                    {
                        Tone(b, sampleRate, i * 0.3f, 0.14f, 880f, 880f, Wave.Square, 0.55f, 0.005f, 6f);
                        Tone(b, sampleRate, i * 0.3f + 0.15f, 0.14f, 622f, 622f, Wave.Square, 0.55f, 0.005f, 6f);
                    }
                    break;
                case Sfx.Recovered:
                    Note(b, sampleRate, 0.00f, 523.25f, 0.30f, 1f);  // C5
                    Note(b, sampleRate, 0.09f, 659.25f, 0.30f, 1f);  // E5
                    Note(b, sampleRate, 0.18f, 783.99f, 0.30f, 1f);  // G5
                    Note(b, sampleRate, 0.27f, 1046.5f, 0.45f, 1f);  // C6
                    break;
                case Sfx.Offline:
                    Note(b, sampleRate, 0.00f, 659.25f, 0.25f, 1f);
                    Note(b, sampleRate, 0.14f, 493.88f, 0.25f, 1f);
                    Note(b, sampleRate, 0.28f, 329.63f, 0.45f, 1f);
                    break;
                case Sfx.Online:
                    Note(b, sampleRate, 0.00f, 659.25f, 0.25f, 1f);
                    Note(b, sampleRate, 0.11f, 987.77f, 0.40f, 1f);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
            Normalize(b, TargetPeak);
            return b;
        }

        /// <summary>Duration in seconds (fixed per effect).</summary>
        public static float Length(Sfx kind)
        {
            switch (kind)
            {
                case Sfx.Click: return 0.06f;
                case Sfx.ViewSwitch: return 0.22f;
                case Sfx.AROn:
                case Sfx.AROff: return 0.5f;
                case Sfx.CardFound: return 0.6f;
                case Sfx.CardLost: return 0.2f;
                case Sfx.PodAdded: return 0.4f;
                case Sfx.PodRemoved: return 0.26f;
                case Sfx.Warning: return 0.62f;
                case Sfx.Recovered: return 0.75f;
                case Sfx.Offline: return 0.75f;
                case Sfx.Online: return 0.5f;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        // A bell-like note: sine plus a quieter octave, quick attack, smooth decay.
        static void Note(float[] b, int sr, float start, float freq, float dur, float gain)
        {
            Tone(b, sr, start, dur, freq, freq, Wave.Sine, gain, 0.004f, 9f);
            Tone(b, sr, start, dur, freq * 2f, freq * 2f, Wave.Sine, gain * 0.22f, 0.004f, 14f);
        }

        // Adds a tone with a linear pitch glide f0 -> f1, a linear attack and an exponential decay.
        static void Tone(float[] b, int sr, float start, float dur, float f0, float f1, Wave wave,
                         float gain, float attack, float decayRate)
        {
            int s0 = (int)(start * sr);
            int n = (int)(dur * sr);
            double phase = 0;
            for (int i = 0; i < n && s0 + i < b.Length; i++)
            {
                float t = i / (float)sr;
                float k = i / (float)n;
                double f = f0 + (f1 - f0) * k;
                phase += f / sr;
                double p = phase - Math.Floor(phase);
                float v;
                switch (wave)
                {
                    case Wave.Triangle: v = (float)(4.0 * Math.Abs(p - 0.5) - 1.0); break;
                    case Wave.Square: v = p < 0.5 ? 0.6f : -0.6f; break;
                    default: v = (float)Math.Sin(2.0 * Math.PI * p); break;
                }
                float env = (t < attack ? t / attack : 1f) * (float)Math.Exp(-decayRate * t);
                float fadeOut = Math.Min(1f, (n - i) / (0.004f * sr)); // avoid clicks at the end
                b[s0 + i] += v * env * fadeOut * gain;
            }
        }

        static void Normalize(float[] b, float peak)
        {
            float max = 0f;
            foreach (var x in b) max = Math.Max(max, Math.Abs(x));
            if (max <= 0f) return;
            float k = peak / max;
            for (int i = 0; i < b.Length; i++) b[i] *= k;
        }

        /// <summary>16-bit PCM mono WAV file bytes (for previewing the effects outside Unity).</summary>
        public static byte[] ToWav(float[] samples, int sampleRate = DefaultSampleRate)
        {
            int dataLen = samples.Length * 2;
            var bytes = new byte[44 + dataLen];
            void Str(int at, string s) { for (int i = 0; i < 4; i++) bytes[at + i] = (byte)s[i]; }
            void I32(int at, int v) { BitConverter.GetBytes(v).CopyTo(bytes, at); }
            void I16(int at, short v) { BitConverter.GetBytes(v).CopyTo(bytes, at); }
            Str(0, "RIFF"); I32(4, 36 + dataLen); Str(8, "WAVE");
            Str(12, "fmt "); I32(16, 16); I16(20, 1); I16(22, 1); I32(24, sampleRate); I32(28, sampleRate * 2); I16(32, 2); I16(34, 16);
            Str(36, "data"); I32(40, dataLen);
            for (int i = 0; i < samples.Length; i++)
            {
                float c = Math.Max(-1f, Math.Min(1f, samples[i]));
                I16(44 + i * 2, (short)(c * short.MaxValue));
            }
            return bytes;
        }
    }
}
