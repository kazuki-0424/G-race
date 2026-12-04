using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// G-race ステージエディタ
/// Tools メニュー → "ステージエディタ" または Ctrl+Shift+E で起動。
///
/// ■ 配置できる要素
///   床・天井（WhiteCourse レイヤー）・障害物・敵・重力ゲート・ブースト・チェックポイント・死亡ゾーン
///
/// ■ 使い方
///   1. ウィンドウを開き「配置モード ON」にする
///   2. パレットから置きたい要素を選ぶ
///   3. 配置方法（矩形ドラッグ / クリック / カーブ）を選び、シーンビューで配置
///   4. 右クリックで選択中オブジェクトを削除（カーブ描画中は1点戻す）
///   5. 後でプレハブを用意したら「プレハブ設定」に登録して一括差し替え
/// </summary>
public class StageEditorWindow : EditorWindow
{
    // =====================================================================
    // 定数・設定テーブル
    // =====================================================================

    static readonly string[] Names =
    {
        "床  Floor", "天井  Ceiling", "障害物  Obstacle",
        "敵  Enemy", "重力ゲート  GravityGate", "ブースト  Boost",
        "チェックポイント  CP", "死亡ゾーン  Death"
    };

    // PlayerMove_2D で使われているタグに合わせる
    static readonly string[] Tags =
    {
        "Untagged",        // Floor
        "Untagged",        // Ceiling
        "Wall",        // Obstacle
        "Enemy",       // Enemy   ← 要追加
        "GravityGate", // GravityGate
        "Boost",       // Boost
        "CheckPoint",  // Checkpoint
        "Death"        // Death
    };

    // Collider が Trigger かどうか
    static readonly bool[] IsTrigger =
    {
        false, // Floor
        false, // Ceiling
        false, // Obstacle
        false, // Enemy
        true,  // GravityGate
        true,  // Boost
        true,  // Checkpoint
        true   // Death
    };

    static readonly Color[] ElementColors =
    {
        new Color(0.55f, 0.37f, 0.19f), // Floor       茶色
        new Color(0.25f, 0.35f, 0.55f), // Ceiling     青系
        new Color(0.80f, 0.20f, 0.20f), // Obstacle    赤
        new Color(0.90f, 0.50f, 0.00f), // Enemy       オレンジ
        new Color(0.60f, 0.00f, 0.90f), // GravityGate 紫
        new Color(0.00f, 0.85f, 0.85f), // Boost       シアン
        new Color(0.10f, 0.80f, 0.10f), // Checkpoint  緑
        new Color(0.95f, 0.10f, 0.10f)  // Death       赤（明）
    };

    static readonly Vector2[] DefaultSizes =
    {
        new Vector2(10f, 1f),  // Floor
        new Vector2(10f, 1f),  // Ceiling
        new Vector2(1f,  2f),  // Obstacle
        new Vector2(1f,  1f),  // Enemy
        new Vector2(0.5f,5f),  // GravityGate
        new Vector2(2f,  1f),  // Boost
        new Vector2(1f,  3f),  // Checkpoint
        new Vector2(5f,  2f)   // Death
    };

    // 障害物を破壊可能(layer 3)にするかどうか（Obstacle 専用）
    static readonly string[] ShortNames =
    {
        "Floor","Ceiling","Obstacle","Enemy","GravityGate","Boost","CheckPoint","Death"
    };

    // =====================================================================
    // ウィンドウ状態
    // =====================================================================

    enum PlacementMode
    {
        DragRect = 0,
        Click    = 1,
        Curve    = 2
    }

    static readonly string[] PlacementModeLabels =
    {
        "矩形ドラッグ", "クリック", "カーブ"
    };

    public static float CurrentGridSnap { get; private set; } = 1f;

    StageElementInfo.ElementType _selected = StageElementInfo.ElementType.Floor;
    GameObject[]  _prefabs     = new GameObject[8];
    Vector2[]     _sizes;                   // ユーザーが編集できるデフォルトサイズ
    bool          _destroyable  = false;    // 障害物を破壊可能(layer 3)にするか
    bool          _active       = true;     // 配置モード ON/OFF
    PlacementMode _placementMode = PlacementMode.DragRect;
    bool          _snapToGrid   = true;
    float         _gridSize     = 1f;
    bool          _showGrid     = true;     // シーンにグリッドを表示
    Transform     _stageParent;
    Vector2       _scrollPos;
    bool          _foldSize     = true;
    bool          _foldPrefab   = false;
    bool          _foldSettings = true;

    // カーブ設定・描画状態
    float               _curveThickness  = 1f;
    int                 _curveSegments   = 16;
    bool                _curveSmooth     = true;
    bool                _curveClosedLoop = false;
    readonly List<Vector2> _curvePoints  = new List<Vector2>();

