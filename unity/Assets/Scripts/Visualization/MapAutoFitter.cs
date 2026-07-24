using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class MapAutoFitter : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float targetHorizontalSize = 1.5f;

        public Bounds FitNow()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(transform.position, Vector3.one);

            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);

            var horizontalSize = Mathf.Max(bounds.size.x, bounds.size.z);
            if (horizontalSize > Mathf.Epsilon)
                transform.localScale *= targetHorizontalSize / horizontalSize;

            bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);
            transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return bounds;
        }
    }
}
