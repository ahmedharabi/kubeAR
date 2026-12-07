using K8sAR.Models;
using UnityEngine;

namespace K8sAR.Visualization
{
    /// <summary>A Kubernetes node shown as a server rack with status LEDs.</summary>
    public class NodeRenderer : ResourceView
    {
        [Tooltip("Small LEDs on the rack units; they blink while the node is healthy.")]
        public Renderer[] leds;
        [Tooltip("Point where pod connections attach (top of the rack).")]
        public Transform podAnchor;

        public NodeInfo Data { get; private set; }

        public Vector3 AnchorLocalPosition =>
            podAnchor != null ? transform.localPosition + transform.localRotation * Vector3.Scale(podAnchor.localPosition, transform.localScale)
                              : transform.localPosition + Vector3.up * 2.2f * transform.localScale.y;

        public void SetData(NodeInfo node)
        {
            Data = node.Clone();
            Key = node.Key;
            SetHealth(StatusMapper.ForNode(node.status));
            RefreshLabel();
            gameObject.name = "Node " + node.name;
        }

        public int PodCount { get; private set; }

        /// <summary>Number of pods scheduled on this node (set by the renderer on every layout).</summary>
        public void SetPodCount(int count)
        {
            PodCount = count;
            RefreshLabel();
        }

        void RefreshLabel()
        {
            if (Data == null) return;
            SetLabel($"<b>{Data.name}</b>\n<color=#{Hex(Health)}>{Data.status}</color>  ·  {Data.cpu} CPU  ·  {QuantityFormat.Memory(Data.memory)}\n" +
                     $"<size=80%>{PodCount} pod{(PodCount == 1 ? "" : "s")}</size>");
        }

        public override string Describe() => Data == null ? "" :
            $"NODE  {Data.name}\nStatus: {Data.status}\nCPU: {Data.cpu}\nMemory: {QuantityFormat.Memory(Data.memory)} ({Data.memory})\nPods: {PodCount}";

        protected override void Update()
        {
            base.Update();
            if (leds == null || Block == null) return;
            var baseColor = StatusMapper.ToColor(Health);
            for (int i = 0; i < leds.Length; i++)
            {
                if (leds[i] == null) continue;
                // Healthy: fast random "activity" blinking; otherwise slow pulse.
                float k = Health == HealthState.Healthy
                    ? (Mathf.PerlinNoise(Time.time * 3f + i * 7.3f, Phase) > 0.45f ? 1.6f : 0.25f)
                    : 0.4f + 0.6f * (0.5f + 0.5f * Mathf.Sin(Time.time * 3f + i * 0.4f));
                leds[i].GetPropertyBlock(Block);
                Block.SetColor(ColorId, baseColor);
                Block.SetColor(EmissionId, baseColor * k);
                leds[i].SetPropertyBlock(Block);
            }
        }
    }
}
