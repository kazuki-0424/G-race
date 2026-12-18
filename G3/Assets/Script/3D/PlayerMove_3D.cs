using JetBrains.Annotations;
using System.Security.Cryptography;
using Unity.Cinemachine;
using Unity.XR.Oculus.Input;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent (typeof(Rigidbody))]
public class PlayerMove_3D : MonoBehaviour
{

    [Header("移動系")]
    [SerializeField] bool OnMove = true;
    [SerializeField] float speedBuf = 0.02f;
    [SerializeField] float moveSpeed = 3f;
    [SerializeField] float turnSpeed = 100f;
    private Rigidbody rb;
    private Transform MachinePos;

    [Space]
    [SerializeField] public float boost = 0f;
    [SerializeField] public float speed = 1f;
    [SerializeField] public float maxspeed = 5;

    [Header("ドリフト系の変数")]
    bool isDriftingInput;
    [SerializeField] bool isDrifting = false;
    [SerializeField] public float DriftSpeedDebuf = 0;
    [SerializeField] float DriftSpeedMax= 0;
    [SerializeField] int DriftCount = 0;
    [SerializeField] int DriftCount_Low = 60;

    [Header("重力系")]
    [SerializeField] GravityController Gravity;
    [SerializeField] bool IsGravityCTR = false;

    [Header("ジャンプ系コード")]
    [SerializeField] bool JUMP = true;
    [SerializeField] int jump_move = 0;
    [SerializeField] int jump_count = 0;
    [SerializeField] float jump_y = 0;
    [SerializeField] float jump_buf = 2000;
    
    [Header("カメラ操作")]
    [SerializeField] CinemachineFollow CinemaFollow;
    [SerializeField] CinemachineRotationComposer Rotator;
    [SerializeField] float[] Cameratargets;

    [Header("リセット用の変数")]
    [SerializeField] Vector3 InitTrans;

    [Header("ゲージの変数")]
    [SerializeField] public int HP = 100;
    [SerializeField] public int MaxHP = 100;
    [SerializeField] public float BoostGage = 100;
    [SerializeField] public float MaxBoost = 100;


    [Header("SE")]
    [SerializeField] AudioSource WalkSE;
    [SerializeField] AudioSource SE;
    [SerializeField] AudioClip[] SE_clip;

    [Header("エフェクト管理")]
    [SerializeField] Transform FlameSize;
    [SerializeField] Transform FlareSize;
    [SerializeField] Transform[] WheelEffects;
    [SerializeField] int MAXWE = 60;
    [SerializeField] int WE = 0;//車輪エフェクトの大きさ変更用

    void Start()
    {
        // VSyncをオフにする
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;

        MachinePos = GetComponent<Transform>();
        rb = GetComponent<Rigidbody>();if (PlayerData.Change)
        {

            MachinePos.position = PlayerData.ChangePosition;
            MachinePos.rotation = PlayerData.ChangeRotation;
            MachinePos.localScale = PlayerData.ChangeScale;

            if (rb != null)
            {
                rb.position = PlayerData.ChangePosition;
                rb.linearVelocity = Vector3.zero;
            }

            if (PlayerData.ChangeGravity)
            {
                GRAVITY();
            }
            IsGravityCTR = PlayerData.ChangeGravityControll;
            PlayerData.Change = false;


            Debug.Log("座標変更完了！");
            Debug.Log("設定座標：" + PlayerData.ChangePosition);
            Debug.Log("現在座標：" + MachinePos.position);
        }
        IsGravityCTR = false;
        //CinemaFollow.FollowOffset.y = 2;
        //Rotator.TargetOffset.y = 1;
        Cameratargets = new float[2];
        Cameratargets[0] = CinemaFollow.FollowOffset.y;
        Cameratargets[1] = Rotator.TargetOffset.y;
    }

