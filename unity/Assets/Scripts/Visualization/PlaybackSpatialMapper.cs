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
        [SerializeField, Min(0.000001f)] private float minimumDisplayScale = 0.0001f;
        [SerializeField, Min(0.000001f)] private float maximumDisplayScale = 0.1f;

        [Header("Manual fallback")]
        [SerializeField, Min(0.001f)] private float telemetryDisplayScale = 0.025f;
        [SerializeField, Min(0.001f)] private float altitudeDisplayScale = 0.01f;

        [Header("Visual alignment")]
        [SerializeField, Min(0.01f)] private float altitudeExaggeration = 1f;
        [SerializeField] private float trajectoryYawDegrees = 200f;

        private float horizontalScale;
        private float verticalScale;
        private bool configured;

        public float Scale => configured ? horizontalScale : telemetryDisplayScale;
        public float VerticalScale => configured ? verticalScale : altitudeDisplayScale;
        public bool IsConfigured => configured;

        private void Awake() => UseManualScale();

        public bool ConfigureForSession(IReadOnlyList<TelemetrySample> samples)
        {
            if (configured)
                return true;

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
                maximumDisplayScale);
            verticalScale = horizontalScale * altitudeExaggeration;
            configured = true;
            Debug.Log(
                $"Session display fitted: {horizontalRangeMeters:0.###} m horizontal range, " +
                $"{horizontalScale:0.######} Unity units per metre.",
                this);
            return true;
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
            horizontalScale = telemetryDisplayScale;
            verticalScale = altitudeDisplayScale;
        }

        public Vector3 ToDisplay(Vector3 canonicalUnityPosition)
        {
            var scaled = new Vector3(
                canonicalUnityPosition.x * Scale,
                canonicalUnityPosition.y * VerticalScale,
                canonicalUnityPosition.z * Scale);
            return Quaternion.Euler(0f, trajectoryYawDegrees, 0f) * scaled;
        }
    }
}