    // ドラッグ状態
    bool    _isDragging;
    Vector3 _dragStart;
    Vector3 _dragEnd;

    // 白スプライトのキャッシュ
    static Sprite _whiteSprite;

    // =====================================================================
    // 開く
    // =====================================================================

    [MenuItem("Tools/ステージエディタ %#e")]
    public static void Open()
    {
        var w = GetWindow<StageEditorWindow>("ステージエディタ");
        w.minSize = new Vector2(290, 520);
        w.Show();
    }

    // =====================================================================
    // Unity コールバック
    // =====================================================================

    void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        _sizes = DefaultSizes.ToArray(); // コピー
        CurrentGridSnap = Mathf.Max(0.05f, _gridSize);
        EnsureRequiredTagsAndLayers();
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        _curvePoints.Clear();
        _isDragging = false;
    }

    // =====================================================================
    // Inspector (ウィンドウ本体)
    // =====================================================================

    void OnGUI()
    {
        _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

        // ── ヘッダー ──────────────────────────────────────────────────
        EditorGUILayout.Space(6);
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("ステージエディタ", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("タグ・レイヤー確認", GUILayout.Width(115)))
                EnsureRequiredTagsAndLayers();
        }
        EditorGUILayout.Space(4);

        // ── 配置モードトグル ─────────────────────────────────────────
        var prevBG = GUI.backgroundColor;
        GUI.backgroundColor = _active ? new Color(0.4f, 0.9f, 0.4f) : new Color(0.6f, 0.6f, 0.6f);
        string activeLabel = _active ? "✔  配置モード ON  (右クリック = 削除)" : "✖  配置モード OFF  (選択カーブ編集可能)";
        if (GUILayout.Button(activeLabel, GUILayout.Height(32)))
        {
            _active = !_active;
            if (!_active)
            {
                _curvePoints.Clear();
                _isDragging = false;
            }
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = prevBG;

        EditorGUILayout.Space(6);

        // ── パレット ─────────────────────────────────────────────────
        GUILayout.Label("パレット  (1〜8 キーで切替)", EditorStyles.boldLabel);
        DrawPalette();

        // 障害物選択中のみ「破壊可能」オプション表示
        if (_selected == StageElementInfo.ElementType.Obstacle)
        {
            EditorGUI.indentLevel++;
            _destroyable = EditorGUILayout.Toggle("破壊可能 (Layer 3)", _destroyable);
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(6);

        // ── 配置方法 ─────────────────────────────────────────────────
        GUILayout.Label("配置方法", EditorStyles.boldLabel);
        var nextMode = (PlacementMode)GUILayout.Toolbar(
            (int)_placementMode,
            PlacementModeLabels,
            GUILayout.Height(26));
        if (nextMode != _placementMode)
        {
            _placementMode = nextMode;
            _curvePoints.Clear();
            _isDragging = false;
            SceneView.RepaintAll();
        }

        if (_placementMode == PlacementMode.Curve)
            DrawCurveSettingsPanel();

        EditorGUILayout.Space(6);

        // ── 配置設定 ─────────────────────────────────────────────────
        _foldSettings = EditorGUILayout.Foldout(_foldSettings, "グリッド設定", true);
        if (_foldSettings)
        {
            EditorGUI.indentLevel++;
            _snapToGrid = EditorGUILayout.Toggle("グリッドスナップ", _snapToGrid);
            if (_snapToGrid)
            {
                EditorGUI.indentLevel++;
                _gridSize = Mathf.Max(0.05f, EditorGUILayout.FloatField("グリッドサイズ", _gridSize));
                CurrentGridSnap = _gridSize;
                _showGrid = EditorGUILayout.Toggle("グリッド表示", _showGrid);
                EditorGUI.indentLevel--;
            }
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);

        // ── 親オブジェクト ───────────────────────────────────────────
        GUILayout.Label("ステージ親オブジェクト", EditorStyles.boldLabel);
        _stageParent = (Transform)EditorGUILayout.ObjectField(
            "Parent", _stageParent, typeof(Transform), true);
        if (_stageParent == null)
        {
            if (GUILayout.Button("\"Stage\" を作成 / 検索"))
                _stageParent = GetOrCreateStageParent();
        }

        EditorGUILayout.Space(4);

        // ── サイズ設定 ───────────────────────────────────────────────
        _foldSize = EditorGUILayout.Foldout(_foldSize, "デフォルトサイズ設定", true);
        if (_foldSize)
        {
            EditorGUI.indentLevel++;
            for (int i = 0; i < 8; i++)
            {
                var c = GUI.backgroundColor;
                GUI.backgroundColor = ElementColors[i] * 0.9f;
                _sizes[i] = EditorGUILayout.Vector2Field(ShortNames[i], _sizes[i]);
                GUI.backgroundColor = c;
            }
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);

        // ── プレハブ差し替え設定 ─────────────────────────────────────
        _foldPrefab = EditorGUILayout.Foldout(_foldPrefab, "プレハブ設定（将来のアセット差し替え用）", true);
        if (_foldPrefab)
        {
            EditorGUI.indentLevel++;
            for (int i = 0; i < 8; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var c = GUI.backgroundColor;
                    GUI.backgroundColor = ElementColors[i];
                    GUILayout.Label(ShortNames[i], GUILayout.Width(130));
                    GUI.backgroundColor = c;
                    _prefabs[i] = (GameObject)EditorGUILayout.ObjectField(
                        _prefabs[i], typeof(GameObject), false);
                }
            }
            EditorGUI.indentLevel--;

            EditorGUILayout.HelpBox(
                "プレハブを設定すると、以降の配置でそのプレハブが使われます。\n" +
                "未設定なら矩形(SpriteRenderer)で配置します。",
                MessageType.Info);

            EditorGUILayout.Space(4);
            if (GUILayout.Button("シーン内の矩形を一括プレハブ差し替え"))
                ReplaceAllWithPrefabs();
        }

        EditorGUILayout.Space(10);
        EditorGUILayout.EndScrollView();
    }

    // ── パレット描画 ─────────────────────────────────────────────────

    void DrawPalette()
    {
        int cols = 2;
        for (int row = 0; row < 4; row++)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int col = 0; col < cols; col++)
                {
                    int idx = row * cols + col;
                    bool isSelected = (int)_selected == idx;
                    var c = GUI.backgroundColor;
                    GUI.backgroundColor = isSelected ? ElementColors[idx] : ElementColors[idx] * 0.55f;
                    var style = new GUIStyle(GUI.skin.button)
                    {
                        fontStyle  = isSelected ? FontStyle.Bold : FontStyle.Normal,
                        fixedHeight = 38,
                        fontSize   = 11,
                        wordWrap   = true,
                        alignment  = TextAnchor.MiddleCenter
                    };
                    string label = $"[{idx + 1}]  {Names[idx].Split("  ")[0]}";
                    if (isSelected) label = "▶ " + label;
                    if (GUILayout.Button(label, style))
                        _selected = (StageElementInfo.ElementType)idx;
                    GUI.backgroundColor = c;
                }
            }
        }
    }

    // ── カーブ設定パネル ─────────────────────────────────────────────

    void DrawCurveSettingsPanel()
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            GUILayout.Label("カーブ設定", EditorStyles.boldLabel);
            _curveThickness  = Mathf.Max(0.1f, EditorGUILayout.FloatField("太さ (幅)", _curveThickness));
            _curveSegments   = EditorGUILayout.IntSlider("分割数", _curveSegments, 2, 48);
            _curveSmooth     = EditorGUILayout.Toggle("滑らかカーブ (Catmull-Rom)", _curveSmooth);
            _curveClosedLoop = EditorGUILayout.Toggle("閉じたループ", _curveClosedLoop);

            if (_curvePoints.Count > 0)
            {
                EditorGUILayout.Space(4);
                GUILayout.Label($"配置中の制御点: {_curvePoints.Count} 点", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUI.enabled = _curvePoints.Count >= 2;
                    if (GUILayout.Button("カーブ確定 (Enter)"))
                    {
                        ConfirmCurve();
                        SceneView.RepaintAll();
                    }
                    GUI.enabled = true;

                    if (GUILayout.Button("1点戻す"))
                    {
                        _curvePoints.RemoveAt(_curvePoints.Count - 1);
                        SceneView.RepaintAll();
                    }

                    if (GUILayout.Button("キャンセル"))
                    {
                        _curvePoints.Clear();
                        SceneView.RepaintAll();
                    }
                }
            }

            EditorGUILayout.HelpBox(
                "左クリック: 制御点を追加\n" +
                "ダブルクリック / Enter: カーブを確定\n" +
                "右クリック / Backspace: 1点戻す（点がない時は削除）\n" +
                "Esc: キャンセル\n" +
                "※ 配置後に「配置モード OFF」にすると制御点をドラッグ編集できます",
                MessageType.None);
        }
    }

    // =====================================================================
    // シーンビュー
    // =====================================================================

    void OnSceneGUI(SceneView sv)
    {
        // 1〜8 キー・カーブ確定/取消キー
        HandleKeyboardShortcuts();

        if (!_active) return;

        // マウス位置を z=0 平面上のワールド座標へ変換
        Vector3 mouseWorld = GetMouseWorldOnZ0(Event.current.mousePosition);
        mouseWorld = SnapToGrid(mouseWorld);

        // グリッドオーバーレイ
        if (_snapToGrid && _showGrid)
            DrawGridOverlay(sv, mouseWorld);

        // HUD 描画（シーンクリックより先に処理し、HUD上のクリックは透過させない）
        bool pointerOverHud = DrawSceneLabel(sv);
        if (pointerOverHud && Event.current.type == EventType.MouseDown)
            return;

        int cid = GUIUtility.GetControlID(FocusType.Passive);
        if (Event.current.type == EventType.Layout && !Event.current.alt)
            HandleUtility.AddDefaultControl(cid);

        switch (_placementMode)
        {
            case PlacementMode.DragRect:
                HandleDragMode(sv, mouseWorld, cid);
                break;
            case PlacementMode.Click:
                HandleClickMode(sv, mouseWorld, cid);
                break;
            case PlacementMode.Curve:
                HandleCurveMode(sv, mouseWorld, cid);
                break;
        }

        sv.Repaint();
    }

    // ── キーボードショートカット 1〜8 / カーブ操作 ───────────────────

    void HandleKeyboardShortcuts()
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown) return;

        if (_active && _placementMode == PlacementMode.Curve)
        {
            if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && _curvePoints.Count >= 2)
            {
                ConfirmCurve();
                Repaint();
                e.Use();
                return;
            }
            if (e.keyCode == KeyCode.Backspace && _curvePoints.Count > 0)
            {
                _curvePoints.RemoveAt(_curvePoints.Count - 1);
                Repaint();
                e.Use();
                return;
            }
            if (e.keyCode == KeyCode.Escape && _curvePoints.Count > 0)
            {
                _curvePoints.Clear();
                Repaint();
                e.Use();
                return;
            }
        }

        int key = -1;
        if (e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha8)
            key = e.keyCode - KeyCode.Alpha1;
        if (e.keyCode >= KeyCode.Keypad1 && e.keyCode <= KeyCode.Keypad8)
            key = e.keyCode - KeyCode.Keypad1;
        if (key >= 0)
        {
            _selected = (StageElementInfo.ElementType)key;
            Repaint();
            e.Use();
        }
    }

    // ── カーブ配置モード ─────────────────────────────────────────────

    void HandleCurveMode(SceneView sv, Vector3 mouse, int cid)
    {
        var e   = Event.current;
        int idx = (int)_selected;
        Color col = ElementColors[idx];
        Vector2 mouse2D = new Vector2(mouse.x, mouse.y);

        // 入力処理
        switch (e.type)
        {
            case EventType.MouseDown when e.button == 0 && !e.alt:
                GUIUtility.hotControl = cid;
                if (e.clickCount >= 2 && _curvePoints.Count >= 2)
                {
                    if (Vector2.Distance(_curvePoints[_curvePoints.Count - 1], mouse2D) > 0.05f)
                        _curvePoints.Add(mouse2D);
                    ConfirmCurve();
                    Repaint();
                }
                else if (_curvePoints.Count == 0 ||
                         Vector2.Distance(_curvePoints[_curvePoints.Count - 1], mouse2D) > 0.01f)
                {
                    _curvePoints.Add(mouse2D);
                    Repaint();
                }
                e.Use();
                break;

            case EventType.MouseUp when e.button == 0 && GUIUtility.hotControl == cid:
                GUIUtility.hotControl = 0;
                e.Use();
                break;

            case EventType.MouseDown when e.button == 1 && !e.alt:
                if (_curvePoints.Count > 0)
                {
                    _curvePoints.RemoveAt(_curvePoints.Count - 1);
                    Repaint();
                }
                else
                {
                    DeleteUnderMouse(mouse);
                }
                e.Use();
                break;
        }

        // プレビュー描画
        DrawCurvePreview(mouse2D, col);
    }

    void DrawCurvePreview(Vector2 mouse2D, Color col)
    {
        // カーソル位置の太さガイド円
        Handles.color = new Color(col.r, col.g, col.b, 0.7f);
        Handles.DrawWireDisc(mouse2D, Vector3.forward, _curveThickness * 0.5f);

        var previewPoints = new List<Vector2>(_curvePoints);
        if (previewPoints.Count == 0 || Vector2.Distance(previewPoints[previewPoints.Count - 1], mouse2D) > 0.01f)
            previewPoints.Add(mouse2D);

        if (previewPoints.Count >= 2)
        {
            bool isClosed = _curveClosedLoop && previewPoints.Count >= 3;
            List<Vector2> centerPts = StageCurve.SampleCenterline(
                previewPoints, _curveSegments, _curveSmooth, isClosed);

            if (centerPts.Count >= 2)
            {
                StageCurve.BuildRibbonEdges(
                    centerPts, _curveThickness, isClosed,
                    out List<Vector2> upper, out List<Vector2> lower);

                Color fillCol = new Color(col.r, col.g, col.b, 0.30f);
                Handles.color = fillCol;

                int segCount = isClosed ? centerPts.Count : centerPts.Count - 1;
                for (int i = 0; i < segCount; i++)
                {
                    int next = (i + 1) % centerPts.Count;
                    var quad = new Vector3[]
                    {
                        upper[i],
                        upper[next],
                        lower[next],
                        lower[i]
                    };
                    Handles.DrawAAConvexPolygon(quad);
                }

                // 輪郭線
                Handles.color = col;
                for (int i = 0; i < segCount; i++)
                {
                    int next = (i + 1) % centerPts.Count;
                    Handles.DrawLine(upper[i], upper[next]);
                    Handles.DrawLine(lower[i], lower[next]);
                }

                if (!isClosed)
                {
                    Handles.DrawLine(upper[0], lower[0]);
                    Handles.DrawLine(upper[centerPts.Count - 1], lower[centerPts.Count - 1]);
                }
            }
        }

        // 確定済み制御点のガイド線・番号
        if (_curvePoints.Count > 0)
        {
            Handles.color = new Color(1f, 1f, 1f, 0.45f);
            for (int i = 0; i < _curvePoints.Count - 1; i++)
                Handles.DrawDottedLine(_curvePoints[i], _curvePoints[i + 1], 4f);
            Handles.DrawDottedLine(_curvePoints[_curvePoints.Count - 1], mouse2D, 4f);

            for (int i = 0; i < _curvePoints.Count; i++)
            {
                Vector3 pt = _curvePoints[i];
                float r = HandleUtility.GetHandleSize(pt) * 0.08f;
                Handles.color = Color.white;
                Handles.DrawSolidDisc(pt, Vector3.forward, r);
                Handles.Label(pt + Vector3.up * (r * 1.6f), i.ToString(),
                    new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.white } });
            }
        }

        Handles.color = Color.white;
    }

    // ── ドラッグモード ───────────────────────────────────────────────

    void HandleDragMode(SceneView sv, Vector3 mouse, int cid)
    {
        var e = Event.current;
        int idx = (int)_selected;

        switch (e.type)
        {
            case EventType.MouseDown when e.button == 0:
                _isDragging = true;
                _dragStart  = mouse;
                _dragEnd    = mouse;
                GUIUtility.hotControl = cid;
                e.Use();
                break;

            case EventType.MouseDrag when _isDragging && e.button == 0:
                _dragEnd = mouse;
                e.Use();
                break;

            case EventType.MouseUp when e.button == 0 && _isDragging:
                _isDragging = false;
                GUIUtility.hotControl = 0;
                var center = (_dragStart + _dragEnd) * 0.5f;
                var size = new Vector2(
                    Mathf.Max(Mathf.Abs(_dragEnd.x - _dragStart.x), 0.1f),
                    Mathf.Max(Mathf.Abs(_dragEnd.y - _dragStart.y), 0.1f)
                );
                PlaceElement(center, size);
                e.Use();
                break;

            case EventType.MouseDown when e.button == 1:
                DeleteUnderMouse(mouse);
                e.Use();
                break;
        }

        // プレビュー描画
        Color col = ElementColors[idx];
        if (_isDragging)
        {
            var c   = (_dragStart + _dragEnd) * 0.5f;
            var s   = new Vector2(
                Mathf.Max(Mathf.Abs(_dragEnd.x - _dragStart.x), 0.1f),
                Mathf.Max(Mathf.Abs(_dragEnd.y - _dragStart.y), 0.1f)
            );
            DrawRect(c, s, new Color(col.r, col.g, col.b, 0.35f), col);
            Handles.Label(_dragStart, $"{s.x:F1} x {s.y:F1}",
                new GUIStyle { normal = { textColor = col }, fontStyle = FontStyle.Bold });
        }
        else
        {
            DrawRect(mouse, _sizes[idx],
                new Color(col.r, col.g, col.b, 0.12f),
                new Color(col.r, col.g, col.b, 0.5f));
        }
    }

    // ── クリックモード ───────────────────────────────────────────────

    void HandleClickMode(SceneView sv, Vector3 mouse, int cid)
    {
        var e   = Event.current;
        int idx = (int)_selected;
        Color col = ElementColors[idx];

        // プレビュー
        DrawRect(mouse, _sizes[idx],
            new Color(col.r, col.g, col.b, 0.2f), col);

        switch (e.type)
        {
            case EventType.MouseDown when e.button == 0:
                GUIUtility.hotControl = cid;
                PlaceElement(mouse, _sizes[idx]);
                e.Use();
                break;
            case EventType.MouseUp when e.button == 0:
                GUIUtility.hotControl = 0;
                e.Use();
                break;
            case EventType.MouseDown when e.button == 1:
                DeleteUnderMouse(mouse);
                e.Use();
                break;
        }
    }

    // =====================================================================
    // 要素の配置
    // =====================================================================

    void PlaceElement(Vector3 center, Vector2 size)
    {
        int idx = (int)_selected;

        Undo.SetCurrentGroupName($"配置: {ShortNames[idx]}");
        int undoGroup = Undo.GetCurrentGroup();

        GameObject go;

        if (_prefabs[idx] != null)
        {
            // ── プレハブモード ──────────────────────────────────────
            go = (GameObject)PrefabUtility.InstantiatePrefab(_prefabs[idx]);
            Undo.RegisterCreatedObjectUndo(go, "place prefab");
            go.transform.position   = center;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
        }
        else
        {
            // ── 矩形モード ─────────────────────────────────────────
            go = new GameObject(ShortNames[idx]);
            Undo.RegisterCreatedObjectUndo(go, "place rect");
            go.transform.position   = center;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);

            // SpriteRenderer（白スプライト + 色付け）
            var sr   = go.AddComponent<SpriteRenderer>();
            sr.sprite = GetOrCreateWhiteSprite();
            sr.color  = ElementColors[idx];

            // Collider2D
            var col2d = go.AddComponent<BoxCollider2D>();
            col2d.isTrigger = IsTrigger[idx];
        }

        // タグ・レイヤー設定
        TrySetTag(go, Tags[idx]);
        ApplyElementLayer(go, _selected, _destroyable);

        // StageElementInfo をアタッチ
        var info = go.AddComponent<StageElementInfo>();
        info.elementType = _selected;

        // 親に格納
        if (_stageParent != null)
            Undo.SetTransformParent(go.transform, _stageParent, "re-parent");

        Undo.CollapseUndoOperations(undoGroup);
        Selection.activeGameObject = go;
        EditorUtility.SetDirty(go);
    }

    void ConfirmCurve()
    {
        if (_curvePoints.Count < 2) return;

        int idx = (int)_selected;

        Undo.SetCurrentGroupName($"カーブ配置: {ShortNames[idx]}");
        int undoGroup = Undo.GetCurrentGroup();

        // ピボットを平均座標（中心）に置く
        Vector2 sum = Vector2.zero;
        for (int i = 0; i < _curvePoints.Count; i++)
            sum += _curvePoints[i];
        Vector2 center2D = sum / _curvePoints.Count;

        var localPoints = new List<Vector2>(_curvePoints.Count);
        for (int i = 0; i < _curvePoints.Count; i++)
            localPoints.Add(_curvePoints[i] - center2D);

        var go = new GameObject($"{ShortNames[idx]}_Curve");
        Undo.RegisterCreatedObjectUndo(go, "place curve");
        go.transform.position = new Vector3(center2D.x, center2D.y, 0f);

        var curve = go.AddComponent<StageCurve>();
        curve.Configure(
            localPoints,
            _curveThickness,
            _curveSegments,
            _curveSmooth,
            _curveClosedLoop,
            ElementColors[idx]);

        var col2d = go.GetComponent<PolygonCollider2D>();
        if (col2d != null)
            col2d.isTrigger = IsTrigger[idx];

        // タグ・レイヤー設定（床・天井は WhiteCourse）
        TrySetTag(go, Tags[idx]);
        ApplyElementLayer(go, _selected, _destroyable);

        // StageElementInfo（矩形の一括プレハブ差し替え対象からは除外）
        var info = go.AddComponent<StageElementInfo>();
        info.elementType        = _selected;
        info.excludeFromReplace = true;

        if (_stageParent != null)
            Undo.SetTransformParent(go.transform, _stageParent, "re-parent");

        Undo.CollapseUndoOperations(undoGroup);
        _curvePoints.Clear();
        Selection.activeGameObject = go;
        EditorUtility.SetDirty(go);
    }

    // =====================================================================
    // 右クリック削除
    // =====================================================================

    void DeleteUnderMouse(Vector3 worldPos)
    {
        // マウス座標のコライダーを検索（2D）
        var cols = Physics2D.OverlapPointAll(new Vector2(worldPos.x, worldPos.y));
        foreach (var c in cols)
        {
            if (c.GetComponent<StageElementInfo>() != null)
            {
                Undo.DestroyObjectImmediate(c.gameObject);
                return;
            }
        }
    }

    // =====================================================================
    // プレハブ一括差し替え
    // =====================================================================

    void ReplaceAllWithPrefabs()
    {
        var elements = FindObjectsByType<StageElementInfo>(FindObjectsSortMode.None);
        int count    = 0;

        Undo.SetCurrentGroupName("一括プレハブ差し替え");
        int undoGroup = Undo.GetCurrentGroup();

        foreach (var elem in elements)
        {
            if (elem.excludeFromReplace) continue;
            int idx = (int)elem.elementType;
            if (_prefabs[idx] == null) continue;

            var t        = elem.transform;
            var pos      = t.position;
            var scale    = t.localScale;
            var parent   = t.parent;
            var elemType = elem.elementType;
            bool wasDestroyable = elem.gameObject.layer == 3;

            Undo.DestroyObjectImmediate(elem.gameObject);

            var newGo = (GameObject)PrefabUtility.InstantiatePrefab(_prefabs[idx]);
            Undo.RegisterCreatedObjectUndo(newGo, "replace");
            newGo.transform.position   = pos;
            newGo.transform.localScale = scale;
            ApplyElementLayer(newGo, elemType, wasDestroyable);
            if (parent != null)
                Undo.SetTransformParent(newGo.transform, parent, "re-parent");
            count++;
        }

        Undo.CollapseUndoOperations(undoGroup);
        Debug.Log($"[StageEditor] {count} 個の要素をプレハブに差し替えました。");
    }

    // =====================================================================
    // グリッド描画
    // =====================================================================

    void DrawGridOverlay(SceneView sv, Vector3 center)
    {
        float camSize  = sv.camera.orthographicSize;
        float camAsp   = sv.camera.aspect;
        int   stepsX   = Mathf.CeilToInt(camSize * camAsp / _gridSize) + 2;
        int   stepsY   = Mathf.CeilToInt(camSize / _gridSize) + 2;

        float startX   = Mathf.Floor(sv.camera.transform.position.x / _gridSize) * _gridSize;
        float startY   = Mathf.Floor(sv.camera.transform.position.y / _gridSize) * _gridSize;

        Handles.color  = new Color(1f, 1f, 1f, 0.07f);

        for (int i = -stepsX; i <= stepsX; i++)
        {
            float x = startX + i * _gridSize;
            Handles.DrawLine(
                new Vector3(x, startY - stepsY * _gridSize, 0),
                new Vector3(x, startY + stepsY * _gridSize, 0));
        }
        for (int j = -stepsY; j <= stepsY; j++)
        {
            float y = startY + j * _gridSize;
            Handles.DrawLine(
                new Vector3(startX - stepsX * _gridSize, y, 0),
                new Vector3(startX + stepsX * _gridSize, y, 0));
        }
        Handles.color = Color.white;
    }

    // =====================================================================
    // ユーティリティ
    // =====================================================================

    bool DrawSceneLabel(SceneView sv)
    {
        int idx   = (int)_selected;
        Color col = ElementColors[idx];
        Handles.BeginGUI();

        var style = new GUIStyle(GUI.skin.box)
        {
            fontSize  = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal    = { textColor = col }
        };

        string mode = PlacementModeLabels[(int)_placementMode];
        string hint = _placementMode == PlacementMode.Curve
            ? (_curvePoints.Count > 0 ? $"頂点:{_curvePoints.Count} | ダブルクリック/Enter=確定 | 右クリック=1点戻す" : "クリックで頂点追加 | 右クリック=削除")
            : "右クリック=削除";
        string text = $"[ステージエディタ]  {ShortNames[idx]}  |  {mode}  |  {hint}";

        var hudRect = new Rect(8, 8, 560, 24);
        GUI.Box(hudRect, text, style);

        bool pointerOverHud = hudRect.Contains(Event.current.mousePosition);

        if (_placementMode == PlacementMode.Curve && _curvePoints.Count > 0)
        {
            var barRect = new Rect(8, 36, 330, 24);
            pointerOverHud |= barRect.Contains(Event.current.mousePosition);

            GUILayout.BeginArea(barRect);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.enabled = _curvePoints.Count >= 2;
                if (GUILayout.Button("確定 (Enter)", GUILayout.Height(22)))
                {
                    ConfirmCurve();
                    Repaint();
                }
                GUI.enabled = true;

                if (GUILayout.Button("1点戻す", GUILayout.Height(22)))
                {
                    _curvePoints.RemoveAt(_curvePoints.Count - 1);
                    Repaint();
                }

                if (GUILayout.Button("キャンセル", GUILayout.Height(22)))
                {
                    _curvePoints.Clear();
                    Repaint();
                }
            }
            GUILayout.EndArea();
        }

        Handles.EndGUI();
        return pointerOverHud;
    }

    static Vector3 GetMouseWorldOnZ0(Vector2 guiMousePos)
    {
        var ray = HandleUtility.GUIPointToWorldRay(guiMousePos);
        var plane = new Plane(Vector3.forward, Vector3.zero);
        if (plane.Raycast(ray, out float enter))
        {
            Vector3 hit = ray.GetPoint(enter);
            return new Vector3(hit.x, hit.y, 0f);
        }
        return new Vector3(ray.origin.x, ray.origin.y, 0f);
    }

    void DrawRect(Vector3 center, Vector2 size, Color fill, Color outline)
    {
        float hw = size.x * 0.5f, hh = size.y * 0.5f;
        var verts = new Vector3[]
        {
            center + new Vector3(-hw, -hh, 0),
            center + new Vector3(-hw,  hh, 0),
            center + new Vector3( hw,  hh, 0),
            center + new Vector3( hw, -hh, 0),
        };
        Handles.DrawSolidRectangleWithOutline(verts, fill, outline);
    }

    Vector3 SnapToGrid(Vector3 pos)
    {
        if (!_snapToGrid) return pos;
        return new Vector3(
            Mathf.Round(pos.x / _gridSize) * _gridSize,
            Mathf.Round(pos.y / _gridSize) * _gridSize,
            0f);
    }

    Transform GetOrCreateStageParent()
    {
        var found = GameObject.Find("Stage");
        if (found != null) return found.transform;
        var go = new GameObject("Stage");
        Undo.RegisterCreatedObjectUndo(go, "Create Stage Parent");
        return go.transform;
    }

    static void ApplyElementLayer(GameObject go, StageElementInfo.ElementType type, bool destroyableObstacle)
    {
        if (type == StageElementInfo.ElementType.Floor ||
            type == StageElementInfo.ElementType.Ceiling)
        {
            int whiteCourseLayer = LayerMask.NameToLayer("WhiteCourse");
            if (whiteCourseLayer >= 0)
                go.layer = whiteCourseLayer;
            else
                Debug.LogWarning("[StageEditor] \"WhiteCourse\" レイヤーが見つかりません。「タグ・レイヤー確認」ボタンを押してください。");
            return;
        }

        if (type == StageElementInfo.ElementType.Obstacle && destroyableObstacle)
            go.layer = 3;
    }

    static void TrySetTag(GameObject go, string tag)
    {
        try   { go.tag = tag; }
        catch { Debug.LogWarning($"[StageEditor] タグ \"{tag}\" が存在しません。「タグ・レイヤー確認」ボタンを押してください。"); }
    }

    // =====================================================================
    // 必要なタグ・レイヤーを自動追加
    // =====================================================================

    static readonly string[] RequiredTags =
    {
        "Wall", "Enemy", "GravityGate", "Boost", "CheckPoint", "Death"
    };

    static void EnsureRequiredTagsAndLayers()
    {
        var tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (tagManagerAssets == null || tagManagerAssets.Length == 0) return;

        var tagManager = new SerializedObject(tagManagerAssets[0]);
        var tagsProp   = tagManager.FindProperty("tags");
        var layersProp = tagManager.FindProperty("layers");

        bool changed = false;
        foreach (var required in RequiredTags)
        {
            bool found = false;
            for (int i = 0; i < tagsProp.arraySize; i++)
            {
                if (tagsProp.GetArrayElementAtIndex(i).stringValue == required)
                { found = true; break; }
            }
            if (!found)
            {
                tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
                tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = required;
                changed = true;
                Debug.Log($"[StageEditor] タグ \"{required}\" を追加しました。");
            }
        }

        if (layersProp != null && LayerMask.NameToLayer("WhiteCourse") < 0)
        {
            for (int i = 8; i < layersProp.arraySize; i++)
            {
                var elem = layersProp.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(elem.stringValue))
                {
                    elem.stringValue = "WhiteCourse";
                    changed = true;
                    Debug.Log($"[StageEditor] レイヤー {i} に \"WhiteCourse\" を追加しました。");
                    break;
                }
            }
        }

        if (changed) tagManager.ApplyModifiedProperties();
    }

    // =====================================================================
    // 白スプライト生成
    // =====================================================================

    static Sprite GetOrCreateWhiteSprite()
    {
        if (_whiteSprite != null) return _whiteSprite;

        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
        {
            name        = "StageEditor_WhiteSquare",
            filterMode  = FilterMode.Point,
            wrapMode    = TextureWrapMode.Clamp
        };
        var pixels = new Color[16];
        for (int i = 0; i < 16; i++) pixels[i] = Color.white;
        tex.SetPixels(pixels);
        tex.Apply();

        _whiteSprite = Sprite.Create(
            tex,
            new Rect(0, 0, 4, 4),
            new Vector2(0.5f, 0.5f),
            4f);
        _whiteSprite.name = "StageEditor_WhiteSquare";
        return _whiteSprite;
    }
}
