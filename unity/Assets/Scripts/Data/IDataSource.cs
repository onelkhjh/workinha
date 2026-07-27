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
        bool TryGetOriginWgs84(out Wgs84Origin origin);
        bool TryGetTelemetryAtOrBefore(long sessionTimeNs, out TelemetrySample sample);
        void CopyTelemetryRange(long startTimeNs, long endTimeNs, List<TelemetrySample> destination);
    }

    public readonly struct Wgs84Origin
    {
        public Wgs84Origin(double latitudeDeg, double longitudeDeg, double altitudeM, string altitudeReference)
        {
            LatitudeDeg = latitudeDeg;
            LongitudeDeg = longitudeDeg;
            AltitudeM = altitudeM;
            AltitudeReference = altitudeReference;
        }

        public double LatitudeDeg { get; }
        public double LongitudeDeg { get; }
        public double AltitudeM { get; }
        public string AltitudeReference { get; }
    }
}
