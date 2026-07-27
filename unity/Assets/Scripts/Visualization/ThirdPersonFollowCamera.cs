using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class ThirdPersonFollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField, Min(0.05f)] private float followDistance = 0.20f;
        [SerializeField, Min(0f)] private float followHeight = 0.12f;
        [SerializeField, Min(0f)] private float lookAhead = 0.08f;
        [SerializeField, Min(0f)] private float focusHeight = 0.015f;
        [SerializeField, Min(0.01f)] private float smoothTime = 0.22f;
        [SerializeField, Min(0.0001f)] private float directionThreshold = 0.002f;
        [SerializeField] private bool followDroneForward = true;
        [SerializeField] private bool invertDroneForward = true;
        [SerializeField, Min(0.01f)] private float directionSmoothSpeed = 8f;

        private Vector3 lastTargetPosition;
        private Vector3 travelDirection = Vector3.forward;
        private Vector3 velocity;
        private bool initialized;

        private void OnEnable()
        {
            initialized = false;
            velocity = Vector3.zero;
        }

        private void LateUpdate()
        {
            if (target == null || !target.gameObject.activeInHierarchy)
                return;

            var targetPosition = target.position;
            if (!initialized)
            {
                lastTargetPosition = targetPosition;
                var droneForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
                if (followDroneForward && droneForward.sqrMagnitude >= directionThreshold * directionThreshold)
                    travelDirection = GetDroneViewDirection(droneForward);
                initialized = true;
                Snap(targetPosition);
                return;
            }

            var movement = targetPosition - lastTargetPosition;
            movement.y = 0f;
            var movementIsValid = movement.sqrMagnitude >= directionThreshold * directionThreshold;
            var desiredDirection = movementIsValid ? movement.normalized : travelDirection;
            if (followDroneForward)
            {
                var droneForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
                if (droneForward.sqrMagnitude >= directionThreshold * directionThreshold)
                    desiredDirection = GetDroneViewDirection(droneForward);
            }
            travelDirection = Vector3.Slerp(
                travelDirection,
                desiredDirection,
                1f - Mathf.Exp(-directionSmoothSpeed * Time.deltaTime));
            lastTargetPosition = targetPosition;

            var desiredPosition = targetPosition - travelDirection * followDistance +
                Vector3.up * followHeight;
            transform.position = Vector3.SmoothDamp(
                transform.position, desiredPosition, ref velocity, smoothTime);
            transform.LookAt(targetPosition + travelDirection * lookAhead + Vector3.up * focusHeight);
        }

        private Vector3 GetDroneViewDirection(Vector3 droneForward) =>
            (invertDroneForward ? -droneForward : droneForward).normalized;

        private void Snap(Vector3 targetPosition)
        {
            transform.position = targetPosition - travelDirection * followDistance +
                Vector3.up * followHeight;
            transform.LookAt(targetPosition + travelDirection * lookAhead + Vector3.up * focusHeight);
        }
    }
}
