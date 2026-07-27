using UnityEngine;
using UnityEngine.UI;

namespace IwGcs.UI
{
    public sealed class TrajectoryMiniMapPanel : MonoBehaviour
    {
        [SerializeField] private Transform mapRoot;
        [SerializeField] private Transform followTarget;
        [SerializeField, Min(0.1f)] private float followZoom = 0.8f;
        [SerializeField] private Vector2 panelSize = new(390f, 390f);
        [SerializeField] private Vector2 bottomLeftMargin = new(8f, 8f);
        [Header("UAV marker")]
        [SerializeField, Min(12f)] private float droneMarkerSize = 200f;
        [SerializeField] private Color droneMarkerColor = new(1f, 0.32f, 0.04f, 1f);
        [SerializeField] private Color droneMarkerOutlineColor = new(0.02f, 0.02f, 0.025f, 0.95f);

        private GameObject hudRoot;
        private Camera mapCamera;
        private RenderTexture mapTexture;
        private int mapFrameRefreshes;
        private float mapCameraHeight;
        private float mapCameraFarClip;
        private RectTransform droneHeadingMarker;

        private void Awake()
        {
            if (mapRoot == null || followTarget == null)
            {
                Debug.LogError("TrajectoryMiniMapPanel requires a map root and follow target.", this);
                enabled = false;
                return;
            }
            BuildHud();
        }

        private void Update()
        {
            if (mapFrameRefreshes >= 120)
                return;
            FrameMapCamera();
            mapFrameRefreshes++;
        }

        private void LateUpdate()
        {
            if (mapCamera == null || mapCameraHeight <= 0f)
                return;
            var target = followTarget.position;
            mapCamera.transform.SetPositionAndRotation(
                new Vector3(target.x, mapCameraHeight, target.z), Quaternion.Euler(90f, 0f, 0f));
            mapCamera.orthographicSize = followZoom;
            mapCamera.farClipPlane = mapCameraFarClip;
            if (droneHeadingMarker != null)
                droneHeadingMarker.localRotation = Quaternion.Euler(
                    0f, 0f, -followTarget.eulerAngles.y);
        }

        private void BuildHud()
        {
            hudRoot = new GameObject("2D Map HUD", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = hudRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 85;
            var scaler = hudRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var panel = new GameObject("2D Map", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(hudRoot.transform, false);
            var panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.zero;
            panelRect.pivot = Vector2.zero;
            panelRect.anchoredPosition = bottomLeftMargin;
            panelRect.sizeDelta = panelSize;
            panel.GetComponent<Image>().color = new Color(0.035f, 0.055f, 0.08f, 0.94f);

            var mapObject = new GameObject("Map View", typeof(RectTransform), typeof(RawImage));
            mapObject.transform.SetParent(panel.transform, false);
            var mapRect = mapObject.GetComponent<RectTransform>();
            mapRect.anchorMin = new Vector2(0.5f, 0.5f);
            mapRect.anchorMax = new Vector2(0.5f, 0.5f);
            mapRect.pivot = new Vector2(0.5f, 0.5f);
            mapRect.anchoredPosition = Vector2.zero;
            mapRect.sizeDelta = new Vector2(370f, 370f);

            mapTexture = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32)
            {
                name = "2D Map Texture",
                antiAliasing = 2
            };
            mapTexture.Create();
            mapObject.GetComponent<RawImage>().texture = mapTexture;
            BuildDroneMarker(panel.transform);

            var titleObject = new GameObject("Title", typeof(RectTransform), typeof(Text), typeof(Outline));
            titleObject.transform.SetParent(panel.transform, false);
            var titleRect = titleObject.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0.05f, 0.88f);
            titleRect.anchorMax = new Vector2(0.95f, 0.98f);
            titleRect.offsetMin = titleRect.offsetMax = Vector2.zero;
            var title = titleObject.GetComponent<Text>();
            title.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            title.fontSize = 18;
            title.fontStyle = FontStyle.Bold;
            title.color = new Color(0f, 0.82f, 1f, 1f);
            title.alignment = TextAnchor.MiddleLeft;
            title.text = "2D MAP";
            titleObject.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);

            var cameraObject = new GameObject("2D Map Camera", typeof(Camera));
            mapCamera = cameraObject.GetComponent<Camera>();
            mapCamera.orthographic = true;
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = new Color(0.025f, 0.04f, 0.055f, 1f);
            mapCamera.targetTexture = mapTexture;
            mapCamera.allowHDR = false;
            mapCamera.allowMSAA = true;
            mapCamera.depth = -20f;
        }

