using System;
using System.Collections.Generic;
using System.Globalization;
using IwGcs.Data;
using IwGcs.Playback;
using UnityEngine;
using UnityEngine.UI;

namespace IwGcs.UI
{
    public sealed class AttitudePanel : MonoBehaviour
    {
        [SerializeField] private SessionRepository repository;
        [SerializeField] private PlaybackClock playbackClock;
        [SerializeField] private string titleLabel = "RPY Attitude (deg)";
        [SerializeField] private string unavailableLabel = "R —   P —   Y —";
        [SerializeField] private string unverifiedFrameLabel = "UNVERIFIED SOURCE FRAME";
        [SerializeField] private string legendLabel = "ROLL     PITCH     YAW";
        [SerializeField] private Vector2 panelSize = new(520f, 260f);
        [SerializeField] private Vector2 topRightMargin = new(24f, 24f);

        private readonly List<TelemetrySample> samples = new();
        private GameObject hudRoot;
        private AttitudeGraphGraphic graph;
        private RectTransform cursor;
        private Text valueText;
        private Text qualityText;
        private bool prepared;

        private void Awake()
        {
            repository ??= GetComponent<SessionRepository>();
            playbackClock ??= GetComponent<PlaybackClock>();
            if (repository == null || playbackClock == null)
            {
                Debug.LogError("AttitudePanel requires a SessionRepository and PlaybackClock.", this);
                enabled = false;
                return;
            }
            BuildHud();
        }

        private void OnEnable()
        {
            if (playbackClock != null)
                playbackClock.TimeChanged += OnTimeChanged;
        }

        private void OnDisable()
        {
            if (playbackClock != null)
                playbackClock.TimeChanged -= OnTimeChanged;
        }

        private void Update()
        {
            if (prepared || repository == null || repository.Status != DataSourceStatus.Ready)
                return;
            prepared = true;
            repository.CopyTelemetryRange(repository.AvailableStartTimeNs, repository.AvailableEndTimeNs, samples);
            graph.SetSamples(samples, repository.AvailableStartTimeNs, repository.AvailableEndTimeNs);
            RefreshCurrent();
        }

        private void OnDestroy()
        {
            if (hudRoot != null)
                Destroy(hudRoot);
        }

        private void OnTimeChanged(long _) => RefreshCurrent();

        private void RefreshCurrent()
        {
            if (!prepared)
                return;

            var durationNs = Math.Max(1L, repository.AvailableEndTimeNs - repository.AvailableStartTimeNs);
            var normalized = (float)((double)(playbackClock.CurrentTimeNs - repository.AvailableStartTimeNs) / durationNs);
            cursor.anchorMin = new Vector2(Mathf.Clamp01(normalized), 0f);
            cursor.anchorMax = new Vector2(Mathf.Clamp01(normalized), 1f);
            cursor.gameObject.SetActive(playbackClock.DurationNs > 0L);

            if (!repository.TryGetTelemetryAtOrBefore(playbackClock.CurrentTimeNs, out var sample) ||
                !AttitudeDisplayConverter.TryConvert(sample, out var attitude))
            {
                valueText.text = unavailableLabel;
                qualityText.text = string.Empty;
                return;
            }

            valueText.text = string.Format(
                CultureInfo.InvariantCulture,
                "R {0,7:0.0}°   P {1,7:0.0}°   Y {2,7:0.0}°",
                attitude.RollDeg,
                attitude.PitchDeg,
                attitude.YawDeg);
            qualityText.text = sample.OrientationQuality.Contains("unverified", StringComparison.OrdinalIgnoreCase)
                ? unverifiedFrameLabel
                : sample.OrientationQuality;
        }

        private void BuildHud()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hudRoot = new GameObject("Attitude HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = hudRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            var scaler = hudRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var panel = new GameObject("Attitude Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(hudRoot.transform, false);
            var panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.one;
            panelRect.anchorMax = Vector2.one;
            panelRect.pivot = Vector2.one;
            panelRect.anchoredPosition = new Vector2(-topRightMargin.x, -topRightMargin.y);
            panelRect.sizeDelta = panelSize;
            panel.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.9f);

            CreateText(panel.transform, titleLabel, font, 22, new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.98f), TextAnchor.MiddleLeft);
            valueText = CreateText(panel.transform, unavailableLabel, font, 20, new Vector2(0.04f, 0.72f), new Vector2(0.96f, 0.85f), TextAnchor.MiddleLeft);
            qualityText = CreateText(panel.transform, string.Empty, font, 15, new Vector2(0.04f, 0.63f), new Vector2(0.96f, 0.73f), TextAnchor.MiddleLeft);
            qualityText.color = new Color(1f, 0.65f, 0.15f, 1f);
            CreateText(panel.transform, legendLabel, font, 14, new Vector2(0.04f, 0.54f), new Vector2(0.96f, 0.64f), TextAnchor.MiddleLeft)
                .color = new Color(0.75f, 0.85f, 0.92f, 1f);

            var graphObject = new GameObject("RPY Graph", typeof(RectTransform), typeof(AttitudeGraphGraphic));
            graphObject.transform.SetParent(panel.transform, false);
            var graphRect = graphObject.GetComponent<RectTransform>();
            SetAnchors(graphRect, new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.55f));
            graph = graphObject.GetComponent<AttitudeGraphGraphic>();

            var centerLine = new GameObject("Zero Axis", typeof(RectTransform), typeof(Image));
            centerLine.transform.SetParent(graphObject.transform, false);
            var centerRect = centerLine.GetComponent<RectTransform>();
            centerRect.anchorMin = new Vector2(0f, 0.5f);
            centerRect.anchorMax = new Vector2(1f, 0.5f);
            centerRect.sizeDelta = new Vector2(0f, 1f);
            centerLine.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.18f);

            var cursorObject = new GameObject("Playback Cursor", typeof(RectTransform), typeof(Image));
            cursorObject.transform.SetParent(graphObject.transform, false);
            cursor = cursorObject.GetComponent<RectTransform>();
            cursor.pivot = new Vector2(0.5f, 0.5f);
            cursor.sizeDelta = new Vector2(2f, 0f);
            cursorObject.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.8f);
        }

        private static Text CreateText(
            Transform parent,
            string value,
            Font font,
            int fontSize,
            Vector2 anchorMin,
            Vector2 anchorMax,
            TextAnchor alignment)
        {
            var gameObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            gameObject.transform.SetParent(parent, false);
            SetAnchors(gameObject.GetComponent<RectTransform>(), anchorMin, anchorMax);
            var text = gameObject.GetComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.color = Color.white;
            text.alignment = alignment;
            text.text = value;
            return text;
        }

        private static void SetAnchors(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
