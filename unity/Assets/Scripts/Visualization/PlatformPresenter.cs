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
        [SerializeField, Min(0f)] private float heightAboveMapMeters = 0.025f;
        [SerializeField] private bool applyUnverifiedYaw = true;
        [SerializeField] private float yawOffsetDegrees;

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

            // Temporary visualization: Sensor Logger's source frame is still unverified, so only yaw is
            // applied. ENU yaw is measured East -> North, while Unity's Y rotation is North -> East.
            if (applyUnverifiedYaw &&
                AttitudeDisplayConverter.TryConvert(sample, out var attitude))
            {
                var unityYawDegrees = 90f - (float)attitude.YawDeg + yawOffsetDegrees;
                vehicle.localRotation = Quaternion.Euler(0f, unityYawDegrees, 0f);
            }
        }
    }
}
