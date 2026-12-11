using UnityEngine;

/// <summary>
/// Tagを使用せず、LayerMask（WhiteCourse）とCollider2Dのみで
/// 白いコース（地面・斜面・曲面・天井）の表面法線を検出するコンポーネント。
/// </summary>
public class WhiteCourseDetector2D : MonoBehaviour
{
    [Header("白いコース検出設定（Tag不使用・LayerMaskのみ）")]
    [Tooltip("白いコースに割り当てたLayer（未設定時は自動で 'WhiteCourse' レイヤーを検索します）")]
    [SerializeField] private LayerMask whiteCourseLayer;

    [Header("Raycast検出設定")]
    [Tooltip("接地中にコース表面を追従検出する距離")]
    [SerializeField] private float groundCheckDistance = 0.55f;

    [Tooltip("空中でコース着地を判定する距離（大きすぎると空中で吸い付きます）")]
    [SerializeField] private float airCheckDistance = 0.3f;

    [Tooltip("空中で「下側にあるコース」を探して姿勢制御に使う距離")]
    [SerializeField] private float airAttitudeCheckDistance = 1000f;

    [Tooltip("進行方向前方の急斜面・曲面を先読み検出する距離")]
    [SerializeField] private float forwardCheckDistance = 0.65f;

    [Tooltip("1フレームで追従を許可する最大の法線変化角度")]
    [SerializeField] private float maxSlopeStepAngle = 95f;

    [Tooltip("曲面に沿って法線を滑らかに補間する速度")]
    [SerializeField] private float normalSmoothSpeed = 20f;

    [Tooltip("空中で法線を水平（重力基準）へ戻す補間速度")]
    [SerializeField] private float airNormalResetSpeed = 6f;

    [Header("デバッグ")]
    [SerializeField] private bool drawDebugRays = false;

    private readonly RaycastHit2D[] raycastBuffer = new RaycastHit2D[16];
    private readonly ContactPoint2D[] contactBuffer = new ContactPoint2D[16];
    private ContactFilter2D contactFilter;

    private bool hasCachedContact = false;
    private Vector2 cachedContactNormal = Vector2.up;
    private Collider2D cachedContactCollider;

    /// <summary>白いコースに接地しているか</summary>
    public bool IsGrounded { get; private set; }

    /// <summary>現在検出しているコース表面の法線ベクトル</summary>
    public Vector2 SurfaceNormal { get; private set; } = Vector2.up;

    /// <summary>曲面追従用に滑らかに補間された法線ベクトル</summary>
    public Vector2 SmoothedNormal { get; private set; } = Vector2.up;

    /// <summary>現在接地している白いコースのCollider2D</summary>
    public Collider2D GroundCollider { get; private set; }

    /// <summary>空中で自機の下側（重力方向）に検出した白いコースの法線</summary>
    public Vector2 BelowSurfaceNormal { get; private set; } = Vector2.up;

    /// <summary>空中で下側に白いコースを検出できているか</summary>
    public bool HasBelowSurface { get; private set; }

    void Awake()
    {
        EnsureWhiteCourseLayerMask();
        SetupContactFilter();
    }

    void OnValidate()
    {
        EnsureWhiteCourseLayerMask();
        SetupContactFilter();
    }

    // 接線の向き（進行方向）のキャッシュ。重力反転ではリセットしない
    private Vector2 tangentCache = Vector2.right;

