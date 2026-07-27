using IwGcs.Visualization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IwGcs.Editor
{
    [InitializeOnLoad]
    public static class GpsControlPointSetup
    {
        private const string DemoScenePath = "Assets/Scenes/ARMapDemo.unity";
        private const string RootName = "GPS_Control_Points";

        static GpsControlPointSetup()
        {
            EditorApplication.delayCall += EnsureControlPointsAfterReload;
        }

        [MenuItem("IW GCS/GPS/Select or Create A-B-C Control Points")]
        public static void SelectOrCreateControlPoints()
        {
            if (!EnsureControlPoints(saveScene: true, out var root))
                return;

            Selection.activeGameObject = root;
            EditorGUIUtility.PingObject(root);
            SceneView.lastActiveSceneView?.FrameSelected();
        }

        public static void RepairDemoSceneForBatch()
        {
            if (SceneManager.GetActiveScene().path != DemoScenePath)
                EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
            if (!EnsureControlPoints(saveScene: true, out _))
                throw new System.InvalidOperationException("Could not update the AR map demo scene.");
        }

        private static void EnsureControlPointsAfterReload()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            EnsureControlPoints(saveScene: true, out _);
        }

        private static bool EnsureControlPoints(bool saveScene, out GameObject root)
        {
            root = null;
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != DemoScenePath)
                return false;

            root = GameObject.Find(RootName);
            var changed = false;
            if (root == null)
            {
                root = new GameObject(RootName);
                Undo.RegisterCreatedObjectUndo(root, "Create GPS control points");
                changed = true;
            }

            changed |= EnsurePoint(root.transform, "A", new Vector3(-0.5f, 0.15f, 0f));
            changed |= EnsurePoint(root.transform, "B", new Vector3(0f, 0.15f, 0f));
            changed |= EnsurePoint(root.transform, "C", new Vector3(0.5f, 0.15f, 0f));
            changed |= EnsureLogOrigin(root.transform);
            changed |= GpsControlPoint.UpdateLogOriginFromControlPoints(root.transform);
            changed |= EnsureGpsLogOriginMapping(root.transform);
            changed |= RemoveLegacyDisplayAnchor();
            changed |= EnsureTrajectoryRenderer();

            if (!changed)
                return true;

            EditorSceneManager.MarkSceneDirty(scene);
            if (saveScene)
                EditorSceneManager.SaveScene(scene);
            Debug.Log("GPS control points A, B and C are ready. Move GPS_A/GPS_B/GPS_C and save the scene.");
            return true;
        }

        private static bool EnsurePoint(Transform root, string id, Vector3 initialPosition)
        {
            var child = root.Find($"GPS_{id}");
            if (child != null)
                return false;

            var pointObject = new GameObject($"GPS_{id}");
            Undo.RegisterCreatedObjectUndo(pointObject, $"Create GPS {id}");
            pointObject.transform.SetParent(root, worldPositionStays: false);
            pointObject.transform.localPosition = initialPosition;
            pointObject.AddComponent<GpsControlPoint>().Configure(id, 0.005f);
            return true;
        }

        private static bool EnsureLogOrigin(Transform root)
        {
            var child = root.Find("GPS_LOG_ORIGIN");
            if (child != null)
                return false;

            var pointObject = new GameObject("GPS_LOG_ORIGIN");
            Undo.RegisterCreatedObjectUndo(pointObject, "Create log GPS origin");
            pointObject.transform.SetParent(root, worldPositionStays: false);
            pointObject.transform.localPosition = new Vector3(0.3499813f, 0.0826972f, 1.2708197f);
            var point = pointObject.AddComponent<GpsControlPoint>();
            point.Configure("LOG_ORIGIN", 0.007f);
            point.SetCoordinates(37.4508582, 126.6515406);
            return true;
        }

        private static bool EnsureGpsLogOriginMapping(Transform root)
        {
            var mapper = Object.FindFirstObjectByType<PlaybackSpatialMapper>();
            var logOrigin = root.Find("GPS_LOG_ORIGIN");
            if (mapper == null || logOrigin == null)
                return false;

            var serializedMapper = new SerializedObject(mapper);
            var transformProperty = serializedMapper.FindProperty("sessionOriginTransform");
            var nameProperty = serializedMapper.FindProperty("sessionOriginTransformName");
            var changed = transformProperty.objectReferenceValue != logOrigin ||
                          nameProperty.stringValue != "GPS_LOG_ORIGIN";
            if (!changed)
                return false;

            transformProperty.objectReferenceValue = logOrigin;
            nameProperty.stringValue = "GPS_LOG_ORIGIN";
            serializedMapper.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static bool RemoveLegacyDisplayAnchor()
        {
            var legacy = GameObject.Find("PlaybackDisplayAnchor") ?? GameObject.Find("LogStartPoint");
            if (legacy == null)
                return false;

            Undo.DestroyObjectImmediate(legacy);
            return true;
        }

        private static bool EnsureTrajectoryRenderer()
        {
            var presenter = Object.FindFirstObjectByType<TrajectoryPresenter>();
            if (presenter == null)
                return false;

            var serializedPresenter = new SerializedObject(presenter);
            var trajectoryProperty = serializedPresenter.FindProperty("trajectory");
            if (trajectoryProperty?.objectReferenceValue != null)
                return false;

            var trajectoryObject = new GameObject("Trajectory");
            Undo.RegisterCreatedObjectUndo(trajectoryObject, "Restore trajectory renderer");
            trajectoryObject.transform.SetParent(presenter.transform, worldPositionStays: false);

            var line = trajectoryObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.SetPosition(0, Vector3.zero);
            line.SetPosition(1, Vector3.forward);
            line.widthMultiplier = 0.008f;
            line.numCornerVertices = 0;
            line.numCapVertices = 0;
            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
                line.sharedMaterial = new Material(shader) { name = "Trajectory Material" };

            trajectoryProperty.objectReferenceValue = line;
            serializedPresenter.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }
    }
}
