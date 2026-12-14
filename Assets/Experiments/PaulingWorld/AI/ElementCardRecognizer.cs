using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Meta.XR;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/*
 * ElementCardRecognizer（PaulingWorld 元素卡辨識）
 * ================================================
 * 由 WebcamMobileNet 改寫：相機、權限、UI 的做法完全相同，
 * 模型換成自己訓練的 element_cards.onnx（5 類：C, H, N, O, background）。
 *
 * 跟舊版的差別：
 *   - 不再做 ImageNet 標準化（已經包在 element_cards.onnx 裡，重複做會壞掉）
 *   - 不需要 class_desc.txt 和題目清單
 *   - 加上「連續幾次都是同一個元素」才算穩定，避免翻卡時亂跳
 *   - 預設自動確認（Auto Confirm）；關掉時改用 A 鍵（電腦：空白鍵）確認
 *   - B 鍵（電腦：P 鍵，避開 PC 模擬器的 WASD）存下模型看到的畫面
 *
 * 用法：
 *   1. 掛在空的 GameObject 上
 *   2. Model Asset ← element_cards.onnx
 *      Quest Camera ← 場景裡的 PassthroughCameraAccess（跟舊版一樣，先取消勾選）
 *      Camera View / Crop View / Result Text ← 沿用舊版的 UI
 *   3. 把舊的 WebcamMobileNet 元件取消勾選
 */
public class ElementCardRecognizer : MonoBehaviour
{
    [Header("Model")]
    public ModelAsset modelAsset;
    public BackendType backend = BackendType.GPUCompute;

    [Header("Quest Camera")]
    [Tooltip("Quest 上用的 PassthroughCameraAccess（Inspector 先取消勾選，拿到權限後會自動開啟）。電腦上會改用 Webcam。")]
    public PassthroughCameraAccess questCamera;

    [Header("UI")]
    public RawImage cameraView;
    public RawImage cropView;
    public TMP_Text resultText;

    [Header("Crop（裁切框）")]
    [Tooltip("裁切正方形邊長 / 畫面短邊。卡片在 Crop View 裡約佔 5~7 成最好")]
    [Range(0.15f, 1f)] public float cropFraction = 0.35f;
    [Tooltip("裁切中心（0~1）。Quest 相機在頭盔側邊，卡片在正前方卻偏一邊時微調這裡")]
    public Vector2 cropCenter = new Vector2(0.5f, 0.5f);
    [Tooltip("Crop View 上下顛倒時勾選")]
    public bool flipVertical = false;
    [Tooltip("電腦上用筆電鏡頭時的裁切大小（筆電鏡頭視野比 Quest 窄，框要大一點）")]
    [Range(0.15f, 1f)] public float webcamCropFraction = 0.7f;

    [Tooltip("電腦上要用第幾個鏡頭（-1 = 自動，跳過名稱含 Virtual / OBS 等的虛擬鏡頭）。按 Play 後 Console 會列出所有鏡頭編號")]
    public int webcamIndex = -1;

    [Header("Debug（電腦上的除錯畫面）")]
    [Tooltip("在 Game 視窗右上角顯示模型看到的畫面和 5 類機率（只在 Unity Editor 中顯示）")]
    public bool showDebugOnScreen = true;

    [Header("Decision（判斷規則）")]
    public float inferenceInterval = 0.1f;
    [Tooltip("最高機率超過這個值才算數")]
    [Range(0f, 1f)] public float minConfidence = 0.7f;
    [Tooltip("連續幾次推論都是同一個元素才算穩定（0.1 秒一次 × 5 = 0.5 秒）")]
    public int stableCount = 5;

    [Header("Confirm（確認方式）")]
    [Tooltip("勾選：認出穩定就自動確認，不用按鍵。同一張卡要先移開（畫面回到背景）才會再觸發一次")]
    public bool autoConfirm = true;

    [Header("Controller（autoConfirm 關閉時才用得到）")]
    public OVRInput.Button confirmButton = OVRInput.Button.One;   // A
    public OVRInput.Button saveCropButton = OVRInput.Button.Two;  // B

    // ===== 給其他腳本（例如 GameManager）讀取 =====
    public static readonly string[] Labels = { "C", "H", "N", "O", "background" };
    const int BackgroundIndex = 4;

