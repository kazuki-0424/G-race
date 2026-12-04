using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 制御点から滑らかなカーブ形状（Mesh + PolygonCollider2D）を生成するコンポーネント。
/// WhiteCourseDetector2D の Raycast / 接触判定に対応した厚みのある2Dコースを構築する。
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(PolygonCollider2D))]
public class StageCurve : MonoBehaviour
{
    [Header("カーブ制御点（ローカル2D座標）")]
    [SerializeField] private List<Vector2> controlPoints = new List<Vector2>
    {
        new Vector2(-5f, 0f),
        new Vector2(0f, 1.5f),
        new Vector2(5f, 0f)
    };

    [Header("形状・見た目設定")]
    [Min(0.1f)]
    [SerializeField] private float thickness = 1f;

    [Range(2, 48)]
    [SerializeField] private int segmentsPerSpan = 16;

    [Tooltip("ON: Centripetal Catmull-Rom 曲線 / OFF: 直線ポリライン")]
    [SerializeField] private bool smoothCurve = true;

    [Tooltip("ON: 始点と終点を繋いで閉じたループにする（3点以上）")]
    [SerializeField] private bool closedLoop = false;

    [SerializeField] private Color curveColor = new Color(0.55f, 0.37f, 0.19f, 1f);

    [Tooltip("未設定時はビルトインの Sprites-Default マテリアルを使用します")]
    [SerializeField] private Material customMaterial = null;

    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = 0;

    [NonSerialized] private Mesh _mesh;
    [NonSerialized] private MaterialPropertyBlock _propBlock;

    private MeshFilter _meshFilter;
    private MeshRenderer _meshRenderer;
    private PolygonCollider2D _polygonCollider;

    private static Material _fallbackMaterial;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public List<Vector2> ControlPoints => controlPoints;
    public float Thickness
    {
        get => thickness;
        set { thickness = Mathf.Max(0.1f, value); Rebuild(); }
    }
    public int SegmentsPerSpan
    {
        get => segmentsPerSpan;
        set { segmentsPerSpan = Mathf.Clamp(value, 2, 48); Rebuild(); }
    }
    public bool SmoothCurve
    {
        get => smoothCurve;
        set { smoothCurve = value; Rebuild(); }
    }
    public bool ClosedLoop
    {
        get => closedLoop;
        set { closedLoop = value; Rebuild(); }
    }
    public Color CurveColor
    {
        get => curveColor;
        set { curveColor = value; ApplyVisualColor(); }
    }

    public void Configure(
        IEnumerable<Vector2> localPoints,
        float curveThickness,
        int curveSegments,
        bool isSmooth,
        bool isClosedLoop,
        Color color)
    {
        controlPoints = new List<Vector2>(localPoints);
        thickness = Mathf.Max(0.1f, curveThickness);
        segmentsPerSpan = Mathf.Clamp(curveSegments, 2, 48);
        smoothCurve = isSmooth;
        closedLoop = isClosedLoop;
        curveColor = color;
        Rebuild();
    }

    void Awake()
    {
        CacheComponents();
        Rebuild(_polygonCollider.pathCount == 0);
    }

    void OnEnable()
    {
        CacheComponents();
        Rebuild(_polygonCollider.pathCount == 0);
    }

    void OnValidate()
    {
        thickness = Mathf.Max(0.1f, thickness);
        segmentsPerSpan = Mathf.Clamp(segmentsPerSpan, 2, 48);
        Rebuild(true);
    }

    void OnDestroy()
    {
        if (_mesh != null)
        {
            if (Application.isPlaying)
                Destroy(_mesh);
            else
                DestroyImmediate(_mesh);
        }
    }

