
using UnityEngine;

public class ParallaxBackground : MonoBehaviour
{
    [Header("í«è]Ç∑ÇÈÉJÉÅÉâ")]
    [SerializeField] private Transform targetCamera;

    [Header("îwåiÇÃà⁄ìÆó¶")]
    [Range(0f, 1f)]
    [SerializeField] private float parallaxX = 0.2f;

    [Range(0f, 1f)]
    [SerializeField] private float parallaxY = 0.1f;

    private Vector3 startPosition;
    private Vector3 cameraStartPosition;

    void Start()
    {
        if (targetCamera == null && Camera.main != null)
        {
            targetCamera = Camera.main.transform;
        }

        if (targetCamera == null)
        {
            Debug.LogWarning("Camera not found.");
            enabled = false;
            return;
        }

        startPosition = transform.position;
        cameraStartPosition = targetCamera.position;
    }

    void LateUpdate()
    {
        Vector3 movement =
            targetCamera.position - cameraStartPosition;

        transform.position = new Vector3(
            startPosition.x + movement.x * parallaxX,
            startPosition.y + movement.y * parallaxY,
            startPosition.z
        );
    }
}
