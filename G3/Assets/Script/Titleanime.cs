using UnityEngine;

public class Titleanime : MonoBehaviour
{
    [Header("HoberRacerの移動設定")]
    [SerializeField] private Transform HoberRacer;  // 空でも、このスクリプトを付けたオブジェクトを使う
    [SerializeField] private float MoveSpeed = 3f;  // 移動速度

    [Header("表示設定")]
    [SerializeField] private float displayZ = -0.5f; // 背景よりカメラ側に置く
    [SerializeField] private int sortingOrder = 10;  // 背景より前に描く

    // ルート1: 下段を左→右
    // ルート2: 上段を右→左（画像だけ左右反転）
    private Vector3 _startPosBottom;
    private Vector3 _endPosBottom;
    private Vector3 _startPosTop;
    private Vector3 _endPosTop;

    private SpriteRenderer _spriteRenderer;
    private int _phase;

    private void Awake()
    {
        if (HoberRacer == null)
        {
            HoberRacer = transform;
        }

        _spriteRenderer = HoberRacer.GetComponent<SpriteRenderer>();
        if (_spriteRenderer == null)
        {
            Debug.LogError("[Titleanime] HoberRacerにSpriteRendererがありません。");
            enabled = false;
            return;
        }

        _startPosBottom = new Vector3(-10f, -2f, displayZ);
        _endPosBottom = new Vector3(10f, -2f, displayZ);
        _startPosTop = new Vector3(10f, 0f, displayZ);
        _endPosTop = new Vector3(-10f, 0f, displayZ);
    }

    private void Start()
    {
        if (_spriteRenderer == null) return;

        HoberRacer.gameObject.SetActive(true);
        _spriteRenderer.enabled = true;
        _spriteRenderer.sortingOrder = sortingOrder;

        Color color = _spriteRenderer.color;
        color.a = 1f;
        _spriteRenderer.color = color;

        // 180度回転で上下まで逆にならないよう、回転は戻して左右反転で向きを変える
        HoberRacer.rotation = Quaternion.identity;
        _spriteRenderer.flipX = false;
        HoberRacer.position = _startPosBottom;
        _phase = 0;
    }

    private void Update()
    {
        if (_spriteRenderer == null) return;

        if (_phase == 0)
        {
            MoveTowards(_endPosBottom);
            if (Vector3.Distance(HoberRacer.position, _endPosBottom) < 0.05f)
            {
                HoberRacer.position = _startPosTop;
                _spriteRenderer.flipX = true;
                _phase = 1;
            }
        }
        else
        {
            MoveTowards(_endPosTop);
            if (Vector3.Distance(HoberRacer.position, _endPosTop) < 0.05f)
            {
                HoberRacer.position = _startPosBottom;
                _spriteRenderer.flipX = false;
                _phase = 0;
            }
        }
    }

    private void MoveTowards(Vector3 target)
    {
        HoberRacer.position = Vector3.MoveTowards(
            HoberRacer.position,
            target,
            MoveSpeed * Time.deltaTime
        );
    }
}
