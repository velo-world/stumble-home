using System;
using UnityEngine;

namespace Velo.StumbleHome.Player
{
    /// <summary>
    /// 취기(BAC 0~100) 시스템. 기획 v0.2 4.3.
    /// 흔들림 진폭 = 기본값 × (BAC/100)^1.4, BAC 100에서도 이동은 가능하다(조작 불능 구간 없음).
    /// </summary>
    public sealed class DrunkMeter : MonoBehaviour
    {
        public enum Stage
        {
            Sober = 0,     // 0~29  멀쩡
            Tipsy = 1,     // 30~59 기분 좋음
            Drunk = 2,     // 60~79 제대로 취함
            Blackout = 3   // 80~100 블랙아웃 직전
        }

        [Header("시작 상태")]
        [Tooltip("라운드 시작 취기. 기획: 순한맛 50 / 보통 30 / 사망 70.")]
        [SerializeField, Range(0f, 100f)] private float startBac = 30f;

        [Header("변화량")]
        [Tooltip("시간 경과에 따른 감소량(/분). 기획 기본 -8.")]
        [SerializeField, Min(0f)] private float decayPerMinute = 8f;

        [Tooltip("술 한 잔(+). 기획 15~25.")]
        [SerializeField, Min(0f)] private float drinkAmount = 20f;

        [Tooltip("토하기(-).")]
        [SerializeField, Min(0f)] private float throwUpAmount = 25f;

        [Tooltip("물 마시기(-). 팀원이 물 먹여주기.")]
        [SerializeField, Min(0f)] private float waterAmount = 10f;

        [Header("숙취해소제")]
        [Tooltip("취기 0 유지 시간(초).")]
        [SerializeField, Min(0f)] private float soberBuffDuration = 10f;

        [Tooltip("버프 중 이동 속도 배율(직선 전력 질주).")]
        [SerializeField, Min(1f)] private float soberBuffSpeedMultiplier = 1.35f;

        [Header("무방비")]
        [Tooltip("토한 뒤 조작 불가 시간(초).")]
        [SerializeField, Min(0f)] private float vulnerableDuration = 2f;

        public event Action<float> BacChanged;
        public event Action<Stage> StageChanged;
        public event Action<bool> SoberBuffChanged;

        /// <summary>BAC 0~100.</summary>
        public float Bac { get; private set; }

        /// <summary>남은 숙취해소제 버프 시간(초).</summary>
        public float SoberBuffRemaining { get; private set; }

        /// <summary>남은 무방비 시간(초).</summary>
        public float VulnerableRemaining { get; private set; }

        public bool IsSoberBuffActive => SoberBuffRemaining > 0f;
        public bool IsVulnerable => VulnerableRemaining > 0f;
        public Stage CurrentStage => ToStage(Bac);

        /// <summary>0~1로 정규화된 흔들림 세기. 진폭 = (BAC/100)^1.4.</summary>
        public float NormalizedStagger => Mathf.Pow(Mathf.Clamp01(Bac / 100f), 1.4f);

        /// <summary>컨트롤러가 쓰는 흔들림 배율. 숙취해소제 중에는 0(직선 질주).</summary>
        public float SwayScale => IsSoberBuffActive ? 0f : NormalizedStagger;

        /// <summary>이동 속도 배율. 버프 중엔 빨라지고, 무방비 상태에선 느려진다.</summary>
        public float MoveSpeedMultiplier
        {
            get
            {
                if (IsSoberBuffActive) return soberBuffSpeedMultiplier;
                if (IsVulnerable) return 0.35f;
                return 1f;
            }
        }

        /// <summary>입력 반응 지연(초). BAC 80 이상에서 최대 0.12초.</summary>
        public float InputDelaySeconds => Mathf.Lerp(0f, 0.12f, Mathf.InverseLerp(80f, 100f, Bac));

        private Stage _lastStage;
        private bool _wasBuffActive;

        private void Awake()
        {
            Bac = Mathf.Clamp(startBac, 0f, 100f);
            _lastStage = CurrentStage;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (IsVulnerable) VulnerableRemaining = Mathf.Max(0f, VulnerableRemaining - dt);

            if (IsSoberBuffActive)
            {
                SoberBuffRemaining = Mathf.Max(0f, SoberBuffRemaining - dt);
                SetBac(0f);
            }
            else if (decayPerMinute > 0f && Bac > 0f)
            {
                SetBac(Bac - decayPerMinute * dt / 60f);
            }

            bool buffActive = IsSoberBuffActive;
            if (buffActive != _wasBuffActive)
            {
                _wasBuffActive = buffActive;
                SoberBuffChanged?.Invoke(buffActive);
            }

            Stage stage = CurrentStage;
            if (stage != _lastStage)
            {
                _lastStage = stage;
                StageChanged?.Invoke(stage);
            }
        }

        /// <summary>술 한 잔.</summary>
        public void Drink(float amount = -1f)
        {
            AddBac(amount > 0f ? amount : drinkAmount);
        }

        public void AddBac(float amount)
        {
            if (IsSoberBuffActive) return;
            SetBac(Bac + amount);
        }

        /// <summary>토하기. 취기 -25, 무방비 2초.</summary>
        public void ThrowUp()
        {
            SetBac(Bac - throwUpAmount);
            VulnerableRemaining = Mathf.Max(VulnerableRemaining, vulnerableDuration);
        }

        /// <summary>물 마시기. 취기 -10.</summary>
        public void DrinkWater()
        {
            SetBac(Bac - waterAmount);
        }

        /// <summary>숙취해소제. 10초간 취기 0 + 직선 질주.</summary>
        public void ConsumeSoberPill()
        {
            SoberBuffRemaining = soberBuffDuration;
            SetBac(0f);
        }

        public void SetBac(float value)
        {
            float next = Mathf.Clamp(value, 0f, 100f);
            if (Mathf.Approximately(next, Bac)) return;
            Bac = next;
            BacChanged?.Invoke(Bac);
        }

        public static Stage ToStage(float bac)
        {
            if (bac < 30f) return Stage.Sober;
            if (bac < 60f) return Stage.Tipsy;
            if (bac < 80f) return Stage.Drunk;
            return Stage.Blackout;
        }
    }
}
