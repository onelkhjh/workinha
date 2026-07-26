using System.Collections.Generic;
using IwGcs.Data;
using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class MapAlignmentPresenter : MonoBehaviour
    {
        [SerializeField] private SessionRepository repository;
        [SerializeField] private Transform mapRoot;
        [SerializeField] private Camera previewCamera;
        [SerializeField] private PlaybackSpatialMapper spatialMapper;
        [SerializeField] private bool alignMapOnLoad;
        [SerializeField, Min(1f)] private float cameraPadding = 1.3f;
        [SerializeField] private string anchorTransformName =
            "f_fac_building_28_202606_2/1/3_CHUNK_MESH_mesh_geometry";
        [SerializeField, Min(0.01f)] private float displayScale = 0.65f;

        private readonly List<TelemetrySample> samples = new();
        private bool prepared;

        private void Awake()
        {
            repository ??= GetComponent<SessionRepository>();
            spatialMapper ??= GetComponent<PlaybackSpatialMapper>();
            if (repository == null || mapRoot == null || spatialMapper == null)
                Debug.LogError("MapAlignmentPresenter requires a repository, map root and spatial mapper.", this);
        }

        private void Update()
        {
            if (prepared || repository == null || mapRoot == null || spatialMapper == null ||
                repository.Status != DataSourceStatus.Ready)
                return;

            prepared = true;
            repository.CopyTelemetryRange(
                repository.AvailableStartTimeNs,
                repository.AvailableEndTimeNs,
                samples);
            if (!spatialMapper.ConfigureForSession(samples))
                return;

            if (!TryGetPositionBounds(out var bounds, out var projectedOrigin))
                return;

            if (alignMapOnLoad)
                AlignMap(projectedOrigin);
            FitPreviewCamera(bounds);
        }

        private bool TryGetPositionBounds(out Bounds bounds, out Vector2 projectedOrigin)
        {
            bounds = default;
            projectedOrigin = default;
            var found = false;
            foreach (var sample in samples)
            {
                if (!sample.PositionValid)
                    continue;
                if (!found)
                {
                    bounds = new Bounds(spatialMapper.ToDisplay(sample.UnityPosition), Vector3.zero);
                    projectedOrigin = sample.Epsg5186Position;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(spatialMapper.ToDisplay(sample.UnityPosition));
                }
            }
            return found;
        }

        private void AlignMap(Vector2 projectedOrigin)
        {
            mapRoot.localScale = Vector3.one * displayScale;
            var anchor = FindDescendantByExactName(mapRoot, anchorTransformName);
            if (anchor != null && TryGetRendererBounds(anchor, out var anchorBounds))
            {
                var anchorRoofCenter = new Vector3(
                    anchorBounds.center.x,
                    anchorBounds.max.y,
                    anchorBounds.center.z);
                var sessionOriginWorld = transform.TransformPoint(spatialMapper.DisplayOrigin);
                mapRoot.position += sessionOriginWorld - anchorRoofCenter;
                Debug.Log(
                    $"Map display aligned to anchor '{anchorTransformName}' at {displayScale:0.###}x scale. " +
                    "This is a visual alignment and not a surveyed geodetic calibration.",
                    this);
                return;
            }

            Debug.LogWarning(
                $"Map anchor '{anchorTransformName}' was not found; falling back to projected-origin alignment.",
                this);
            var renderers = mapRoot.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                Debug.LogWarning("Map root has no renderers to align.", this);
                return;
            }

            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);

            var appearsAbsolute = Mathf.Abs(bounds.center.x) > 10_000f || Mathf.Abs(bounds.center.z) > 10_000f;
            if (!appearsAbsolute)
            {
                Debug.LogWarning(
                    "FBX appears to use a local origin. Set its EPSG:5186 export offset before claiming geodetic alignment.",
                    this);
                return;
            }

            mapRoot.localPosition = new Vector3(-projectedOrigin.x, mapRoot.localPosition.y, -projectedOrigin.y);
            Debug.Log("EPSG:5186 map aligned to the session origin.", this);
        }

        private static Transform FindDescendantByExactName(Transform root, string targetName)
        {
            foreach (var candidate in root.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name == targetName)
                    return candidate;
            }
            return null;
        }

        private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return false;
            bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);
            return true;
        }

        private void FitPreviewCamera(Bounds trajectoryBounds)
        {
            if (previewCamera == null)
                return;

            var horizontalSize = Mathf.Max(trajectoryBounds.size.x, trajectoryBounds.size.z, 1f);
            var halfFovRadians = previewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
            var distance = Mathf.Max(2f, horizontalSize * cameraPadding / (2f * Mathf.Tan(halfFovRadians)));
            var center = transform.TransformPoint(trajectoryBounds.center);
            previewCamera.transform.position = center + new Vector3(0f, distance * 0.55f, -distance);
            previewCamera.transform.LookAt(center);
        }
    }
}
