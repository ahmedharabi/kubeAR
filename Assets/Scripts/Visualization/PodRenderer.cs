using K8sAR.Models;
using UnityEngine;

namespace K8sAR.Visualization
{
    /// <summary>A pod shown as a small container that hovers above its node.</summary>
    public class PodRenderer : ResourceView
    {
        public PodInfo Data { get; private set; }

        /// <summary>Key of the node this pod is currently drawn on (null when unscheduled).</summary>
        public string ParentNodeKey { get; set; }

        public Vector3 BottomLocalPosition => transform.localPosition + Vector3.down * 0.2f * transform.localScale.y;

        public void SetData(PodInfo pod)
        {
            bool changed = Data != null && (Data.status != pod.status || Data.ip != pod.ip || Data.node != pod.node);
            Data = pod.Clone();
            Key = pod.Key;
            SetHealth(StatusMapper.ForPod(pod.status));
            if (changed) Flash();
            var node = string.IsNullOrEmpty(pod.node) ? "<i>unscheduled</i>" : pod.node;
            var ip = string.IsNullOrEmpty(pod.ip) ? "no IP" : pod.ip;
            SetLabel($"<b>{pod.name}</b>\n<color=#{Hex(Health)}>{pod.status}</color>  ·  {ip}\n<size=80%>on {node}</size>");
            gameObject.name = "Pod " + pod.name;
        }

        public override string Describe() => Data == null ? "" :
            $"POD  {Data.name}\nStatus: {Data.status}\nIP: {(string.IsNullOrEmpty(Data.ip) ? "-" : Data.ip)}\n" +
            $"Node: {(string.IsNullOrEmpty(Data.node) ? "(unscheduled)" : Data.node)}" +
            (string.IsNullOrEmpty(Data.@namespace) ? "" : $"\nNamespace: {Data.@namespace}");

        protected override Vector3 IdleOffset() =>
            Vector3.up * (Mathf.Sin(Time.time * 1.4f + Phase) * 0.06f);

        protected override void Update()
        {
            base.Update();
            if (IsDespawning) return;
            transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.5f + Phase) * 12f, 0f);
            if (Health == HealthState.Pending)
                ApplyStatusColor(0.5f + 0.5f * Mathf.Abs(Mathf.Sin(Time.time * 3f + Phase)));
        }
    }
}