    public void Rebuild(bool rebuildCollider = true)
    {
        CacheComponents();

        if (_mesh == null)
        {
            _mesh = new Mesh { name = "StageCurveMesh" };
        }

        if (controlPoints == null || controlPoints.Count < 2)
        {
            _mesh.Clear();
            _meshFilter.sharedMesh = _mesh;
            if (rebuildCollider)
                _polygonCollider.pathCount = 0;
            return;
        }

        bool isClosed = closedLoop && controlPoints.Count >= 3;
        List<Vector2> centerPts = SampleCenterline(controlPoints, segmentsPerSpan, smoothCurve, isClosed);
        if (centerPts.Count < 2)
        {
            _mesh.Clear();
            _meshFilter.sharedMesh = _mesh;
            if (rebuildCollider)
                _polygonCollider.pathCount = 0;
            return;
        }

        BuildRibbonEdges(centerPts, thickness, isClosed, out List<Vector2> upper, out List<Vector2> lower);

        BuildMesh(centerPts, upper, lower, isClosed);
        if (rebuildCollider)
            BuildCollider(centerPts, upper, lower, isClosed);
        EnsureMaterialAndColor();
    }

    private void CacheComponents()
    {
        if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
        if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();
        if (_polygonCollider == null) _polygonCollider = GetComponent<PolygonCollider2D>();
    }

    private void BuildMesh(
        List<Vector2> centerPts,
        List<Vector2> upper,
        List<Vector2> lower,
        bool isClosed)
    {
        int count = centerPts.Count;
        int ringCount = isClosed ? count + 1 : count;

        var vertices = new Vector3[ringCount * 2];
        var normals = new Vector3[ringCount * 2];
        var colors = new Color[ringCount * 2];
        var uvs = new Vector2[ringCount * 2];
        var triangles = new int[(ringCount - 1) * 6];

        float totalLength = 0f;
        for (int i = 0; i < ringCount; i++)
        {
            int idx = i % count;
            if (i > 0)
            {
                int prevIdx = (i - 1) % count;
                totalLength += Vector2.Distance(centerPts[prevIdx], centerPts[idx]);
            }

            int vUpper = i * 2;
            int vLower = i * 2 + 1;

            vertices[vUpper] = new Vector3(upper[idx].x, upper[idx].y, 0f);
            vertices[vLower] = new Vector3(lower[idx].x, lower[idx].y, 0f);

            normals[vUpper] = Vector3.back;
            normals[vLower] = Vector3.back;

            colors[vUpper] = Color.white;
            colors[vLower] = Color.white;

            uvs[vUpper] = new Vector2(totalLength, 1f);
            uvs[vLower] = new Vector2(totalLength, 0f);

            if (i < ringCount - 1)
            {
                int t = i * 6;
                triangles[t + 0] = vUpper;
                triangles[t + 1] = vUpper + 2;
                triangles[t + 2] = vLower;

                triangles[t + 3] = vLower;
                triangles[t + 4] = vUpper + 2;
                triangles[t + 5] = vLower + 2;
            }
        }

        _mesh.Clear();
        _mesh.vertices = vertices;
        _mesh.normals = normals;
        _mesh.colors = colors;
        _mesh.uv = uvs;
        _mesh.triangles = triangles;
        _mesh.RecalculateBounds();

        _meshFilter.sharedMesh = _mesh;
    }

    private void BuildCollider(
        List<Vector2> centerPts,
        List<Vector2> upper,
        List<Vector2> lower,
        bool isClosed)
    {
        List<Vector2> cleanUpper = SanitizeSidePoints(centerPts, upper, isClosed);
        List<Vector2> cleanLower = SanitizeSidePoints(centerPts, lower, isClosed);

        if (cleanUpper.Count < 2 || cleanLower.Count < 2)
        {
            _polygonCollider.pathCount = 0;
            return;
        }

        if (isClosed && cleanUpper.Count >= 3 && cleanLower.Count >= 3)
        {
            _polygonCollider.pathCount = 2;
            _polygonCollider.SetPath(0, cleanUpper.ToArray());
            _polygonCollider.SetPath(1, cleanLower.ToArray());
        }
        else
        {
            var perimeter = new Vector2[cleanUpper.Count + cleanLower.Count];
            for (int i = 0; i < cleanUpper.Count; i++)
                perimeter[i] = cleanUpper[i];
            for (int i = 0; i < cleanLower.Count; i++)
                perimeter[cleanUpper.Count + i] = cleanLower[cleanLower.Count - 1 - i];

            _polygonCollider.pathCount = 1;
            _polygonCollider.SetPath(0, perimeter);
        }
    }

