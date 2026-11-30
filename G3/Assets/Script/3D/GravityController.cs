using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class GravityController : MonoBehaviour
{
    [Header("重力設定")]
    [SerializeField] private float GravityPower = 20f;

    private Rigidbody rb;

    // 重力方向（通常は下向き）
    private Vector3 GravityDirection = Vector3.down;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();

        // Unity標準の重力を無効化
        rb.useGravity = false;
    }

    private void FixedUpdate()
    {
        // 自作重力を適用
        rb.AddForce(GravityDirection * GravityPower, ForceMode.Acceleration);
    }

    // 重力反転
    public void ReverseGravity()
    {
        GravityDirection *= -1f;
    }

    // 通常重力に戻す
    public void ResetGravity()
    {
        GravityDirection = Vector3.down;
    }

    // 重力方向を取得
    public Vector3 GetGravityDirection()
    {
        return GravityDirection;
    }
}