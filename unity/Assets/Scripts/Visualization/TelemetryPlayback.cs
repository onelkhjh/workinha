using System.Collections;
using IwGcs.Data;
using IwGcs.Playback;
using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class TelemetryPlayback : MonoBehaviour
    {
        [SerializeField] private SessionRepository repository;
        [SerializeField] private PlaybackClock playbackClock;

        private IEnumerator Start()
        {
            repository ??= GetComponent<SessionRepository>();
            playbackClock ??= GetComponent<PlaybackClock>();
            if (repository == null || playbackClock == null)
            {
                Debug.LogError("TelemetryPlayback requires a SessionRepository and PlaybackClock.", this);
                yield break;
            }

            yield return repository.Initialize();
            if (repository.Status != DataSourceStatus.Ready)
            {
                Debug.LogError(repository.ErrorMessage ?? "The telemetry repository failed to initialize.", this);
                yield break;
            }

            playbackClock.ConfigureDuration(repository.AvailableEndTimeNs);
        }
    }
}