    /// <summary>目前穩定辨識到的元素（"C" "H" "N" "O"），沒有則為空字串</summary>
    public string StableElement { get; private set; } = "";
    /// <summary>最近一次推論的 5 類機率，順序同 Labels</summary>
    public float[] Probs { get; } = new float[5];
    /// <summary>每次推論完成：(穩定的元素或空字串, 最高機率)</summary>
    public event Action<string, float> OnClassified;
    /// <summary>玩家按下確認鍵、且卡片穩定時觸發：參數為 "C" / "H" / "N" / "O"</summary>
    public event Action<string> OnElementConfirmed;

    public string CameraStatus { get; private set; } = "尚未啟動";
    public string CameraMessage { get; private set; } = "請確認模型與相機設定。";
    public float LastConfidence { get; private set; }
    public int StableSampleCount { get { int count = 0, last = -2; foreach (int item in history) { count = item < 0 || item == BackgroundIndex ? 0 : item == last ? count + 1 : 1; last = item; } return count; } }
    public Texture CropTexture => cropRT;
    public bool DebugOverlaySuppressed { get; set; }
    const int Size = 224;
    const string HeadsetCameraPermission = "horizonos.permission.HEADSET_CAMERA";

    WebCamTexture webcam;
    RenderTexture cropRT;
    Tensor<float> input;
    Worker worker;
    float timer;
    bool checkedSoftmax;
    readonly Queue<int> history = new Queue<int>();
    string lockedElement = "";   // 自動確認過、還沒移開的元素

    void Start()
    {
        // 沒有手動指定時，自動找場景裡的 PassthroughCameraAccess（包含未啟用的）
        if (questCamera == null)
            questCamera = FindFirstObjectByType<PassthroughCameraAccess>(FindObjectsInactive.Include);

        if (modelAsset == null)
        {
            CameraStatus = "缺少模型";
            CameraMessage = "請在 Model Asset 指定 element_cards.onnx。";
            enabled = false;
            return;
        }
        // 模型已內含標準化與 softmax，直接載入即可
        var model = ModelLoader.Load(modelAsset);
        worker = new Worker(model, backend);

        input = new Tensor<float>(new TensorShape(1, 3, Size, Size));
        cropRT = new RenderTexture(Size, Size, 0);
        if (cropView) cropView.texture = cropRT;

        if (Application.platform == RuntimePlatform.Android && questCamera != null)
            StartQuestCamera();
        else
            StartWebcam();
    }

    void StartWebcam()
    {
        var devices = WebCamTexture.devices;
        if (devices.Length == 0)
        {
            CameraStatus = "找不到相機";
            CameraMessage = "PC 請接上實體 Webcam；也可以先用引導的練習原子測試。";
            Debug.LogWarning("[ElementCard] 找不到任何鏡頭");
            Show("No camera found");
            enabled = false;
            return;
        }

        // 列出所有鏡頭，方便在 Inspector 指定 Webcam Index
        var list = new StringBuilder("[ElementCard] 可用的鏡頭：");
        for (int i = 0; i < devices.Length; i++) list.Append($"\n  {i}: {devices[i].name}");
        Debug.Log(list.ToString());

        int pick = webcamIndex;
        if (pick < 0 || pick >= devices.Length)
        {
            pick = -1;
            string[] virtualWords = { "virtual", "obs", "link", "droidcam", "snap", "manycam", "xsplit", "nvidia broadcast", "unity", "meta quest", "oculus" };
            for (int i = 0; i < devices.Length; i++)
            {
                string n = devices[i].name.ToLowerInvariant();
                bool isVirtual = false;
                foreach (var w in virtualWords) if (n.Contains(w)) { isVirtual = true; break; }
                if (!isVirtual) { pick = i; break; }
            }
        }
        if (pick < 0)
        {
            CameraStatus = "沒有實體 Webcam";
            CameraMessage = "只找到 Quest / OBS 等虛擬相機。請接上實體 Webcam，或在 Quest 實機測試；練習生成不受影響。";
            Show(CameraMessage);
            return;
        }
        CameraStatus = "相機啟動中";
        CameraMessage = "使用 " + devices[pick].name + "；請將字卡放在裁切框中央。";
        Debug.Log($"[ElementCard] 使用鏡頭 {pick}: {devices[pick].name}");
        webcam = new WebCamTexture(devices[pick].name, 1280, 720, 30);
        webcam.Play();
    }

