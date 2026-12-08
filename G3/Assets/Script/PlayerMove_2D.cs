using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(WhiteCourseDetector2D))]
public class PlayerMove_2D : MonoBehaviour
{
    [Header("移動系")]
    [SerializeField] bool MoveOn = true;
    [SerializeField] float SpeedBuf = 0.2f;
    [SerializeField] float SpeedMax = 20f;
    [SerializeField] float Speed;
    [SerializeField] float Boost = 0f;
    [SerializeField] int Boost_Max = 1200;
    [SerializeField] int Boost_Cost = 240;
    [SerializeField] int Boost_Gage = 0;
    [SerializeField] Transform MachinePos;
    [SerializeField] Rigidbody2D MachineRb;

    [Header("コース追従・見た目制御")]
    [Tooltip("回転・上下反転演出を担当する子オブジェクト（未設定時はMachinePosを使用）")]
    [SerializeField] Transform VisualTransform;
    [SerializeField] WhiteCourseDetector2D courseDetector;
    [SerializeField] float rotateSpeed = 720f;
    [SerializeField] float surfaceGravity = 35f;
    [SerializeField] float maxFallSpeed = 30f;
    [SerializeField] float groundStickSpeed = 2.5f;
    [Tooltip("高速走行時に地面へ吸着する強さの増加係数（|速度|×この値をgroundStickSpeedに加算）")]
    [SerializeField] float speedStickFactor = 0.6f;
    [Tooltip("ジャンプしていないのに地面から離れた場合、落下重力を強める最大倍率（最高速時にこの倍率、停止時は1倍）")]
    [SerializeField] float airborneGravityBoostMax = 3f;
    [SerializeField] float gravityFlipDetachTime = 0.1f;

    [Header("エフェクト(色系)")]
    [SerializeField] SpriteRenderer MachineRenderer;
    [SerializeField] Color MachineColor = Color.white;
    [SerializeField] Color GravityColor = Color.cyan;
    [SerializeField] Color BoostColor = Color.yellow;
    [SerializeField] Color DamageColor = Color.red;

    [Header("ジャンプ用")]
    [SerializeField] KeyCode actionKey = KeyCode.LeftShift;
    [SerializeField] KeyCode altActionKey = KeyCode.Space;
    [SerializeField] bool JUMP = true;
    [SerializeField] int jump_move = 0;
    [SerializeField] int jump_count = 0;
    [SerializeField] float jump_y = 0;
    [Tooltip("LinearVelocity方式ジャンプの初速（押した瞬間に速度へ直接代入する）")]
    [SerializeField] float jumpPower = 12f;
    [Tooltip("ジャンプボタンを離した時に上昇速度へ掛ける倍率（小さいほど低く跳ぶ）")]
    [SerializeField] float jumpCutMultiplier = 0.45f;

    [Header("HP・ダメージ用")]
    [SerializeField] int hp = 100;
    [SerializeField] int hpmax = 100;
    [SerializeField] int damage = 40;

    [Header("リスポーン・リセット用")]
    [SerializeField] Vector2 RespawnPos_First;
    [SerializeField] Vector2 RespawnPos;
    [SerializeField] int RespawnCount = 0;
    [SerializeField] int RespawnCT = 120;

    [Header("重力用")]
    [SerializeField] bool RespawnGravity = false;
    [SerializeField] int Gravity_y = 1;
    [SerializeField] bool GRAVITY_CTR;

    [Header("ゴール用")]
    [SerializeField] bool isGoal = false;
    [SerializeField] GameObject GoalUI;
    [SerializeField] GoalTimeEvaluator goalTimeEvaluator;

    [Header("UI")]
    [SerializeField] bool UION;
    [SerializeField] GameObject GravityUI;
    [SerializeField] Slider HPGage;
    [SerializeField] Slider BoostGage;

    // 移動SEの再生管理（押しっぱなしで連続再生しないようにするフラグ）
    private bool _isMoveSEPlaying = false;

    private Collider2D machineCollider;
    private Vector3 initialVisualScale = Vector3.one;

