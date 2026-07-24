using UnityEngine;

namespace IwGcs.Data
{
    public readonly struct TelemetrySample
    {
        public readonly long TimestampNs;
        public readonly long SessionTimeNs;
        public double SessionTimeSeconds => SessionTimeNs / 1_000_000_000.0;
        public readonly bool PositionValid;
        public readonly Vector3 UnityPosition;
        public readonly Vector2 Epsg5186Position;
        public readonly float HorizontalAccuracyM;
        public readonly float VerticalAccuracyM;
        public readonly bool OrientationValid;
        public readonly Quaternion Orientation;
        public readonly string OrientationQuality;
        public readonly bool AccelerationValid;
        public readonly Vector3 AccelerationMps2;
        public readonly bool AngularVelocityValid;
        public readonly Vector3 AngularVelocityRadps;

        public TelemetrySample(
            long timestampNs,
            long sessionTimeNs,
            bool positionValid,
            Vector3 unityPosition,
            Vector2 epsg5186Position,
            float horizontalAccuracyM,
            float verticalAccuracyM,
            bool orientationValid,
            Quaternion orientation,
            string orientationQuality,
            bool accelerationValid,
            Vector3 accelerationMps2,
            bool angularVelocityValid,
            Vector3 angularVelocityRadps)
        {
            TimestampNs = timestampNs;
            SessionTimeNs = sessionTimeNs;
            PositionValid = positionValid;
            UnityPosition = unityPosition;
            Epsg5186Position = epsg5186Position;
            HorizontalAccuracyM = horizontalAccuracyM;
            VerticalAccuracyM = verticalAccuracyM;
            OrientationValid = orientationValid;
            Orientation = orientation;
            OrientationQuality = orientationQuality;
            AccelerationValid = accelerationValid;
            AccelerationMps2 = accelerationMps2;
            AngularVelocityValid = angularVelocityValid;
            AngularVelocityRadps = angularVelocityRadps;
        }
    }
}
