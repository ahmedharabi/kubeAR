using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace K8sAR.Visualization
{
    /// <summary>
    /// Builds the node (server rack) and pod (container) models from primitives.
    /// Used at runtime when no prefab is assigned, and by the editor setup to generate the prefabs.
    /// </summary>
    public static class VisualFactory
    {
        public static NodeRenderer CreateNode(VisualTheme theme, Transform parent)
        {
            var root = new GameObject("Node");
            root.transform.SetParent(parent, false);
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.1f, 0f);
            col.size = new Vector3(2f, 2.3f, 1.6f);

            Box(root.transform, "Plinth", new Vector3(0f, 0.07f, 0f), new Vector3(2.0f, 0.14f, 1.6f), theme.nodeTrim);
            Box(root.transform, "Body", new Vector3(0f, 1.14f, 0f), new Vector3(1.5f, 2.0f, 1.15f), theme.nodeBody);
            var leds = new List<Renderer>();
            for (int i = 0; i < 5; i++)
            {
                float y = 0.42f + i * 0.36f;
                Box(root.transform, "Unit" + i, new Vector3(0f, y, -0.58f), new Vector3(1.32f, 0.27f, 0.05f), theme.nodeUnit);
                Box(root.transform, "Vent" + i + "a", new Vector3(-0.25f, y + 0.05f, -0.61f), new Vector3(0.7f, 0.025f, 0.02f), theme.nodeBody);
                Box(root.transform, "Vent" + i + "b", new Vector3(-0.25f, y - 0.05f, -0.61f), new Vector3(0.7f, 0.025f, 0.02f), theme.nodeBody);
                leds.Add(Box(root.transform, "Led" + i, new Vector3(0.5f, y, -0.615f), new Vector3(0.08f, 0.08f, 0.03f), theme.statusLight));
                leds.Add(Box(root.transform, "Led" + i + "b", new Vector3(0.36f, y, -0.615f), new Vector3(0.05f, 0.05f, 0.03f), theme.statusLight));
            }
            var top = Box(root.transform, "StatusBar", new Vector3(0f, 2.17f, 0f), new Vector3(1.56f, 0.07f, 1.2f), theme.statusLight);
            var anchor = new GameObject("PodAnchor").transform;
            anchor.SetParent(root.transform, false);
            anchor.localPosition = new Vector3(0f, 2.2f, 0f);

            var node = root.AddComponent<NodeRenderer>();
            node.statusRenderers = new[] { top };
            node.leds = leds.ToArray();
            node.podAnchor = anchor;
            node.label = Label(root.transform, theme, new Vector3(0f, 0.6f, -1.55f), 3.2f);
            // Node labels are drawn on top of geometry so racks never hide them.
            if (theme.overlayLabelMaterial != null) node.label.fontSharedMaterial = theme.overlayLabelMaterial;
            return node;
        }

        public static PodRenderer CreatePod(VisualTheme theme, Transform parent)
        {
            var root = new GameObject("Pod");
            root.transform.SetParent(parent, false);
            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(0.5f, 0.45f, 0.5f);

            Box(root.transform, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.42f, 0.3f, 0.42f), theme.podBody);
            var band = Box(root.transform, "StatusBand", new Vector3(0f, -0.06f, 0f), new Vector3(0.44f, 0.07f, 0.44f), theme.statusLight);
            Box(root.transform, "Lid", new Vector3(0f, 0.175f, 0f), new Vector3(0.47f, 0.06f, 0.47f), theme.podLid);
            Box(root.transform, "Handle", new Vector3(0f, 0.22f, 0f), new Vector3(0.16f, 0.035f, 0.06f), theme.podLid);
            for (int i = 0; i < 4; i++)
            {
                // Vertical ribs on the corners give it a shipping-container look.
                float x = (i % 2 == 0 ? -1 : 1) * 0.2f, z = (i < 2 ? -1 : 1) * 0.2f;
                Box(root.transform, "Rib" + i, new Vector3(x, 0f, z), new Vector3(0.04f, 0.3f, 0.04f), theme.podLid);
            }

            var pod = root.AddComponent<PodRenderer>();
            pod.statusRenderers = new[] { band };
            pod.label = Label(root.transform, theme, new Vector3(0f, 0.5f, 0f), 1.7f);
            return pod;
        }

        static Renderer Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>()); // one collider on the root is enough
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return r;
        }

        static TextMeshPro Label(Transform parent, VisualTheme theme, Vector3 pos, float size)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tmp = go.AddComponent<TextMeshPro>();
            if (theme.font != null) tmp.font = theme.font;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.color = new Color(0.92f, 0.95f, 1f);
            tmp.rectTransform.sizeDelta = new Vector2(8f, 2f);
            tmp.outlineWidth = 0f;
            go.AddComponent<Billboard>();
            return tmp;
        }
    }
}
