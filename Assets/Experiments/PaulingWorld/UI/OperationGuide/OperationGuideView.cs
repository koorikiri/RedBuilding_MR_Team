using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>PaulingWorld 操作手冊的 Canvas 視圖；由 Editor 安裝器建立並保存。</summary>
public class OperationGuideView : MonoBehaviour
{
    public Canvas canvas;
    public RectTransform expanded;
    public RectTransform compact;
    public TMP_Text title, subtitle, instructions, tip, status, progress, compactText, previewCaption;
    public RawImage cameraPreview;
    public UnityEngine.UI.Button previous, next, close, reopen, practiceWater, practiceHydrogen, clearPractice;
    public UnityEngine.UI.Button resetAssembly;
    public UnityEngine.UI.Button[] tabs;
    public AudioSource clickSound;
    public static readonly Color Background = new Color32(14, 25, 40, 255);
    public static readonly Color Card = new Color32(24, 43, 60, 255);
    public static readonly Color Accent = new Color32(78, 225, 202, 255);
    public static readonly Color Ink = new Color32(235, 245, 251, 255);
    public static readonly Color Muted = new Color32(170, 194, 209, 255);

    public void PlayClick() { if (clickSound) clickSound.Play(); }

    public void Build(TMP_FontAsset font)
    {
        canvas = GetComponent<Canvas>();
        if (!canvas) canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 0;
        ((RectTransform)transform).sizeDelta = new Vector2(1160, 760);
        var scaler = GetComponent<CanvasScaler>();
        if (!scaler) scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 1000);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var raycaster = GetComponent<GraphicRaycaster>();
        if (!raycaster) raycaster = gameObject.AddComponent<GraphicRaycaster>();
        raycaster.blockingObjects = GraphicRaycaster.BlockingObjects.ThreeD;
        raycaster.blockingMask = ~0;

        expanded = Box("GuidePanel", transform, 0, 0, 1160, 760, Background);
        expanded.anchorMin = expanded.anchorMax = new Vector2(.5f, .5f);
        expanded.pivot = new Vector2(.5f, .5f);
        expanded.anchoredPosition = Vector2.zero;
        var shadow = expanded.gameObject.AddComponent<UnityEngine.UI.Shadow>();
        shadow.effectColor = new Color(0, 0, 0, .5f);
        shadow.effectDistance = new Vector2(8, -10);
        Box("AccentLine", expanded, 0, 0, 1160, 5, Accent);
        Text("Eyebrow", expanded, "PAULING WORLD  /  互動實驗室", 32, 22, 850, 28, 20, Accent, font);
        title = Text("Title", expanded, "操作引導", 32, 58, 760, 50, 38, Ink, font);
        subtitle = Text("Subtitle", expanded, "從認識控制器，到辨識元素卡、組裝分子。", 32, 111, 1080, 36, 23, Muted, font);
        close = Button("Minimize", expanded, "收起", 1010, 53, 116, 48, font);
        resetAssembly = Button("ResetAssembly", expanded, "重新組裝", 826, 53, 170, 48, font);

        string[] labels = {"01 開始", "02 控制器", "03 抓取", "04 成鍵", "05 辨識", "06 練習", "07 展區", "08 排除"};
        tabs = new UnityEngine.UI.Button[labels.Length];
        for (int i = 0; i < tabs.Length; i++) tabs[i] = Button("Tab" + i, expanded, labels[i], 32 + i * 137, 160, 130, 46, font);
        Box("InstructionsCard", expanded, 32, 226, 716, 308, Card);
        instructions = Text("Instructions", expanded, "", 56, 245, 668, 270, 28, Ink, font);
        instructions.lineSpacing = 7;
        Box("TipCard", expanded, 32, 550, 716, 104, new Color32(26, 63, 68, 255));
        tip = Text("Tip", expanded, "", 56, 567, 668, 72, 23, Ink, font);
        Box("LiveCard", expanded, 772, 226, 356, 428, Card);
        Text("LiveLabel", expanded, "LIVE  /  目前狀態", 796, 244, 308, 32, 23, Accent, font);
        status = Text("LiveStatus", expanded, "等待開始", 796, 290, 308, 185, 22, Ink, font);
        var previewRect = Box("CameraPreview", expanded, 796, 475, 140, 140, new Color32(7, 15, 23, 255));
        DestroyImmediate(previewRect.GetComponent<UnityEngine.UI.Image>());
        cameraPreview = previewRect.gameObject.AddComponent<RawImage>();
        cameraPreview.raycastTarget = false;
        previewCaption = Text("PreviewCaption", expanded, "字卡畫面", 954, 495, 150, 105, 21, Muted, font);

