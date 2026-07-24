using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace IwGcs.UI
{
    public sealed class TrajectoryMiniMapGraphic : MaskableGraphic
    {
        [SerializeField] private Color pathColor = new(0f, 0.85f, 1f, 1f);
        [SerializeField] private Color markerColor = new(1f, 0.28f, 0.08f, 1f);
        [SerializeField] private Color axisColor = new(1f, 1f, 1f, 0.14f);
        [SerializeField, Min(0.5f)] private float lineThickness = 2.5f;
        [SerializeField, Min(2f)] private float markerSize = 10f;

        private readonly List<Vector2> points = new();
        private Vector2 marker;
        private bool markerVisible;

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        public void SetPath(IReadOnlyList<Vector2> normalizedPoints)
        {
            points.Clear();
            for (var index = 0; index < normalizedPoints.Count; index++)
                points.Add(normalizedPoints[index]);
            SetVerticesDirty();
        }

        public void SetMarker(Vector2 normalizedPosition, bool visible)
        {
            marker = normalizedPosition;
            markerVisible = visible;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            var rect = rectTransform.rect;
            AddLine(helper, new Vector2(rect.xMin, rect.center.y), new Vector2(rect.xMax, rect.center.y), axisColor, 1f);
            AddLine(helper, new Vector2(rect.center.x, rect.yMin), new Vector2(rect.center.x, rect.yMax), axisColor, 1f);
            for (var index = 1; index < points.Count; index++)
                AddLine(helper, ToLocal(points[index - 1], rect), ToLocal(points[index], rect), pathColor, lineThickness);
            if (markerVisible)
                AddMarker(helper, ToLocal(marker, rect));
        }

        private void AddMarker(VertexHelper helper, Vector2 center)
        {
            var half = markerSize * 0.5f;
            var first = helper.currentVertCount;
            helper.AddVert(center + new Vector2(-half, -half), markerColor, Vector2.zero);
            helper.AddVert(center + new Vector2(-half, half), markerColor, Vector2.zero);
            helper.AddVert(center + new Vector2(half, half), markerColor, Vector2.zero);
            helper.AddVert(center + new Vector2(half, -half), markerColor, Vector2.zero);
            helper.AddTriangle(first, first + 1, first + 2);
            helper.AddTriangle(first, first + 2, first + 3);
        }

        private static void AddLine(
            VertexHelper helper, Vector2 from, Vector2 to, Color color, float thickness)
        {
            var direction = to - from;
            if (direction.sqrMagnitude < 0.0001f)
                return;
            var normal = new Vector2(-direction.y, direction.x).normalized * (thickness * 0.5f);
            var first = helper.currentVertCount;
            helper.AddVert(from - normal, color, Vector2.zero);
            helper.AddVert(from + normal, color, Vector2.zero);
            helper.AddVert(to + normal, color, Vector2.zero);
            helper.AddVert(to - normal, color, Vector2.zero);
            helper.AddTriangle(first, first + 1, first + 2);
            helper.AddTriangle(first, first + 2, first + 3);
        }

        private static Vector2 ToLocal(Vector2 point, Rect rect) => new(
            rect.xMin + Mathf.Clamp01(point.x) * rect.width,
            rect.yMin + Mathf.Clamp01(point.y) * rect.height);
    }
}
