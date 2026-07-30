using UnityEngine;

namespace IwGcs.Visualization
{
    public static class MapBuildingTint
    {
        private const string TargetName = "building_28_202606_2/1/3_CHUNK_MESH_mesh_geometry";
        private static readonly Color TargetColor = new(0.60f, 0.60f, 0.60f, 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Apply()
        {
            foreach (var candidate in Object.FindObjectsByType<Transform>(
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                if (candidate.name != TargetName)
                    continue;

                foreach (var renderer in candidate.GetComponentsInChildren<Renderer>(true))
                {
                    var properties = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(properties);
                    properties.SetColor("_BaseColor", TargetColor);
                    properties.SetColor("_Color", TargetColor);
                    renderer.SetPropertyBlock(properties);
                }
            }
        }
    }
}
