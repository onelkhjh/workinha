using System;
using UnityEngine;

namespace IwGcs.Playback
{
    public sealed class PlaybackClock : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float speed = 1f;
        [SerializeField] private bool playOnLoad = true;
        [SerializeField] private bool loop = true;

        public event Action<long> TimeChanged;
        public event Action<long> DurationChanged;
        public event Action<bool> PlaybackStateChanged;
        public event Action<float> SpeedChanged;

        public long CurrentTimeNs { get; private set; }
        public long DurationNs { get; private set; }
        public double CurrentTimeSeconds => CurrentTimeNs / 1_000_000_000.0;
        public double DurationSeconds => DurationNs / 1_000_000_000.0;
        public bool IsPlaying { get; private set; }
        public float Speed => speed;

        private void Awake()
        {
            IsPlaying = playOnLoad;
        }

        private void Update()
        {
            if (!IsPlaying || DurationNs <= 0L)
                return;

            var deltaNs = (long)Math.Round(Time.deltaTime * speed * 1_000_000_000d);
            SetTimeNs(CurrentTimeNs + deltaNs);
        }

        public void ConfigureDuration(long durationNs)
        {
            DurationNs = Math.Max(0L, durationNs);
            DurationChanged?.Invoke(DurationNs);
            Seek(0L);
            IsPlaying = playOnLoad && DurationNs > 0L;
            PlaybackStateChanged?.Invoke(IsPlaying);
        }

        public void Play()
        {
            if (DurationNs > 0L)
            {
                IsPlaying = true;
                PlaybackStateChanged?.Invoke(true);
            }
        }

        public void Pause()
        {
            if (!IsPlaying)
                return;
            IsPlaying = false;
            PlaybackStateChanged?.Invoke(false);
        }

        public void Seek(long timeNs)
        {
            CurrentTimeNs = Math.Max(0L, Math.Min(timeNs, DurationNs));
            TimeChanged?.Invoke(CurrentTimeNs);
        }

        public void SetSpeed(float value)
        {
            speed = Mathf.Max(0.05f, value);
            SpeedChanged?.Invoke(speed);
        }

        private void SetTimeNs(long timeNs)
        {
            if (timeNs < DurationNs)
            {
                CurrentTimeNs = timeNs;
            }
            else if (loop)
            {
                CurrentTimeNs = timeNs % DurationNs;
            }
            else
            {
                CurrentTimeNs = DurationNs;
                IsPlaying = false;
                PlaybackStateChanged?.Invoke(false);
            }

            TimeChanged?.Invoke(CurrentTimeNs);
        }
    }
}
