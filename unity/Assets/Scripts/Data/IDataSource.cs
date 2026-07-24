using System;
using System.Collections;
using System.Collections.Generic;

namespace IwGcs.Data
{
    public interface IDataSource
    {
        DataSourceStatus Status { get; }
        string ErrorMessage { get; }
        long AvailableStartTimeNs { get; }
        long AvailableEndTimeNs { get; }

        event Action AvailabilityChanged;

        IEnumerator Initialize();
        bool TryGetTelemetryAtOrBefore(long sessionTimeNs, out TelemetrySample sample);
        void CopyTelemetryRange(long startTimeNs, long endTimeNs, List<TelemetrySample> destination);
    }
}
