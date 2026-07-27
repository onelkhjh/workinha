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