        practiceHydrogen = Button("PracticeH2", expanded, "練習 H<sub>2</sub>", 56, 478, 206, 44, font);
        practiceWater = Button("PracticeH2O", expanded, "練習 H<sub>2</sub>O", 274, 478, 232, 44, font);
        clearPractice = Button("ClearPractice", expanded, "清除練習", 518, 478, 206, 44, font);
        previous = Button("Previous", expanded, "上一頁", 32, 681, 150, 48, font);
        next = Button("Next", expanded, "下一頁", 978, 681, 150, 48, font);
        progress = Text("Progress", expanded, "", 200, 683, 760, 48, 21, Muted, font);
        progress.alignment = TextAlignmentOptions.Center;

        compact = Box("GuideShortcut", transform, 0, 0, 510, 78, Background);
        compact.anchorMin = compact.anchorMax = new Vector2(.5f, .5f);
        compact.pivot = new Vector2(.5f, .5f);
        compact.anchoredPosition = Vector2.zero;
        compactText = Text("ShortcutText", compact, "操作引導  ·  Tab / 左手選單鍵", 18, 12, 355, 52, 22, Ink, font);
        reopen = Button("Reopen", compact, "開啟", 390, 15, 104, 48, font);
        compact.gameObject.SetActive(false);
    }

    public void SetPage(int page, bool open)
    {
        expanded.gameObject.SetActive(open);
        compact.gameObject.SetActive(!open);
        for (int i = 0; i < tabs.Length; i++) tabs[i].GetComponent<UnityEngine.UI.Image>().color = i == page ? new Color32(30, 101, 98, 255) : Card;
        previous.interactable = page > 0;
        next.interactable = page < tabs.Length - 1;
        bool practice = page == 5;
        practiceHydrogen.gameObject.SetActive(practice);
        practiceWater.gameObject.SetActive(practice);
        clearPractice.gameObject.SetActive(practice);
        cameraPreview.gameObject.SetActive(page == 4 || page == 7);
        previewCaption.gameObject.SetActive(page == 4 || page == 7);
    }

    static RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
        return r;
    }

    static RectTransform Box(string name, Transform parent, float x, float y, float w, float h, Color color)
    {
        var r = Rect(name, parent, x, y, w, h);
        var image = r.gameObject.AddComponent<UnityEngine.UI.Image>();
        image.color = color;
        image.raycastTarget = false;
        return r;
    }

    static TMP_Text Text(string name, Transform parent, string value, float x, float y, float w, float h, float size, Color color, TMP_FontAsset font)
    {
        var text = Rect(name, parent, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.color = color;
        text.text = value;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Overflow;
        return text;
    }

    static UnityEngine.UI.Button Button(string name, Transform parent, string label, float x, float y, float w, float h, TMP_FontAsset font)
    {
        var r = Box(name, parent, x, y, w, h, Card);
        r.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
        var b = r.gameObject.AddComponent<UnityEngine.UI.Button>();
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.4f, 1.65f, 1.65f);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = Accent;
        colors.disabledColor = new Color(.5f, .5f, .5f, .6f);
        colors.fadeDuration = .15f;
        b.colors = colors;
        var t = Text("Label", r, label, 4, 4, w - 8, h - 8, 22, Ink, font);
        t.alignment = TextAlignmentOptions.Center;
        return b;
    }
}