    private void EnsureMaterialAndColor()
    {
        if (customMaterial != null)
        {
            _meshRenderer.sharedMaterial = customMaterial;
        }
        else if (_meshRenderer.sharedMaterial == null)
        {
            _meshRenderer.sharedMaterial = GetDefaultMaterial();
        }

        _meshRenderer.sortingLayerName = sortingLayerName;
        _meshRenderer.sortingOrder = sortingOrder;
        ApplyVisualColor();
    }

    private void ApplyVisualColor()
    {
        CacheComponents();
        if (_meshRenderer == null) return;

        if (_propBlock == null) _propBlock = new MaterialPropertyBlock();
        _meshRenderer.GetPropertyBlock(_propBlock);
        _propBlock.SetColor(ColorId, curveColor);
        _propBlock.SetColor(BaseColorId, curveColor);
        _meshRenderer.SetPropertyBlock(_propBlock);
    }

    private static Material GetDefaultMaterial()
    {
        Material builtin = Resources.GetBuiltinResource<Material>("Sprites-Default.mat");
        if (builtin != null) return builtin;

        if (_fallbackMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader != null)
                _fallbackMaterial = new Material(shader) { name = "StageCurve_Fallback" };
        }
        return _fallbackMaterial;
    }

    // =====================================================================
    // カーブ計算ユーティリティ（Editor プレビューからも共用）
    // =====================================================================

    public static List<Vector2> SampleCenterline(
        IReadOnlyList<Vector2> controlPoints,
        int segmentsPerSpan,
        bool smoothCurve,
        bool closedLoop)
    {
        var result = new List<Vector2>();
        if (controlPoints == null || controlPoints.Count < 2) return result;

        int n = controlPoints.Count;
        bool isClosed = closedLoop && n >= 3;

        if (!smoothCurve || n == 2)
        {
            for (int i = 0; i < n; i++)
                AddIfDistinct(result, controlPoints[i]);
            return result;
        }

        int spans = isClosed ? n : n - 1;
        int steps = Mathf.Max(2, segmentsPerSpan);

        for (int i = 0; i < spans; i++)
        {
            Vector2 p0 = GetControlPoint(controlPoints, i - 1, isClosed);
            Vector2 p1 = GetControlPoint(controlPoints, i, isClosed);
            Vector2 p2 = GetControlPoint(controlPoints, i + 1, isClosed);
            Vector2 p3 = GetControlPoint(controlPoints, i + 2, isClosed);

            for (int s = 0; s < steps; s++)
            {
                float u = s / (float)steps;
                AddIfDistinct(result, EvaluateCentripetalCatmullRom(p0, p1, p2, p3, u));
            }
        }

        if (!isClosed)
            AddIfDistinct(result, controlPoints[n - 1]);

        return result;
    }

    public static void BuildRibbonEdges(
        IReadOnlyList<Vector2> centerPts,
        float thickness,
        bool isClosed,
        out List<Vector2> upper,
        out List<Vector2> lower)
    {
        int n = centerPts.Count;
        upper = new List<Vector2>(n);
        lower = new List<Vector2>(n);

        float halfT = Mathf.Max(0.05f, thickness * 0.5f);

        for (int i = 0; i < n; i++)
        {
            Vector2 prevDir;
            Vector2 nextDir;

            if (isClosed)
            {
                prevDir = (centerPts[i] - centerPts[(i - 1 + n) % n]).normalized;
                nextDir = (centerPts[(i + 1) % n] - centerPts[i]).normalized;
            }
            else if (i == 0)
            {
                prevDir = (centerPts[1] - centerPts[0]).normalized;
                nextDir = prevDir;
            }
            else if (i == n - 1)
            {
                prevDir = (centerPts[n - 1] - centerPts[n - 2]).normalized;
                nextDir = prevDir;
            }
            else
            {
                prevDir = (centerPts[i] - centerPts[i - 1]).normalized;
                nextDir = (centerPts[i + 1] - centerPts[i]).normalized;
            }

            Vector2 tangentSum = prevDir + nextDir;
            Vector2 tangent = tangentSum.sqrMagnitude > 1e-5f ? tangentSum.normalized : prevDir;
            if (tangent.sqrMagnitude < 1e-5f) tangent = Vector2.right;

            Vector2 normal = new Vector2(-tangent.y, tangent.x);
            Vector2 segNormal = new Vector2(-prevDir.y, prevDir.x);
            float miter = 1f / Mathf.Max(0.45f, Vector2.Dot(normal, segNormal));
            miter = Mathf.Min(miter, 2.2f);

            Vector2 offset = normal * (halfT * miter);
            upper.Add(centerPts[i] + offset);
            lower.Add(centerPts[i] - offset);
        }
    }

    private static List<Vector2> SanitizeSidePoints(
        IReadOnlyList<Vector2> centerPts,
        IReadOnlyList<Vector2> sidePts,
        bool isClosed)
    {
        int n = sidePts.Count;
        var clean = new List<Vector2>(n);
        if (n == 0) return clean;

        clean.Add(sidePts[0]);
        for (int i = 1; i < n; i++)
        {
            Vector2 centerDir = centerPts[i] - centerPts[i - 1];
            if (centerDir.sqrMagnitude < 1e-6f) continue;

            // 急カーブ内側で頂点が逆行して自己交差するのを防ぐ
            while (clean.Count > 1 && Vector2.Dot(sidePts[i] - clean[clean.Count - 1], centerDir) <= 0.0005f)
            {
                clean.RemoveAt(clean.Count - 1);
            }

            if (Vector2.Dot(sidePts[i] - clean[clean.Count - 1], centerDir) > 0.0005f || (!isClosed && i == n - 1))
            {
                clean.Add(sidePts[i]);
            }
        }

        return clean;
    }

    private static Vector2 GetControlPoint(IReadOnlyList<Vector2> pts, int index, bool isClosed)
    {
        int n = pts.Count;
        if (isClosed)
            return pts[((index % n) + n) % n];

        if (index < 0)
            return pts[0] * 2f - pts[1];
        if (index >= n)
            return pts[n - 1] * 2f - pts[n - 2];
        return pts[index];
    }

    private static Vector2 EvaluateCentripetalCatmullRom(
        Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float u)
    {
        const float alpha = 0.5f;
        float t0 = 0f;
        float t1 = t0 + Mathf.Max(Mathf.Pow((p1 - p0).magnitude, alpha), 0.0001f);
        float t2 = t1 + Mathf.Max(Mathf.Pow((p2 - p1).magnitude, alpha), 0.0001f);
        float t3 = t2 + Mathf.Max(Mathf.Pow((p3 - p2).magnitude, alpha), 0.0001f);

        float t = Mathf.Lerp(t1, t2, u);

        Vector2 a1 = ((t1 - t) / (t1 - t0)) * p0 + ((t - t0) / (t1 - t0)) * p1;
        Vector2 a2 = ((t2 - t) / (t2 - t1)) * p1 + ((t - t1) / (t2 - t1)) * p2;
        Vector2 a3 = ((t3 - t) / (t3 - t2)) * p2 + ((t - t2) / (t3 - t2)) * p3;

        Vector2 b1 = ((t2 - t) / (t2 - t0)) * a1 + ((t - t0) / (t2 - t0)) * a2;
        Vector2 b2 = ((t3 - t) / (t3 - t1)) * a2 + ((t - t1) / (t3 - t1)) * a3;

        return ((t2 - t) / (t2 - t1)) * b1 + ((t - t1) / (t2 - t1)) * b2;
    }

    private static void AddIfDistinct(List<Vector2> list, Vector2 point)
    {
        if (list.Count == 0 || (list[list.Count - 1] - point).sqrMagnitude > 1e-6f)
            list.Add(point);
    }
}
