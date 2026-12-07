using UnityEngine;

namespace K8sAR.Visualization
{
    /// <summary>Pure layout maths for nodes and pods (unit-tested).</summary>
    public static class ClusterLayout
    {
        public const int PodsPerRing = 8;
        public const float PodRingRadius = 1.35f;
        public const float PodBaseHeight = 2.95f;
        public const float PodRingSpacing = 0.95f;

        /// <summary>Nodes on a centred, roughly square grid on the XZ plane.</summary>
        public static Vector3 NodePosition(int index, int count, float spacing)
        {
            if (count <= 0) return Vector3.zero;
            int cols = Mathf.CeilToInt(Mathf.Sqrt(count));
            int rows = Mathf.CeilToInt(count / (float)cols);
            int col = index % cols;
            int row = index / cols;
            // The last row may be shorter: centre it on its own.
            int inRow = row == rows - 1 ? count - row * cols : cols;
            float x = (col - (inRow - 1) * 0.5f) * spacing;
            float z = (row - (rows - 1) * 0.5f) * spacing;
            return new Vector3(x, 0f, z);
        }

        /// <summary>Pod position relative to its node: stacked rings of up to 8 pods hovering above the rack.</summary>
        public static Vector3 PodLocalPosition(int index, int count)
        {
            if (count <= 1) return new Vector3(0f, PodBaseHeight + 0.15f, 0f);
            int ring = index / PodsPerRing;
            int inRing = Mathf.Min(PodsPerRing, count - ring * PodsPerRing);
            int slot = index % PodsPerRing;
            if (inRing == 1) return new Vector3(0f, PodBaseHeight + ring * PodRingSpacing, 0f);
            // Offset alternate rings so pods do not sit directly above each other.
            float angle = (slot / (float)inRing + (ring % 2) * 0.5f / inRing) * Mathf.PI * 2f + Mathf.PI * 0.5f;
            return new Vector3(Mathf.Cos(angle) * PodRingRadius,
                               PodBaseHeight + ring * PodRingSpacing,
                               -Mathf.Sin(angle) * PodRingRadius);
        }

        // Nodes view: racks side by side.
        public const float NodesViewSpacing = 3.4f;
        public const int NodesPerRow = 6;
        // Pods view: enlarged pods, one row per node.
        public const float PodsViewScale = 1.7f;
        public const int PodsPerRow = 6;
        public const float PodsViewGapX = 4.2f;
        public const float PodsViewGapZ = 2.4f;

        /// <summary>Items in centred rows of at most <paramref name="perRow"/>, rows going back (+Z).</summary>
        public static Vector3 RowPosition(int index, int count, float spacing, int perRow)
        {
            if (count <= 0) return Vector3.zero;
            int rows = (count + perRow - 1) / perRow;
            int row = index / perRow;
            int inRow = row == rows - 1 ? count - row * perRow : perRow;
            float x = (index % perRow - (inRow - 1) * 0.5f) * spacing;
            float z = (row - (rows - 1) * 0.5f) * spacing;
            return new Vector3(x, 0f, z);
        }

        /// <summary>Pods view: row <paramref name="row"/> of <paramref name="rowCount"/> (first row at the back), centred.</summary>
        public static Vector3 PodsViewPosition(int row, int rowCount, int index, int countInRow)
        {
            float x = (index - (countInRow - 1) * 0.5f) * PodsViewGapX;
            float z = ((rowCount - 1) * 0.5f - row) * PodsViewGapZ;
            return new Vector3(x, 0.75f, z);
        }

        /// <summary>Pods without a (known) node wait in a row in front of the cluster.</summary>
        public static Vector3 UnscheduledPosition(int index, int count, float frontZ)
        {
            const float gap = 1.1f;
            return new Vector3((index - (count - 1) * 0.5f) * gap, 0.45f, frontZ);
        }
    }
}
