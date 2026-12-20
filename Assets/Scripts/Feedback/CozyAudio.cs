using UnityEngine;

namespace Doodle.Feedback
{
    /// <summary>
    /// Synthesizes cozy placeholder PCM audio at runtime (ambient meadow bed, till, sow,
    /// water droplets, harvest blip, chest deposit, milestone fanfare, UI click) with a
    /// clean MusicVol / SFXVol gain layer and pause ducking (-6 dB).
    /// </summary>
    public class CozyAudio : MonoBehaviour
    {
        public const int SampleRate = 44100;

        public AudioSource ambientSource;
        public AudioSource sfx2DSource;
        public AudioSource sfx3DSource;

        private float _musicVol = 0.72f;
        private float _sfxVol = 0.85f;
        private bool _pausedDucked;

        private AudioClip _ambientClip;
        private AudioClip _tillClip;
        private AudioClip _plantClip;
        private AudioClip _waterClip;
        private AudioClip _harvestClip;
        private AudioClip _depositClip;
        private AudioClip _milestoneClip;
        private AudioClip _uiClickClip;

        public float MusicVol
        {
            get => _musicVol;
            set
            {
                _musicVol = Mathf.Clamp01(value);
                ApplyVolumes();
            }
        }

        public float SFXVol
        {
            get => _sfxVol;
            set
            {
                _sfxVol = Mathf.Clamp01(value);
                ApplyVolumes();
            }
        }

        private void Awake()
        {
            EnsureSources();
            GenerateClips();
            ApplyVolumes();

            if (ambientSource != null && _ambientClip != null)
            {
                ambientSource.clip = _ambientClip;
                ambientSource.loop = true;
                ambientSource.Play();
            }
        }

        public void SetPausedDucking(bool paused)
        {
            _pausedDucked = paused;
            ApplyVolumes();
        }

        public void PlayUiClick()
        {
            Play2D(_uiClickClip, 0.55f, Random.Range(0.96f, 1.04f));
        }

        public void PlayTill(Vector3 pos)
        {
            Play3D(_tillClip, pos, 0.65f, Random.Range(0.92f, 1.08f));
        }

        public void PlayPlant(Vector3 pos)
        {
            Play3D(_plantClip, pos, 0.65f, Random.Range(0.94f, 1.08f));
        }

        public void PlayWater(Vector3 pos)
        {
            Play3D(_waterClip, pos, 0.72f, Random.Range(0.92f, 1.10f));
        }

        public void PlayHarvest(Vector3 pos)
        {
            Play3D(_harvestClip, pos, 0.78f, Random.Range(0.92f, 1.08f));
        }

        public void PlayDeposit(Vector3 pos)
        {
            Play3D(_depositClip, pos, 0.82f, Random.Range(0.96f, 1.04f));
        }

        public void PlayMilestoneSting()
        {
            Play2D(_milestoneClip, 0.85f, 1f);
        }

        private void Play2D(AudioClip clip, float baseGain, float pitch)
        {
            if (sfx2DSource == null || clip == null) return;
            sfx2DSource.pitch = pitch;
            sfx2DSource.PlayOneShot(clip, baseGain * _sfxVol);
        }

        private void Play3D(AudioClip clip, Vector3 pos, float baseGain, float pitch)
        {
            if (sfx3DSource == null || clip == null) return;
            sfx3DSource.transform.position = pos;
            sfx3DSource.pitch = pitch;
            sfx3DSource.PlayOneShot(clip, baseGain * _sfxVol);
        }

        private void ApplyVolumes()
        {
            float duckFactor = _pausedDucked ? 0.5f : 1f;
            if (ambientSource != null)
            {
                ambientSource.volume = 0.28f * _musicVol * duckFactor;
            }
            if (sfx2DSource != null)
            {
                sfx2DSource.volume = 1f;
            }
            if (sfx3DSource != null)
            {
                sfx3DSource.volume = 1f;
            }
        }

