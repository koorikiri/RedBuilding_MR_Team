using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Socket 式展示框：放開手的分子只要有原子進入吸附範圍，就吸到中心並判定。
///   成功 → 播放成功音效，分子固定在框內並緩慢自轉展示，不能再拿走。
///   失敗 → 播放失敗音效，停留片刻後把分子往指定方向輕輕丟出框外。
/// 單顆原子不會被吸附。展示框彼此距離請大於兩倍吸附半徑。
/// </summary>
public class DisplaySlot : MonoBehaviour
{
    [Tooltip("這個框需要的分子")]
    public MoleculeData target;

    [Tooltip("吸附中心；留空就用這個物件的位置")]
    public Transform snapPoint;

    [Tooltip("任一原子中心進入此半徑（公尺）就吸附")]
    public float snapRadius = 0.12f;

    [Header("顏色回饋（可留空）")]
    public Renderer indicator;
    public Color idleColor = Color.white;
    public Color successColor = Color.green;
    public Color failColor = Color.red;

    [Header("音效（把音檔拖進來即可，留空就不播）")]
    [Tooltip("播放用的 AudioSource；留空會自動使用或新增這個物件上的")]
    public AudioSource audioSource;
    public AudioClip successClip;
    public AudioClip failClip;
    [Range(0f, 1f)] public float volume = 1f;

    [Header("判定失敗：丟出分子")]
    [Tooltip("失敗後，分子在框內停留多久（秒）才被丟出，讓玩家看到紅色回饋")]
    public float ejectDelay = 0.6f;

    [Tooltip("丟出方向（在下方『方向參考』的座標系中）。預設 X 負向 + Y 正向，也就是 45 度角")]
    public Vector3 ejectDirection = new Vector3(-1f, 1f, 0f);

    [Tooltip("丟出的初速（公尺/秒）。數字越大丟越遠；2 約落在 40 公分外")]
    public float ejectSpeed = 2f;

    [Tooltip("丟出後，紅色回饋再維持多久（秒）才恢復")]
    public float failColorHold = 1f;

    [Tooltip("丟出方向與自轉軸的參考座標系；留空使用最上層的父物件（ScienceLab_Root）")]
    public Transform directionSpace;

    [Header("判定成功：自轉展示")]
    [Tooltip("自轉速度（度/秒）")]
    public float spinSpeed = 20f;

    [Tooltip("自轉軸（在『方向參考』的座標系中），預設垂直轉")]
    public Vector3 spinAxis = Vector3.up;

    [Header("事件（之後接說明／提示面板）")]
    public UnityEvent onSuccess;
    public UnityEvent onFail;
    public UnityEvent onCleared;

    public bool IsCompleted { get; private set; }
    public MoleculeCheckResult LastResult { get; private set; }
    public int OccupantCount => occupant.Count;

    public bool ContainsAny(IReadOnlyCollection<Atom> atoms)
    {
        foreach (var atom in atoms) if (occupant.Contains(atom)) return true;
        return false;
    }

    /// <summary>取回此框中的分子供重新組裝，不影響其他展示框。</summary>
    public Atom[] TakeForReassembly()
    {
        var released = occupant.FindAll(a => a != null).ToArray();
        pendingEject = false;
        ejectAt = resetColorAt = spinAngle = 0f;
        IsCompleted = false;
        LastResult = MoleculeCheckResult.Incomplete;
        spinEntries.Clear();
        occupant.Clear();
        ignoreUntilLeft.Clear();
        foreach (var atom in released) atom.Undock();
        SetColor(idleColor);
        onCleared?.Invoke();
        return released;
    }

    struct SpinEntry
    {
        public Atom atom;
        public Vector3 offset;     // 相對於吸附中心
        public Quaternion rotation;
    }

    readonly List<Atom> occupant = new List<Atom>();
    readonly List<Atom> candidate = new List<Atom>();
    readonly List<SpinEntry> spinEntries = new List<SpinEntry>();
    readonly HashSet<Atom> ignoreUntilLeft = new HashSet<Atom>();

    bool pendingEject;
    float ejectAt;
    float resetColorAt;
    float spinAngle;

    Vector3 Center => snapPoint != null ? snapPoint.position : transform.position;
    Transform DirSpace => directionSpace != null ? directionSpace : transform.root;