    void StartQuestCamera()
    {
#if UNITY_ANDROID
        if (Permission.HasUserAuthorizedPermission(HeadsetCameraPermission))
        {
            questCamera.enabled = true;
            CameraStatus = "Quest 相機啟動中";
            CameraMessage = "權限已允許，等待相機畫面。";
            return;
        }
        questCamera.enabled = false;
        CameraStatus = "等待相機權限";
        CameraMessage = "請在頭盔允許相機權限，才能辨識元素卡。";
        Show("Waiting for camera permission...");
        var callbacks = new PermissionCallbacks();
        callbacks.PermissionGranted += _ => { questCamera.enabled = true; CameraStatus = "Quest 相機啟動中"; CameraMessage = "請將字卡置於裁切框中央。"; };
        callbacks.PermissionDenied += _ => { CameraStatus = "相機權限被拒絕"; CameraMessage = "請在裝置設定允許本應用程式使用相機，然後重新進入。"; Show("Camera permission denied"); };
        Permission.RequestUserPermission(HeadsetCameraPermission, callbacks);
#endif
    }

    Texture GetSource()
    {
        // 電腦上一律用筆電鏡頭：Editor 裡的 PassthroughCameraAccess 只會給 Meta 的模擬色條
        if (!Application.isEditor && questCamera != null && questCamera.enabled && questCamera.IsPlaying)
            return questCamera.GetTexture();
        if (webcam != null && webcam.isPlaying && webcam.width > 16)
            return webcam;
        return null;
    }

    void Update()
    {
        if (!autoConfirm && ConfirmPressed() && StableElement != "")
        {
            Debug.Log($"[ElementCard] 確認：{StableElement}");
            OnElementConfirmed?.Invoke(StableElement);
            history.Clear();
            StableElement = "";
        }
        if (SavePressed()) SaveCrop();

        Texture source = GetSource();
        if (source == null) return;
        CameraStatus = "畫面已就緒";
        if (cameraView && cameraView.texture != source) cameraView.texture = source;

        timer += Time.deltaTime;
        if (timer < inferenceInterval) return;
        timer = 0f;
        Classify(source);
    }

    void Classify(Texture source)
    {
        // 1. 裁正方形並縮成 224x224
        float w = source.width, h = source.height;
        float frac = (source == webcam) ? webcamCropFraction : cropFraction;
        float side = Mathf.Min(w, h) * frac;
        var scale = new Vector2(side / w, side / h);
        var offset = new Vector2(cropCenter.x - scale.x / 2f, cropCenter.y - scale.y / 2f);
        if (flipVertical)
        {
            offset.y += scale.y;
            scale.y = -scale.y;
        }
        Graphics.Blit(source, cropRT, scale, offset);

        // 2. 推論（輸入 RGB 0~1，不用再標準化）
        TextureConverter.ToTensor(cropRT, input);
        worker.Schedule(input);
        using (var probT = (worker.PeekOutput() as Tensor<float>).ReadbackAndClone())
        {
            for (int i = 0; i < Probs.Length; i++) Probs[i] = probT[i];
        }

        LastConfidence = 0f;
        for (int i = 0; i < Probs.Length; i++) LastConfidence = Mathf.Max(LastConfidence, Probs[i]);

        if (!checkedSoftmax)
        {
            checkedSoftmax = true;
            float sum = 0f;
            foreach (var p in Probs) sum += p;
            if (Mathf.Abs(sum - 1f) > 0.05f)
                Debug.LogWarning($"[ElementCard] 模型輸出加總 = {sum:0.00}，看起來不是機率，請確認放的是 element_cards.onnx。");
        }

        // 3. 最高機率 + 連續幀判斷
        int best = 0;
        for (int i = 1; i < Probs.Length; i++) if (Probs[i] > Probs[best]) best = i;

        history.Enqueue(Probs[best] >= minConfidence ? best : -1);
        while (history.Count > stableCount) history.Dequeue();
        StableElement = IsStable(out int idx) ? Labels[idx] : "";
        OnClassified?.Invoke(StableElement, Probs[best]);

        // 自動確認：穩定時觸發一次；卡片移開（判斷為背景）才解鎖
        if (autoConfirm)
        {
            if (best == BackgroundIndex) lockedElement = "";
            if (StableElement != "" && StableElement != lockedElement)
            {
                lockedElement = StableElement;
                Debug.Log($"[ElementCard] 自動確認：{StableElement}");
                OnElementConfirmed?.Invoke(StableElement);
            }
        }

        // 4. 顯示
        var sb = new StringBuilder();
        if (StableElement != "") sb.AppendLine(autoConfirm ? $"{StableElement}  <size=60%>detected</size>" : $"{StableElement}  <size=60%>Press A to confirm</size>");
        else if (best == BackgroundIndex) sb.AppendLine("Show a card");
        else sb.AppendLine($"{Labels[best]}?  {Probs[best] * 100f:0}%  <size=60%>hold steady</size>");
        sb.Append("<size=50%>");
        for (int i = 0; i < Labels.Length; i++)
            sb.Append($"\n{(i == best ? "> " : "   ")}{Labels[i]}  {Probs[i] * 100f:0}%");
        sb.Append("</size>");
        Show(sb.ToString());
    }