        private void EnsureSources()
        {
            if (ambientSource == null)
            {
                var go = new GameObject("AmbientSource");
                go.transform.SetParent(transform, false);
                ambientSource = go.AddComponent<AudioSource>();
                ambientSource.spatialBlend = 0f;
                ambientSource.playOnAwake = false;
            }
            if (sfx2DSource == null)
            {
                var go = new GameObject("SFX2DSource");
                go.transform.SetParent(transform, false);
                sfx2DSource = go.AddComponent<AudioSource>();
                sfx2DSource.spatialBlend = 0f;
                sfx2DSource.playOnAwake = false;
            }
            if (sfx3DSource == null)
            {
                var go = new GameObject("SFX3DSource");
                go.transform.SetParent(transform, false);
                sfx3DSource = go.AddComponent<AudioSource>();
                sfx3DSource.spatialBlend = 0.85f;
                sfx3DSource.minDistance = 4f;
                sfx3DSource.maxDistance = 26f;
                sfx3DSource.playOnAwake = false;
            }
        }

        private void GenerateClips()
        {
            _ambientClip = CreateAmbientBed(6.0f);
            _tillClip = CreateThump(0.11f, 155f, 75f);
            _plantClip = CreateSweep(0.10f, 420f, 640f);
            _waterClip = CreateWaterBubbles(0.24f);
            _harvestClip = CreateSweep(0.095f, 880f, 1320f);
            _depositClip = CreateDoubleChime(0.24f, 587.33f, 880f);
            _milestoneClip = CreateTriadSting();
            _uiClickClip = CreateUiClick(0.024f);
        }

        private static AudioClip CreateAmbientBed(float seconds)
        {
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[count];
            float brown = 0f;
            System.Random rng = new System.Random(1337);

            float[] notes = { 261.63f, 293.66f, 329.63f, 392.00f, 440.00f, 523.25f };
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                brown = Mathf.Clamp((brown + white * 0.035f) * 0.985f, -0.5f, 0.5f);

                // Warm breeze + gentle pad harmonic
                float swell = 0.5f + 0.5f * Mathf.Sin(t * (2f * Mathf.PI / seconds));
                float pad = (Mathf.Sin(2f * Mathf.PI * 196f * t) * 0.14f +
                             Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.09f) * (0.45f + 0.35f * swell);

                // Soft acoustic pluck every 1.5s
                float slot = t % 1.5f;
                int noteIdx = Mathf.FloorToInt(t / 1.5f) % notes.Length;
                float pluckEnv = Mathf.Exp(-slot * 4.5f) * Mathf.Clamp01(slot * 80f);
                float pluck = Mathf.Sin(2f * Mathf.PI * notes[noteIdx] * t) * pluckEnv * 0.16f;

                data[i] = Mathf.Clamp(brown * 0.25f + pad + pluck, -0.95f, 0.95f);
            }

            ApplyLoopCrossfade(data, 441);
            return BuildClip("CozyAmbientBed", data);
        }

        private static AudioClip CreateThump(float seconds, float fStart, float fEnd)
        {
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[count];
            float phase = 0f;
            System.Random rng = new System.Random(42);
            for (int i = 0; i < count; i++)
            {
                float u = (float)i / count;
                float freq = Mathf.Lerp(fStart, fEnd, u);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Exp(-u * 6.5f);
                float dirt = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.18f * Mathf.Exp(-u * 12f);
                data[i] = (Mathf.Sin(phase) * 0.72f + dirt) * env;
            }
            ApplyEdgeFade(data, 220);
            return BuildClip("TillSfx", data);
        }

