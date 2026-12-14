using System.Collections.Generic;
using UnityEngine;

/*
 * AtomSpawner（PaulingWorld）
 * ===========================
 * 接收 ElementCardRecognizer 的辨識結果，在玩家面前生成對應的原子 prefab。
 * 生成的原子帶有組員寫好的 Atom + LabGrabbable，可以直接用搖桿抓取、靠近成鍵。
 *
 * 用法：
 *   1. 掛在「場景最外層」的物件上，不要放在 ScienceLab_Root 底下：
 *      Quest 上 ScienceLab_Root 要等房間對位成功才會開啟，放在底下的話對位前腳本不會執行
 *   2. Recognizer      ← 場景裡掛著 ElementCardRecognizer 的物件
 *      Spawn Parent    ← ScienceLab_Root/PaulingWorld（原子要放這底下才會受 MR 遮擋）
 *      四個 Prefab     ← Experiments/PaulingWorld/Prefabs 裡的 Hydrogen / Carbon / Nitrogen / Oxygen
 *   3. Head 可留空：自動使用目前啟用的相機（Quest 是 CenterEyeAnchor，按 Play 時是 PC 模擬器的相機）
 *
 * 測試：Inspector 元件右上角 ⋮ 選單有「Test Spawn H / C / N / O」，不用字卡也能先試生成。
 */
public class AtomSpawner : MonoBehaviour
{
    [Header("References")]
    public ElementCardRecognizer recognizer;
    [Tooltip("生成的原子放在這底下：ScienceLab_Root/PaulingWorld")]
    public Transform spawnParent;
    [Tooltip("可選：固定在 PaulingWorld 的生成位置；設定後不會依玩家位置生成")]
    public Transform spawnAnchor;
    [Tooltip("玩家頭部。留空會自動用目前啟用的相機")]
    public Transform head;

    [Header("Room Alignment（房間對位）")]
    [Tooltip("保留舊場景欄位。所有原子一律生成在 ScienceLab_Root/PaulingWorld，該區未啟用時停止生成。")]
    public bool requireAlignedRoom = true;

    [Header("Prefabs")]
    public GameObject hydrogenPrefab;
    public GameObject carbonPrefab;
    public GameObject nitrogenPrefab;
    public GameObject oxygenPrefab;

    [Header("Spawn Position")]
    [Tooltip("生成在頭部前方幾公尺")]
    public float distance = 0.4f;
    [Tooltip("相對眼睛高度的上下偏移（負值 = 往下，大約胸口高度）")]
    public float heightOffset = -0.15f;
    [Tooltip("連續生成時左右錯開的距離，避免原子疊在一起")]
    public float sideSpacing = 0.12f;

    [Header("PC 模擬器測試")]
    [Tooltip("在 Unity Editor 用 PC 模擬器時，原子直接生在模擬手把的射線上（右、左輪流），生出來就點得到。Quest 上不影響")]
    public bool spawnOnPcRay = true;
    [Tooltip("生在射線上距離手把多遠")]
    public float pcRayDistance = 0.5f;

    [Header("Physics")]
    [Tooltip("勾選：生成的原子不受重力，會漂浮在空中方便組裝。取消：照 prefab 原本設定（會掉到地上）")]
    public bool disableGravity = true;
    [Tooltip("漂浮時的移動阻尼，避免被碰到後一直飄走")]
    public float floatDamping = 3f;
    [Tooltip("可選：實驗區範圍，原子離開範圍會被 LabGrabbable 拉回生成位置")]
    public BoxCollider zoneBounds;

    [Header("Limit")]
    [Tooltip("場上最多幾顆原子，超過會刪掉最舊的")]
    public int maxAtoms = 20;

    readonly List<GameObject> spawned = new List<GameObject>();
    int spawnIndex;
    public event System.Action<string, GameObject> OnAtomSpawned;
    public string LastSpawnFailure { get; private set; } = "";

    [Tooltip("Spawn Parent 沒有指定時，自動尋找這個名稱的物件")]
    public string spawnParentName = "PaulingWorld";

