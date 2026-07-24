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

        private GameObject hudRoot;
        private Camera mapCamera;
        private RenderTexture mapTexture;
        private int mapFrameRefreshes;
        private float mapCameraHeight;
        private float mapCameraFarClip;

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
