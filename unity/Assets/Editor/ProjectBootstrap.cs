using System.IO;
using IwGcs.AR;
using IwGcs.Data;
using IwGcs.Playback;
using IwGcs.UI;
using IwGcs.Visualization;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace IwGcs.Editor
{
    [InitializeOnLoad]
    public static class ProjectBootstrap
    {
        private static double nextSceneRecoveryCheck;
        private static double stopSceneRecoveryChecks;

        static ProjectBootstrap()
        {
            EditorApplication.delayCall += BuildOnFirstOpen;
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            nextSceneRecoveryCheck = EditorApplication.timeSinceStartup + 0.5d;
            stopSceneRecoveryChecks = EditorApplication.timeSinceStartup + 20d;
            EditorApplication.update += ReplaceRecoveredScene;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            var openedPath = scene.path.Replace('\\', '/');
            if (!openedPath.Contains("__Backupscenes"))
                return;
            EditorApplication.delayCall += OpenDemoSceneAfterRecovery;
        }

        private static void OpenDemoSceneAfterRecovery()
        {
            const string demoScenePath = "Assets/Scenes/ARMapDemo.unity";
            if (!EditorApplication.isPlayingOrWillChangePlaymode &&
                AssetDatabase.LoadAssetAtPath<SceneAsset>(demoScenePath) != null)
                EditorSceneManager.OpenScene(demoScenePath, OpenSceneMode.Single);
        }

        private static void ReplaceRecoveredScene()
        {
            if (Application.isBatchMode || EditorApplication.timeSinceStartup >= stopSceneRecoveryChecks)
            {
                EditorApplication.update -= ReplaceRecoveredScene;
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.timeSinceStartup < nextSceneRecoveryCheck)
                return;

            nextSceneRecoveryCheck = EditorApplication.timeSinceStartup + 0.5d;
            var activePath = SceneManager.GetActiveScene().path.Replace('\\', '/');
            if (!activePath.Contains("/Temp/__Backupscenes/") &&
                !activePath.StartsWith("Temp/__Backupscenes/"))
                return;

            const string demoScenePath = "Assets/Scenes/ARMapDemo.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(demoScenePath) != null)
                EditorSceneManager.OpenScene(demoScenePath, OpenSceneMode.Single);
        }

        private static void BuildOnFirstOpen()
        {
            if (Application.isBatchMode)
                return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += BuildOnFirstOpen;
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/ARMapDemo.unity") != null)
            {
                if (SceneManager.GetActiveScene().path != "Assets/Scenes/ARMapDemo.unity")
                    EditorSceneManager.OpenScene("Assets/Scenes/ARMapDemo.unity");
                EnsureTrackedPoseDriverAndSave();
                return;
            }
            BuildArDemoScene();
            EditorSceneManager.OpenScene("Assets/Scenes/ARMapDemo.unity");
        }

        [MenuItem("IW GCS/Build AR Demo Scene")]
        public static void BuildArDemoScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightObject = new GameObject("Directional Light", typeof(Light));
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            lightObject.GetComponent<Light>().type = LightType.Directional;
            lightObject.GetComponent<Light>().intensity = 1.2f;

            var sessionObject = new GameObject("AR Session", typeof(ARSession), typeof(ARInputManager));
            var originObject = new GameObject("XR Origin", typeof(XROrigin), typeof(ARRaycastManager), typeof(ARPlaneManager));
            var cameraOffset = new GameObject("Camera Offset");
            cameraOffset.transform.SetParent(originObject.transform, false);
            var cameraObject = new GameObject(
                "Main Camera", typeof(Camera), typeof(AudioListener), typeof(ARCameraManager), typeof(ARCameraBackground));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(cameraOffset.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.2f, -2.2f);
            cameraObject.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 1000f;
            var trackedPoseDriver = ConfigureTrackedPoseDriver(cameraObject);
            trackedPoseDriver.enabled = false;

            var xrOrigin = originObject.GetComponent<XROrigin>();
            xrOrigin.Camera = camera;
            xrOrigin.CameraFloorOffsetObject = cameraOffset;
            var arSession = sessionObject.GetComponent<ARSession>();
            var inputManager = sessionObject.GetComponent<ARInputManager>();
            var raycastManager = originObject.GetComponent<ARRaycastManager>();
            var planeManager = originObject.GetComponent<ARPlaneManager>();
            var cameraManager = cameraObject.GetComponent<ARCameraManager>();
            var cameraBackground = cameraObject.GetComponent<ARCameraBackground>();
            arSession.enabled = false;
            inputManager.enabled = false;
            raycastManager.enabled = false;
            planeManager.enabled = false;
            cameraManager.enabled = false;
            cameraBackground.enabled = false;

            var content = new GameObject("AR Map Content");
            var mapRoot = new GameObject("Map Root");
            mapRoot.transform.SetParent(content.transform, false);
            var mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Map/3dmappingblenderfinalfinalfinal.fbx");
            if (mapPrefab == null)
                throw new FileNotFoundException("FBX map was not found in Assets/Map.");
            var mapInstance = PrefabUtility.InstantiatePrefab(mapPrefab, mapRoot.transform) as GameObject;
            mapInstance.name = "FBX Map";

            var trajectoryObject = new GameObject("Trajectory", typeof(LineRenderer));
            trajectoryObject.transform.SetParent(content.transform, false);
            var line = trajectoryObject.GetComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.widthMultiplier = 0.008f;
            line.material = new Material(Shader.Find("Sprites/Default"));
            line.startColor = new Color(0f, 0.9f, 1f, 1f);
            line.endColor = new Color(1f, 0.35f, 0.05f, 1f);

            var vehicle = CreatePlaybackAvatar(content.transform);
            CreateScalePoint(content.transform, "ScalePoint_A", new Vector3(-0.5f, 0f, 0f));
            CreateScalePoint(content.transform, "ScalePoint_B", new Vector3(0.5f, 0f, 0f));

            var clock = content.AddComponent<PlaybackClock>();
            var spatialMapper = content.AddComponent<PlaybackSpatialMapper>();
            var playbackControls = content.AddComponent<PlaybackControlsPanel>();
            var attitudePanel = content.AddComponent<AttitudePanel>();
            var flightLogPanel = content.AddComponent<FlightLogPanel>();
            var miniMapPanel = content.AddComponent<TrajectoryMiniMapPanel>();
            var dataSource = content.AddComponent<SessionDataSource>();
            var repository = content.AddComponent<SessionRepository>();
            var playback = content.AddComponent<TelemetryPlayback>();
            var platformPresenter = content.AddComponent<PlatformPresenter>();
            var trajectoryPresenter = content.AddComponent<TrajectoryPresenter>();
            var mapAlignmentPresenter = content.AddComponent<MapAlignmentPresenter>();
            SetObject(playback, "playbackClock", clock);
            SetObject(playbackControls, "playbackClock", clock);
            SetObject(attitudePanel, "repository", repository);
            SetObject(attitudePanel, "playbackClock", clock);
            SetObject(flightLogPanel, "repository", repository);
            SetObject(flightLogPanel, "playbackClock", clock);
            SetObject(miniMapPanel, "mapRoot", mapRoot.transform);
            SetObject(miniMapPanel, "followTarget", vehicle.transform);
            SetObject(playback, "repository", repository);
            SetObject(repository, "dataSourceBehaviour", dataSource);
            SetObject(platformPresenter, "vehicle", vehicle.transform);
            SetObject(platformPresenter, "repository", repository);
            SetObject(platformPresenter, "playbackClock", clock);
            SetObject(platformPresenter, "spatialMapper", spatialMapper);
            SetObject(trajectoryPresenter, "repository", repository);
            SetObject(trajectoryPresenter, "trajectory", line);
            SetObject(trajectoryPresenter, "spatialMapper", spatialMapper);
            SetObject(mapAlignmentPresenter, "repository", repository);
            SetObject(mapAlignmentPresenter, "mapRoot", mapRoot.transform);
            SetObject(mapAlignmentPresenter, "previewCamera", camera);
            SetObject(mapAlignmentPresenter, "spatialMapper", spatialMapper);

            var placement = originObject.AddComponent<ARPlacementController>();
            SetObject(placement, "raycastManager", raycastManager);
            SetObject(placement, "planeManager", planeManager);
            SetObject(placement, "arSession", arSession);
            SetObject(placement, "inputManager", inputManager);
            SetObject(placement, "cameraManager", cameraManager);
            SetObject(placement, "cameraBackground", cameraBackground);
            SetObject(placement, "trackedPoseDriver", trackedPoseDriver);
            SetObject(placement, "content", content.transform);
            SetObject(placement, "arCamera", camera);
            var followCamera = cameraObject.AddComponent<ThirdPersonFollowCamera>();
            SetObject(followCamera, "target", vehicle.transform);

            content.transform.position = new Vector3(0f, 0f, 1.5f);

            EditorSceneManager.SaveScene(scene, "Assets/Scenes/ARMapDemo.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/ARMapDemo.unity", true) };
            AssetDatabase.SaveAssets();
            Debug.Log("IW GCS AR demo scene created: Assets/Scenes/ARMapDemo.unity");
        }

        private static void EnsureTrackedPoseDriverAndSave()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != "Assets/Scenes/ARMapDemo.unity" || EditorApplication.isPlaying)
                return;

            var mainCamera = Camera.main;
            var placement = Object.FindAnyObjectByType<ARPlacementController>();
            if (mainCamera == null || placement == null)
                return;

            var driver = ConfigureTrackedPoseDriver(mainCamera.gameObject);
            driver.enabled = false;
            SetObject(placement, "trackedPoseDriver", driver);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static TrackedPoseDriver ConfigureTrackedPoseDriver(GameObject cameraObject)
        {
            var driver = cameraObject.GetComponent<TrackedPoseDriver>() ??
                         cameraObject.AddComponent<TrackedPoseDriver>();
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            if (driver.positionInput.action == null)
            {
                driver.positionInput = new InputActionProperty(new InputAction(
                    "XR Center Eye Position",
                    InputActionType.Value,
                    "<XRHMD>/centerEyePosition"));
            }
            if (driver.rotationInput.action == null)
            {
                driver.rotationInput = new InputActionProperty(new InputAction(
                    "XR Center Eye Rotation",
                    InputActionType.Value,
                    "<XRHMD>/centerEyeRotation"));
            }
            return driver;
        }

        private static void CreateScalePoint(Transform parent, string name, Vector3 localPosition)
        {
            var point = new GameObject(name);
            point.transform.SetParent(parent, false);
            point.transform.localPosition = localPosition;
        }

        private static GameObject CreatePlaybackAvatar(Transform parent)
        {
            var avatarRoot = new GameObject("Flight Log UAV Avatar");
            avatarRoot.transform.SetParent(parent, false);
            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Drone/Art/model/drone.fbx");
            if (modelPrefab == null)
            {
                Debug.LogWarning("Drone model was not found; using a capsule playback avatar.");
                var fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                fallback.name = "Fallback UAV Mesh";
                fallback.transform.SetParent(avatarRoot.transform, false);
                fallback.transform.localScale = new Vector3(0.035f, 0.0125f, 0.05f);
                fallback.GetComponent<Renderer>().sharedMaterial.color = new Color(1f, 0.2f, 0.1f);
                return avatarRoot;
            }

            var model = PrefabUtility.InstantiatePrefab(modelPrefab, avatarRoot.transform) as GameObject;
            model.name = "Drone Model (Read Only Playback)";
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.transform.localScale = Vector3.one;

            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return avatarRoot;
            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);
            var maximumSize = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (maximumSize > 0.0001f)
                model.transform.localScale = Vector3.one * (0.015f / maximumSize);

            bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);
            model.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            return avatarRoot;
        }

        private static void SetObject(Object target, string propertyName, Object value)
        {
            var serializedObject = new SerializedObject(target);
            serializedObject.FindProperty(propertyName).objectReferenceValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
