using UnityEngine;

public class SpeedZoom2D : MonoBehaviour
{
    public Rigidbody2D playerRb; // プレイヤーのRigidbody2D
    public float maxSize = 6.5f; // ブースト中のサイズ
    public float boostThreshold = 5.1f; // これを超えたらブースト中

    private Camera cam; // 自分のカメラ
    private float baseSize; // 普通のときのサイズ

    void Start()
    {
        cam = GetComponent<Camera>();
        baseSize = cam.orthographicSize;
    }

    void LateUpdate()
    {
        if (playerRb == null || cam == null) return;

        float speed = Mathf.Abs(playerRb.linearVelocity.x);

        // Dだけだと最大5まで、Qブーストで5を超えるから
        // 5.1を超えたときだけブースト中
        bool isBoosting = speed > boostThreshold;
        float targetSize = isBoosting ? maxSize : baseSize;

        // 引くときは速く、戻るときはゆっくり
        float zoomSpeed = isBoosting ? 8f : 3f;
        cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, targetSize, Time.deltaTime * zoomSpeed);
    }
}
