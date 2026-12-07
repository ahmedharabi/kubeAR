using UnityEngine;
using UnityEngine.InputSystem;

namespace K8sAR.Visualization
{
    /// <summary>
    /// Desktop orbit camera that keeps the visible cluster framed.
    /// Left/right mouse drag: orbit · Scroll: zoom · slowly auto-rotates when idle.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public ClusterRenderer target;
        public float yaw = 35f;
        public float pitch = 32f;
        public float minPitch = 8f, maxPitch = 80f;
        public float orbitSpeed = 0.25f;
        public float idleAutoRotateSpeed = 4f;   // degrees/second
        public float idleDelay = 6f;
        public float framingPadding = 1.25f;

        float _zoom = 1f;
        float _idle;
        Vector3 _focus;
        float _distance = 14f;
        Camera _cam;

        void Awake() => _cam = GetComponent<Camera>();

        void OnEnable()
        {
            if (target != null) { _focus = target.transform.TransformPoint(target.LocalBounds.center); }
        }

        void LateUpdate()
        {
            var mouse = Mouse.current;
            bool interacting = false;
            if (mouse != null)
            {
                if (mouse.leftButton.isPressed || mouse.rightButton.isPressed)
                {
                    var d = mouse.delta.ReadValue();
                    yaw += d.x * orbitSpeed;
                    pitch = Mathf.Clamp(pitch - d.y * orbitSpeed, minPitch, maxPitch);
                    interacting = d.sqrMagnitude > 0f;
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    _zoom = Mathf.Clamp(_zoom * (scroll > 0 ? 0.9f : 1.1f), 0.35f, 2.5f);
                    interacting = true;
                }
            }
            _idle = interacting ? 0f : _idle + Time.deltaTime;
            if (_idle > idleDelay) yaw += idleAutoRotateSpeed * Time.deltaTime;

            if (target != null)
            {
                var b = target.LocalBounds;
                var worldCenter = target.transform.TransformPoint(b.center);
                float radius = b.extents.magnitude * target.transform.lossyScale.x;
                float fov = (_cam != null ? _cam.fieldOfView : 50f) * Mathf.Deg2Rad;
                float want = Mathf.Max(4f, radius * framingPadding / Mathf.Sin(fov * 0.5f)) * _zoom;
                float k = 1f - Mathf.Exp(-Time.deltaTime * 3f);
                _focus = Vector3.Lerp(_focus, worldCenter, k);
                _distance = Mathf.Lerp(_distance, want, k);
            }

            var rot = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(_focus - rot * Vector3.forward * _distance, rot);
        }

        public void ResetView()
        {
            _zoom = 1f;
            yaw = 35f;
            pitch = 32f;
            _idle = 0f;
        }
    }
}