    void Update()
    {
        //if (OnMove) Move();
        if (FlameSize != null && FlareSize != null)
        {
            if (speed != 0)
            {
                FlameSize.localScale = new Vector3(
                    (speed-DriftSpeedDebuf) / maxspeed + boost / maxspeed + 0.2f,
                    (speed-DriftSpeedDebuf) / maxspeed + boost / maxspeed + 0.2f,
                    (speed - DriftSpeedDebuf) / maxspeed + boost / maxspeed + 0.2f);
                FlareSize.localScale = new Vector3(
                    FlameSize.localScale.x / 2,
                    FlameSize.localScale.y / 2,
                    FlameSize.localScale.z / 2);
            }
            else
            {
                FlameSize.localScale = new Vector3(0, 0, 0);
                FlareSize.localScale = new Vector3(0, 0, 0);
            }
            if (WheelEffects != null)
            {
                for (int i = 0; i < WheelEffects.Length; i++)
                {
                    WheelEffects[i].localScale = new Vector3(
                        (float)(MAXWE + WE) / 60, (float)(MAXWE + WE) / 60, (float)(MAXWE + WE) / 60);
                }
            }
        }
    }

    private void FixedUpdate()
    {
        if (OnMove) Move();
    }

    private void Move()
    {
        if (WE != 0) WE -= 2;
        if (WalkSE != null)
            WalkSE.volume = (speed + boost - DriftSpeedDebuf) / maxspeed / 2;
        if (BoostGage < MaxBoost)
            BoostGage += 0.2f;

        if (Input.GetKeyDown(KeyCode.Q) && BoostGage >= 40)
        {
            SEplay(0);
            BoostGage -= 40;
            boost += 5;
        }

        isDriftingInput = Input.GetKey(KeyCode.LeftShift);
        // 入力
        float turn = Input.GetAxis("Horizontal");
        isDrifting = isDriftingInput;

        // 回転（ドリフトで強化）
        float turnPower = isDrifting ? turnSpeed * 1.5f : turnSpeed;
        rb.MoveRotation(rb.rotation * Quaternion.Euler(0, turn * turnPower * Time.fixedDeltaTime, 0));

        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.D))
        {
            if (speed > maxspeed * 0.4f)
            {
                if (isDrifting)
                {
                    DriftSpeedMax = maxspeed * 0.3f;
                }
                else
                {
                    DriftSpeedMax = maxspeed * 0.2f;
                }
            }
            if (isDrifting) DriftCount++;
            if (DriftSpeedDebuf < DriftSpeedMax)
                DriftSpeedDebuf += speedBuf;
            if (DriftSpeedDebuf > DriftSpeedMax)
                DriftSpeedDebuf = DriftSpeedMax;
        }
        else
        {
            if (DriftCount != 0)
            {
                if (DriftCount > DriftCount_Low)
                {
                    SEplay(0);
                    boost = (float)DriftCount / DriftCount_Low * 2;
                }
                DriftCount = 0;
            }
            if (DriftSpeedDebuf != 0f)
                DriftSpeedDebuf = DriftSpeedDebuf * 0.8f;
            if (DriftSpeedDebuf < 0.001)
                DriftSpeedDebuf = 0f;
        }

        if (boost > 0f)
        {
            boost -= speedBuf * 10;
            if (boost < 0.0001f)
                boost = 0;
        }

        // ===== 速度計算 =====
        float currentSpeed = moveSpeed * (speed + boost - DriftSpeedDebuf);

        if (Input.GetKey(KeyCode.S))
        {
            if (speed > 0)
                speed = 0;
            if (speed > -maxspeed * 0.5f) speed -= speedBuf * 0.5f;
        }
        else if (Input.GetKey(KeyCode.W))
        {
            if (speed < 0)
                speed = 0;
            if (speed < maxspeed)
            {
                speed += speedBuf;
            }
        }
        else
        {

            if (speed != 0f)
            {
                speed = speed * 0.95f;
                if (speed <= speedBuf && -speedBuf * 0.5f <= speed)
                    speed = 0f;
            }
        }

        Vector3 forwardVel = transform.forward * currentSpeed;

        // 横滑り
        Vector3 sideVel = transform.right * Vector3.Dot(rb.linearVelocity, transform.right);
        float grip = isDrifting ? 0.3f : 0f;

        // Y保持
        float yVel = (rb.linearVelocity.y + jump_y);

        Vector3 newVel = forwardVel + sideVel * grip;
        newVel.y = yVel;

        rb.linearVelocity = newVel;

        rb.angularVelocity = Vector3.zero;
        if (Input.GetKeyDown(KeyCode.R))
        {
            rb.position = InitTrans;
            rb.linearVelocity = new Vector3(0, 0, 0);
            MachinePos.rotation = Quaternion.identity;
        }
        else if (Input.GetKeyDown(KeyCode.Space)&&BoostGage>10)
        {
            WE = MAXWE * 2;
            if (IsGravityCTR)
            {
                GRAVITY();
            }
            else if (JUMP)
            {
                //2段ジャンプ
                if (jump_move != 0)
                    JUMP = false;
                //1段ジャンプ
                //JUMP = false;
                BoostGage -= 10;
                jump_move = 1;
                jump_count = 0;
                jump_y = (Gravity.GravityDirection.y * Gravity.GravityPower) / (jump_buf/-40);
            }
        }
        if (jump_move == 1)
        {
            jump_count++;
            float j = 0;
            if (Input.GetKey(KeyCode.Space))
            {
                j = 1f;
            }
            else
            {
                j = 3f;
            }
            jump_y += (Gravity.GravityDirection.y * Gravity.GravityPower) / (jump_buf * -j);
            if (jump_count == 25)
            {
                jump_count = 0;
                jump_move = 2;
            }
        }
        if (jump_move != 1 && jump_y != 0)
        {
            jump_y = jump_y * 0.5f;
            if (jump_y < 0.001 &&
                jump_y > -0.001)
            {
                jump_y = 0;
            }
        }
        if (CinemaFollow.FollowOffset.y != Cameratargets[0])
        {
            if (CinemaFollow.FollowOffset.y < Cameratargets[0])
                CinemaFollow.FollowOffset.y += 0.05f;
            else if (CinemaFollow.FollowOffset.y > Cameratargets[0])
                CinemaFollow.FollowOffset.y -= 0.05f;
            if (CinemaFollow.FollowOffset.y < Cameratargets[0] + 0.1f &&
                CinemaFollow.FollowOffset.y > Cameratargets[0] - 0.1f)
                CinemaFollow.FollowOffset.y = Cameratargets[0];
        }
        if (Rotator.TargetOffset.y != Cameratargets[1])
        {
            if (Rotator.TargetOffset.y < Cameratargets[1])
                Rotator.TargetOffset.y += 0.05f;
            else if (Rotator.TargetOffset.y > Cameratargets[1])
                Rotator.TargetOffset.y -= 0.05f;
            if (Rotator.TargetOffset.y < Cameratargets[1] + 0.1f &&
                Rotator.TargetOffset.y > Cameratargets[1] - 0.1f)
                Rotator.TargetOffset.y = Cameratargets[1];
        }
    }

    public void SEplay(int a)
    {
        SE.PlayOneShot(SE_clip[a]);
    }

    void GRAVITY()
    {
        Debug.Log("重力反転！");
        SEplay(1);
        Gravity.ReverseGravity();
        MachinePos.localScale = 
            new Vector3(MachinePos.localScale.x, -MachinePos.localScale.y, MachinePos.localScale.z);
        BoostGage -= 10;
        // FollowOffset・TargetOffsetを変更
        for (int i = 0; i < Cameratargets.Length; i++)
        {
            Cameratargets[i] = -Cameratargets[i];
        }
    }

    void OnTriggerEnter(Collider collision)
    {
        if (collision.CompareTag("Boost"))
        {
            boost += maxspeed * 2f;
        }
        else if (collision.CompareTag("Gravity"))
        {
            GRAVITY();
        }
        else if (collision.CompareTag("GravityGate"))
        {
            Debug.Log("重力コントロール変更");
            IsGravityCTR = !IsGravityCTR;
        }
        else if (collision.gameObject.tag == "Wall")
        {
            Debug.Log("ダメージ！");
            SEplay(2);
            Destroy(collision.gameObject);
            speed -= maxspeed * 0.5f;
            HP -= 30;
        }
        else if (collision.gameObject.tag == "DimentionGate")
        {
            DimentionChange a = collision.GetComponent<DimentionChange>();
            a.Dimension();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (jump_move != 0)
        {
            JUMP = true;
            jump_move = 0;
            jump_count = 0;
            jump_y = 0;
        }
    }
}