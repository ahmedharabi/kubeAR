using UnityEngine;

namespace K8sAR.Models
{
    public enum HealthState { Healthy, Pending, Failed, Unknown }

    /// <summary>Human-readable formatting of Kubernetes quantities.</summary>
    public static class QuantityFormat
    {
        /// <summary>"4009852Ki" -> "3.8 GiB", "2048Mi" -> "2 GiB", "512Mi" -> "512 MiB". Unknown formats are returned unchanged.</summary>
        public static string Memory(string q)
        {
            if (string.IsNullOrEmpty(q)) return "?";
            q = q.Trim();
            double factor;
            string number;
            if (q.EndsWith("Ki")) { factor = 1024d; number = q.Substring(0, q.Length - 2); }
            else if (q.EndsWith("Mi")) { factor = 1024d * 1024; number = q.Substring(0, q.Length - 2); }
            else if (q.EndsWith("Gi")) { factor = 1024d * 1024 * 1024; number = q.Substring(0, q.Length - 2); }
            else if (q.EndsWith("Ti")) { factor = 1024d * 1024 * 1024 * 1024; number = q.Substring(0, q.Length - 2); }
            else { factor = 1d; number = q; }
            if (!double.TryParse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
                return q;
            double bytes = value * factor;
            const double gib = 1024d * 1024 * 1024, mib = 1024d * 1024;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (bytes >= gib) return (bytes / gib).ToString(bytes / gib >= 10 || (bytes / gib) % 1 < 0.05 ? "0" : "0.0", inv) + " GiB";
            if (bytes >= mib) return (bytes / mib).ToString("0", inv) + " MiB";
            return q;
        }
    }

    /// <summary>Maps Kubernetes status strings to a colour-coded health state.</summary>
    public static class StatusMapper
    {
        public static HealthState ForNode(string status)
        {
            switch ((status ?? "").Trim().ToLowerInvariant())
            {
                case "ready": return HealthState.Healthy;
                case "notready": return HealthState.Failed;
                case "schedulingdisabled": return HealthState.Pending;
                default: return HealthState.Unknown;
            }
        }

        public static HealthState ForPod(string status)
        {
            switch ((status ?? "").Trim().ToLowerInvariant())
            {
                case "running":
                case "succeeded":
                case "completed":
                    return HealthState.Healthy;
                case "pending":
                case "containercreating":
                case "podinitializing":
                case "terminating":
                    return HealthState.Pending;
                case "failed":
                case "error":
                case "crashloopbackoff":
                case "imagepullbackoff":
                case "errimagepull":
                case "oomkilled":
                case "evicted":
                    return HealthState.Failed;
                default:
                    return HealthState.Unknown;
            }
        }

        public static Color ToColor(HealthState state)
        {
            switch (state)
            {
                case HealthState.Healthy: return new Color(0.20f, 0.85f, 0.45f);
                case HealthState.Pending: return new Color(1.00f, 0.80f, 0.15f);
                case HealthState.Failed: return new Color(0.95f, 0.25f, 0.25f);
                default: return new Color(0.55f, 0.58f, 0.62f);
            }
        }
    }
}
