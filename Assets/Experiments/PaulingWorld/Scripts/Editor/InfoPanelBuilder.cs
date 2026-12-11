using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 選取場景中的 DisplaySlot，選單 Tools → Pauling → 為選取的展示框建立說明面板，
/// 就會在它底下建好一個世界空間 Canvas（背景、標題、說明文字）並接好 MoleculeInfoPanel。
/// </summary>
public static class InfoPanelBuilder
{
    const string FontPath = "Assets/Experiments/PaulingWorld/Font/NotoSansTC-VF SDF.asset";

    [MenuItem("Tools/Pauling/為選取的展示框建立說明面板")]
    static void Build()
    {
        int made = 0;
        foreach (GameObject go in Selection.gameObjects)
        {
            var slot = go.GetComponent<DisplaySlot>();
            if (slot == null) continue;

            if (slot.GetComponentInChildren<MoleculeInfoPanel>(true) != null)
            {
                Debug.LogWarning($"[InfoPanelBuilder] {go.name} 已經有說明面板，略過。", go);
                continue;
            }

            BuildFor(slot);
            made++;
        }

        if (made == 0)
            Debug.LogWarning("[InfoPanelBuilder] 請先在 Hierarchy 選取一個以上的 DisplaySlot 物件。");
    }

    static void BuildFor(DisplaySlot slot)
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
            Debug.LogWarning($"[InfoPanelBuilder] 找不到中文字型 {FontPath}，文字會用預設字型（中文會變方框）。");

        // 父物件有縮放時，要反過來補償，讓面板在世界中是固定大小
        float parentScale = Mathf.Max(0.0001f, slot.transform.lossyScale.x);
        const float worldPerPixel = 0.001f; // 1 個 UI 單位 = 1 公釐

        // ---- Canvas ----
        var root = new GameObject("InfoPanel", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(root, "Create Info Panel");
        root.transform.SetParent(slot.transform, false);
        root.transform.localPosition = new Vector3(0f, 0.6f / parentScale, 0f);
        root.transform.localScale = Vector3.one * (worldPerPixel / parentScale);

        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        // 不加 GraphicRaycaster：這個面板不需要點按

        var rt = root.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(520f, 320f);

        // ---- 背景 ----
        var bg = NewUI("Background", root.transform);
        Stretch(bg, 0f);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = new Color(0.05f, 0.08f, 0.12f, 0.85f);
        bgImg.raycastTarget = false;

        // ---- 結構式圖片（沒有圖片時會自動隱藏）----
        var imgRt = NewUI("Structure", root.transform);
        imgRt.anchorMin = imgRt.anchorMax = new Vector2(1f, 1f);
        imgRt.pivot = new Vector2(1f, 1f);
        imgRt.anchoredPosition = new Vector2(-16f, -16f);
        imgRt.sizeDelta = new Vector2(110f, 70f);
        var structure = imgRt.gameObject.AddComponent<Image>();
        structure.preserveAspect = true;
        structure.raycastTarget = false;

        // ---- 標題 ----
        var titleRt = NewUI("Title", root.transform);
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.offsetMin = new Vector2(24f, -84f);
        titleRt.offsetMax = new Vector2(-136f, -16f);
        var title = titleRt.gameObject.AddComponent<TextMeshProUGUI>();
        StyleText(title, font, 38f, new Color(1f, 0.95f, 0.6f), TextAlignmentOptions.MidlineLeft);
        title.text = "標題";

        // ---- 內容 ----
        var bodyRt = NewUI("Body", root.transform);
        Stretch(bodyRt, 0f);
        bodyRt.offsetMin = new Vector2(24f, 20f);
        bodyRt.offsetMax = new Vector2(-24f, -96f);
        var body = bodyRt.gameObject.AddComponent<TextMeshProUGUI>();
        StyleText(body, font, 28f, Color.white, TextAlignmentOptions.TopLeft);
        body.overflowMode = TextOverflowModes.Ellipsis;
        body.text = "說明文字";

        // ---- 控制腳本 ----
        var panel = root.AddComponent<MoleculeInfoPanel>();
        panel.slot = slot;
        panel.canvas = canvas;
        panel.titleText = title;
        panel.bodyText = body;
        panel.structureImage = structure;

        EditorSceneManager.MarkSceneDirty(slot.gameObject.scene);
        Selection.activeGameObject = root;
        Debug.Log($"[InfoPanelBuilder] 已為 {slot.name} 建立說明面板，請在 Scene 視窗調整位置與朝向。", root);
    }

    static RectTransform NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
    }

    static void StyleText(TMP_Text t, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
    {
        if (font != null) t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
    }
}
