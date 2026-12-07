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
        private AudioClip _jumpClip;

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
            _jumpClip = BuildVoiceClip("Sfx_Jump_Hup", 0.16f, 190f, 310f, 270f, false);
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