    /// <summary>
    /// 現在の法線から、コース表面に沿った接線方向（進行方向）を返す
    /// </summary>
    public Vector2 GetTangent(int gravitySign)
    {
        // 空中では接線を更新しない（最後に接地していた接線を維持する）。
        // 空中は SmoothedNormal が defaultUp へ補間される途中で、落下前の法線と
        // 正反対の向きを経由して大きさがほぼ0になる瞬間があり、そこから接線を
        // 計算すると向きが不安定になり、着地時に進行方向が反転してしまうため。
        // （例：天井面から落下して床に着地すると、機体が左向きになる）
        if (!IsGrounded) return tangentCache;

        Vector2 n = SmoothedNormal.sqrMagnitude > 0.0001f ? SmoothedNormal.normalized : Vector2.up;
        Vector2 tangent = new Vector2(n.y, -n.x);
        if (tangent.sqrMagnitude < 0.0001f) return tangentCache;

        // 接線の向きは重力符号では決めず、前回の接線との連続性で決める。
        // 従来は接線に gravitySign を掛けていたため、法線が下向きのコース
        // （ループ上面・天井側の面）を左向きに進んでいる時に重力を反転すると、
        // 法線は変わらないのに接線だけが180度反転し、速度と機体の向き
        // （X方向）まで反転してしまっていた。
        if (Vector2.Dot(tangent, tangentCache) < 0f)
            tangent = -tangent;
        tangentCache = tangent;
        return tangent;
    }

    /// <summary>
    /// 進行方向のキャッシュを初期方向（右向き）へ戻す。リスポーン・リセット専用で、
    /// 重力反転時には呼ばないこと（呼ぶと進行方向がリセットされてしまう）
    /// </summary>
    public void ResetForwardDirection(Vector2 direction)
    {
        tangentCache = direction.sqrMagnitude > .0001f ? direction.normalized : Vector2.right;
    }

    public void ResumeFollowing(Collider2D surface, Vector2 normal, Vector2 forward)
    {
        ResetForwardDirection(forward);
        GroundCollider = surface;
        SurfaceNormal = normal;
        SmoothedNormal = normal;
        IsGrounded = true;
        HasBelowSurface = false;
    }

    /// <summary>
    /// 着地した瞬間に、進行方向を実際の速度（着地時の移動方向）へ合わせる。
    /// 天井面→床のように法線が180度違う面へ着地しても、接線の向きが
    /// 移動方向と食い違って機体が後ろ向きになるのを防ぐための保険。
    /// X成分が小さい場合（壁面など）は何もしない。
    /// </summary>
    public void AlignForwardToVelocity(Vector2 velocity)
    {
        if (Mathf.Abs(velocity.x) < 0.1f) return;
        if (Mathf.Abs(tangentCache.x) < 0.1f) return;
        if (Mathf.Sign(tangentCache.x) != Mathf.Sign(velocity.x))
            tangentCache = -tangentCache;
    }

    /// <summary>
    /// 接線ベクトルから機体の目標回転角（度数法・水平地面で0度）を返す
    /// </summary>
    public float GetTargetAngle(int gravitySign)
    {
        // 空中でも、下側にあるコース（WhiteCourse）に沿った姿勢にする。
        // カーブでジャンプした時に機体の向きが変わらずコースから外れる対策。
        // 向き（左右）は接地時の進行方向キャッシュと連続する方を選ぶ。
        if (!IsGrounded && HasBelowSurface)
        {
            Vector2 n = BelowSurfaceNormal.sqrMagnitude > 0.0001f ? BelowSurfaceNormal.normalized : Vector2.up;
            Vector2 belowTangent = new Vector2(n.y, -n.x);
            if (belowTangent.sqrMagnitude > 0.0001f && Vector2.Dot(belowTangent, tangentCache) < 0f)
                belowTangent = -belowTangent;
            return Mathf.Atan2(belowTangent.y, belowTangent.x) * Mathf.Rad2Deg;
        }

        Vector2 tangent = GetTangent(gravitySign);
        return Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
    }

    /// <summary>
    /// 検出状態をリセットする（リスポーン・リセット・重力反転直後など）
    /// </summary>
    public void ResetState(int gravitySign)
    {
        Vector2 defaultUp = gravitySign >= 0 ? Vector2.up : Vector2.down;
        IsGrounded = false;
        GroundCollider = null;
        SurfaceNormal = defaultUp;
        SmoothedNormal = defaultUp;
        BelowSurfaceNormal = defaultUp;
        HasBelowSurface = false;
        hasCachedContact = false;
        cachedContactCollider = null;
    }

