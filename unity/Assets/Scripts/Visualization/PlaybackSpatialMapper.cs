using System.Collections.Generic;
using IwGcs.Data;
using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class PlaybackSpatialMapper : MonoBehaviour
    {
        [Header("Automatic session fitting")]
        [SerializeField] private bool autoFitSession = true;
        [SerializeField, Min(0.01f)] private float targetHorizontalSize = 1.5f;
        [SerializeField, Min(0.01f)] private float logScaleCorrection = 0.03556843f;
        [SerializeField, Min(0.000001f)] private float minimumDisplayScale = 0.0001f;
        [SerializeField, Min(0.000001f)] private float maximumDisplayScale = 0.1f;

        [Header("Manual fallback")]
        [SerializeField, Min(0.001f)] private float telemetryDisplayScale = 0.025f;
        [SerializeField, Min(0.001f)] private float altitudeDisplayScale = 0.01f;

        [Header("Visual alignment")]
        [SerializeField, Min(0.01f)] private float altitudeExaggeration = 1f;
        [SerializeField] private bool applyAltitudeChanges;
        [SerializeField] private float trajectoryYawDegrees = 200f;
        [SerializeField] private Transform sessionOriginTransform;
        [SerializeField] private string sessionOriginTransformName = "GPS_LOG_ORIGIN";
        [SerializeField] private Vector3 sessionOriginOffset;
        [SerializeField] private SessionRepository repository;

        private float horizontalScale;
        private float verticalScale;
        private bool configured;
        private Vector3 displayOrigin;
        private Vector3 canonicalSessionOrigin;

        public float Scale => configured ? horizontalScale : telemetryDisplayScale;
        public float VerticalScale => configured ? verticalScale : altitudeDisplayScale;
        public bool IsConfigured => configured;
        public Vector3 DisplayOrigin => displayOrigin;

        private void Awake()
        {
            UseManualScale();
            repository ??= GetComponent<SessionRepository>();
            if (!string.IsNullOrWhiteSpace(sessionOriginTransformName))
            {
                var originObject = GameObject.Find(sessionOriginTransformName);
                if (originObject != null)
                    sessionOriginTransform = originObject.transform;
            }

            if (sessionOriginTransform == null)
            {
                Debug.LogWarning(
                    $"Session origin '{sessionOriginTransformName}' was not found; using the configured offset.",
                    this);
            }

            RefreshDisplayOrigin();
        }

        public bool ConfigureForSession(IReadOnlyList<TelemetrySample> samples)
        {
            if (configured)
                return true;

            if (!ApplyManifestGpsOrigin())
                return false;

            if (!TryGetFirstValidPosition(samples, out canonicalSessionOrigin))
                return false;

            // ARPlacementController moves the content in Start, after this component's Awake.
            // Recalculate here so the first telemetry point still lands on the fixed marker.
            RefreshDisplayOrigin();

            if (!autoFitSession)
            {
                UseManualScale();
                configured = true;
                return true;
            }

            if (!TryGetHorizontalRange(samples, out var horizontalRangeMeters))
                return false;

            horizontalScale = CalculateDisplayScale(
                horizontalRangeMeters,
                targetHorizontalSize,
                minimumDisplayScale,
                maximumDisplayScale) * logScaleCorrection;
            verticalScale = horizontalScale * altitudeExaggeration;
            configured = true;
            Debug.Log(
                $"Session display fitted: {horizontalRangeMeters:0.###} m horizontal range, " +
                $"{horizontalScale:0.######} Unity units per metre " +
                $"(log scale correction {logScaleCorrection:0.###}x).",
                this);
            return true;
        }

        private bool ApplyManifestGpsOrigin()
        {
            if (repository == null || !repository.TryGetOriginWgs84(out var origin))
            {
                Debug.LogError("The ready session did not provide a WGS84 origin.", this);
                return false;
            }

            var marker = sessionOriginTransform != null
                ? sessionOriginTransform.GetComponent<GpsControlPoint>()
                : null;
            if (marker == null)
            {
                Debug.LogError("GPS_LOG_ORIGIN must have a GpsControlPoint component.", this);
                return false;
            }

            marker.SetCoordinates(origin.LatitudeDeg, origin.LongitudeDeg);
            if (!GpsControlPoint.TryCalculateLogOriginPosition(
                    marker.transform.parent,
                    out _,
                    out var calibratedPosition))
            {
                Debug.LogError("A/B/C GPS control points cannot calibrate the session origin.", this);
                return false;
            }

            marker.transform.localPosition = calibratedPosition;
            marker.transform.hasChanged = false;
            RefreshDisplayOrigin();
            return true;
        }

        private void RefreshDisplayOrigin()
        {
            // Keep the marker stationary. Convert its current world position into this content
            // object's local space only after scene/AR placement has settled.
            displayOrigin = sessionOriginTransform != null
                ? transform.InverseTransformPoint(sessionOriginTransform.position)
                : sessionOriginOffset;
        }

        private static bool TryGetFirstValidPosition(
            IReadOnlyList<TelemetrySample> samples,
            out Vector3 position)
        {
            position = default;
            if (samples == null)
                return false;

            for (var index = 0; index < samples.Count; index++)
            {
                if (!samples[index].PositionValid)
                    continue;
                position = samples[index].UnityPosition;
                return true;
            }
            return false;
        }

        public static float CalculateDisplayScale(
            float horizontalRangeMeters,
            float targetSize,
            float minimumScale,
            float maximumScale)
        {
            var safeMinimum = Mathf.Max(0.000001f, minimumScale);
            var safeMaximum = Mathf.Max(safeMinimum, maximumScale);
            if (horizontalRangeMeters <= Mathf.Epsilon)
                return safeMaximum;
            return Mathf.Clamp(targetSize / horizontalRangeMeters, safeMinimum, safeMaximum);
        }

        private static bool TryGetHorizontalRange(
            IReadOnlyList<TelemetrySample> samples,
            out float horizontalRangeMeters)
        {
            horizontalRangeMeters = 0f;
            if (samples == null)
                return false;

            var found = false;
            var minimum = Vector2.zero;
            var maximum = Vector2.zero;
            for (var index = 0; index < samples.Count; index++)
            {
                var sample = samples[index];
                if (!sample.PositionValid)
                    continue;
                var horizontal = new Vector2(sample.UnityPosition.x, sample.UnityPosition.z);
                if (!found)
                {
                    minimum = horizontal;
                    maximum = horizontal;
                    found = true;
                    continue;
                }
                minimum = Vector2.Min(minimum, horizontal);
                maximum = Vector2.Max(maximum, horizontal);
            }

            if (!found)
                return false;
            var size = maximum - minimum;
            horizontalRangeMeters = Mathf.Max(size.x, size.y);
            return true;
        }

        private void UseManualScale()
        {
            horizontalScale = telemetryDisplayScale * logScaleCorrection;
            verticalScale = altitudeDisplayScale * logScaleCorrection;
        }

        public Vector3 ToDisplay(Vector3 canonicalUnityPosition)
        {
            var positionFromSessionStart = canonicalUnityPosition - canonicalSessionOrigin;
            var scaled = new Vector3(
                positionFromSessionStart.x * Scale,
                applyAltitudeChanges ? positionFromSessionStart.y * VerticalScale : 0f,
                positionFromSessionStart.z * Scale);
            return displayOrigin + Quaternion.Euler(0f, trajectoryYawDegrees, 0f) * scaled;
        }
    }
}
