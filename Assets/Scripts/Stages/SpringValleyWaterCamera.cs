using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class SpringValleyWaterCamera : MonoBehaviour
{
    private void OnEnable()
    {
        // The creek samples opaque depth for bank refraction and local reflections.
        GetComponent<Camera>().depthTextureMode |= DepthTextureMode.Depth;
    }
}
