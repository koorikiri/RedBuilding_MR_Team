using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 展示框旁邊的說明／提示面板。
///   一開始隱藏。
///   判定成功 → 常駐顯示該分子的名稱與說明（文字來自 MoleculeData.description）。
///   判定失敗 → 顯示原因與組裝提示（文字來自 MoleculeData.hint），幾秒後自動消失。
/// 會自動監聽同一個 DisplaySlot 的 onSuccess / onFail 事件，不需要在 Inspector 接事件。
/// </summary>
public class MoleculeInfoPanel : MonoBehaviour
{
    [Header("連結")]
    [Tooltip("要監聽的展示框；留空會往上層父物件找")]
    public DisplaySlot slot;

    [Tooltip("用來顯示/隱藏面板的 Canvas；留空會使用這個物件上的")]
    public Canvas canvas;

    public TMP_Text titleText;
    public TMP_Text bodyText;

    [Tooltip("結構式圖片（可留空；MoleculeData 沒有放圖片時會自動隱藏）")]
    public Image structureImage;

    [Header("顯示設定")]
    [Tooltip("失敗提示顯示多久（秒）後自動消失")]
    public float hintDuration = 5f;

    [Header("通用文字（可直接修改）")]
    [Tooltip("成功時的標題。{0} = 分子名稱，{1} = 化學式")]
    public string successTitleFormat = "{0}（{1}）";

    [Tooltip("失敗時的標題")]
    public string hintTitle = "組裝提示";

    [TextArea] public string incompleteReason = "分子還沒組完整，還有原子的鍵沒有接滿。";
    [TextArea] public string wrongAtomsReason = "原子的種類或數量不對。";
    [TextArea] public string wrongStructureReason = "原子都對了，但連接的方式不一樣。";

    Coroutine hideRoutine;

    void Awake()
    {
        if (slot == null) slot = GetComponentInParent<DisplaySlot>();
        if (canvas == null) canvas = GetComponent<Canvas>();

        if (slot != null)
        {
            slot.onSuccess.AddListener(OnSuccess);
            slot.onFail.AddListener(OnFail);
        }
        else
        {
            Debug.LogWarning("[MoleculeInfoPanel] 找不到 DisplaySlot，請在 Inspector 指定。", this);
        }
    }

    void Start()
    {
        Hide();
    }

    void OnDestroy()
    {
        if (slot != null)
        {
            slot.onSuccess.RemoveListener(OnSuccess);
            slot.onFail.RemoveListener(OnFail);
        }
    }

    // ---------- 事件 ----------

    void OnSuccess()
    {
        StopHideTimer();

        MoleculeData data = slot.target;
        SetTexts(
            string.Format(successTitleFormat, data.displayName, data.formula),
            data.description,
            data.structureImage);
        Show();
        // 成功後常駐，不會自動隱藏
    }

    void OnFail()
    {
        if (slot.IsCompleted) return;
        StopHideTimer();

        MoleculeData data = slot.target;
        string reason = ReasonFor(slot.LastResult);
        string body = string.IsNullOrEmpty(data.hint) ? reason : reason + "\n" + data.hint;

        SetTexts(hintTitle, body, null);
        Show();
        hideRoutine = StartCoroutine(HideAfter(hintDuration));
    }

    string ReasonFor(MoleculeCheckResult result)
    {
        switch (result)
        {
            case MoleculeCheckResult.Incomplete:     return incompleteReason;
            case MoleculeCheckResult.WrongAtoms:     return wrongAtomsReason;
            case MoleculeCheckResult.WrongStructure: return wrongStructureReason;
            default: return "";
        }
    }

    // ---------- 顯示控制 ----------

    void SetTexts(string title, string body, Sprite image)
    {
        if (titleText != null) titleText.text = title;
        if (bodyText != null) bodyText.text = body;

        if (structureImage != null)
        {
            structureImage.sprite = image;
            structureImage.gameObject.SetActive(image != null);
        }
    }

    void Show()
    {
        if (canvas != null) canvas.enabled = true;
    }

    void Hide()
    {
        StopHideTimer();
        if (canvas != null) canvas.enabled = false;
    }

    IEnumerator HideAfter(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        hideRoutine = null;
        if (slot != null && !slot.IsCompleted) Hide();
    }

    void StopHideTimer()
    {
        if (hideRoutine != null)
        {
            StopCoroutine(hideRoutine);
            hideRoutine = null;
        }
    }
}
