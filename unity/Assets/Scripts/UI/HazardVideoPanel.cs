using System;
using System.Collections.Generic;
using System.IO;
using IwGcs.Data;
using IwGcs.Playback;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace IwGcs.UI
{
    public sealed class HazardVideoPanel : MonoBehaviour
    {
        private readonly List<GameObject> boxes = new();
        private PlaybackClock clock; private HazardDetectionStore detections;
        private GameObject root; private RectTransform videoRect; private RawImage videoImage; private Text status;
        private VideoPlayer player; private AspectRatioFitter aspectRatioFitter;
        private bool videoLoaded; private bool wasClockPlaying; private float nextDriftCheckTime;
        private void Awake()
        {
            clock = GetComponent<PlaybackClock>(); detections = GetComponent<HazardDetectionStore>(); BuildUi();
            player = gameObject.AddComponent<VideoPlayer>(); player.playOnAwake = false;
            player.audioOutputMode = VideoAudioOutputMode.None; player.renderMode = VideoRenderMode.APIOnly;
            player.skipOnDrop = true; player.waitForFirstFrame = true; player.isLooping = false;
            player.prepareCompleted += OnVideoPrepared;
            player.errorReceived += OnVideoError;
        }
        private void OnEnable() { if (clock != null) clock.TimeChanged += Refresh; }
        private void OnDisable() { if (clock != null) clock.TimeChanged -= Refresh; }
        private void Update()
        {
            if (!detections.IsReady) { status.text = string.IsNullOrEmpty(detections.ErrorMessage) ? "YOLO ANALYSIS · LOADING" : "YOLO ANALYSIS · UNAVAILABLE"; return; }
            if (!videoLoaded) LoadVideo(detections.Data.video);
            if (!player.isPrepared) return;
            if (player.texture != null && videoImage.texture != player.texture)
                videoImage.texture = player.texture;
            player.playbackSpeed = clock.Speed;

            if (clock.IsPlaying != wasClockPlaying)
            {
                SynchronizeVideo();
                if (clock.IsPlaying) player.Play(); else player.Pause();
                wasClockPlaying = clock.IsPlaying;
                nextDriftCheckTime = Time.unscaledTime + 1f;
            }
            else if (clock.IsPlaying)
            {
                if (!player.isPlaying && VideoTimeSeconds < player.length) player.Play();
                if (Time.unscaledTime >= nextDriftCheckTime)
                {
                    nextDriftCheckTime = Time.unscaledTime + 1f;
                    if (Math.Abs(player.time - VideoTimeSeconds) > .75d) SynchronizeVideo();
                }
            }
            else if (Math.Abs(player.time - VideoTimeSeconds) > .04d)
            {
                SynchronizeVideo();
            }
        }
        private void LoadVideo(HazardVideoInfo info)
        {
            videoLoaded = true;
            var packagedPath = Path.Combine(Application.streamingAssetsPath, "HazardSession", "video.mp4");
            var selectedPath = File.Exists(packagedPath) ? packagedPath : info.path;
            player.url = new Uri(selectedPath).AbsoluteUri;
            status.text = "VIDEO · PREPARING";
            player.Prepare();
        }

        private void OnVideoPrepared(VideoPlayer source)
        {
            videoImage.texture = source.texture;
            if (source.height > 0) aspectRatioFitter.aspectRatio = (float)source.width / source.height;
            status.text = "VIDEO + FIRE/SMOKE YOLO";
            wasClockPlaying = clock.IsPlaying;
            SynchronizeVideo();
            if (clock.IsPlaying) source.Play();
            Refresh(clock.CurrentTimeNs);
        }

        private void OnVideoError(VideoPlayer source, string message)
        {
            status.text = "VIDEO ERROR · CHECK CONSOLE";
            Debug.LogError($"Hazard video failed to open '{source.url}': {message}", this);
        }
        private void Refresh(long timeNs)
        {
            foreach (var item in boxes) item.SetActive(false);
            if (!detections.TryGetSample(timeNs, out var sample)) return;
            var objects = sample.objects ?? Array.Empty<HazardObject>(); for (var index = 0; index < objects.Length; index++) ShowBox(index, objects[index]);
        }
        private double VideoTimeSeconds => Math.Min(clock.CurrentTimeSeconds, Math.Max(0d, player.length - (1d / 30d)));
        private void SynchronizeVideo() => player.time = VideoTimeSeconds;
        private void ShowBox(int index, HazardObject item)
        {
            while (boxes.Count <= index) boxes.Add(CreateBox(boxes.Count));
            var box = boxes[index]; box.SetActive(true); var b = item.bounding_box; var rect = box.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(b.x, 1f - b.y - b.height); rect.anchorMax = new Vector2(b.x + b.width, 1f - b.y); rect.offsetMin = rect.offsetMax = Vector2.zero;
            var color = item.class_name == "fire" ? new Color(1f, .18f, .04f) : new Color(1f, .78f, .08f);
            box.GetComponent<Outline>().effectColor = color; var label = box.GetComponentInChildren<Text>(); label.color = color; label.text = $"{item.class_name.ToUpperInvariant()} {item.confidence:P0}";
        }
        private GameObject CreateBox(int index)
        {
            var box = new GameObject($"BBox {index}", typeof(RectTransform), typeof(Image), typeof(Outline)); box.transform.SetParent(videoRect, false);
            box.GetComponent<Image>().color = new Color(1f, 1f, 1f, .015f); box.GetComponent<Outline>().effectDistance = new Vector2(3f, 3f);
            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)); label.transform.SetParent(box.transform, false);
            var rect = label.GetComponent<RectTransform>(); rect.anchorMin = new Vector2(0f, 1f); rect.anchorMax = new Vector2(1f, 1f); rect.pivot = new Vector2(0f, 0f); rect.sizeDelta = new Vector2(0f, 30f);
            var text = label.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = 18; text.fontStyle = FontStyle.Bold; return box;
        }
        private void BuildUi()
        {
            root = new GameObject("Hazard Video HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 80;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            var panel = new GameObject("Video Panel", typeof(RectTransform), typeof(Image)); panel.transform.SetParent(root.transform, false);
            var panelRect = panel.GetComponent<RectTransform>(); panelRect.anchorMin = panelRect.anchorMax = new Vector2(1f, 0f); panelRect.pivot = new Vector2(1f, 0f); panelRect.anchoredPosition = new Vector2(-24f, 24f); panelRect.sizeDelta = new Vector2(540f, 720f); panel.GetComponent<Image>().color = new Color(.02f, .025f, .035f, .96f);
            var video = new GameObject("Video", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter)); video.transform.SetParent(panel.transform, false);
            videoRect = video.GetComponent<RectTransform>(); videoRect.anchorMin = new Vector2(.03f, .06f); videoRect.anchorMax = new Vector2(.97f, .94f); videoRect.offsetMin = videoRect.offsetMax = Vector2.zero;
            videoImage = video.GetComponent<RawImage>(); aspectRatioFitter = video.GetComponent<AspectRatioFitter>(); aspectRatioFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent; aspectRatioFitter.aspectRatio = 1080f / 1920f;
            var title = new GameObject("Status", typeof(RectTransform), typeof(Text)); title.transform.SetParent(panel.transform, false);
            var titleRect = title.GetComponent<RectTransform>(); titleRect.anchorMin = new Vector2(.03f, .95f); titleRect.anchorMax = new Vector2(.97f, .995f); titleRect.offsetMin = titleRect.offsetMax = Vector2.zero;
            status = title.GetComponent<Text>(); status.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); status.fontSize = 18; status.fontStyle = FontStyle.Bold; status.color = new Color(1f, .55f, .1f);
        }
        private void OnDestroy()
        {
            if (player != null) { player.prepareCompleted -= OnVideoPrepared; player.errorReceived -= OnVideoError; }
            if (root != null) Destroy(root);
        }
    }
}
