using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// StageCurve の Inspector と SceneView ハンドル編集を提供するカスタムエディタ。
/// シーン上で制御点のドラッグ移動・中間点の追加・削除を行える。
/// </summary>
[CustomEditor(typeof(StageCurve))]
public class StageCurveEditor : Editor
{
    private int _selectedPointIndex = -1;

    public override void OnInspectorGUI()
    {
        var curve = (StageCurve)target;
        var info = curve.GetComponent<StageElementInfo>();

        serializedObject.Update();

        // WhiteCourse レイヤー案内（床・天井で未設定の場合）
        if (info != null &&
            (info.elementType == StageElementInfo.ElementType.Floor ||
             info.elementType == StageElementInfo.ElementType.Ceiling))
        {
            int whiteLayer = LayerMask.NameToLayer("WhiteCourse");
            if (whiteLayer >= 0 && curve.gameObject.layer != whiteLayer)
            {
                EditorGUILayout.HelpBox(
                    "床/天井ですがレイヤーが WhiteCourse になっていません。",
                    MessageType.Warning);
                if (GUILayout.Button("WhiteCourse レイヤーを適用"))
                {
                    Undo.RecordObject(curve.gameObject, "Set WhiteCourse Layer");
                    curve.gameObject.layer = whiteLayer;
                    EditorUtility.SetDirty(curve.gameObject);
                }
            }
        }

        EditorGUI.BeginChangeCheck();
        DrawDefaultInspector();
        bool changed = EditorGUI.EndChangeCheck();

        serializedObject.ApplyModifiedProperties();
        if (changed)
            curve.Rebuild();

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("カーブ編集ツール", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Sceneビューで緑の点をドラッグして形状を編集できます。\n" +
            "点の間にある「+」で点を追加、Shift+クリックで点を削除します。",
            MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("+ 末尾に点を追加"))
            {
                AddPointAtEnd(curve);
            }

            GUI.enabled = _selectedPointIndex >= 0 &&
                          _selectedPointIndex < curve.ControlPoints.Count &&
                          curve.ControlPoints.Count > 2;
            if (GUILayout.Button("選択点を削除"))
            {
                RemovePointAt(curve, _selectedPointIndex);
            }
            GUI.enabled = true;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("制御点の順序を反転"))
            {
                Undo.RecordObject(curve, "Reverse Curve Points");
                curve.ControlPoints.Reverse();
                curve.Rebuild();
                EditorUtility.SetDirty(curve);
            }

            if (GUILayout.Button("ステージエディタを開く"))
            {
                StageEditorWindow.Open();
            }
        }
    }

    void OnSceneGUI()
    {
        var curve = (StageCurve)target;
        List<Vector2> pts = curve.ControlPoints;
        if (pts == null || pts.Count == 0) return;

        Transform t = curve.transform;
        Event e = Event.current;

        // 制御点同士のガイド線
        Handles.color = new Color(0.2f, 1f, 0.4f, 0.45f);
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Handles.DrawDottedLine(
                t.TransformPoint(pts[i]),
                t.TransformPoint(pts[i + 1]),
                4f);
        }
        if (curve.ClosedLoop && pts.Count >= 3)
        {
            Handles.DrawDottedLine(
                t.TransformPoint(pts[pts.Count - 1]),
                t.TransformPoint(pts[0]),
                4f);
        }

        // 中間点に「+」挿入ボタンを描画
        int spanCount = (curve.ClosedLoop && pts.Count >= 3) ? pts.Count : pts.Count - 1;
        for (int i = 0; i < spanCount; i++)
        {
            int nextIdx = (i + 1) % pts.Count;
            Vector3 pA = t.TransformPoint(pts[i]);
            Vector3 pB = t.TransformPoint(pts[nextIdx]);
            Vector3 mid = (pA + pB) * 0.5f;
            float handleSize = HandleUtility.GetHandleSize(mid) * 0.08f;

            Handles.color = new Color(1f, 0.9f, 0.2f, 0.85f);
            if (Handles.Button(mid, Quaternion.identity, handleSize, handleSize * 1.4f, Handles.RectangleHandleCap))
            {
                Undo.RecordObject(curve, "Insert Curve Point");
                Vector2 localMid = (pts[i] + pts[nextIdx]) * 0.5f;
                int insertAt = i + 1;
                pts.Insert(insertAt, localMid);
                _selectedPointIndex = insertAt;
                curve.Rebuild();
                EditorUtility.SetDirty(curve);
                Repaint();
                return;
            }
        }

        // 各制御点のドラッグハンドル
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 worldPos = t.TransformPoint(pts[i]);
            float handleSize = HandleUtility.GetHandleSize(worldPos) * 0.12f;

            bool isSelected = i == _selectedPointIndex;
            Handles.color = isSelected ? Color.yellow : new Color(0.2f, 1f, 0.45f, 1f);

            // Shift+クリックで削除
            if (e.shift && e.type == EventType.MouseDown && e.button == 0 && pts.Count > 2)
            {
                Vector2 guiPt = HandleUtility.WorldToGUIPoint(worldPos);
                if (Vector2.Distance(guiPt, e.mousePosition) <= 14f)
                {
                    RemovePointAt(curve, i);
                    e.Use();
                    return;
                }
            }

            EditorGUI.BeginChangeCheck();
            Vector3 movedWorld = Handles.FreeMoveHandle(
                worldPos,
                handleSize,
                Vector3.zero,
                Handles.CircleHandleCap);

            if (EditorGUI.EndChangeCheck())
            {
                _selectedPointIndex = i;
                if (e.control)
                {
                    float snap = StageEditorWindow.CurrentGridSnap;
                    movedWorld.x = Mathf.Round(movedWorld.x / snap) * snap;
                    movedWorld.y = Mathf.Round(movedWorld.y / snap) * snap;
                }
                movedWorld.z = worldPos.z;

                Undo.RecordObject(curve, "Move Curve Point");
                Vector3 local = t.InverseTransformPoint(movedWorld);
                pts[i] = new Vector2(local.x, local.y);
                curve.Rebuild();
                EditorUtility.SetDirty(curve);
            }

            Handles.Label(
                worldPos + Vector3.up * (handleSize * 1.4f),
                i.ToString(),
                new GUIStyle(EditorStyles.boldLabel)
                {
                    normal = { textColor = isSelected ? Color.yellow : Color.white }
                });
        }

        Handles.color = Color.white;
    }

    private void AddPointAtEnd(StageCurve curve)
    {
        List<Vector2> pts = curve.ControlPoints;
        Vector2 newPt = Vector2.right * 3f;
        if (pts.Count >= 2)
        {
            Vector2 dir = pts[pts.Count - 1] - pts[pts.Count - 2];
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.right * 3f;
            newPt = pts[pts.Count - 1] + dir;
        }
        else if (pts.Count == 1)
        {
            newPt = pts[0] + Vector2.right * 3f;
        }

        Undo.RecordObject(curve, "Add Curve Point");
        pts.Add(newPt);
        _selectedPointIndex = pts.Count - 1;
        curve.Rebuild();
        EditorUtility.SetDirty(curve);
    }

    private void RemovePointAt(StageCurve curve, int index)
    {
        if (curve.ControlPoints.Count <= 2) return;
        if (index < 0 || index >= curve.ControlPoints.Count) return;

        Undo.RecordObject(curve, "Remove Curve Point");
        curve.ControlPoints.RemoveAt(index);
        _selectedPointIndex = Mathf.Clamp(index - 1, 0, curve.ControlPoints.Count - 1);
        curve.Rebuild();
        EditorUtility.SetDirty(curve);
        Repaint();
    }
}
