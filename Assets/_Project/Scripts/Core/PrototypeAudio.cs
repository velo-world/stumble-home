using UnityEngine;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 외부 오디오 파일 없이 런타임에 간단한 효과음·기합 소리를 합성해 재생한다.
    /// 추후 실제 성우 보이스·사운드 에셋이 들어오면 AudioClip 교체로 대체한다.
    /// </summary>
    public sealed class PrototypeAudio : MonoBehaviour
    {
        private const int SampleRate = 22050;

        private AudioSource _source;
        private AudioClip _kickClip;
        private AudioClip _fallClip;
        private AudioClip _punchClip;
        private AudioClip _wasaBariClip;
        private AudioClip _jumpClip;
        private AudioClip _taserClip;
        private AudioClip _impactClip;
        private AudioClip _alertClip;
        private AudioClip _checkpointClip;
        private AudioClip _catHissClip;
        private AudioClip _sprintCollapseClip;
        private AudioClip _wrongDoorClip;

        public static PrototypeAudio EnsureOn(GameObject host)
        {
            PrototypeAudio audio = host.GetComponent<PrototypeAudio>();
            if (audio == null) audio = host.AddComponent<PrototypeAudio>();
            return audio;
        }

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();
            _source.spatialBlend = 0f;
            _source.playOnAwake = false;

            _kickClip = BuildVoiceClip("Sfx_Kick_Euya", 0.34f, 210f, 340f, 175f, true);
            _fallClip = BuildVoiceClip("Sfx_Fall_Ah", 0.48f, 260f, 120f, 95f, false);
            _punchClip = BuildVoiceClip("Sfx_Punch_Huk", 0.20f, 180f, 230f, 130f, true);
            _wasaBariClip = BuildVoiceClip("Sfx_WasaBari_Kiai", 0.24f, 400f, 300f, 120f, true);
            _jumpClip = BuildVoiceClip("Sfx_Jump_Hup", 0.16f, 190f, 310f, 270f, false);
            _taserClip = BuildBuzzClip("Sfx_Taser_Zap", 0.55f, 1750f, 0.55f);
            _impactClip = BuildImpactClip("Sfx_Impact_Thud", 0.45f);
            _alertClip = BuildVoiceClip("Sfx_Police_Halt", 0.42f, 320f, 268f, 190f, true);
            _checkpointClip = BuildChimeClip("Sfx_Checkpoint", 0.5f);
            _catHissClip = BuildVoiceClip("Sfx_Cat_Hiss", 0.32f, 820f, 1280f, 540f, true);
            _sprintCollapseClip = BuildGaspClip("Sfx_SprintGasp", 0.62f);
            _wrongDoorClip = BuildBuzzClip("Sfx_WrongDoor", 0.5f, 300f, 0.35f);
        }

        /// <summary>거리감을 주고 싶은 소리(경찰 등)에 공간 음향을 건다.</summary>
        public void SetSpatialBlend(float blend)
        {
            if (_source == null) return;
            _source.spatialBlend = Mathf.Clamp01(blend);
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = 3f;
            _source.maxDistance = 26f;
        }

        public void PlayJump()
        {
            if (_source != null && _jumpClip != null) _source.PlayOneShot(_jumpClip, 0.55f);
        }

        public void PlayKick()
        {
            if (_source != null && _kickClip != null) _source.PlayOneShot(_kickClip, 0.7f);
        }

        public void PlayFall()
        {
            if (_source != null && _fallClip != null) _source.PlayOneShot(_fallClip, 0.75f);
        }

        public void PlayPunch()
        {
            if (_source != null && _punchClip != null) _source.PlayOneShot(_punchClip, 0.6f);
        }

        /// <summary>와사바리 기합 — 목을 감아 잡을 때 짧게 지르는 "흣!" 소리.</summary>
        public void PlayWasaBari()
        {
            if (_source != null && _wasaBariClip != null) _source.PlayOneShot(_wasaBariClip, 0.85f);
        }

        public void PlayTaser()
        {
            if (_source != null && _taserClip != null) _source.PlayOneShot(_taserClip, 0.85f);
        }

        public void PlayImpact()
        {
            if (_source != null && _impactClip != null) _source.PlayOneShot(_impactClip, 0.95f);
        }

        public void PlayAlert()
        {
            if (_source != null && _alertClip != null) _source.PlayOneShot(_alertClip, 0.9f);
        }

        public void PlayCheckpoint()
        {
            if (_source != null && _checkpointClip != null) _source.PlayOneShot(_checkpointClip, 0.6f);
        }

        public void PlayCatHiss()
        {
            if (_source != null && _catHissClip != null) _source.PlayOneShot(_catHissClip, 0.85f);
        }

        /// <summary>남의 집 도어락에 손댔을 때 나는 낮은 경고음.</summary>
        public void PlayWrongDoor()
        {
            if (_source != null && _wrongDoorClip != null) _source.PlayOneShot(_wrongDoorClip, 0.8f);
        }

        /// <summary>질주 끝에 다리가 풀리며 "허억" 하고 숨이 끊기는 소리 + 바닥에 털썩.</summary>
        public void PlaySprintCollapse()
        {
            if (_source != null && _sprintCollapseClip != null) _source.PlayOneShot(_sprintCollapseClip, 0.9f);
        }

        private static AudioClip BuildGaspClip(string name, float duration)
        {
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phase = 0f;
            float phase2 = 0f;
            float thudPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                // 숨이 급히 빠져나가듯 음도 같이 아래로 꺾인다.
                float freq = Mathf.Lerp(310f, 118f, Mathf.Pow(t, 0.7f));
                phase += 2f * Mathf.PI * freq / SampleRate;
                phase2 += 2f * Mathf.PI * (freq * 1.5f) / SampleRate;

                float breath = Mathf.PerlinNoise(i * 0.6f, 2.1f) * 2f - 1f;
                float voice = Mathf.Sin(phase) * 0.30f + Mathf.Sin(phase2) * 0.14f;
                float env = Mathf.Clamp01(t / 0.06f) * Mathf.Pow(1f - t, 0.8f);

                // 뒤늦게 몸이 바닥에 닿는 둔탁한 소리.
                float thudT = Mathf.Clamp01((t - 0.55f) / 0.45f);
                thudPhase += 2f * Mathf.PI * Mathf.Lerp(120f, 46f, thudT) / SampleRate;
                float thud = thudT > 0f ? Mathf.Sin(thudPhase) * Mathf.Exp(-thudT * 4.5f) * 0.5f : 0f;

                samples[i] = Mathf.Clamp((voice + breath * 0.35f) * env + thud, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip BuildBuzzClip(string name, float duration, float carrierHz, float noiseAmount)
        {
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float freq = Mathf.Lerp(carrierHz, carrierHz * 0.34f, Mathf.Clamp01(t * 1.7f));
                phase += 2f * Mathf.PI * freq / SampleRate;

                float buzz = Mathf.Sign(Mathf.Sin(phase)) * 0.30f + Mathf.Sin(phase * 2.7f) * 0.16f;
                float crackle = (Mathf.PerlinNoise(i * 0.9f, 1.7f) * 2f - 1f) * noiseAmount;
                float env = Mathf.Clamp01(t / 0.02f) * Mathf.Pow(1f - t, 1.5f);

                samples[i] = Mathf.Clamp((buzz + crackle) * env * 0.9f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip BuildImpactClip(string name, float duration)
        {
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float freq = Mathf.Lerp(150f, 44f, Mathf.Clamp01(t * 1.2f));
                phase += 2f * Mathf.PI * freq / SampleRate;

                float thud = Mathf.Sin(phase) * 0.72f;
                float crunch = (Mathf.PerlinNoise(i * 0.35f, 4.3f) * 2f - 1f) * 0.32f;
                float env = Mathf.Exp(-t * 6.5f);

                samples[i] = Mathf.Clamp((thud + crunch) * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip BuildChimeClip(string name, float duration)
        {
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phaseA = 0f;
            float phaseB = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                phaseA += 2f * Mathf.PI * 880f / SampleRate;
                phaseB += 2f * Mathf.PI * 1320f / SampleRate;

                float tone = Mathf.Sin(phaseA) * 0.5f + Mathf.Sin(phaseB) * 0.28f;
                float env = Mathf.Exp(-t * 5f) * Mathf.Clamp01(t / 0.01f);

                samples[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip BuildVoiceClip(string name, float duration, float startHz, float midHz, float endHz, bool includeWhoosh)
        {
            int count = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[count];
            float phase = 0f;
            float phase2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float freq = t < 0.35f
                    ? Mathf.Lerp(startHz, midHz, t / 0.35f)
                    : Mathf.Lerp(midHz, endHz, (t - 0.35f) / 0.65f);

                phase += 2f * Mathf.PI * freq / SampleRate;
                phase2 += 2f * Mathf.PI * (freq * 2.02f) / SampleRate;

                // 성대 느낌의 배음 + 약간의 바람 소리
                float voice = Mathf.Sin(phase) * 0.55f + Mathf.Sin(phase2) * 0.25f + Mathf.Sin(phase * 3f) * 0.12f;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.08f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.3f);
                float noise = includeWhoosh ? ((Mathf.PerlinNoise(i * 0.05f, 0.5f) * 2f - 1f) * 0.16f * (1f - t)) : 0f;

                samples[i] = Mathf.Clamp((voice * env + noise) * 0.65f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