    // Updateで取得した入力・状態をFixedUpdateの物理演算へ受け渡す
    private bool inputAccel = false;
    private bool inputBrake = false;
    private float normalVelocity = 0f;
    private float detachTimer = 0f;
    private bool wasGroundedOnCourse = false;
    private Vector2 lastGroundedTangentVelocity = Vector2.zero;

    void Awake()
    {
        // VSyncをオフにする
        QualitySettings.vSyncCount = 0;

        // フレームレートを60に固定する
        Application.targetFrameRate = 60;

        if (MachinePos == null) MachinePos = transform;
        if (MachineRb == null) MachineRb = GetComponent<Rigidbody2D>();
        machineCollider = GetComponent<Collider2D>();

        if (courseDetector == null) courseDetector = GetComponent<WhiteCourseDetector2D>();
        if (courseDetector == null) courseDetector = gameObject.AddComponent<WhiteCourseDetector2D>();

        Transform visualTarget = VisualTransform != null ? VisualTransform : MachinePos;
        initialVisualScale = visualTarget.localScale;
        initialVisualScale.y = Mathf.Abs(initialVisualScale.y);

        // 高速走行・ブースト時のガタつきとすり抜けを防止するRigidbody2D設定
        if (MachineRb != null)
        {
            MachineRb.interpolation = RigidbodyInterpolation2D.Interpolate;
            MachineRb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            MachineRb.constraints |= RigidbodyConstraints2D.FreezeRotation;
            MachineRb.gravityScale = 0f;

            // 重心を自機の中心（Transform原点）に固定する。
            // 既定の自動計算では Collider の重心が使われるが、Player の
            // CapsuleCollider2D は Offset (1.37, 0.35) の分だけ先端（前方）寄りに
            // ずれているため、重力や回転が先端についているように見えていた。
            MachineRb.centerOfMass = Vector2.zero;
        }
    }

    void Start()
    {
        if (goalTimeEvaluator == null)
        {
            goalTimeEvaluator = FindFirstObjectByType<GoalTimeEvaluator>();
        }
        RespawnPos_First = new Vector2(MachinePos.position.x, MachinePos.position.y);
        Reset();
    }

    void Update()
    {
        if (isGoal) return;

        if (MoveOn)
        {
            HandleInputAndVisuals();
        }
        else
        {
            inputAccel = false;
            inputBrake = false;
            _isMoveSEPlaying = false;
        }

        if (Boost_Gage < Boost_Max)
            Boost_Gage++;

        if (UION)
        {
            if (GravityUI != null) GravityUI.SetActive(GRAVITY_CTR);
            if (HPGage != null) HPGage.value = (float)hp / hpmax;
            if (BoostGage != null) BoostGage.value = (float)Boost_Gage / Boost_Max;
        }

        if (hp <= 0 && MoveOn)
        {
            hp = 0;
            MachineColor = new Color(0.5f, 0.5f, 0.5f);
            if (MachineRenderer != null) MachineRenderer.color = MachineColor;
            MoveOn = false;
        }

        if (!MoveOn)
            RespawnCount++;
        if (RespawnCount >= RespawnCT)
            Respawn();

        if (Input.GetKeyDown(KeyCode.R))
            Respawn();

        if (Input.GetKeyDown(KeyCode.E))
            Reset();
    }

    private void FixedUpdate()
    {
        if (MachineRb == null) return;

        if (isGoal || !MoveOn)
        {
            MachineRb.linearVelocity = Vector2.zero;
            return;
        }

        // 外部変更があっても自前重力制御と競合しないようgravityScaleは0を維持
        if (MachineRb.gravityScale != 0f)
            MachineRb.gravityScale = 0f;

        if (detachTimer > 0f)
            detachTimer -= Time.fixedDeltaTime;

        UpdateSpeedAndBoostFixed();

        bool isRisingFromJump = normalVelocity > 0.5f;
        bool suppressGroundSnap = isRisingFromJump || (detachTimer > 0f);

        courseDetector.UpdateDetection(
            machineCollider,
            MachinePos,
            Gravity_y,
            Speed + Boost,
            suppressGroundSnap);

        ApplyCourseAlignedMovement();
        UpdateMachineAngleFixed();

        wasGroundedOnCourse = courseDetector.IsGrounded;
    }

