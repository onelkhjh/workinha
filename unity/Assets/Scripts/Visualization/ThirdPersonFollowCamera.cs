using UnityEngine;

namespace IwGcs.Visualization
{
    public sealed class ThirdPersonFollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField, Min(0.1f)] private float followDistance = 0.9f;
        [SerializeField, Min(0f)] private float followHeight = 0.4f;
        [SerializeField, Min(0f)] private float lookAhead = 0.15f;
        [SerializeField, Min(0.01f)] private float smoothTime = 0.22f;
        [SerializeField, Min(0.0001f)] private float directionThreshold = 0.002f;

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
                initialized = true;
                Snap(targetPosition);
                return;
            }

            var movement = targetPosition - lastTargetPosition;
            movement.y = 0f;
            if (movement.sqrMagnitude >= directionThreshold * directionThreshold)
                travelDirection = movement.normalized;
            lastTargetPosition = targetPosition;

            var desiredPosition = targetPosition - travelDirection * followDistance +
                Vector3.up * followHeight;
            transform.position = Vector3.SmoothDamp(
                transform.position, desiredPosition, ref velocity, smoothTime);
            transform.LookAt(targetPosition + travelDirection * lookAhead + Vector3.up * 0.15f);
        }

        private void Snap(Vector3 targetPosition)
        {
            transform.position = targetPosition - travelDirection * followDistance +
                Vector3.up * followHeight;
            transform.LookAt(targetPosition + travelDirection * lookAhead + Vector3.up * 0.15f);
        }
    }
}
