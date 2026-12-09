using System;
using System.Collections.Generic;
using UnityEngine;

namespace Athanasia.Audio
{
    public enum TabletopSfxType
    {
        CardHover,
        CardDraw,
        CardFlip,
        CardSlam,
        DiceClatter,
        PawnHop,
        GateUnlock,
        SanggaDeflect,
        TurnChime,
        VictoryFanfare
    }

    /// <summary>
    /// Procedural tabletop SFX synthesizer using AudioClip.Create with mute and master volume controls.
    /// </summary>
    [DisallowMultipleComponent]
    public class TabletopAudioController : MonoBehaviour
    {
        private const int SampleRate = 44100;

        [SerializeField] private AudioSource sfxSource;
        [SerializeField, Range(0f, 1f)] private float masterVolume = 0.85f;
        [SerializeField] private bool isMuted;

        private readonly Dictionary<TabletopSfxType, AudioClip> _clips = new Dictionary<TabletopSfxType, AudioClip>();
        private bool _initialized;

        public float MasterVolume => masterVolume;
        public bool IsMuted => isMuted;

        public event Action<bool> OnMuteChanged;
        public event Action<float> OnVolumeChanged;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            foreach (AudioClip clip in _clips.Values)
            {
                if (clip != null)
                {
                    Destroy(clip);
                }
            }
            _clips.Clear();
            _initialized = false;
        }

        public void SetMuted(bool muted)
        {
            if (isMuted == muted)
            {
                return;
            }

            isMuted = muted;
            if (sfxSource != null)
            {
                sfxSource.mute = isMuted;
            }
            OnMuteChanged?.Invoke(isMuted);
        }

        public void ToggleMute()
        {
            SetMuted(!isMuted);
        }

        public void SetVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            if (Mathf.Approximately(masterVolume, clamped))
            {
                return;
            }