    private void HandleInputAndVisuals()
    {
        // A（ブレーキ・後退）/ D（アクセル）入力取得とSE再生
        inputAccel = Input.GetKey(KeyCode.D);
        inputBrake = !inputAccel && Input.GetKey(KeyCode.A);

        if (inputAccel || inputBrake)
        {
            if (!_isMoveSEPlaying)
            {
                AudioManager.Instance?.PlayMove();
                _isMoveSEPlaying = true;
            }
        }
        else
        {
            _isMoveSEPlaying = false;
        }

        // 手動ブースト
        if (Input.GetKeyDown(KeyCode.Q) && Boost_Gage >= Boost_Cost)
        {
            BOOST();
            Boost_Gage -= Boost_Cost;
            if (Boost_Gage < 0)
                Boost_Gage = 0;
        }

        // 重力反転・ジャンプ（LeftShift / Space対応）
        bool actionDown = Input.GetKeyDown(actionKey) || Input.GetKeyDown(altActionKey);
        bool actionUp = Input.GetKeyUp(actionKey) || Input.GetKeyUp(altActionKey);

        if (actionDown)
        {
            if (GRAVITY_CTR)
            {
                GRAVITY();
            }
            else if (JUMP)
            {
                Jump();
            }
        }

        // ジャンプボタンを離したら上昇速度をカットして高さを調整する（LinearVelocity方式）
        // 従来の「押しっぱなしで jump_y を加算し続ける」方式は廃止
        if (actionUp && jump_move == 2 && normalVelocity > 0f)
        {
            normalVelocity *= jumpCutMultiplier;
            jump_y = Mathf.Max(0f, normalVelocity);

            Vector2 vel = MachineRb.linearVelocity;
            Vector2 upDir = Gravity_y >= 0 ? Vector2.up : Vector2.down;
            float upSpeed = Vector2.Dot(vel, upDir);
            if (upSpeed > 0f)
                MachineRb.linearVelocity = vel - upDir * (upSpeed * (1f - jumpCutMultiplier));
        }

        // 色を元に戻す
        if (MachineColor.g != 1f)
            MachineColor.g = Mathf.Min(1f, MachineColor.g + 0.02f);
        if (MachineColor.r != 1f)
            MachineColor.r = Mathf.Min(1f, MachineColor.r + 0.02f);
        if (MachineColor.b != 1f)
            MachineColor.b = Mathf.Min(1f, MachineColor.b + 0.02f);

        if (MachineRenderer != null)
            MachineRenderer.color = MachineColor;
    }

    private void UpdateSpeedAndBoostFixed()
    {
        // 60FPS基準の加減速をFixedUpdateのステップ時間へ正規化
        float dtScale = Time.fixedDeltaTime * 60f;

        if (inputAccel)
        {
            if (Speed < 0f)
                Speed = 0f;
            Speed = Mathf.Min(Speed + SpeedBuf * dtScale, SpeedMax);
        }
        else if (inputBrake)
        {
            if (Speed > 0f)
                Speed = 0f;
            Speed = Mathf.Max(Speed - SpeedBuf * 0.5f * dtScale, -SpeedMax * 0.5f);
        }
        else if (Speed != 0f)
        {
            Speed *= Mathf.Pow(0.95f, dtScale);
            if (Speed <= SpeedBuf && -SpeedBuf * 0.5f <= Speed)
                Speed = 0f;
        }

        if (Boost != 0f)
        {
            Boost = Mathf.Max(0f, Boost - SpeedBuf * 2f * dtScale);
        }
    }

