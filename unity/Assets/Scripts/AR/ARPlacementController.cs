using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace IwGcs.AR
{
    public sealed class ARPlacementController : MonoBehaviour
    {
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private Transform content;
        [SerializeField] private Camera arCamera;
        [SerializeField] private float editorDistance = 2f;
        [SerializeField] private bool placeInFrontOfCameraInEditor;
        [SerializeField] private bool allowRuntimePlacement;

        private static readonly List<ARRaycastHit> Hits = new();
        private bool placed;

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
            if (touch.phase != TouchPhase.Began || EventSystem.current?.IsPointerOverGameObject(touch.fingerId) == true)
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
    }
}
