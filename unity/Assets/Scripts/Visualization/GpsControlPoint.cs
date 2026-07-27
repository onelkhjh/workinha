using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace IwGcs.Visualization
{
    [ExecuteAlways]
    public sealed class GpsControlPoint : MonoBehaviour
    {
        private const string LogOriginId = "LOG_ORIGIN";

        [SerializeField] private string pointId = "A";
        [SerializeField, Min(0.001f)] private float handleSize = 0.005f;
        [SerializeField] private double latitudeDeg;
        [SerializeField] private double longitudeDeg;
        [SerializeField] private bool coordinatesConfigured;

        public string PointId => pointId;
        public double LatitudeDeg => latitudeDeg;
        public double LongitudeDeg => longitudeDeg;

        public void Configure(string id, float size)
        {
            pointId = id;
            handleSize = Mathf.Max(0.001f, size);
            name = $"GPS_{id}";
        }

        public void SetCoordinates(double latitude, double longitude)
        {
            latitudeDeg = latitude;
            longitudeDeg = longitude;
            coordinatesConfigured = true;
        }

        private void Update()
        {
            if (pointId == LogOriginId || !transform.hasChanged)
                return;

            transform.hasChanged = false;
            UpdateLogOriginFromControlPoints(transform.parent);
        }

        private void OnValidate()
        {
            if (pointId != LogOriginId)
                UpdateLogOriginFromControlPoints(transform.parent);
        }

        public static bool UpdateLogOriginFromControlPoints(Transform root)
        {
            if (!TryCalculateLogOriginPosition(root, out var logOrigin, out var calibratedPosition))
                return false;

            if ((logOrigin.transform.localPosition - calibratedPosition).sqrMagnitude < 1e-12f)
                return false;

            logOrigin.transform.localPosition = calibratedPosition;
            logOrigin.transform.hasChanged = false;
            return true;
        }

        public static bool TryCalculateLogOriginPosition(
            Transform root,
            out GpsControlPoint logOrigin,
            out Vector3 calibratedPosition)
        {
            logOrigin = null;
            calibratedPosition = default;
            if (root == null)
                return false;

            GpsControlPoint pointA = null;
            GpsControlPoint pointB = null;
            GpsControlPoint pointC = null;
            foreach (var point in root.GetComponentsInChildren<GpsControlPoint>(true))
            {
                switch (point.pointId)
                {
                    case "A": pointA = point; break;
                    case "B": pointB = point; break;
                    case "C": pointC = point; break;
                    case LogOriginId: logOrigin = point; break;
                }
            }

            if (pointA == null || pointB == null || pointC == null || logOrigin == null ||
                !logOrigin.coordinatesConfigured)
                return false;

            var denominator =
                (pointB.latitudeDeg - pointC.latitudeDeg) *
                (pointA.longitudeDeg - pointC.longitudeDeg) +
                (pointC.longitudeDeg - pointB.longitudeDeg) *
                (pointA.latitudeDeg - pointC.latitudeDeg);
            if (System.Math.Abs(denominator) < 1e-15)
                return false;

            var weightA =
                ((pointB.latitudeDeg - pointC.latitudeDeg) *
                 (logOrigin.longitudeDeg - pointC.longitudeDeg) +
                 (pointC.longitudeDeg - pointB.longitudeDeg) *
                 (logOrigin.latitudeDeg - pointC.latitudeDeg)) / denominator;
            var weightB =
                ((pointC.latitudeDeg - pointA.latitudeDeg) *
                 (logOrigin.longitudeDeg - pointC.longitudeDeg) +
                 (pointA.longitudeDeg - pointC.longitudeDeg) *
                 (logOrigin.latitudeDeg - pointC.latitudeDeg)) / denominator;
            var weightC = 1.0 - weightA - weightB;
            calibratedPosition =
                pointA.transform.localPosition * (float)weightA +
                pointB.transform.localPosition * (float)weightB +
                pointC.transform.localPosition * (float)weightC;
            return true;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            var color = pointId switch
            {
                "A" => new Color(1f, 0.25f, 0.2f, 1f),
                "B" => new Color(0.2f, 0.85f, 0.3f, 1f),
                "C" => new Color(0.2f, 0.55f, 1f, 1f),
                "LOG_ORIGIN" => new Color(1f, 0.2f, 0.85f, 1f),
                _ => Color.yellow
            };

            Gizmos.color = color;
            Gizmos.DrawSphere(transform.position, handleSize);
            Gizmos.DrawWireSphere(transform.position, handleSize * 1.35f);

            var labelStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 8,
                normal = { textColor = color }
            };
            var label = pointId == LogOriginId && !coordinatesConfigured
                ? "GPS LOG ORIGIN\n(waiting for session manifest)"
                : $"GPS {pointId}\n{transform.position.x:0.######}, " +
                  $"{transform.position.y:0.######}, {transform.position.z:0.######}\n" +
                  $"{latitudeDeg:0.00000000}, {longitudeDeg:0.00000000}";
            Handles.Label(
                transform.position + Vector3.up * handleSize * 1.8f,
                label,
                labelStyle);
        }
#endif
    }
}