    /// <summary>
    /// FixedUpdateから呼び出し、白いコースとの接地・法線を更新する
    /// </summary>
    public void UpdateDetection(
        Collider2D playerCollider,
        Transform playerTransform,
        int gravitySign,
        float currentForwardSpeed,
        bool suppressGroundSnap)
    {
        if (playerCollider == null || playerTransform == null) return;

        EnsureWhiteCourseLayerMask();
        SetupContactFilter();

        Vector2 worldGravityDir = gravitySign >= 0 ? Vector2.down : Vector2.up;
        Vector2 defaultUp = -worldGravityDir;

        GetColliderGeometry(playerCollider, playerTransform, out Vector2 center, out float halfLength, out float halfHeight);

        if (suppressGroundSnap)
        {
            IsGrounded = false;
            GroundCollider = null;
            SurfaceNormal = defaultUp;
            // 重力反転直後も、下側のコースに沿った姿勢制御は継続する
            UpdateBelowSurface(center, halfHeight, worldGravityDir);
            Vector2 airTarget = HasBelowSurface ? BelowSurfaceNormal : defaultUp;
            SmoothedNormal = Vector2.Lerp(
                SmoothedNormal,
                airTarget,
                Mathf.Clamp01(Time.fixedDeltaTime * airNormalResetSpeed)).normalized;
            hasCachedContact = false;
            return;
        }

        Vector2 currentTangent = GetTangent(gravitySign);
        Vector2 castDir = IsGrounded ? -SmoothedNormal.normalized : worldGravityDir;
        // 高速時は1フレームの移動量ぶん接地判定距離を伸ばし、凸カーブで表面を見失わないようにする
        float speedExtend = Mathf.Abs(currentForwardSpeed) * Time.fixedDeltaTime * 1.5f;
        float checkDist = halfHeight + (IsGrounded ? groundCheckDistance + speedExtend : airCheckDistance);

        // 進行方向の先読みレイキャスト（接地中に急な上り斜面・曲面を滑らかに捉える）
        bool hasForwardHit = false;
        RaycastHit2D forwardHit = default;
        if (IsGrounded && Mathf.Abs(currentForwardSpeed) > 0.1f)
        {
            Vector2 moveDir = currentTangent * Mathf.Sign(currentForwardSpeed);
            Vector2 fwdOrigin = center - SmoothedNormal * (halfHeight * 0.25f);
            float fwdDist = halfLength + forwardCheckDistance;

            if (CastWhiteCourse(fwdOrigin, moveDir, fwdDist, Color.cyan, out forwardHit))
            {
                if (Vector2.Angle(forwardHit.normal, SurfaceNormal) <= maxSlopeStepAngle &&
                    Vector2.Dot(forwardHit.normal, moveDir) < -0.15f)
                {
                    hasForwardHit = true;
                }
            }
        }

        // 前・中央・後ろの3点レイキャストでコース表面を検出
        Vector2 lateralAxis = IsGrounded ? currentTangent : Vector2.right;
        float probeSpan = halfLength * 0.75f;

        bool hasFront = CastWhiteCourse(center + lateralAxis * probeSpan, castDir, checkDist, Color.green, out RaycastHit2D frontHit);
        bool hasCenter = CastWhiteCourse(center, castDir, checkDist, Color.green, out RaycastHit2D centerHit);
        bool hasBack = CastWhiteCourse(center - lateralAxis * probeSpan, castDir, checkDist, Color.green, out RaycastHit2D backHit);

        Vector2 normalSum = Vector2.zero;
        int validCount = 0;
        Collider2D hitCollider = null;

        TryAccumulateHit(hasFront, frontHit, worldGravityDir, ref normalSum, ref validCount, ref hitCollider);
        TryAccumulateHit(hasCenter, centerHit, worldGravityDir, ref normalSum, ref validCount, ref hitCollider);
        TryAccumulateHit(hasBack, backHit, worldGravityDir, ref normalSum, ref validCount, ref hitCollider);

        if (hasForwardHit)
        {
            normalSum += forwardHit.normal.normalized;
            validCount++;
            if (hitCollider == null) hitCollider = forwardHit.collider;
        }

        if (validCount > 0)
        {
            Vector2 averagedNormal = (normalSum / validCount).normalized;
            SurfaceNormal = averagedNormal;
            SmoothedNormal = Vector2.Lerp(
                SmoothedNormal,
                SurfaceNormal,
                Mathf.Clamp01(Time.fixedDeltaTime * normalSmoothSpeed)).normalized;
            IsGrounded = true;
            GroundCollider = hitCollider;
            hasCachedContact = false;
            HasBelowSurface = false;
            return;
        }

        // レイキャストの隙間を補う物理接触フォールバック（接地維持・着地時）
        if (hasCachedContact && IsValidSurfaceNormal(cachedContactNormal, worldGravityDir))
        {
            SurfaceNormal = cachedContactNormal.normalized;
            SmoothedNormal = Vector2.Lerp(
                SmoothedNormal,
                SurfaceNormal,
                Mathf.Clamp01(Time.fixedDeltaTime * normalSmoothSpeed)).normalized;
            IsGrounded = true;
            GroundCollider = cachedContactCollider;
            hasCachedContact = false;
            HasBelowSurface = false;
            return;
        }

        // コース端から離れた場合は空中移動へ切り替える（強制引き寄せなし）
        IsGrounded = false;
        GroundCollider = null;
        SurfaceNormal = defaultUp;
        // 空中でも下側のコースを探し、法線をそちらへ寄せる（姿勢制御用）
        UpdateBelowSurface(center, halfHeight, worldGravityDir);
        Vector2 airNormalTarget = HasBelowSurface ? BelowSurfaceNormal : defaultUp;
        SmoothedNormal = Vector2.Lerp(
            SmoothedNormal,
            airNormalTarget,
            Mathf.Clamp01(Time.fixedDeltaTime * airNormalResetSpeed)).normalized;
        hasCachedContact = false;
    }

