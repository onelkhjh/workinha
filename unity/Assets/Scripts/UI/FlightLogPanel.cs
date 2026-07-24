using System;
using System.Globalization;
using IwGcs.Data;
using IwGcs.Playback;
using UnityEngine;
using UnityEngine.UI;

namespace IwGcs.UI
{
    public sealed class FlightLogPanel : MonoBehaviour
    {
        [SerializeField] private SessionRepository repository;
        [SerializeField] private PlaybackClock playbackClock;
        [SerializeField] private Vector2 panelSize = new(500f, 350f);
        [SerializeField] private Vector2 topLeftMargin = new(24f, 24f);
        [SerializeField, Min(0.05f)] private float speedSampleWindowSeconds = 0.5f;

        private GameObject hudRoot;
        private Text bodyText;
        private Text statusText;

        private void Awake()
        {
            repository ??= GetComponent<SessionRepository>();
            playbackClock ??= GetComponent<PlaybackClock>();
            if (repository == null || playbackClock == null)
            {
                Debug.LogError("FlightLogPanel requires a SessionRepository and PlaybackClock.", this);
                enabled = false;
                return;
            }
            BuildHud();
        }

        private void OnEnable()
        {
            if (playbackClock != null)
                playbackClock.TimeChanged += Refresh;
        }

        private void OnDisable()
        {
            if (playbackClock != null)
                playbackClock.TimeChanged -= Refresh;
        }

        private void Update()
        {
            if (repository == null || bodyText == null)
                return;
            if (repository.Status != DataSourceStatus.Ready)
            {
                statusText.text = repository.Status == DataSourceStatus.Failed
                    ? $"LOG ERROR · {repository.ErrorMessage}"
                    : $"LOG · {repository.Status.ToString().ToUpperInvariant()}";
                return;
            }
            if (string.IsNullOrEmpty(bodyText.text))
                Refresh(playbackClock.CurrentTimeNs);
        }

        private void Refresh(long sessionTimeNs)
        {
            if (repository == null || repository.Status != DataSourceStatus.Ready ||
                !repository.TryGetTelemetryAtOrBefore(sessionTimeNs, out var sample))
            {
                if (bodyText != null)
                    bodyText.text = "Waiting for the first valid log sample…";
                return;
            }

            statusText.text = "FLIGHT LOG · OFFLINE PLAYBACK";
            var position = sample.PositionValid
                ? string.Format(CultureInfo.InvariantCulture,
                    "ENU       E {0,8:0.00}  N {1,8:0.00}  U {2,7:0.00} m\n" +
                    "EPSG:5186 {3,10:0.00}, {4,10:0.00}\n" +
                    "GPS ACC   H {5,6:0.0} m   V {6,6:0.0} m",
                    sample.UnityPosition.x, sample.UnityPosition.z, sample.UnityPosition.y,
                    sample.Epsg5186Position.x, sample.Epsg5186Position.y,
                    sample.HorizontalAccuracyM, sample.VerticalAccuracyM)
                : "POSITION  unavailable\nEPSG:5186 unavailable\nGPS ACC   unavailable";

            var speed = TrySpeed(sample, out var speedMps)
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} m/s", speedMps)
                : "unavailable";
            var attitude = AttitudeDisplayConverter.TryConvert(sample, out var rpy)
                ? string.Format(CultureInfo.InvariantCulture,
                    "R {0,7:0.0}°  P {1,7:0.0}°  Y {2,7:0.0}°",
                    rpy.RollDeg, rpy.PitchDeg, rpy.YawDeg)
                : "R —  P —  Y —";
            var acceleration = sample.AccelerationValid
                ? Vector(sample.AccelerationMps2, "m/s²")
                : "unavailable";
            var angularVelocity = sample.AngularVelocityValid
                ? Vector(sample.AngularVelocityRadps, "rad/s")
                : "unavailable";
            var utc = DateTimeOffset.FromUnixTimeMilliseconds(sample.TimestampNs / 1_000_000)
                .UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff 'UTC'", CultureInfo.InvariantCulture);

            bodyText.text = string.Join("\n", new[]
            {
                $"TIME      {utc}",
                $"T+        {sample.SessionTimeSeconds:0.000} s    SPEED {speed}",
                position,
                $"ATTITUDE  {attitude}",
                $"ACCEL     {acceleration}",
                $"GYRO      {angularVelocity}",
                $"QUALITY   {sample.OrientationQuality}"
            });
        }

        private bool TrySpeed(TelemetrySample current, out float speedMps)
        {
            speedMps = 0f;
            if (!current.PositionValid)
                return false;
            var windowNs = (long)Math.Round(speedSampleWindowSeconds * 1_000_000_000d);
            var previousTime = Math.Max(repository.AvailableStartTimeNs, current.SessionTimeNs - windowNs);
            if (!repository.TryGetTelemetryAtOrBefore(previousTime, out var previous) || !previous.PositionValid)
                return false;
            var deltaSeconds = (current.SessionTimeNs - previous.SessionTimeNs) / 1_000_000_000d;
            if (deltaSeconds <= 0d)
                return false;
            speedMps = (float)(Vector3.Distance(current.UnityPosition, previous.UnityPosition) / deltaSeconds);
            return float.IsFinite(speedMps);
        }

        private static string Vector(Vector3 value, string unit) => string.Format(
            CultureInfo.InvariantCulture,
            "X {0,7:0.00}  Y {1,7:0.00}  Z {2,7:0.00} {3}",
            value.x, value.y, value.z, unit);

        private void BuildHud()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hudRoot = new GameObject("Flight Log HUD", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = hudRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            var scaler = hudRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var panel = new GameObject("Flight Log Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(hudRoot.transform, false);
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(topLeftMargin.x, -topLeftMargin.y);
            rect.sizeDelta = panelSize;
            panel.GetComponent<Image>().color = new Color(0.035f, 0.055f, 0.08f, 0.94f);

            statusText = CreateText(panel.transform, font, 19, FontStyle.Bold,
                new Vector2(0.04f, 0.86f), new Vector2(0.96f, 0.97f));
            statusText.color = new Color(0f, 0.82f, 1f, 1f);
            statusText.text = "FLIGHT LOG · LOADING";
            bodyText = CreateText(panel.transform, font, 17, FontStyle.Normal,
                new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.86f));
            bodyText.text = string.Empty;
        }

        private static Text CreateText(
            Transform parent, Font font, int size, FontStyle style, Vector2 min, Vector2 max)
        {
            var item = new GameObject("Label", typeof(RectTransform), typeof(Text));
            item.transform.SetParent(parent, false);
            var rect = item.GetComponent<RectTransform>();
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var text = item.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = Color.white;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private void OnDestroy()
        {
            if (hudRoot != null)
                Destroy(hudRoot);
        }
    }
}
