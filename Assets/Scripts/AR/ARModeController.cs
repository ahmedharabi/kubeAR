using K8sAR.Visualization;
using UnityEngine;

namespace K8sAR.AR
{
    /// <summary>
    /// AR presentation: shows the webcam image behind the scene, matches the camera's field of view
    /// to the webcam, and places the cluster on top of the detected card.
    /// Enabling/disabling it switches between AR mode and the normal desktop 3D view.
    /// </summary>
    public class ARModeController : MonoBehaviour
    {
        public Camera arCamera;
        public WebcamManager webcam;
        public ImageTracker tracker;
        public ClusterRenderer cluster;
        public CameraRig desktopRig;
        [Tooltip("Unlit material for the video background (Unlit/Texture).")]
        public Material videoMaterial;
        [Tooltip("Largest horizontal size of the cluster on the card, in metres.")]
        public float footprintMeters = 0.16f;
        [Tooltip("Pose smoothing (higher = snappier, lower = steadier).")]
        public float smoothing = 14f;

        public bool Active { get; private set; }
        /// <summary>Screen rectangle (GUI coordinates, y down) where the video is shown.</summary>
        public Rect VideoScreenRect { get; private set; }

        Transform _background;
        Material _videoMatInstance;
        // saved desktop state
        float _savedFov, _savedNear, _savedFar;
        CameraClearFlags _savedClear;
        Color _savedBg;
        bool _savedFog;
        Vector3 _savedCamPos;
        Quaternion _savedCamRot;
        bool _poseInitialized;

        public bool Enter()
        {
            if (Active) return true;
            tracker.StartTracking();
            if (!tracker.IsTracking) return false;

            _savedFov = arCamera.fieldOfView; _savedNear = arCamera.nearClipPlane; _savedFar = arCamera.farClipPlane;
            _savedClear = arCamera.clearFlags; _savedBg = arCamera.backgroundColor; _savedFog = RenderSettings.fog;
            _savedCamPos = arCamera.transform.position; _savedCamRot = arCamera.transform.rotation;

            if (desktopRig != null) desktopRig.enabled = false;
            arCamera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            arCamera.nearClipPlane = 0.01f;
            arCamera.farClipPlane = 60f;
            arCamera.clearFlags = CameraClearFlags.SolidColor;
            arCamera.backgroundColor = Color.black;
            RenderSettings.fog = false;

            if (_background == null)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "WebcamBackground";
                Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(arCamera.transform, false);
                _videoMatInstance = new Material(videoMaterial != null ? videoMaterial : new Material(Shader.Find("Unlit/Texture")));
                var r = quad.GetComponent<Renderer>();
                r.sharedMaterial = _videoMatInstance;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _background = quad.transform;
            }
            _background.gameObject.SetActive(true);
            _poseInitialized = false;
            cluster.gameObject.SetActive(false);
            Active = true;
            return true;
        }

        public void Exit()
        {
            if (!Active) return;
            Active = false;
            tracker.StopTracking();
            if (_background != null) _background.gameObject.SetActive(false);

            arCamera.fieldOfView = _savedFov; arCamera.nearClipPlane = _savedNear; arCamera.farClipPlane = _savedFar;
            arCamera.clearFlags = _savedClear; arCamera.backgroundColor = _savedBg; RenderSettings.fog = _savedFog;
            arCamera.transform.SetPositionAndRotation(_savedCamPos, _savedCamRot);

            var t = cluster.transform;
            t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
            cluster.gameObject.SetActive(true);
            if (desktopRig != null) desktopRig.enabled = true;
        }

        void LateUpdate()
        {
            if (!Active) return;
            UpdateBackground();

            var card = tracker.Current;
            if (!card.HasValue || !card.Value.HasPose)
            {
                cluster.gameObject.SetActive(false);
                _poseInitialized = false;
                return;
            }
            cluster.gameObject.SetActive(true);

            var c = card.Value;
            var camT = arCamera.transform;
            Quaternion targetRot = camT.rotation * c.Rotation;
            Vector3 cardPos = camT.TransformPoint(c.Position);

            var b = cluster.LocalBounds;
            float scale = footprintMeters / Mathf.Max(1f, Mathf.Max(b.size.x, b.size.z));
            // Centre the content's footprint on the card.
            Vector3 offset = new Vector3(b.center.x, 0f, b.center.z) * scale;
            Vector3 targetPos = cardPos - targetRot * offset;

            var t = cluster.transform;
            if (!_poseInitialized)
            {
                t.SetPositionAndRotation(targetPos, targetRot);
                t.localScale = Vector3.one * scale;
                _poseInitialized = true;
            }
            else
            {
                float k = 1f - Mathf.Exp(-Time.deltaTime * smoothing);
                t.SetPositionAndRotation(Vector3.Lerp(t.position, targetPos, k), Quaternion.Slerp(t.rotation, targetRot, k));
                t.localScale = Vector3.Lerp(t.localScale, Vector3.one * scale, k);
            }
        }

        void UpdateBackground()
        {
            if (!webcam.HasFrames || _background == null) return;
            var tex = webcam.Texture;
            _videoMatInstance.mainTexture = tex;

            float aspect = tex.width / (float)tex.height;
            float hfov = tracker.webcamHorizontalFov * Mathf.Deg2Rad;
            float vfov = 2f * Mathf.Atan(Mathf.Tan(hfov * 0.5f) / aspect);
            float screenAspect = Screen.width / (float)Mathf.Max(1, Screen.height);

            // Fit the whole webcam image on screen: the camera FOV must cover the video in both directions.
            float camVfov = screenAspect >= aspect ? vfov : 2f * Mathf.Atan(Mathf.Tan(hfov * 0.5f) / screenAspect);
            arCamera.fieldOfView = camVfov * Mathf.Rad2Deg;

            const float dist = 50f;
            float hgt = 2f * dist * Mathf.Tan(vfov * 0.5f);
            _background.localPosition = new Vector3(0f, 0f, dist);
            _background.localRotation = Quaternion.identity;
            _background.localScale = new Vector3(hgt * aspect, tex.videoVerticallyMirrored ? -hgt : hgt, 1f);

            // Screen rect of the video (for debug overlays).
            float videoHeightPx = Screen.height * Mathf.Tan(vfov * 0.5f) / Mathf.Tan(camVfov * 0.5f);
            float videoWidthPx = videoHeightPx * aspect;
            VideoScreenRect = new Rect((Screen.width - videoWidthPx) * 0.5f, (Screen.height - videoHeightPx) * 0.5f, videoWidthPx, videoHeightPx);
        }
    }
}
