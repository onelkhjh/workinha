using UnityEngine;

namespace IwGcs.AR
{
    public sealed class EditorOrbitCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private float moveSpeed = 2f;
        [SerializeField] private float lookSpeed = 90f;

        private void Update()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            var horizontal = Input.GetAxisRaw("Horizontal");
            var vertical = Input.GetAxisRaw("Vertical");
            transform.position += (transform.right * horizontal + transform.forward * vertical) * (moveSpeed * Time.deltaTime);
            if (Input.GetMouseButton(1))
            {
                var yaw = Input.GetAxis("Mouse X") * lookSpeed * Time.deltaTime;
                var pitch = -Input.GetAxis("Mouse Y") * lookSpeed * Time.deltaTime;
                transform.Rotate(Vector3.up, yaw, Space.World);
                transform.Rotate(Vector3.right, pitch, Space.Self);
            }
            if (target != null && Input.GetKeyDown(KeyCode.F))
                transform.LookAt(target);
#endif
        }
    }
}
