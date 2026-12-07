using K8sAR.Models;
using UnityEngine;

namespace K8sAR.Visualization
{
    /// <summary>
    /// Curved line from a pod down to its node's rack. Follows both ends every frame,
    /// so movement and reassignment animate smoothly. Drawn in the cluster root's local space,
    /// so it scales together with the cluster (important for AR mode).
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class ConnectionRenderer : MonoBehaviour
    {
        const int Segments = 16;

        public PodRenderer Pod { get; private set; }
        public NodeRenderer Node { get; private set; }

        LineRenderer _line;
        readonly Vector3[] _points = new Vector3[Segments + 1];
        float _fade;

        public static ConnectionRenderer Create(Transform parent, Material material)
        {
            var go = new GameObject("Connection");
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = Segments + 1;
            line.widthMultiplier = 0.07f;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1f));
            line.textureMode = LineTextureMode.Tile;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = material;
            var c = go.AddComponent<ConnectionRenderer>();
            c._line = line;
            return c;
        }

        public void Bind(PodRenderer pod, NodeRenderer node)
        {
            if (Node != node) _fade = Application.isPlaying ? 0f : 1f;
            Pod = pod;
            Node = node;
            gameObject.name = $"Connection {pod.Data?.name} -> {node.Data?.name}";
            UpdateLine();
        }

        void LateUpdate()
        {
            if (Pod == null || Node == null) return;
            _fade = Mathf.Min(1f, _fade + Time.deltaTime * 1.5f);
            UpdateLine();
        }

        public void UpdateLine()
        {
            if (_line == null) _line = GetComponent<LineRenderer>();
            if (Pod == null || Node == null) return;

            // Pods and nodes live in sibling containers of the cluster root with identity transforms,
            // so their localPositions share this line's local space.
            Vector3 a = Pod.BottomLocalPosition;
            Vector3 b = Node.AnchorLocalPosition;
            // Quadratic Bezier: leave the pod downward, arrive vertically onto the rack.
            Vector3 control = new Vector3(Mathf.Lerp(a.x, b.x, 0.85f), Mathf.Lerp(a.y, b.y, 0.15f), Mathf.Lerp(a.z, b.z, 0.85f));
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                float u = 1f - t;
                _points[i] = u * u * a + 2f * u * t * control + t * t * b;
            }
            _line.SetPositions(_points);

            var c = StatusMapper.ToColor(Pod.Health);
            var start = c; start.a = 0.9f * _fade;
            var end = c * 0.6f; end.a = 0.5f * _fade;
            _line.startColor = start;
            _line.endColor = end;
        }
    }
}