    private void ApplyCourseAlignedMovement()
    {
        Vector2 worldGravityDir = Gravity_y >= 0 ? Vector2.down : Vector2.up;
        Vector2 worldUpDir = -worldGravityDir;
        float moveSpeed = Speed + Boost;

        if (courseDetector.IsGrounded)
        {
            // 着地した瞬間は、進行方向を着地時の実際の速度に合わせる。
            // 天井面から落下して床に着地した時に、機体だけ左向き（進行方向と逆）に
            // なる不具合の対策。後退中（moveSpeed < 0）は向きと速度が逆で正常なので対象外。
            if (!wasGroundedOnCourse && moveSpeed >= 0f)
            {
                courseDetector.AlignForwardToVelocity(MachineRb.linearVelocity);
            }

            // コースに再接地した瞬間にジャンプ状態をリセット
            if (!wasGroundedOnCourse && !JUMP)
            {
                JUMP = true;
                jump_move = 0;
                jump_count = 0;
            }

            // 接地中はジャンプ状態を持ち越さない（LinearVelocity方式では jump_move == 2 が
            // ジャンプ中を表すため、接地したら 0 に戻して次のジャンプ・斜面離脱判定を正しくする）
            if (jump_move == 2)
            {
                jump_move = 0;
                jump_count = 0;
            }

            Vector2 tangent = courseDetector.GetTangent(Gravity_y);
            Vector2 normal = courseDetector.SmoothedNormal;

            normalVelocity = 0f;
            jump_y = 0f;

            Vector2 tangentVel = tangent * moveSpeed;
            // 段差や曲面で浮きすぎないよう法線方向へ接地補助する。
            // 高速になるほど吸着を強くし、カーブで速度を上げても地面から離れないようにする
            float stickSpeed = groundStickSpeed + Mathf.Abs(moveSpeed) * speedStickFactor;
            Vector2 stickVel = -normal * stickSpeed;

            MachineRb.linearVelocity = tangentVel + stickVel;
            lastGroundedTangentVelocity = tangentVel;
        }
        else
        {
            // コース端から飛び出した直後は斜面の勢いを引き継いで自然な放物線を描く
            // （ジャンプで離れた場合＝jump_move == 2 は対象外）
            if (wasGroundedOnCourse && jump_move != 2 && detachTimer <= 0f)
            {
                normalVelocity = Vector2.Dot(lastGroundedTangentVelocity, worldUpDir);
            }

            if (jump_move == 0)
            {
                // ジャンプしていないのに離れた（カーブで高速時に浮いた等）場合は
                // 重力を速度に応じて強め、すぐに地面へ引き戻す。落下速度の上限も連動させる。
                // ジャンプ後の落下（jump_move == 2）は通常の重力のままにする。
                float speedRatio = Mathf.Clamp01(Mathf.Abs(moveSpeed) / Mathf.Max(1f, SpeedMax));
                float gravityBoost = Mathf.Lerp(1f, airborneGravityBoostMax, speedRatio);
                normalVelocity = Mathf.Max(
                    normalVelocity - surfaceGravity * gravityBoost * Time.fixedDeltaTime,
                    -maxFallSpeed * gravityBoost);
                jump_y = Mathf.Max(0f, normalVelocity);
            }
            else
            {
                normalVelocity = Mathf.Max(normalVelocity - surfaceGravity * Time.fixedDeltaTime, -maxFallSpeed);
                jump_y = Mathf.Max(0f, normalVelocity);
            }

            // 空中ではコースへ強制引き寄せせず、通常の空中移動を行う。
            // 水平方向は常に右固定にせず、コース接線のX成分（＝直前までの進行方向）を
            // 維持する。従来は Vector2.right * moveSpeed だったため、左向きに進んで
            // いる時に重力反転で空中へ出ると、右向きへ戻されてしまっていた。
            Vector2 airTangent = courseDetector.GetTangent(Gravity_y);
            float airDirX = Mathf.Abs(airTangent.x) > 0.001f
                ? airTangent.x
                : (lastGroundedTangentVelocity.x >= 0f ? 1f : -1f);
            Vector2 airHorizontal = Vector2.right * airDirX * moveSpeed;
            Vector2 airVertical = worldUpDir * normalVelocity;
            MachineRb.linearVelocity = airHorizontal + airVertical;
        }
    }