    void Awake()
    {
        // 做成 prefab 後拖進任何場景都能直接用：欄位沒填就自動尋找
        if (recognizer == null) recognizer = GetComponent<ElementCardRecognizer>();
        if (recognizer == null) recognizer = FindFirstObjectByType<ElementCardRecognizer>(FindObjectsInactive.Include);
        if (spawnParent == null && !string.IsNullOrEmpty(spawnParentName))
        {
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == spawnParentName && t.gameObject.scene.IsValid()) { spawnParent = t; break; }
            if (spawnParent == null) Debug.LogWarning($"[AtomSpawner] 找不到名為 {spawnParentName} 的物件");
        }
    }

    void OnEnable()
    {
        if (recognizer != null) recognizer.OnElementConfirmed += HandleConfirmed;
        else Debug.LogWarning("[AtomSpawner] 沒有指定 Recognizer，只能用 Test Spawn 測試。");
    }

    void OnDisable()
    {
        if (recognizer != null) recognizer.OnElementConfirmed -= HandleConfirmed;
    }

    // 事件需要沒有回傳值的函式，所以用這個轉接到 Spawn
    void HandleConfirmed(string element) => Spawn(element);

    /// <summary>生成一顆原子。element = "H" / "C" / "N" / "O"</summary>
    public GameObject Spawn(string element)
    {
        LastSpawnFailure = "";
        if (!spawnParent || spawnParent.name != "PaulingWorld" || !spawnParent.parent || spawnParent.parent.name != "ScienceLab_Root")
        {
            spawnParent = null;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "PaulingWorld" && t.parent && t.parent.name == "ScienceLab_Root" && t.gameObject.scene == gameObject.scene) { spawnParent = t; break; }
        }
        if (!spawnParent || !spawnParent.gameObject.activeInHierarchy)
        {
            LastSpawnFailure = "ScienceLab_Root/PaulingWorld 尚未就緒，請先完成房間對位";
            return null;
        }
        GameObject prefab = PrefabFor(element);
        if (prefab == null)
        {
            LastSpawnFailure = $"沒有設定 {element} 的 Prefab";
            Debug.LogWarning($"[AtomSpawner] 沒有設定元素 {element} 的 prefab");
            return null;
        }

        Transform h = GetHead();
        if (h == null)
        {
            LastSpawnFailure = "找不到啟用中的相機";
            Debug.LogWarning("[AtomSpawner] 找不到啟用中的相機，無法決定生成位置");
            return null;
        }

        // 水平方向的正前方（不受低頭抬頭影響），左右輪流錯開
        Vector3 forward = Vector3.ProjectOnPlane(h.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f) forward = h.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float side = ((spawnIndex % 5) - 2) * sideSpacing;   // -2,-1,0,1,2 輪流
        spawnIndex++;

        Vector3 pos = h.position + forward * distance + Vector3.up * heightOffset + right * side;
        Quaternion rot = Quaternion.LookRotation(forward, Vector3.up);

        // PC 模擬器：生在模擬手把的射線上，右手、左手輪流，同一條射線上往前錯開
        if (spawnAnchor)
        {
            pos = spawnAnchor.position + spawnAnchor.right * side;
            rot = spawnAnchor.rotation;
        }
        else if (Application.isEditor && spawnOnPcRay)
        {
            bool useRight = (spawnIndex % 2) == 1;   // spawnIndex 已經 +1：第 1 顆右手、第 2 顆左手…
            GameObject hand = GameObject.Find(useRight ? "PC_RightHand" : "PC_LeftHand");
            if (hand != null)
            {
                float along = pcRayDistance + ((spawnIndex - 1) / 2 % 4) * 0.15f;
                pos = hand.transform.position + hand.transform.forward * along;
            }
        }

        GameObject atom = Instantiate(prefab, pos, rot, spawnParent);
        atom.name = $"{prefab.name}_{spawnIndex}";

        var rb = atom.GetComponent<Rigidbody>();
        if (rb != null && disableGravity)
        {
            rb.useGravity = false;
            rb.linearDamping = floatDamping;
        }

        var grab = atom.GetComponent<LabGrabbable>();
        if (grab != null && zoneBounds != null) grab.zoneBounds = zoneBounds;

        spawned.Add(atom);
        TrimOldAtoms();

        Debug.Log($"[AtomSpawner] 生成 {element} @ {pos}");
        OnAtomSpawned?.Invoke(element, atom);
        return atom;
    }

    GameObject PrefabFor(string element)
    {
        switch (element)
        {
            case "H": return hydrogenPrefab;
            case "C": return carbonPrefab;
            case "N": return nitrogenPrefab;
            case "O": return oxygenPrefab;
            default: return null;
        }
    }

    Transform GetHead()
    {
        if (head != null && head.gameObject.activeInHierarchy) return head;
        if (Camera.main != null && Camera.main.isActiveAndEnabled) return Camera.main.transform;
        foreach (var cam in Camera.allCameras)
            if (cam.isActiveAndEnabled) return cam.transform;
        return null;
    }

    void TrimOldAtoms()
    {
        spawned.RemoveAll(a => a == null);
        while (spawned.Count > maxAtoms)
        {
            Destroy(spawned[0]);
            spawned.RemoveAt(0);
        }
    }

    /// <summary>清掉所有生成的原子（可接到重置按鈕）</summary>
    [ContextMenu("Clear All Atoms（清除全部原子）")]
    public void ClearAll()
    {
        foreach (var a in spawned) if (a != null) Destroy(a);
        spawned.Clear();
        spawnIndex = 0;
    }

    // ---- Editor 測試用：Inspector 元件右上角 ⋮ 選單 ----
    [ContextMenu("Test Spawn H")] void TestH() => Spawn("H");
    [ContextMenu("Test Spawn C")] void TestC() => Spawn("C");
    [ContextMenu("Test Spawn N")] void TestN() => Spawn("N");
    [ContextMenu("Test Spawn O")] void TestO() => Spawn("O");
}