    void Awake()
    {
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f; // 3D 音效，從展示框的位置發出
        }
    }

    void Start()
    {
        SetColor(idleColor);
    }

    void FixedUpdate()
    {
        if (target == null || IsCompleted) return;

        if (resetColorAt > 0f && Time.time >= resetColorAt)
        {
            resetColorAt = 0f;
            SetColor(idleColor);
            onCleared?.Invoke();
        }

        if (pendingEject)
        {
            if (Time.time >= ejectAt) Eject();
            return;
        }

        TryCapture();
    }

    // 自轉用 Update：畫面每一幀都更新，比 FixedUpdate 順
    void Update()
    {
        if (!IsCompleted || spinEntries.Count == 0) return;

        spinAngle += spinSpeed * Time.deltaTime;
        Quaternion q = Quaternion.AngleAxis(spinAngle, DirSpace.TransformDirection(spinAxis).normalized);
        Vector3 center = Center;

        foreach (var e in spinEntries)
        {
            if (e.atom == null) continue;
            e.atom.transform.SetPositionAndRotation(center + q * e.offset, q * e.rotation);
        }
    }

    void TryCapture()
    {
        Vector3 center = Center;
        var all = Atom.Registry;

        for (int i = 0; i < all.Count; i++)
        {
            Atom a = all[i];
            if (a.IsDocked) continue;

            float dist = Vector3.Distance(a.transform.position, center);

            // 剛被丟出去的分子，要先離開範圍才會再被吸回來
            if (ignoreUntilLeft.Contains(a))
            {
                if (dist > snapRadius) ignoreUntilLeft.Remove(a);
                continue;
            }

            if (dist > snapRadius) continue;

            a.GetMolecule(candidate);
            if (candidate.Count < 2 || !IsReady(candidate)) continue;

            Capture();
            return;
        }
    }

    // 整個分子都放開手、且沒有等待中的鍵角排列，才能吸附
    static bool IsReady(List<Atom> atoms)
    {
        foreach (var a in atoms)
            if (a.IsHeld || a.HasPendingLayout) return false;
        return true;
    }

    void Capture()
    {
        occupant.Clear();
        occupant.AddRange(candidate);

        LastResult = MoleculeRecognizer.Check(occupant, target);
        bool ok = LastResult == MoleculeCheckResult.Correct;

        // 分子中心（各原子平均位置）移到吸附點，保持原本的朝向
        Vector3 mid = Vector3.zero;
        foreach (var a in occupant) mid += a.Body.position;
        mid /= occupant.Count;
        Vector3 offset = Center - mid;

        // 固定期間都不能被抓走（失敗的會馬上被丟出，成功的永久展示）
        foreach (var a in occupant) a.Dock(a.Body.position + offset, false);
        Physics.SyncTransforms();

        LogResult();

        resetColorAt = 0f;

        if (ok)
        {
            IsCompleted = true;
            BeginSpin();
            SetColor(successColor);
            Play(successClip);
            onSuccess?.Invoke();
        }
        else
        {
            pendingEject = true;
            ejectAt = Time.time + ejectDelay;
            SetColor(failColor);
            Play(failClip);
            onFail?.Invoke();
        }
    }

    // ---------- 失敗：丟出 ----------

    void Eject()
    {
        pendingEject = false;
        resetColorAt = Time.time + failColorHold;

        Vector3 dir = DirSpace.TransformDirection(ejectDirection).normalized;
        Vector3 velocity = dir * ejectSpeed;

        foreach (var a in occupant)
        {
            if (a == null) continue;

            a.Undock(); // 解除固定，並恢復可被抓取
            ignoreUntilLeft.Add(a);

            if (!a.Body.isKinematic)
            {
                a.Body.linearVelocity = velocity;
                a.Body.angularVelocity = Vector3.zero;
            }
        }
        occupant.Clear();
    }

    // ---------- 成功：自轉展示 ----------

    void BeginSpin()
    {
        spinEntries.Clear();
        spinAngle = 0f;

        Vector3 center = Center;
        foreach (var a in occupant)
        {
            spinEntries.Add(new SpinEntry
            {
                atom = a,
                offset = a.Body.position - center,
                rotation = a.Body.rotation
            });
        }
    }

    // ---------- 共用 ----------

    void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, volume);
    }

    // 只在編輯器與開發版輸出判定結果
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    void LogResult()
    {
        Debug.Log($"[DisplaySlot] {target.formula}: {LastResult}", this);
    }

    // 用 MaterialPropertyBlock 改色，不會替每個展示框複製一份材質
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    MaterialPropertyBlock colorBlock;

    void SetColor(Color c)
    {
        if (indicator == null) return;

        if (colorBlock == null) colorBlock = new MaterialPropertyBlock();
        indicator.GetPropertyBlock(colorBlock);
        // 同時寫兩個常見的顏色屬性，不論用 FrameOutline（_BaseColor）還是一般材質（_Color）都適用
        colorBlock.SetColor(BaseColorId, c);
        colorBlock.SetColor(ColorId, c);
        indicator.SetPropertyBlock(colorBlock);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(Center, snapRadius);

        // 丟出方向
        Gizmos.color = Color.red;
        Vector3 d = DirSpace.TransformDirection(ejectDirection).normalized * 0.3f;
        Gizmos.DrawLine(Center, Center + d);
        Gizmos.DrawSphere(Center + d, 0.01f);
    }
}