    private void UpdateMachineAngleFixed()
    {
        float targetAngle = courseDetector.GetTargetAngle(Gravity_y);

        if (VisualTransform != null)
        {
            // 子オブジェクトの見た目だけを滑らかに回転させ、親の物理判定と分離する
            float currentAngle = VisualTransform.localEulerAngles.z;
            float nextAngle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, rotateSpeed * Time.fixedDeltaTime);
            VisualTransform.localRotation = Quaternion.Euler(0f, 0f, nextAngle);

            if (MachinePos.rotation != Quaternion.identity)
                MachinePos.rotation = Quaternion.identity;
        }
        else
        {
            // 見た目分離がない場合はFreezeRotation下のRigidbody2DをMoveRotationで滑らかに回転
            float currentAngle = MachineRb.rotation;
            float nextAngle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, rotateSpeed * Time.fixedDeltaTime);
            MachineRb.MoveRotation(nextAngle);
        }
    }

    private void Respawn()//リスポーン
    {
        MoveOn = true;
        RespawnCount = 0;
        MachinePos.position = new Vector3(RespawnPos.x, RespawnPos.y, 0);
        MachinePos.rotation = Quaternion.identity;

        Transform visualTarget = VisualTransform != null ? VisualTransform : MachinePos;
        visualTarget.localScale = initialVisualScale;
        visualTarget.localRotation = Quaternion.identity;

        // Rigidbody2Dの速度をリセット
        MachineRb.linearVelocity = Vector2.zero;
        MachineRb.angularVelocity = 0f;
        MachineRb.gravityScale = 0f;

        // ジャンプ・空中状態をリセット
        jump_y = 0f;
        jump_move = 0;
        jump_count = 0;
        normalVelocity = 0f;
        detachTimer = 0f;
        wasGroundedOnCourse = false;
        lastGroundedTangentVelocity = Vector2.zero;
        JUMP = true;

        GRAVITY_CTR = RespawnGravity;
        Gravity_y = 1;

        if (courseDetector != null)
        {
            courseDetector.ResetState(Gravity_y);
            // 進行方向のキャッシュはリスポーン時のみ初期化する（重力反転時は維持）
            courseDetector.ResetForwardDirection();
        }

        Boost_Gage = Boost_Max;
        Speed = 0f;
        Boost = 0f;
        hp = hpmax;
        MachineColor = Color.green;
    }

    private void Jump()//ジャンプ（LinearVelocity方式）
    {
        MachineColor = BoostColor;
        // 2段ジャンプの消費（従来通り：空中でもう一度押すとJUMPが切れる）
        if (jump_move != 0)
            JUMP = false;
        jump_move = 2;
        jump_count = 0;

        // ジャンプ方向：接地中はコース表面の法線、空中では重力と逆向き
        Vector2 jumpUp = (courseDetector != null && courseDetector.IsGrounded)
            ? courseDetector.SmoothedNormal.normalized
            : (Gravity_y >= 0 ? Vector2.up : Vector2.down);
        if (jumpUp.sqrMagnitude < 0.0001f)
            jumpUp = Gravity_y >= 0 ? Vector2.up : Vector2.down;

        // 現在の速度のジャンプ方向成分だけを jumpPower に置き換え、LinearVelocityへ直接代入する
        Vector2 vel = MachineRb.linearVelocity;
        float upSpeed = Vector2.Dot(vel, jumpUp);
        MachineRb.linearVelocity = vel - jumpUp * upSpeed + jumpUp * jumpPower;

        // FixedUpdate側の空中合成（worldUpDir × normalVelocity）と状態を揃える
        Vector2 worldUpDir = Gravity_y >= 0 ? Vector2.up : Vector2.down;
        normalVelocity = jumpPower * Vector2.Dot(jumpUp, worldUpDir);
        jump_y = Mathf.Max(0f, normalVelocity);
        detachTimer = 0.06f;
    }

    private void GRAVITY()//重力反転
    {
        Debug.Log("重力反転！");
        AudioManager.Instance?.PlayGravity();
        MachineColor = GravityColor;
        JUMP = false;
        jump_move = 0;
        jump_count = 0;
        jump_y = 0f;

        Gravity_y *= -1;

        // 見た目の上下反転は「ワールド空間で上下（Y方向）だけ」を反転させる。
        // localScale.y を無条件に反転すると、機体が180度回転して左向きに
        // 進んでいる状態ではワールドのX方向まで反転して見える。
        // 反転後の目標の上方向（新しい重力と逆向き）と、現在の見た目の
        // ワールド上方向を比べ、食い違う場合だけ localScale.y を反転する。
        Transform visualTarget = VisualTransform != null ? VisualTransform : MachinePos;
        Vector3 scale = visualTarget.localScale;
        float visualAngleRad = visualTarget.localEulerAngles.z * Mathf.Deg2Rad;
        float scaleYSign = scale.y >= 0f ? 1f : -1f;
        Vector2 currentWorldUp = new Vector2(
            -Mathf.Sin(visualAngleRad) * scaleYSign,
            Mathf.Cos(visualAngleRad) * scaleYSign);
        Vector2 desiredWorldUp = Gravity_y >= 0 ? Vector2.up : Vector2.down;
        if (Vector2.Dot(currentWorldUp, desiredWorldUp) < 0f)
        {
            visualTarget.localScale = new Vector3(scale.x, -scale.y, scale.z);
        }
        // 重力反転直後は現在のコースから切り離し、反対側への瞬間移動を防ぐ
        detachTimer = gravityFlipDetachTime;
        normalVelocity = 0f;
        wasGroundedOnCourse = false;

        if (courseDetector != null)
            courseDetector.ResetState(Gravity_y);
    }

    private void BOOST()//ブースト
    {
        Debug.Log("ブースト！");
        MachineColor = BoostColor;
        Boost = SpeedMax * 1f;
    }

    private void Reset()//リセット
    {
        isGoal = false;
        if (GoalUI != null) GoalUI.SetActive(false);
        if (goalTimeEvaluator != null) goalTimeEvaluator.ResetTimer();
        MachinePos.position = new Vector3(RespawnPos_First.x, RespawnPos_First.y, 0);
        RespawnPos = new Vector2(MachinePos.position.x, MachinePos.position.y);
        RespawnGravity = false;
        Respawn();
    }

    private void OnCollisionEnter2D(Collision2D other)
    {
        if (other.gameObject.CompareTag("Goal"))
        {
            Goal();
            return;
        }

        if (JUMP == false)
        {
            JUMP = true;
            jump_move = 0;
            jump_count = 0;
        }

        if (other.gameObject.CompareTag("Wall"))
        {
            AudioManager.Instance?.PlayCollision();
            Debug.Log("障害物激突");
            MachineColor = BoostColor;
            hp -= damage;
            Speed -= SpeedMax * 0.5f;
            if (other.gameObject.layer == 3)
                Destroy(other.gameObject);
            MachineColor = DamageColor;
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Boost"))
        {
            BOOST();
        }
        else if (other.CompareTag("Gravity"))
        {
            GRAVITY();
        }
        else if (other.CompareTag("GravityGate"))
        {
            Debug.Log("重力操作切替");
            float a = (Speed + Boost > 0) ? 5.4f : -5.4f;
            Vector3 gateForward = (courseDetector != null && courseDetector.IsGrounded)
                ? (Vector3)courseDetector.GetTangent(Gravity_y)
                : Vector3.right;
            MachinePos.position += gateForward * a;
            GRAVITY_CTR = !GRAVITY_CTR;
            MachineColor = new Color(1, 1, 0, 1);
        }
        else if (other.CompareTag("CheckPoint"))
        {
            Debug.Log("チェックポイント！");
            RespawnPos = new Vector2(MachinePos.position.x, MachinePos.position.y);
            MachineColor = Color.green;
            RespawnGravity = GRAVITY_CTR;
        }
        else if (other.CompareTag("Death"))
        {
            Debug.Log("ﾀﾋ");
            hp = 0;
        }
        else if (other.CompareTag("Goal"))
        {
            Goal();
        }
    }

    private void Goal()
    {
        if (isGoal) return;
        isGoal = true;
        MoveOn = false;
        MachineRb.linearVelocity = Vector2.zero;
        MachineRb.angularVelocity = 0f;
        Debug.Log("ゴール！");
        if (goalTimeEvaluator != null)
        {
            goalTimeEvaluator.StopAndEvaluate();
        }
        if (GoalUI != null)
        {
            GoalUI.SetActive(true);
        }
    }
}
