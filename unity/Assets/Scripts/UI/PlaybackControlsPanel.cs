using System;
using IwGcs.Playback;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace IwGcs.UI
{
    public sealed class PlaybackControlsPanel : MonoBehaviour
    {
        [SerializeField] private PlaybackClock playbackClock;
        [SerializeField] private string playLabel = "Play";
        [SerializeField] private string pauseLabel = "Pause";
        [SerializeField] private string speedLabel = "Speed";
        [SerializeField] private float[] speedOptions = { 0.5f, 1f, 2f };
        [SerializeField] private Vector2 panelSize = new(760f, 76f);
        [SerializeField] private float bottomMargin = 24f;

        private GameObject hudRoot;
        private Button playPauseButton;
        private Slider timelineSlider;
        private Text playPauseText;
        private Text timeText;

        private void Awake()
        {
            playbackClock ??= GetComponent<PlaybackClock>();
            if (playbackClock == null)
            {
                Debug.LogError("PlaybackControlsPanel requires a PlaybackClock.", this);
                enabled = false;
                return;
            }

            BuildHud();
            playPauseButton.onClick.AddListener(TogglePlayback);
            timelineSlider.onValueChanged.AddListener(SeekNormalized);
        }

        private void OnEnable()
        {
            if (playbackClock == null)
                return;
            playbackClock.TimeChanged += OnTimeChanged;
            playbackClock.DurationChanged += OnDurationChanged;
            playbackClock.PlaybackStateChanged += OnPlaybackStateChanged;
            playbackClock.SpeedChanged += OnSpeedChanged;
            RefreshUi();
        }

        private void OnDisable()
        {
            if (playbackClock == null)
                return;
            playbackClock.TimeChanged -= OnTimeChanged;
            playbackClock.DurationChanged -= OnDurationChanged;
            playbackClock.PlaybackStateChanged -= OnPlaybackStateChanged;
            playbackClock.SpeedChanged -= OnSpeedChanged;
        }

        private void RefreshUi()
        {
            if (timelineSlider == null)
                return;
            var normalized = playbackClock.DurationNs > 0L
                ? (float)((double)playbackClock.CurrentTimeNs / playbackClock.DurationNs)
                : 0f;
            timelineSlider.SetValueWithoutNotify(normalized);
            timelineSlider.interactable = playbackClock.DurationNs > 0L;
            playPauseButton.interactable = playbackClock.DurationNs > 0L;
            playPauseText.text = playbackClock.IsPlaying ? pauseLabel : playLabel;
            timeText.text = $"{FormatTime(playbackClock.CurrentTimeSeconds)} / {FormatTime(playbackClock.DurationSeconds)}";
        }

        private void OnTimeChanged(long _) => RefreshUi();
        private void OnDurationChanged(long _) => RefreshUi();
        private void OnPlaybackStateChanged(bool _) => RefreshUi();
        private void OnSpeedChanged(float _) => RefreshUi();

        private void OnDestroy()
        {
            if (hudRoot != null)
                Destroy(hudRoot);
        }

        private void TogglePlayback()
        {
            if (playbackClock.IsPlaying)
                playbackClock.Pause();
            else
                playbackClock.Play();
        }

        private void SeekNormalized(float normalized)
        {
            if (playbackClock.DurationNs <= 0L)
                return;
            var targetNs = (long)Math.Round((double)Mathf.Clamp01(normalized) * playbackClock.DurationNs);
            playbackClock.Seek(targetNs);
        }

        private void SetSpeed(float speed)
        {
            playbackClock.SetSpeed(speed);
        }

        private void BuildHud()
        {
            EnsureEventSystem();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            hudRoot = new GameObject("Playback HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = hudRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = hudRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var panel = new GameObject("Playback Controls", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            panel.transform.SetParent(hudRoot.transform, false);
            var panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0f);
            panelRect.anchorMax = new Vector2(0.5f, 0f);
            panelRect.pivot = new Vector2(0.5f, 0f);
            panelRect.anchoredPosition = new Vector2(0f, bottomMargin);
            panelRect.sizeDelta = panelSize;
            panel.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.92f);
            var layout = panel.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = true;
            layout.childForceExpandWidth = false;

            playPauseButton = CreateButton(panel.transform, playLabel, font, 82f, out playPauseText);
            timelineSlider = CreateSlider(panel.transform, 330f);
            timeText = CreateText(panel.transform, "00:00.000 / 00:00.000", font, 170f, TextAnchor.MiddleCenter);
            CreateText(panel.transform, speedLabel, font, 54f, TextAnchor.MiddleRight);
            foreach (var speed in speedOptions)
            {
                var option = speed;
                var button = CreateButton(panel.transform, $"{option:0.##}x", font, 54f, out _);
                button.onClick.AddListener(() => SetSpeed(option));
            }
        }

        private static Button CreateButton(Transform parent, string label, Font font, float width, out Text text)
        {
            var gameObject = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            gameObject.transform.SetParent(parent, false);
            gameObject.GetComponent<Image>().color = new Color(0.12f, 0.2f, 0.3f, 1f);
            gameObject.GetComponent<LayoutElement>().preferredWidth = width;
            text = CreateText(gameObject.transform, label, font, -1f, TextAnchor.MiddleCenter);
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return gameObject.GetComponent<Button>();
        }

        private static Slider CreateSlider(Transform parent, float width)
        {
            var root = new GameObject("Timeline", typeof(RectTransform), typeof(Slider), typeof(LayoutElement));
            root.transform.SetParent(parent, false);
            root.GetComponent<LayoutElement>().preferredWidth = width;
            var background = CreateImage(root.transform, "Background", new Color(0.2f, 0.24f, 0.3f, 1f));
            Stretch(background.rectTransform, new Vector2(0f, 0.42f), new Vector2(1f, 0.58f));
            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(root.transform, false);
            Stretch(fillArea.GetComponent<RectTransform>(), new Vector2(0f, 0.42f), new Vector2(1f, 0.58f));
            var fill = CreateImage(fillArea.transform, "Fill", new Color(0f, 0.78f, 1f, 1f));
            Stretch(fill.rectTransform, Vector2.zero, Vector2.one);
            var handle = CreateImage(root.transform, "Handle", new Color(1f, 0.45f, 0.12f, 1f));
            var handleRect = handle.rectTransform;
            handleRect.sizeDelta = new Vector2(14f, 34f);
            var slider = root.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            return slider;
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var gameObject = new GameObject(name, typeof(RectTransform), typeof(Image));
            gameObject.transform.SetParent(parent, false);
            var image = gameObject.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private static Text CreateText(Transform parent, string value, Font font, float width, TextAnchor alignment)
        {
            var gameObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            gameObject.transform.SetParent(parent, false);
            if (width >= 0f)
            {
                var layout = gameObject.AddComponent<LayoutElement>();
                layout.preferredWidth = width;
            }
            var text = gameObject.GetComponent<Text>();
            text.font = font;
            text.fontSize = 20;
            text.color = Color.white;
            text.alignment = alignment;
            text.text = value;
            return text;
        }

        private static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current == null && UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private static string FormatTime(double seconds)
        {
            var safeSeconds = Math.Max(0d, seconds);
            var hours = (int)(safeSeconds / 3600d);
            var minutes = (int)(safeSeconds / 60d) % 60;
            var remainder = safeSeconds % 60d;
            return hours > 0
                ? $"{hours}:{minutes:00}:{remainder:00.000}"
                : $"{minutes:00}:{remainder:00.000}";
        }
    }
}