            masterVolume = clamped;
            if (sfxSource != null)
            {
                sfxSource.volume = masterVolume;
            }
            OnVolumeChanged?.Invoke(masterVolume);
        }

        public void PlaySfx(TabletopSfxType sfx, float volumeScale = 1f)
        {
            EnsureInitialized();
            if (isMuted || masterVolume <= 0.001f || sfxSource == null)
            {
                return;
            }

            if (_clips.TryGetValue(sfx, out AudioClip clip) && clip != null)
            {
                sfxSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale) * masterVolume);
            }
        }

        public void PlayCardHover() => PlaySfx(TabletopSfxType.CardHover, 0.55f);
        public void PlayCardDraw() => PlaySfx(TabletopSfxType.CardDraw, 0.85f);
        public void PlayCardFlip() => PlaySfx(TabletopSfxType.CardFlip, 0.9f);
        public void PlayCardSlam() => PlaySfx(TabletopSfxType.CardSlam, 1.0f);
        public void PlayDiceClatter() => PlaySfx(TabletopSfxType.DiceClatter, 0.95f);
        public void PlayPawnHop() => PlaySfx(TabletopSfxType.PawnHop, 0.8f);
        public void PlayGateUnlock() => PlaySfx(TabletopSfxType.GateUnlock, 0.95f);
        public void PlaySanggaDeflect() => PlaySfx(TabletopSfxType.SanggaDeflect, 0.95f);
        public void PlayTurnChime() => PlaySfx(TabletopSfxType.TurnChime, 0.8f);
        public void PlayVictoryFanfare() => PlaySfx(TabletopSfxType.VictoryFanfare, 1.0f);

        private void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            if (sfxSource == null)
            {
                sfxSource = GetComponent<AudioSource>();
                if (sfxSource == null)
                {
                    sfxSource = gameObject.AddComponent<AudioSource>();
                }
            }

            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.mute = isMuted;
            sfxSource.volume = masterVolume;

            _clips[TabletopSfxType.CardHover] = CreateClip("SFX_CardHover", 0.032f, SynthesizeCardHover);
            _clips[TabletopSfxType.CardDraw] = CreateClip("SFX_CardDraw", 0.16f, SynthesizeCardDraw);
            _clips[TabletopSfxType.CardFlip] = CreateClip("SFX_CardFlip", 0.08f, SynthesizeCardFlip);
            _clips[TabletopSfxType.CardSlam] = CreateClip("SFX_CardSlam", 0.19f, SynthesizeCardSlam);
            _clips[TabletopSfxType.DiceClatter] = CreateClip("SFX_DiceClatter", 0.34f, SynthesizeDiceClatter);
            _clips[TabletopSfxType.PawnHop] = CreateClip("SFX_PawnHop", 0.10f, SynthesizePawnHop);
            _clips[TabletopSfxType.GateUnlock] = CreateClip("SFX_GateUnlock", 0.55f, SynthesizeGateUnlock);
            _clips[TabletopSfxType.SanggaDeflect] = CreateClip("SFX_SanggaDeflect", 0.36f, SynthesizeSanggaDeflect);
            _clips[TabletopSfxType.TurnChime] = CreateClip("SFX_TurnChime", 0.42f, SynthesizeTurnChime);
            _clips[TabletopSfxType.VictoryFanfare] = CreateClip("SFX_VictoryFanfare", 1.15f, SynthesizeVictoryFanfare);

            _initialized = true;
        }

        private static AudioClip CreateClip(string clipName, float durationSeconds, Action<float[], System.Random> generator)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(SampleRate * durationSeconds));
            float[] samples = new float[sampleCount];
            var rng = new System.Random(clipName.GetHashCode());
            generator(samples, rng);

            for (int i = 0; i < sampleCount; i++)
            {
                samples[i] = Mathf.Clamp(samples[i], -0.98f, 0.98f);
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static void SynthesizeCardHover(float[] samples, System.Random rng)
        {
            float prevNoise = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 180f) * Mathf.Min(1f, t / 0.002f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hpNoise = noise - prevNoise * 0.7f;
                prevNoise = noise;
                float click = Mathf.Sin(2f * Mathf.PI * 2400f * t) * 0.45f;
                samples[i] = (hpNoise * 0.45f + click) * env * 0.45f;
            }
        }

        private static void SynthesizeCardDraw(float[] samples, System.Random rng)
        {
            float lp = 0f;
            float prevLp = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float u = i / (float)samples.Length;
                float env = Mathf.Sin(Mathf.PI * u) * Mathf.Exp(-u * 1.4f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(0.08f, 0.42f, u);
                lp += (noise - lp) * cutoff;
                float band = lp - prevLp * 0.65f;
                prevLp = lp;
                samples[i] = band * env * 0.9f;
            }
        }

        private static void SynthesizeCardFlip(float[] samples, System.Random rng)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float snap1 = Mathf.Exp(-t * 140f) * Mathf.Sin(2f * Mathf.PI * 1350f * t);
                float t2 = Mathf.Max(0f, t - 0.026f);
                float snap2 = t >= 0.026f
                    ? Mathf.Exp(-t2 * 110f) * (Mathf.Sin(2f * Mathf.PI * 1950f * t2) * 0.6f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f)
                    : 0f;
                samples[i] = (snap1 * 0.5f + snap2 * 0.75f) * 0.65f;
            }
        }

        private static void SynthesizeCardSlam(float[] samples, System.Random rng)
        {
            float lp = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float thudEnv = Mathf.Exp(-t * 28f);
                float freq = Mathf.Lerp(175f, 58f, Mathf.Min(1f, t / 0.07f));
                float thud = Mathf.Sin(2f * Mathf.PI * freq * t) * thudEnv;

                float slapEnv = Mathf.Exp(-t * 95f);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.35f;
                samples[i] = (thud * 0.75f + lp * slapEnv * 0.65f) * 0.85f;
            }
        }

        private static void SynthesizeDiceClatter(float[] samples, System.Random rng)
        {
            float[] hitTimes = { 0.00f, 0.055f, 0.115f, 0.175f, 0.24f };
            float[] hitGains = { 0.85f, 0.72f, 0.58f, 0.42f, 0.28f };
            float[] hitFreqs = { 1120f, 1340f, 980f, 1480f, 1210f };

            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float sum = 0f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);

                for (int h = 0; h < hitTimes.Length; h++)
                {
                    float dt = t - hitTimes[h];
                    if (dt < 0f || dt > 0.06f) continue;

                    float env = Mathf.Exp(-dt * 120f);
                    float wood = Mathf.Sin(2f * Mathf.PI * hitFreqs[h] * dt) * 0.6f +
                                 Mathf.Sin(2f * Mathf.PI * (hitFreqs[h] * 2.17f) * dt) * 0.25f;
                    sum += (wood + noise * 0.25f) * env * hitGains[h];
                }

                samples[i] = sum * 0.65f;
            }
        }

        private static void SynthesizePawnHop(float[] samples, System.Random rng)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 48f) * Mathf.Min(1f, t / 0.003f);
                float freq = Mathf.Lerp(320f, 540f, Mathf.Min(1f, t / 0.065f));
                float body = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * freq * 2.4f * t);
                float tap = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 160f) * 0.25f;
                samples[i] = (body * env * 0.45f) + tap;
            }
        }

        private static void SynthesizeGateUnlock(float[] samples, System.Random rng)
        {
            float[] freqs = { 440f, 554.37f, 659.25f, 880f }; // A major chord
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float sum = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    float onset = n * 0.055f;
                    if (t < onset) continue;
                    float dt = t - onset;
                    float env = Mathf.Exp(-dt * 5.2f) * Mathf.Min(1f, dt / 0.01f);
                    sum += (Mathf.Sin(2f * Mathf.PI * freqs[n] * dt) +
                            0.25f * Mathf.Sin(2f * Mathf.PI * freqs[n] * 2f * dt)) * env;
                }
                samples[i] = sum * 0.28f;
            }
        }

        private static void SynthesizeSanggaDeflect(float[] samples, System.Random rng)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float impactEnv = Mathf.Exp(-t * 42f);
                float shimmerEnv = Mathf.Exp(-t * 8.5f) * Mathf.Min(1f, t / 0.004f);
                float sweep = Mathf.Lerp(920f, 1680f, Mathf.Min(1f, t / 0.14f));
                float metallic = Mathf.Sin(2f * Mathf.PI * sweep * t) * 0.55f +
                                 Mathf.Sin(2f * Mathf.PI * (sweep * 1.49f) * t) * 0.35f;
                float burst = (float)(rng.NextDouble() * 2.0 - 1.0) * impactEnv * 0.35f;
                samples[i] = (metallic * shimmerEnv + burst) * 0.55f;
            }
        }

        private static void SynthesizeTurnChime(float[] samples, System.Random rng)
        {
            float[] freqs = { 587.33f, 880f }; // D5 -> A5
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float sum = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    float onset = n * 0.09f;
                    if (t < onset) continue;
                    float dt = t - onset;
                    float env = Mathf.Exp(-dt * 8.5f) * Mathf.Min(1f, dt / 0.005f);
                    sum += (Mathf.Sin(2f * Mathf.PI * freqs[n] * dt) +
                            0.2f * Mathf.Sin(2f * Mathf.PI * freqs[n] * 3f * dt) * Mathf.Exp(-dt * 18f)) * env;
                }
                samples[i] = sum * 0.38f;
            }
        }

        private static void SynthesizeVictoryFanfare(float[] samples, System.Random rng)
        {
            float[] freqs = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5 E5 G5 C6
            float[] onsets = { 0.00f, 0.12f, 0.24f, 0.38f };
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate;
                float sum = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    float dt = t - onsets[n];
                    if (dt < 0f) continue;
                    float decay = n == freqs.Length - 1 ? 3.2f : 6.5f;
                    float env = Mathf.Exp(-dt * decay) * Mathf.Min(1f, dt / 0.012f);
                    float tone = Mathf.Sin(2f * Mathf.PI * freqs[n] * dt) +
                                 0.35f * Mathf.Sin(2f * Mathf.PI * freqs[n] * 2f * dt) +
                                 0.12f * Mathf.Sin(2f * Mathf.PI * freqs[n] * 3f * dt);
                    sum += tone * env;
                }
                samples[i] = sum * 0.24f;
            }
        }
    }
}
