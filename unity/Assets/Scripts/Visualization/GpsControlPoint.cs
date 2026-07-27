using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace IwGcs.Visualization
{
    [ExecuteAlways]
    public sealed class GpsControlPoint : MonoBehaviour
    {
        [SerializeField] private string pointId = "A";
        [SerializeField, Min(0.001f)] private float handleSize = 0.005f;
        [SerializeField] private double latitudeDeg;
        [SerializeField] private double longitudeDeg;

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
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            var color = pointId switch
            {
                "A" => new Color(1f, 0.25f, 0.2f, 1f),
                "B" => new Color(0.2f, 0.85f, 0.3f, 1f),
                "C" => new Color(0.2f, 0.55f, 1f, 1f),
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
            Handles.Label(
                transform.position + Vector3.up * handleSize * 1.8f,
                $"GPS {pointId}\n{transform.position.x:0.######}, " +
                $"{transform.position.y:0.######}, {transform.position.z:0.######}\n" +
                $"{latitudeDeg:0.00000000}, {longitudeDeg:0.00000000}",
                labelStyle);
        }
#endif
    }
}
