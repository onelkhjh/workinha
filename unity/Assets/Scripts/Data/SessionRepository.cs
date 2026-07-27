using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace IwGcs.Data
{
    public sealed class SessionRepository : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour dataSourceBehaviour;

        private IDataSource dataSource;
        private bool subscribed;

        public DataSourceStatus Status => dataSource?.Status ?? DataSourceStatus.Uninitialized;
        public string ErrorMessage => dataSource?.ErrorMessage;
        public long AvailableStartTimeNs => dataSource?.AvailableStartTimeNs ?? 0L;
        public long AvailableEndTimeNs => dataSource?.AvailableEndTimeNs ?? 0L;

        public event Action AvailabilityChanged;

        public IEnumerator Initialize()
        {
            dataSource ??= ResolveDataSource();
            if (!subscribed)
            {
                dataSource.AvailabilityChanged += OnAvailabilityChanged;
                subscribed = true;
            }
            yield return dataSource.Initialize();
        }

        public bool TryGetTelemetryAtOrBefore(long sessionTimeNs, out TelemetrySample sample)
        {
            sample = default;
            return dataSource != null && dataSource.TryGetTelemetryAtOrBefore(sessionTimeNs, out sample);
        }

        public bool TryGetOriginWgs84(out Wgs84Origin origin)
        {
            origin = default;
            return dataSource != null && dataSource.TryGetOriginWgs84(out origin);
        }

        public void CopyTelemetryRange(long startTimeNs, long endTimeNs, List<TelemetrySample> destination)
        {
            if (dataSource == null)
            {
                destination.Clear();
                return;
            }
            dataSource.CopyTelemetryRange(startTimeNs, endTimeNs, destination);
        }

        private IDataSource ResolveDataSource()
        {
            if (dataSourceBehaviour is IDataSource configured)
                return configured;

            var sessionSource = GetComponent<SessionDataSource>() ?? gameObject.AddComponent<SessionDataSource>();
            dataSourceBehaviour = sessionSource;
            return sessionSource;
        }

        private void OnAvailabilityChanged() => AvailabilityChanged?.Invoke();

        private void OnDestroy()
        {
            if (subscribed && dataSource != null)
                dataSource.AvailabilityChanged -= OnAvailabilityChanged;
        }
    }
}