    bool IsStable(out int idx)
    {
        idx = -1;
        if (history.Count < stableCount) return false;
        foreach (int c in history)
        {
            if (c < 0 || c == BackgroundIndex) return false;
            if (idx == -1) idx = c;
            else if (c != idx) return false;
        }
        return idx >= 0;
    }

    bool ConfirmPressed()
    {
        if (OVRInput.GetDown(confirmButton, OVRInput.Controller.RTouch)) return true;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    bool SavePressed()
    {
        if (OVRInput.GetDown(saveCropButton, OVRInput.Controller.RTouch)) return true;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    // 存下模型實際看到的畫面
    // Quest：/sdcard/Android/data/<套件名稱>/files/crops/
    // 電腦：Application.persistentDataPath/crops（Console 會印出完整路徑）
    void SaveCrop()
    {
        if (cropRT == null) return;
        var dir = Path.Combine(Application.persistentDataPath, "crops");
        Directory.CreateDirectory(dir);
        var prev = RenderTexture.active;
        RenderTexture.active = cropRT;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        int best = 0;
        for (int i = 1; i < Probs.Length; i++) if (Probs[i] > Probs[best]) best = i;
        var path = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Labels[best]}.jpg");
        File.WriteAllBytes(path, tex.EncodeToJPG(92));
        Destroy(tex);
        Debug.Log($"[ElementCard] 已存：{path}");
    }

    // ===== 電腦上的除錯畫面：Game 視窗右上角 =====
    GUIStyle debugStyle;
    void OnGUI()
    {
        if (DebugOverlaySuppressed || !showDebugOnScreen || !Application.isEditor || cropRT == null) return;
        if (debugStyle == null)
            debugStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, richText = true };

        const float size = 260f;
        float x = Screen.width - size - 20f, y = 20f;
        GUI.Box(new Rect(x - 10, y - 10, size + 20, size + 210), "");
        GUI.DrawTexture(new Rect(x, y, size, size), cropRT, ScaleMode.ScaleToFit, false);

        int best = 0;
        for (int i = 1; i < Probs.Length; i++) if (Probs[i] > Probs[best]) best = i;
        var sb = new StringBuilder();
        sb.AppendLine(StableElement != "" ? $"<color=lime><b>{StableElement} 確認</b></color>"
                     : best == BackgroundIndex ? "沒有卡片" : $"<color=yellow>{Labels[best]}? 穩定中…</color>");
        for (int i = 0; i < Labels.Length; i++)
            sb.AppendLine($"{(i == best ? "▶" : "  ")} {Labels[i]}  {Probs[i] * 100f:0}%");
        GUI.Label(new Rect(x, y + size + 5, size, 200), sb.ToString(), debugStyle);
    }

    void Show(string msg)
    {
        // 沒有接 UI 時不印 Log，避免每 0.1 秒洗版 Console
        if (resultText) resultText.text = msg;
    }

    void OnDestroy()
    {
        if (webcam) webcam.Stop();
        worker?.Dispose();
        input?.Dispose();
        if (cropRT) cropRT.Release();
    }
}