        private void BuildDroneMarker(Transform parent)
        {
            var overlayObject = new GameObject("UAV Overlay", typeof(RectTransform), typeof(Canvas));
            overlayObject.transform.SetParent(parent, false);
            var overlayRect = overlayObject.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = overlayRect.offsetMax = Vector2.zero;
            var overlayCanvas = overlayObject.GetComponent<Canvas>();
            overlayCanvas.overrideSorting = true;
            overlayCanvas.sortingOrder = 86;

            var markerObject = new GameObject(
                "UAV Heading Marker",
                typeof(RectTransform));
            markerObject.transform.SetParent(overlayObject.transform, false);
            droneHeadingMarker = markerObject.GetComponent<RectTransform>();
            droneHeadingMarker.anchorMin = droneHeadingMarker.anchorMax = new Vector2(0.5f, 0.5f);
            droneHeadingMarker.pivot = new Vector2(0.5f, 0.5f);
            droneHeadingMarker.anchoredPosition = Vector2.zero;
            droneHeadingMarker.sizeDelta = Vector2.one * droneMarkerSize;

            var armLength = droneMarkerSize * 0.68f;
            var armThickness = Mathf.Max(8f, droneMarkerSize * 0.08f);
            CreateMarkerPart(markerObject.transform, "Arm NE-SW", new Vector2(armLength, armThickness),
                Vector2.zero, 45f, droneMarkerOutlineColor);
            CreateMarkerPart(markerObject.transform, "Arm NW-SE", new Vector2(armLength, armThickness),
                Vector2.zero, -45f, droneMarkerOutlineColor);
            CreateMarkerPart(markerObject.transform, "Arm NE-SW Color",
                new Vector2(armLength, armThickness * 0.48f), Vector2.zero, 45f, droneMarkerColor);
            CreateMarkerPart(markerObject.transform, "Arm NW-SE Color",
                new Vector2(armLength, armThickness * 0.48f), Vector2.zero, -45f, droneMarkerColor);

            var rotorOffset = droneMarkerSize * 0.24f;
            var rotorSize = droneMarkerSize * 0.25f;
            foreach (var position in new[]
                     {
                         new Vector2(-rotorOffset, -rotorOffset),
                         new Vector2(-rotorOffset, rotorOffset),
                         new Vector2(rotorOffset, -rotorOffset),
                         new Vector2(rotorOffset, rotorOffset)
                     })
            {
                CreateMarkerPart(markerObject.transform, "Rotor Outline", Vector2.one * rotorSize,
                    position, 45f, droneMarkerOutlineColor);
                CreateMarkerPart(markerObject.transform, "Rotor", Vector2.one * rotorSize * 0.68f,
                    position, 45f, droneMarkerColor);
            }

            CreateMarkerPart(markerObject.transform, "Body Outline", Vector2.one * droneMarkerSize * 0.31f,
                Vector2.zero, 45f, droneMarkerOutlineColor);
            CreateMarkerPart(markerObject.transform, "Body", Vector2.one * droneMarkerSize * 0.22f,
                Vector2.zero, 45f, droneMarkerColor);

            var noseObject = new GameObject("UAV Nose", typeof(RectTransform), typeof(Text), typeof(Outline));
            noseObject.transform.SetParent(markerObject.transform, false);
            var noseRect = noseObject.GetComponent<RectTransform>();
            noseRect.anchorMin = noseRect.anchorMax = new Vector2(0.5f, 0.5f);
            noseRect.pivot = new Vector2(0.5f, 0.5f);
            noseRect.anchoredPosition = new Vector2(0f, droneMarkerSize * 0.26f);
            noseRect.sizeDelta = new Vector2(droneMarkerSize * 0.36f, droneMarkerSize * 0.36f);
            var nose = noseObject.GetComponent<Text>();
            nose.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            nose.fontSize = Mathf.RoundToInt(droneMarkerSize * 0.25f);
            nose.fontStyle = FontStyle.Bold;
            nose.alignment = TextAnchor.MiddleCenter;
            nose.color = Color.white;
            nose.text = "▲";
            nose.raycastTarget = false;
            noseObject.GetComponent<Outline>().effectColor = Color.black;

            var labelObject = new GameObject("UAV Label", typeof(RectTransform), typeof(Text), typeof(Outline));
            labelObject.transform.SetParent(overlayObject.transform, false);
            var labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = labelRect.anchorMax = new Vector2(0.5f, 0.5f);
            labelRect.pivot = new Vector2(0.5f, 1f);
            labelRect.anchoredPosition = new Vector2(0f, -droneMarkerSize * 0.75f);
            labelRect.sizeDelta = new Vector2(70f, 24f);
            var label = labelObject.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 14;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.text = "UAV";
            labelObject.GetComponent<Outline>().effectColor = Color.black;
        }

        private static void CreateMarkerPart(
            Transform parent,
            string objectName,
            Vector2 size,
            Vector2 position,
            float rotationDegrees,
            Color color)
        {
            var partObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            partObject.transform.SetParent(parent, false);
            var rect = partObject.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0f, 0f, rotationDegrees);
            var image = partObject.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private void FrameMapCamera()
        {
            var renderers = mapRoot.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return;
            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);

            mapCameraHeight = bounds.max.y + Mathf.Max(10f, bounds.size.y);
            mapCameraFarClip = Mathf.Max(50f, bounds.size.y * 3f + 20f);
            mapCamera.nearClipPlane = 0.1f;
        }

        private void OnDestroy()
        {
            if (hudRoot != null)
                Destroy(hudRoot);
            if (mapCamera != null)
                Destroy(mapCamera.gameObject);
            if (mapTexture == null)
                return;
            mapTexture.Release();
            Destroy(mapTexture);
        }
    }
}
