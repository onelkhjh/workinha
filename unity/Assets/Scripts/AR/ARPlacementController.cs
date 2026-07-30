using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace IwGcs.AR
{
    public sealed class ARPlacementController : MonoBehaviour
    {
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private ARSession arSession;
        [SerializeField] private ARInputManager inputManager;
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private ARCameraBackground cameraBackground;
        [SerializeField] private TrackedPoseDriver trackedPoseDriver;
        [SerializeField] private Transform content;
        [SerializeField] private Camera arCamera;
        [SerializeField] private float editorDistance = 2f;
        [SerializeField] private bool placeInFrontOfCameraInEditor;
        [SerializeField] private bool allowRuntimePlacement;

        private static readonly List<ARRaycastHit> Hits = new();
        private bool placed;

        private void Awake()
        {
            ConfigureTrackedPoseDriverInputs();
            SetArFeaturesEnabled(ShouldEnableArFeatures());
        }

        private void Start()
        {
#if UNITY_EDITOR
            if (placeInFrontOfCameraInEditor)
                PlaceInFrontOfCamera();
#endif
        }

        private void Update()
        {
            if (!allowRuntimePlacement || placed || content == null || raycastManager == null || Input.touchCount == 0)
                return;
            var touch = Input.GetTouch(0);
            if (touch.phase != UnityEngine.TouchPhase.Began ||
                EventSystem.current?.IsPointerOverGameObject(touch.fingerId) == true)
                return;
            if (!raycastManager.Raycast(touch.position, Hits, TrackableType.PlaneWithinPolygon))
                return;
            content.SetPositionAndRotation(Hits[0].pose.position, Hits[0].pose.rotation);
            placed = true;
        }

        [ContextMenu("Place In Front Of Camera")]
        public void PlaceInFrontOfCamera()
        {
            if (content == null || arCamera == null)
                return;
            var forward = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f)
                forward = Vector3.forward;
            content.position = arCamera.transform.position + forward * editorDistance - Vector3.up * 0.5f;
            content.rotation = Quaternion.identity;
            placed = true;
        }

        private bool ShouldEnableArFeatures()
        {
            if (!allowRuntimePlacement)
                return false;
#if UNITY_ANDROID || UNITY_IOS
            return !Application.isEditor;
#else
            return false;
#endif
        }

        private void SetArFeaturesEnabled(bool enabledState)
        {
            if (arSession != null)
                arSession.enabled = enabledState;
            if (inputManager != null)
                inputManager.enabled = enabledState;
            if (cameraManager != null)
                cameraManager.enabled = enabledState;
            if (cameraBackground != null)
                cameraBackground.enabled = enabledState;
            if (trackedPoseDriver != null)
                trackedPoseDriver.enabled = enabledState;
            if (planeManager != null)
                planeManager.enabled = enabledState;
            if (raycastManager != null)
                raycastManager.enabled = enabledState;
        }

        private void ConfigureTrackedPoseDriverInputs()
        {
            if (trackedPoseDriver == null)
                return;

            trackedPoseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            trackedPoseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            if (trackedPoseDriver.positionInput.action == null)
            {
                trackedPoseDriver.positionInput = new InputActionProperty(new InputAction(
                    "XR Center Eye Position",
                    InputActionType.Value,
                    "<XRHMD>/centerEyePosition"));
            }
            if (trackedPoseDriver.rotationInput.action == null)
            {
                trackedPoseDriver.rotationInput = new InputActionProperty(new InputAction(
                    "XR Center Eye Rotation",
                    InputActionType.Value,
                    "<XRHMD>/centerEyeRotation"));
            }
        }
    }
}
