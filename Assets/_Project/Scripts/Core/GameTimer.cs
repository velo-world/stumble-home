using System;
using UnityEngine;

namespace Velo.StumbleHome.Core
{
    /// <summary>
    /// 라운드 제한시간(기본 10분) 카운트다운.
    /// 귀가 실패 연출(부인이 문을 잠금)은 Expired 이벤트를 받아 UI/씬 쪽에서 처리한다.
    /// </summary>
    public sealed class GameTimer : MonoBehaviour
    {
        public enum TimerState
        {
            Idle,
            Running,
            Paused,
            Expired
        }

        [Header("설정")]
        [Tooltip("라운드 제한시간(분). 기획 기본값은 10분.")]
        [SerializeField, Min(0.1f)] private float durationMinutes = 10f;

        [Tooltip("활성화되면 Play 시작과 동시에 카운트다운을 시작한다.")]
        [SerializeField] private bool autoStart = true;

        [Tooltip("경고음/경고 UI를 울릴 남은 시간(초). 0이면 사용하지 않음.")]
        [SerializeField, Min(0f)] private float warningSeconds = 60f;

        [Header("디버그")]
        [SerializeField] private bool logEvents;

        /// <summary>남은 시간(초)이 바뀔 때마다 호출.</summary>
        public event Action<float> TimeChanged;

        /// <summary>남은 시간이 warningSeconds 이하로 처음 내려갔을 때 한 번 호출.</summary>
        public event Action<float> WarningReached;

        /// <summary>제한시간 종료 시 한 번 호출.</summary>
        public event Action Expired;

        public float Duration => Mathf.Max(1f, durationMinutes * 60f);
        public float Remaining { get; private set; }
        public float Elapsed => Duration - Remaining;
        public float Normalized => Mathf.Clamp01(Remaining / Duration);
        public TimerState State { get; private set; } = TimerState.Idle;
        public bool IsRunning => State == TimerState.Running;
        public bool IsExpired => State == TimerState.Expired;

        private bool _warningFired;

        public string Formatted
        {
            get
            {
                int totalSeconds = Mathf.CeilToInt(Mathf.Max(0f, Remaining));
                return $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
            }
        }

        private void Awake()
        {
            Remaining = Duration;
        }

        private void Start()
        {
            if (autoStart) StartTimer();
        }

        private void Update()
        {
            if (State != TimerState.Running) return;

            Remaining -= Time.deltaTime;

            if (warningSeconds > 0f && !_warningFired && Remaining <= warningSeconds)
            {
                _warningFired = true;
                WarningReached?.Invoke(Remaining);
                if (logEvents) Debug.Log($"[GameTimer] 경고: {Formatted} 남음", this);
            }

            if (Remaining <= 0f)
            {
                Remaining = 0f;
                State = TimerState.Expired;
                TimeChanged?.Invoke(Remaining);
                Expired?.Invoke();
                if (logEvents) Debug.Log("[GameTimer] 제한시간 종료", this);
                return;
            }

            TimeChanged?.Invoke(Remaining);
        }

        public void StartTimer()
        {
            if (State == TimerState.Expired) Remaining = Duration;
            _warningFired = false;
            State = TimerState.Running;
        }

        public void Pause()
        {
            if (State == TimerState.Running) State = TimerState.Paused;
        }

        public void Resume()
        {
            if (State == TimerState.Paused) State = TimerState.Running;
        }

        public void StopTimer()
        {
            State = TimerState.Idle;
        }

        public void SetDuration(float minutes)
        {
            durationMinutes = Mathf.Max(0.1f, minutes);
            Remaining = Duration;
            _warningFired = false;
            TimeChanged?.Invoke(Remaining);
        }

        /// <summary>타이머를 처음 상태로 되돌린다.</summary>
        public void ResetTimer(bool startImmediately = false)
        {
            Remaining = Duration;
            _warningFired = false;
            State = startImmediately ? TimerState.Running : TimerState.Idle;
            TimeChanged?.Invoke(Remaining);
        }

        /// <summary>남은 시간을 더하거나 뺀다(음수 가능).</summary>
        public void AddTime(float seconds)
        {
            Remaining = Mathf.Clamp(Remaining + seconds, 0f, Duration);
            TimeChanged?.Invoke(Remaining);
        }
    }
}