    /// <summary>
    /// 空中用：自機の下側（重力方向）にある白いコースを探し、その法線を保持する。
    /// 姿勢制御（GetTargetAngle）と空中での法線補間に使う。
    /// </summary>
    private void UpdateBelowSurface(Vector2 center, float halfHeight, Vector2 worldGravityDir)
    {
        float dist = halfHeight + airAttitudeCheckDistance;
        if (CastWhiteCourse(center, worldGravityDir, dist, Color.yellow, out RaycastHit2D hit) &&
            hit.normal.sqrMagnitude > 0.0001f &&
            Vector2.Dot(hit.normal.normalized, worldGravityDir) < -0.15f)
        {
            Vector2 hitNormal = hit.normal.normalized;
            BelowSurfaceNormal = HasBelowSurface
                ? Vector2.Lerp(BelowSurfaceNormal, hitNormal, Mathf.Clamp01(Time.fixedDeltaTime * normalSmoothSpeed)).normalized
                : hitNormal;
            HasBelowSurface = true;
        }
        else
        {
            HasBelowSurface = false;
        }
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        CacheContactIfWhiteCourse(collision);
    }

    void OnCollisionStay2D(Collision2D collision)
    {
        CacheContactIfWhiteCourse(collision);
    }

    private void CacheContactIfWhiteCourse(Collision2D collision)
    {
        if (collision == null || collision.collider == null) return;
        if (((1 << collision.collider.gameObject.layer) & whiteCourseLayer.value) == 0) return;

        int count = collision.GetContacts(contactBuffer);
        for (int i = 0; i < count; i++)
        {
            Vector2 n = contactBuffer[i].normal.normalized;
            if (!hasCachedContact || Vector2.Dot(n, SurfaceNormal) > Vector2.Dot(cachedContactNormal, SurfaceNormal))
            {
                cachedContactNormal = n;
                cachedContactCollider = collision.collider;
                hasCachedContact = true;
            }
        }
    }

