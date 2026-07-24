using IwGcs.Data;
using IwGcs.Playback;
using System.Collections.Generic;
using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class PlatformPresenter : MonoBehaviour
    {
        [SerializeField] private Transform vehicle;
        [SerializeField] private SessionRepository repository;
        [SerializeField] private PlaybackClock playbackClock;
        [SerializeField] private PlaybackSpatialMapper spatialMapper;
        [SerializeField, Min(0f)] private float heightAboveMapMeters = 0.015f;

        private readonly List<TelemetrySample> samples = new();

        private void Awake()
        {
            repository ??= GetComponent<SessionRepository>();
            playbackClock ??= GetComponent<PlaybackClock>();
            spatialMapper ??= GetComponent<PlaybackSpatialMapper>();
            if (repository == null || playbackClock == null || spatialMapper == null)
                Debug.LogError("PlatformPresenter requires a repository, clock and spatial mapper.", this);
        }

        private void Update()
        {
            if (vehicle == null || repository == null || playbackClock == null || spatialMapper == null ||
                repository.Status != DataSourceStatus.Ready)
                return;
            if (!spatialMapper.IsConfigured)
            {
                repository.CopyTelemetryRange(
                    repository.AvailableStartTimeNs,
                    repository.AvailableEndTimeNs,
                    samples);
                if (!spatialMapper.ConfigureForSession(samples))
                    return;
            }
            if (!repository.TryGetTelemetryAtOrBefore(playbackClock.CurrentTimeNs, out var sample))
            {
                vehicle.gameObject.SetActive(false);
                return;
            }
            if (sample.PositionValid)
            {
                vehicle.gameObject.SetActive(true);
                vehicle.localPosition = spatialMapper.ToDisplay(sample.UnityPosition) +
                    Vector3.up * heightAboveMapMeters;
            }
            else
            {
                vehicle.gameObject.SetActive(false);
            }

            // Canonical body-to-ENU frame verification is pending, so orientation is intentionally not applied.
        }
    }
}
