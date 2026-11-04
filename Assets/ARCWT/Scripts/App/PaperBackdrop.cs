using UnityEngine;

namespace ARCWT.App
{
    /// <summary>Keep a desktop paper backdrop without covering passthrough in XR.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshRenderer))]
    public sealed class PaperBackdrop : MonoBehaviour
    {
        void OnEnable()
        {
            // Hide only the quad's renderer. Its collider still supplies the writing plane;
            // guides, ink and calibration markers have their own renderers.
            bool visible = PcDevelopmentMode.Current == ExecutionMode.PcDevelopment;
            GetComponent<MeshRenderer>().enabled = visible;
            Debug.Log($"[ARCWT] Paper backdrop visible={visible}; writing plane remains active");
        }
    }
}
