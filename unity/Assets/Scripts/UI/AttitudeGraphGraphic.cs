using System;
using System.Collections.Generic;
using IwGcs.Data;
using UnityEngine;
using UnityEngine.UI;

namespace IwGcs.UI
{
    public sealed class AttitudeGraphGraphic : MaskableGraphic
    {
        [SerializeField] private Color rollColor = new(1f, 0.28f, 0.2f, 1f);
        [SerializeField] private Color pitchColor = new(0.25f, 1f, 0.42f, 1f);
        [SerializeField] private Color yawColor = new(0.1f, 0.8f, 1f, 1f);
        [SerializeField, Min(0.5f)] private float thickness = 2f;

        private readonly List<Vector2> rollPoints = new();
        private readonly List<Vector2> pitchPoints = new();
        private readonly List<Vector2> yawPoints = new();

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        public void SetSamples(IReadOnlyList<TelemetrySample> samples, long startTimeNs, long endTimeNs)
        {
            rollPoints.Clear();
            pitchPoints.Clear();
            yawPoints.Clear();
            var durationNs = Math.Max(1L, endTimeNs - startTimeNs);

            foreach (var sample in samples)
            {
                if (!AttitudeDisplayConverter.TryConvert(sample, out var attitude))
                {
                    AddGap();
                    continue;
                }

                var x = (float)((double)(sample.SessionTimeNs - startTimeNs) / durationNs);
                AddPoint(rollPoints, x, attitude.RollRad);
                AddPoint(pitchPoints, x, attitude.PitchRad);
                AddPoint(yawPoints, x, attitude.YawRad);
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            AddPolyline(vertexHelper, rollPoints, rollColor);
            AddPolyline(vertexHelper, pitchPoints, pitchColor);
            AddPolyline(vertexHelper, yawPoints, yawColor);
        }

        private void AddGap()
        {
            var gap = new Vector2(float.NaN, float.NaN);
            if (rollPoints.Count == 0 || !float.IsNaN(rollPoints[^1].x))
            {
                rollPoints.Add(gap);
                pitchPoints.Add(gap);
                yawPoints.Add(gap);
            }
        }

        private static void AddPoint(List<Vector2> points, float x, double angleRad)
        {
            var y = (float)(angleRad / Math.PI);
            if (points.Count > 0 && !float.IsNaN(points[^1].x) && Mathf.Abs(y - points[^1].y) > 1f)
                points.Add(new Vector2(float.NaN, float.NaN));
            points.Add(new Vector2(Mathf.Clamp01(x), Mathf.Clamp(y, -1f, 1f)));
        }

        private void AddPolyline(VertexHelper vertexHelper, IReadOnlyList<Vector2> points, Color lineColor)
        {
            var rect = rectTransform.rect;
            for (var index = 1; index < points.Count; index++)
            {
                if (float.IsNaN(points[index - 1].x) || float.IsNaN(points[index].x))
                    continue;
                var from = ToLocal(points[index - 1], rect);
                var to = ToLocal(points[index], rect);
                var direction = to - from;
                if (direction.sqrMagnitude < 0.0001f)
                    continue;
                var normal = new Vector2(-direction.y, direction.x).normalized * (thickness * 0.5f);
                var firstVertex = vertexHelper.currentVertCount;
                vertexHelper.AddVert(from - normal, lineColor, Vector2.zero);
                vertexHelper.AddVert(from + normal, lineColor, Vector2.zero);
                vertexHelper.AddVert(to + normal, lineColor, Vector2.zero);
                vertexHelper.AddVert(to - normal, lineColor, Vector2.zero);
                vertexHelper.AddTriangle(firstVertex, firstVertex + 1, firstVertex + 2);
                vertexHelper.AddTriangle(firstVertex, firstVertex + 2, firstVertex + 3);
            }
        }

        private static Vector2 ToLocal(Vector2 point, Rect rect) => new(
            rect.xMin + point.x * rect.width,
            rect.center.y + point.y * rect.height * 0.5f);
    }
}
