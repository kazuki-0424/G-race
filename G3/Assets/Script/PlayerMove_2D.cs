using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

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
    [SerializeField] float maxFallSpeed = 30f;
    [SerializeField] float groundStickSpeed = 2.5f;
    [Tooltip("高速走行時に地面へ吸着する強さの増加係数（|速度|×この値をgroundStickSpeedに加算）")]
    [SerializeField] float speedStickFactor = 0.6f;
    [Tooltip("空中で落下重力を強める最大倍率（最高速時にこの倍率、停止時は1倍）")]
    [SerializeField] float airborneGravityBoostMax = 3f;
    [SerializeField] float gravityFlipDetachTime = 0.1f;

    [Header("エフェクト(色系)")]
    [SerializeField] SpriteRenderer MachineRenderer;
    [SerializeField] Color MachineColor = Color.white;
    [SerializeField] Color GravityColor = Color.cyan;
    [SerializeField] Color BoostColor = Color.yellow;
    [SerializeField] Color DamageColor = Color.red;

    [Header("アクションキー（重力反転）")]
    [SerializeField] KeyCode actionKey = KeyCode.LeftShift;
    [SerializeField] KeyCode altActionKey = KeyCode.Space;
    [SerializeField] bool courseRelativeJump;
    [SerializeField, Min(0f)] float courseJumpSpeed = 12f;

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
    private int respawnGravitySign = 1;
    private Vector2 respawnForward = Vector2.right;
    private Vector2 respawnNormal;
    private Collider2D respawnSurface;
    private bool checkpointPending;
    private readonly List<Collider2D> spawnOverlaps = new();
    private readonly HashSet<Collider2D> ignoredSpawnGravityTriggers = new();
    private readonly CourseJump2D courseJump = new();
    private bool jumpRequested;
    private bool freeJumpMomentum;
    private Collider2D jumpLanding;
    private Vector2 jumpLandingPosition;
    private Vector2 jumpForward;
    private Vector2 jumpNormal;
    [Tooltip("重力の強さ（下向きがマイナス）。重力は (0, Gravity * G_On, 0) の速度としてスクリプトで再現する")]
    public float Gravity = -30f;
    [Tooltip("重力反転の状態（1 = 通常、-1 = 反転中）。Start時は必ず1")]
    public int G_On = 1;
    [SerializeField] bool GRAVITY_CTR;

    [Header("ゴール用")]
    [SerializeField] bool isGoal = false;
    [SerializeField] GameObject GoalUI;
    [SerializeField] GoalTimeEvaluator goalTimeEvaluator;
    [SerializeField] GameSceneManager gameSceneManager;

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
        G_On = 1; // 重力反転の状態は開始時必ず通常（1）
        if (goalTimeEvaluator == null)
        {
            goalTimeEvaluator = FindFirstObjectByType<GoalTimeEvaluator>();
        }
        if (gameSceneManager == null)
        {
            gameSceneManager = FindFirstObjectByType<GameSceneManager>();
        }
        RespawnPos_First = new Vector2(MachinePos.position.x, MachinePos.position.y);
        Reset();
    }

    void Update()
    {
        if (isGoal) return;
        CaptureCheckpoint();

        // スクリプトで再現する重力（Rigidbody2DのgravityScaleは使わない）
        if (!courseRelativeJump)
            ApplyScriptGravity(Time.deltaTime);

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

    // 重力の再現：Rigidbody2DのUseGravity（gravityScale）は使わず、
    // 重力ベクトル (0, Gravity * G_On, 0) を LinearVelocity のY成分へ毎フレーム加算し、
    // 疑似的に機体の下方向（重力方向）へ常に力を加える。
    // FixedUpdate側の空中移動は、この速度の上下成分を取り出して合成する。
    private void ApplyScriptGravity(float deltaTime)
    {
        if (MachineRb == null) return;
        if (!MoveOn || isGoal) return;

        // 空中（接地していない間）は重力を強める（カーブ高速時の浮き対策）
        float boost = 1f;
        if (courseDetector != null && !courseDetector.IsGrounded && detachTimer <= 0f)
        {
            float speedRatio = Mathf.Clamp01(Mathf.Abs(Speed + Boost) / Mathf.Max(1f, SpeedMax));
            boost = Mathf.Lerp(1f, airborneGravityBoostMax, speedRatio);
        }

        Vector2 vel = MachineRb.linearVelocity;
        vel.y += Gravity * G_On * boost * deltaTime;
        float fallCap = maxFallSpeed * boost;
        vel.y = Mathf.Clamp(vel.y, -fallCap, fallCap);
        MachineRb.linearVelocity = vel;
    }

    private void FixedUpdate()
    {
        if (MachineRb == null) return;
        CaptureCheckpoint();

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

        if (jumpLanding != null)
        {
            if ((MachineRb.position - jumpLandingPosition).sqrMagnitude < .16f)
                courseDetector.ResumeFollowing(jumpLanding, jumpNormal, jumpForward);
            jumpLanding = null;
        }

        if (jumpRequested)
        {
            jumpRequested = false;
            if (courseDetector.IsGrounded && detachTimer <= 0f && !courseJump.Active)
            {
                freeJumpMomentum = false;
                if (!courseJump.Begin(courseDetector.GroundCollider, MachineRb.position,
                        courseDetector.SurfaceNormal, courseDetector.GetTangent(G_On), courseJumpSpeed))
                {
                    MachineRb.linearVelocity = courseDetector.GetTangent(G_On) * (Speed + Boost) +
                        courseDetector.SurfaceNormal * courseJumpSpeed;
                    courseDetector.ResetState(G_On);
                    detachTimer = .06f;
                    freeJumpMomentum = true;
                }
                else
                {
                    courseDetector.ResetState(G_On);
                }
            }
        }
        if (courseJump.Active)
        {
            wasGroundedOnCourse = false;
            if (courseJump.Advance(Speed + Boost, Mathf.Abs(Gravity), Time.fixedDeltaTime,
                    out var target, out jumpForward, out jumpNormal, out var velocity, out jumpLanding))
            {
                jumpLandingPosition = target;
                MachineRb.MovePosition(target);
                UpdateMachineAngleFixed(Mathf.Atan2(jumpForward.y, jumpForward.x) * Mathf.Rad2Deg);
                return;
            }
            MachineRb.linearVelocity = velocity;
            courseDetector.ResetState(G_On);
            freeJumpMomentum = true;
            detachTimer = Mathf.Max(detachTimer, .06f);
        }
        if (courseRelativeJump && !courseDetector.IsGrounded)
            ApplyScriptGravity(Time.fixedDeltaTime);

        bool suppressGroundSnap = detachTimer > 0f || (!courseRelativeJump && normalVelocity > .5f);

        courseDetector.UpdateDetection(
            machineCollider,
            MachinePos,
            G_On,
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

        // 重力反転（LeftShift / Space対応）
        bool actionDown = Input.GetKeyDown(actionKey) || Input.GetKeyDown(altActionKey);

        if (courseRelativeJump)
        {
            if (Input.GetKeyDown(actionKey) && GRAVITY_CTR)
                GRAVITY();
            if (Input.GetKeyDown(altActionKey))
                jumpRequested = true;
        }
        else if (actionDown && GRAVITY_CTR)
        {
            GRAVITY();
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
        Vector2 worldGravityDir = G_On >= 0 ? Vector2.down : Vector2.up;
        Vector2 worldUpDir = -worldGravityDir;
        float moveSpeed = Speed + Boost;

        if (courseDetector.IsGrounded)
        {
            freeJumpMomentum = false;
            // 着地した瞬間は、進行方向を着地時の実際の速度に合わせる。
            // 天井面から落下して床に着地した時に、機体だけ左向き（進行方向と逆）に
            // なる不具合の対策。後退中（moveSpeed < 0）は向きと速度が逆で正常なので対象外。
            if (!wasGroundedOnCourse && moveSpeed >= 0f)
            {
                courseDetector.AlignForwardToVelocity(MachineRb.linearVelocity);
            }

            Vector2 tangent = courseDetector.GetTangent(G_On);
            Vector2 normal = courseDetector.SmoothedNormal;

            normalVelocity = 0f;

            Vector2 tangentVel = tangent * moveSpeed;
            // 段差や曲面で浮きすぎないよう法線方向へ接地補助する。
            // 高速になるほど吸着を強くし、カーブで速度を上げても地面から離れないようにする
            float stickSpeed = groundStickSpeed + Mathf.Abs(moveSpeed) * speedStickFactor;
            Vector2 stickVel = -normal * stickSpeed;

            MachineRb.linearVelocity = tangentVel + stickVel;
            lastGroundedTangentVelocity = tangentVel;
        }
        else if (!freeJumpMomentum)
        {
            // 重力そのものは Update の ApplyScriptGravity() が LinearVelocity へ
            // 加算済みなので、ここでは現在の速度の上下成分を取り出して使う。
            // （以前ここで行っていた surfaceGravity による積算は廃止）
            normalVelocity = Vector2.Dot(MachineRb.linearVelocity, worldUpDir);

            // コース端から飛び出した直後は斜面の勢いを引き継いで自然な放物線を描く
            if (wasGroundedOnCourse && detachTimer <= 0f)
            {
                normalVelocity = Vector2.Dot(lastGroundedTangentVelocity, worldUpDir);
            }

            // 空中ではコースへ強制引き寄せせず、通常の空中移動を行う。
            // 水平方向は常に右固定にせず、コース接線のX成分（＝直前までの進行方向）を
            // 維持する。従来は Vector2.right * moveSpeed だったため、左向きに進んで
            // いる時に重力反転で空中へ出ると、右向きへ戻されてしまっていた。
            Vector2 airTangent = courseDetector.GetTangent(G_On);
            float airDirX = Mathf.Abs(airTangent.x) > 0.001f
                ? airTangent.x
                : (lastGroundedTangentVelocity.x >= 0f ? 1f : -1f);
            Vector2 airHorizontal = Vector2.right * airDirX * moveSpeed;
            Vector2 airVertical = worldUpDir * normalVelocity;
            MachineRb.linearVelocity = airHorizontal + airVertical;
        }
    }

    private void UpdateMachineAngleFixed(float? jumpAngle = null)
    {
        float targetAngle = jumpAngle ?? courseDetector.GetTargetAngle(G_On);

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
        courseJump.Cancel();
        jumpLanding = null;
        jumpRequested = false;
        freeJumpMomentum = false;
        MoveOn = true;
        RespawnCount = 0;
        MachinePos.position = new Vector3(RespawnPos.x, RespawnPos.y, 0);
        MachinePos.rotation = Quaternion.identity;
        MachineRb.position = RespawnPos;
        MachineRb.rotation = 0f;
        checkpointPending = false;

        Transform visualTarget = VisualTransform != null ? VisualTransform : MachinePos;
        G_On = respawnGravitySign;
        var spawnScale = initialVisualScale;
        spawnScale.y *= G_On;
        visualTarget.localScale = spawnScale;
        visualTarget.localRotation = Quaternion.identity;

        // Rigidbody2Dの速度をリセット
        MachineRb.linearVelocity = Vector2.zero;
        MachineRb.angularVelocity = 0f;
        MachineRb.gravityScale = 0f;

        // 空中状態をリセット
        normalVelocity = 0f;
        detachTimer = 0f;
        wasGroundedOnCourse = false;
        lastGroundedTangentVelocity = Vector2.zero;

        GRAVITY_CTR = RespawnGravity;

        if (courseDetector != null)
        {
            courseDetector.ResetState(G_On);
            // 進行方向のキャッシュはリスポーン時のみ初期化する（重力反転時は維持）
            courseDetector.ResetForwardDirection(respawnForward);
            if (respawnSurface != null && respawnSurface.isActiveAndEnabled)
                courseDetector.ResumeFollowing(respawnSurface, respawnNormal, respawnForward);
        }
        ignoredSpawnGravityTriggers.Clear();
        if (machineCollider != null)
        {
            Physics2D.SyncTransforms();
            machineCollider.Overlap(new ContactFilter2D { useTriggers = true }, spawnOverlaps);
            foreach (var overlap in spawnOverlaps)
            {
                if (overlap.isTrigger && (overlap.CompareTag("Gravity") || overlap.CompareTag("GravityGate")))
                    ignoredSpawnGravityTriggers.Add(overlap);
            }
        }

        Boost_Gage = Boost_Max;
        Speed = 0f;
        Boost = 0f;
        hp = hpmax;
        MachineColor = Color.green;
    }

    private void GRAVITY()//重力反転
    {
        if (courseJump.Active || jumpLanding != null)
        {
            courseJump.Cancel();
            jumpLanding = null;
            freeJumpMomentum = true;
        }
        Debug.Log("重力反転！");
        AudioManager.Instance?.PlayGravity();
        MachineColor = GravityColor;

        // 重力反転：状態 G_On と、機体サイズのYを -1 する
        G_On *= -1;
        Transform visualTarget = VisualTransform != null ? VisualTransform : MachinePos;
        Vector3 scale = visualTarget.localScale;
        visualTarget.localScale = new Vector3(scale.x, -scale.y, scale.z);

        // 重力反転直後は現在のコースから切り離し、反対側への瞬間移動を防ぐ
        detachTimer = gravityFlipDetachTime;
        normalVelocity = 0f;
        wasGroundedOnCourse = false;

        if (courseDetector != null)
            courseDetector.ResetState(G_On);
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
        respawnGravitySign = 1;
        respawnForward = Vector2.right;
        respawnSurface = null;
        Respawn();
    }

    private void OnCollisionEnter2D(Collision2D other)
    {
        if (other.gameObject.CompareTag("Goal"))
        {
            Goal();
            return;
        }

        if (other.gameObject.CompareTag("Wall"))
        {
            if (courseJump.Active || jumpLanding != null)
            {
                courseJump.Cancel();
                jumpLanding = null;
                courseDetector.ResetState(G_On);
                freeJumpMomentum = true;
            }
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
        if (ignoredSpawnGravityTriggers.Contains(other)) return;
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
            float a = Mathf.Sign(Speed + Boost) * 5.4f;
            Vector2 gateForward = (courseDetector != null && courseDetector.IsGrounded)
                ? courseDetector.GetTangent(G_On)
                : Vector2.right;
            if (Mathf.Abs(Speed + Boost) > .001f && !courseJump.Active && jumpLanding == null)
                MachineRb.position += gateForward * a;
            GRAVITY_CTR = !GRAVITY_CTR;
            MachineColor = new Color(1, 1, 0, 1);
        }
        else if (other.CompareTag("CheckPoint"))
        {
            Debug.Log("チェックポイント！");
            MachineColor = Color.green;
            checkpointPending = true;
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

    private void OnTriggerExit2D(Collider2D other) => ignoredSpawnGravityTriggers.Remove(other);

    private void CaptureCheckpoint()
    {
        if (!checkpointPending) return;
        checkpointPending = false;
        RespawnPos = MachineRb.position;
        RespawnGravity = GRAVITY_CTR;
        respawnGravitySign = G_On;
        respawnForward = courseJump.Active || jumpLanding != null
            ? jumpForward : courseDetector.GetTangent(G_On);
        respawnSurface = courseDetector.GroundCollider;
        respawnNormal = courseDetector.SurfaceNormal;
    }

    private void Goal()
    {
        if (isGoal) return;
        isGoal = true;
        courseJump.Cancel();
        jumpLanding = null;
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
        if (gameSceneManager != null)
        {
            gameSceneManager.TransitionToResult();
        }
        else
        {
            Debug.LogWarning("GameSceneManagerが見つからないため、Resultシーンへ移行できません。");
        }
    }
}