        private static AudioClip CreateSweep(float seconds, float fStart, float fEnd)
        {
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float u = (float)i / count;
                float freq = Mathf.Lerp(fStart, fEnd, u);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u * 1.15f)) * Mathf.Exp(-u * 2.8f);
                data[i] = Mathf.Sin(phase) * env * 0.72f;
            }
            ApplyEdgeFade(data, 220);
            return BuildClip("PickupSweep", data);
        }

        private static AudioClip CreateWaterBubbles(float seconds)
        {
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[count];
            float p1 = 0f;
            float p2 = 0f;
            for (int i = 0; i < count; i++)
            {
                float u = (float)i / count;
                float f1 = Mathf.Lerp(520f, 960f, Mathf.PingPong(u * 3f, 1f));
                float f2 = Mathf.Lerp(740f, 1280f, Mathf.Clamp01((u - 0.3f) * 2.2f));
                p1 += 2f * Mathf.PI * f1 / SampleRate;
                p2 += 2f * Mathf.PI * f2 / SampleRate;
                float e1 = Mathf.Exp(-u * 5.2f);
                float e2 = u > 0.28f ? Mathf.Exp(-(u - 0.28f) * 6.5f) : 0f;
                data[i] = (Mathf.Sin(p1) * e1 * 0.45f + Mathf.Sin(p2) * e2 * 0.45f);
            }
            ApplyEdgeFade(data, 220);
            return BuildClip("WaterBubbles", data);
        }

        private static AudioClip CreateDoubleChime(float seconds, float f1, float f2)
        {
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[count];
            int split = count / 2;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float s1 = Mathf.Sin(2f * Mathf.PI * f1 * t) * Mathf.Exp(-(float)i / count * 5.5f);
                float s2 = i >= split ? Mathf.Sin(2f * Mathf.PI * f2 * t) * Mathf.Exp(-(float)(i - split) / count * 6f) : 0f;
                data[i] = (s1 * 0.48f + s2 * 0.52f);
            }
            ApplyEdgeFade(data, 220);
            return BuildClip("DepositChime", data);
        }

        private static AudioClip CreateTriadSting()
        {
            float seconds = 0.56f;
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[count];
            float[] freqs = { 523.25f, 659.25f, 783.99f, 1046.5f };
            float step = 0.11f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float sum = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    float local = t - n * step;
                    if (local < 0f) continue;
                    float env = Mathf.Clamp01(local / 0.008f) * Mathf.Exp(-local * 5.2f);
                    sum += (Mathf.Sin(2f * Mathf.PI * freqs[n] * local) * 0.7f +
                            Mathf.Sin(4f * Mathf.PI * freqs[n] * local) * 0.18f) * env;
                }
                data[i] = Mathf.Clamp(sum * 0.42f, -0.95f, 0.95f);
            }
            ApplyEdgeFade(data, 220);
            return BuildClip("MilestoneSting", data);
        }

        private static AudioClip CreateUiClick(float seconds)
        {
            int count = Mathf.RoundToInt(seconds * SampleRate);
            float[] data = new float[count];
            float last = 0f;
            System.Random rng = new System.Random(99);
            for (int i = 0; i < count; i++)
            {
                float u = (float)i / count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                last = last * 0.55f + white * 0.45f;
                float ping = Mathf.Sin(2f * Mathf.PI * 1100f * ((float)i / SampleRate)) * 0.35f;
                data[i] = (last * 0.55f + ping) * Mathf.Exp(-u * 11f);
            }
            ApplyEdgeFade(data, 120);
            return BuildClip("UiClick", data);
        }

        private static void ApplyEdgeFade(float[] data, int fadeSamples)
        {
            int n = Mathf.Min(fadeSamples, data.Length / 4);
            for (int i = 0; i < n; i++)
            {
                float w = (float)i / n;
                data[i] *= w;
                data[data.Length - 1 - i] *= w;
            }
        }

        private static void ApplyLoopCrossfade(float[] data, int fadeSamples)
        {
            int n = Mathf.Min(fadeSamples, data.Length / 8);
            for (int i = 0; i < n; i++)
            {
                float w = (float)i / n;
                data[i] = Mathf.Lerp(data[data.Length - n + i], data[i], w);
            }
        }

        private static AudioClip BuildClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
