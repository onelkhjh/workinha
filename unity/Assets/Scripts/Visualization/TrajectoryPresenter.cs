using System.Collections.Generic;
using IwGcs.Data;
using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class TrajectoryPresenter : MonoBehaviour
    {
        [SerializeField] private SessionRepository repository;
        [SerializeField] private LineRenderer trajectory;
        [SerializeField] private PlaybackSpatialMapper spatialMapper;

        private readonly List<TelemetrySample> samples = new();
        private bool prepared;

        private void Awake()
        {
            repository ??= GetComponent<SessionRepository>();
            spatialMapper ??= GetComponent<PlaybackSpatialMapper>();
            if (repository == null || trajectory == null || spatialMapper == null)
                Debug.LogError("TrajectoryPresenter requires a repository, line and spatial mapper.", this);
        }

        private void Update()
        {
            if (prepared || repository == null || trajectory == null || spatialMapper == null ||
                repository.Status != DataSourceStatus.Ready)
                return;

            prepared = true;
            repository.CopyTelemetryRange(
                repository.AvailableStartTimeNs,
                repository.AvailableEndTimeNs,
                samples);
            if (!spatialMapper.ConfigureForSession(samples))
            {
                trajectory.positionCount = 0;
                return;
            }

            var validCount = 0;
            foreach (var sample in samples)
            {
                if (sample.PositionValid)
                    validCount++;
            }

            trajectory.positionCount = validCount;
            var positionIndex = 0;
            foreach (var sample in samples)
            {
                if (!sample.PositionValid)
                    continue;
                trajectory.SetPosition(positionIndex++, spatialMapper.ToDisplay(sample.UnityPosition));
            }
        }
    }
}
