using UnityEngine;

namespace K8sAR.Visualization
{
    /// <summary>Keeps a label facing the active camera, with constant world orientation (ignores parent wobble).</summary>
    public class Billboard : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