    private void TryAccumulateHit(
        bool hasHit,
        RaycastHit2D hit,
        Vector2 worldGravityDir,
        ref Vector2 normalSum,
        ref int validCount,
        ref Collider2D hitCollider)
    {
        if (!hasHit) return;
        if (!IsValidSurfaceNormal(hit.normal, worldGravityDir)) return;

        normalSum += hit.normal.normalized;
        validCount++;
        if (hitCollider == null) hitCollider = hit.collider;
    }

    private bool IsValidSurfaceNormal(Vector2 normal, Vector2 worldGravityDir)
    {
        if (normal.sqrMagnitude < 0.0001f) return false;
        normal.Normalize();

        if (!IsGrounded)
        {
            // 空中からの着地時は現在の重力方向に対向する面（通常時は床、反転時は天井）のみ許可
            return Vector2.Dot(normal, worldGravityDir) < -0.15f;
        }

        return Vector2.Angle(normal, SurfaceNormal) <= maxSlopeStepAngle;
    }

    private bool CastWhiteCourse(
        Vector2 origin,
        Vector2 direction,
        float distance,
        Color debugColor,
        out RaycastHit2D bestHit)
    {
        if (drawDebugRays)
        {
            Debug.DrawRay(origin, direction * distance, debugColor);
        }

        int count = Physics2D.Raycast(origin, direction, contactFilter, raycastBuffer, distance);
        bestHit = default;
        float minDistance = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit2D hit = raycastBuffer[i];
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (hit.collider.gameObject == gameObject) continue;

            if (hit.distance < minDistance)
            {
                minDistance = hit.distance;
                bestHit = hit;
                found = true;
            }
        }

        return found;
    }

    private void GetColliderGeometry(
        Collider2D col,
        Transform targetTransform,
        out Vector2 center,
        out float halfLength,
        out float halfHeight)
    {
        if (col is BoxCollider2D box)
        {
            Vector3 lossy = targetTransform.lossyScale;
            Vector2 scaledOffset = new Vector2(box.offset.x * lossy.x, box.offset.y * lossy.y);
            center = (Vector2)targetTransform.position + (Vector2)(targetTransform.rotation * scaledOffset);
            halfLength = box.size.x * Mathf.Abs(lossy.x) * 0.5f;
            halfHeight = box.size.y * Mathf.Abs(lossy.y) * 0.5f;
            return;
        }

        if (col is CircleCollider2D circle)
        {
            Vector3 lossy = targetTransform.lossyScale;
            Vector2 scaledOffset = new Vector2(circle.offset.x * lossy.x, circle.offset.y * lossy.y);
            center = (Vector2)targetTransform.position + (Vector2)(targetTransform.rotation * scaledOffset);
            float radius = circle.radius * Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y));
            halfLength = radius;
            halfHeight = radius;
            return;
        }

        if (col is CapsuleCollider2D capsule)
        {
            Vector3 lossy = targetTransform.lossyScale;
            Vector2 scaledOffset = new Vector2(capsule.offset.x * lossy.x, capsule.offset.y * lossy.y);
            center = (Vector2)targetTransform.position + (Vector2)(targetTransform.rotation * scaledOffset);
            halfLength = capsule.size.x * Mathf.Abs(lossy.x) * 0.5f;
            halfHeight = capsule.size.y * Mathf.Abs(lossy.y) * 0.5f;
            return;
        }

        Bounds bounds = col.bounds;
        center = bounds.center;
        halfLength = Mathf.Max(0.25f, bounds.extents.x);
        halfHeight = Mathf.Max(0.25f, bounds.extents.y);
    }

    private void EnsureWhiteCourseLayerMask()
    {
        if (whiteCourseLayer.value == 0)
        {
            int layerIndex = LayerMask.NameToLayer("WhiteCourse");
            if (layerIndex >= 0)
            {
                whiteCourseLayer = 1 << layerIndex;
            }
        }
    }

    private void SetupContactFilter()
    {
        int selfMask = 1 << gameObject.layer;
        contactFilter = new ContactFilter2D
        {
            useTriggers = false,
            useLayerMask = true,
            layerMask = whiteCourseLayer & ~selfMask
        };
    }
}
