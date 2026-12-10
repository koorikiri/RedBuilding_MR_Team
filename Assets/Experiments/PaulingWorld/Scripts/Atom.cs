using System.Collections.Generic;
using UnityEngine;

/// <summary>四種可用的原子。</summary>
public enum AtomElement
{
    Hydrogen = 0, // H
    Carbon   = 1, // C
    Nitrogen = 2, // N
    Oxygen   = 3  // O
}

/// <summary>
/// 掛在原子 prefab 上。依「價鍵理論」管理共價鍵：
///   H=1, O=2, N=3, C=4 個可成鍵電子（價數）。
///   一個原子「已用價數」= 它所有鍵的鍵級總和，剩餘價數 &gt; 0 才能再成鍵。
/// 搖桿抓著原子（LabGrabbable 會把它設成 kinematic）靠近另一個原子時自動成鍵。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(LabGrabbable))]
public class Atom : MonoBehaviour
{
    public const int MaxBondOrder = 3;

    [Header("Element")]
    public AtomElement element = AtomElement.Hydrogen;

    [Header("Bonding")]
    [Tooltip("兩顆原子『表面』距離小於此值（公尺）就會成鍵")]
    public float bondRange = 0.03f;

    [Tooltip("斷鍵後，這顆原子多久（秒）內不會再成鍵，避免剛拉開又立刻黏回去")]
    public float rebondCooldown = 1f;

    [Header("Geometry (VSEPR)")]
    [Tooltip("成鍵後依價層電子對互斥理論調整鍵角（H2O 104.5°、NH3 107°、CH4 109.5°、CO2 180°）")]
    public bool useVSEPR = true;

    [Tooltip("成鍵後兩顆原子『表面』之間保留的距離（公尺），也就是看得到的鍵長")]
    public float bondGap = 0.01f;

    [Header("Visual")]
    [Tooltip("鍵的外觀 prefab（Bonding.prefab）。留空會用內建圓柱代替")]
    public GameObject bondVisualPrefab;

    [Header("Physics")]
    [Tooltip("放開後的旋轉阻尼，避免分子在空中一直自轉")]
    public float angularDamping = 1f;

    // ---- 全域登記：場景中所有存活的原子 ----
    static readonly List<Atom> All = new List<Atom>();

    readonly List<Bond> bonds = new List<Bond>();
    Rigidbody rb;
    SphereCollider sphere;
    LabGrabbable grabbable;
    float lockUntil;

    // 「帶著走」模式：分子只有一隻手抓著時，其他原子暫時變成 kinematic，
    // 跟著被抓的原子做剛體移動（比純靠 FixedJoint 硬挺、不會 Q 彈）
    bool carried;
    Atom carryHolder;
    Vector3 carryOffPos;
    Quaternion carryOffRot = Quaternion.identity;

    // 兩隻手抓著的分子成鍵後，等放開一隻手再補做鍵角排列
    bool needsLayout;

    // 抓取前最後一次的位置／旋轉，以及上一個物理步是否被抓著
    Vector3 lastPos;
    Quaternion lastRot = Quaternion.identity;
    bool wasHeld;

    // 暫存用，避免每個 FixedUpdate 產生垃圾
    static readonly List<Atom> tmpMolecule = new List<Atom>();
    static readonly List<Atom> tmpLayoutMembers = new List<Atom>();

    // 被展示框吸附中：固定不動、不參與成鍵
    bool docked;

    public bool IsDocked => docked;
    public bool HasPendingLayout => needsLayout;
    public static IReadOnlyList<Atom> Registry => All;

    /// <summary>固定在指定位置。grabbable=false 代表之後不能再抓走。</summary>
    public void Dock(Vector3 position, bool grabbableAfter)
    {
        EndCarry();

        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        transform.position = position;
        rb.position = position;

        docked = true;
        grabbable.allowGrab = grabbableAfter;
    }

    /// <summary>解除固定，並恢復可被抓取。</summary>
    public void Undock()
    {
        if (!docked) return;
        docked = false;
        grabbable.allowGrab = true;

        // 被手抓著的那顆，kinematic 由 LabGrabbable 管
        if (!IsHeld) rb.isKinematic = false;
    }

    public Rigidbody Body => rb;
    public IReadOnlyList<Bond> Bonds => bonds;

    // ---------- 價鍵理論 ----------

    public static int ValenceOf(AtomElement e)
    {
        switch (e)
        {
            case AtomElement.Hydrogen: return 1;
            case AtomElement.Oxygen:   return 2;
            case AtomElement.Nitrogen: return 3;
            case AtomElement.Carbon:   return 4;
            default: return 0;
        }
    }

    public static string SymbolOf(AtomElement e)
    {
        switch (e)
        {
            case AtomElement.Hydrogen: return "H";
            case AtomElement.Oxygen:   return "O";
            case AtomElement.Nitrogen: return "N";
            case AtomElement.Carbon:   return "C";
            default: return "?";
        }
    }

    public int Valence => ValenceOf(element);

    public int UsedValence
    {
        get
        {
            int sum = 0;
            for (int i = 0; i < bonds.Count; i++) sum += bonds[i].order;
            return sum;
        }
    }

    public int FreeValence => Valence - UsedValence;

    /// <summary>世界座標下的半徑（球 collider 半徑 × 縮放）。</summary>
    public float Radius
    {
        get
        {
            float r = sphere != null ? sphere.radius : 0.5f;
            Vector3 s = transform.lossyScale;
            return r * Mathf.Max(s.x, Mathf.Max(s.y, s.z));
        }
    }

    /// <summary>目前是否被搖桿（手）抓著。被「帶著走」的原子不算。</summary>
    public bool IsHeld => grabbable != null && grabbable.IsHeld;

    /// <summary>
    /// 兩顆原子能否成鍵：不同顆、雙方都還有剩餘價數、都不在冷卻中、
    /// 且尚未屬於同一個分子（避免重複鍵與環）。
    /// </summary>
    public bool CanBondWith(Atom other)
    {
        if (other == null || other == this) return false;
        if (docked || other.docked) return false;
        if (FreeValence <= 0 || other.FreeValence <= 0) return false;
        if (Time.time < lockUntil || Time.time < other.lockUntil) return false;
        return true;
    }

    /// <summary>此原子所屬分子（透過鍵連通）的全部原子，含自己。</summary>
    public void GetMolecule(List<Atom> result)
    {
        result.Clear();
        result.Add(this);
        for (int i = 0; i < result.Count; i++)
        {
            var bs = result[i].bonds;
            for (int j = 0; j < bs.Count; j++)
            {
                Atom o = bs[j].Other(result[i]);
                if (o != null && !result.Contains(o)) result.Add(o);
            }
        }
    }

    // ---------- 生命週期 ----------

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        sphere = GetComponent<SphereCollider>();
        grabbable = GetComponent<LabGrabbable>();
        rb.angularDamping = Mathf.Max(rb.angularDamping, angularDamping);
        lastPos = rb.position;
        lastRot = rb.rotation;
    }

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
    }

    void OnDestroy()
    {
        BreakAllBonds(0f);
    }

    void FixedUpdate()
    {
        bool held = IsHeld;

        if (docked)
        {
            if (!held)
            {
                lastPos = rb.position;
                lastRot = rb.rotation;
                wasHeld = false;
                return;
            }

            // 從展示框抓出來：整個分子一起解除固定
            var members = new List<Atom>();
            GetMolecule(members);
            foreach (var m in members) m.Undock();
        }

        // 安全網：LabGrabbable 放開時會還原成「抓取前」的 kinematic 狀態，
        // 若抓的當下這顆正被帶著走（kinematic），放開後就會卡在 kinematic，這裡把它救回來
        if (!held && !carried && rb.isKinematic)
        {
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // 帶我走的那顆原子被放開了 → 恢復成一般物理（速度歸零，不會亂飛或自轉）
        if (carried && (carryHolder == null || !carryHolder.IsHeld)) EndCarry();

        // 剛被抓起的瞬間：LabGrabbable 會把這顆原子「瞬間移到手上」，
        // 若分子裡其他原子沒跟著移動，鍵就會被瞬間拉得很長而斷掉。
        // 所以要把整個分子當剛體一起搬過去。
        if (held && !wasHeld) CarryMoleculeAlong();

        if (!held)
        {
            lastPos = rb.position;
            lastRot = rb.rotation;
        }
        wasHeld = held;

        if (needsLayout) TryDeferredLayout();

        // 只有「被抓著的原子所在的分子」會主動尋找可結合的對象
        if (!held) return;
        DriveMolecule();
        TryFormBond();
    }

    // ---------- 帶著分子走（剛性） ----------

    /// <summary>
    /// 分子裡只有這顆被抓著時，其他原子用 kinematic 跟著它做剛體移動；
    /// 兩隻手各抓一顆時則恢復成純關節，才能把分子拉開斷鍵。
    /// </summary>
    void DriveMolecule()
    {
        Transform hand = grabbable.Holder;
        if (hand == null) return;

        GetMolecule(tmpMolecule);

        int heldCount = 0;
        for (int i = 0; i < tmpMolecule.Count; i++)
            if (tmpMolecule[i].IsHeld) heldCount++;

        if (heldCount > 1)
        {
            for (int i = 0; i < tmpMolecule.Count; i++)
                if (tmpMolecule[i] != this) tmpMolecule[i].EndCarry();
            return;
        }

        // 被抓原子「這一步的目標姿態」就是手的姿態（LabGrabbable 也是移到那裡）
        Vector3 p = hand.position;
        Quaternion q = hand.rotation;

        for (int i = 0; i < tmpMolecule.Count; i++)
        {
            Atom m = tmpMolecule[i];
            if (m == this) continue;

            if (!m.carried) m.BeginCarry(this);

            m.rb.MovePosition(p + q * m.carryOffPos);
            m.rb.MoveRotation(q * m.carryOffRot);
        }
    }

    void BeginCarry(Atom holder)
    {
        // 記錄相對於「被抓原子」的結構（用目前實際姿態，此時整個分子是剛性的）
        Quaternion inv = Quaternion.Inverse(holder.rb.rotation);
        carryOffPos = inv * (rb.position - holder.rb.position);
        carryOffRot = inv * rb.rotation;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;

        carried = true;
        carryHolder = holder;
    }

    void EndCarry()
    {
        if (!carried) return;

        carried = false;
        carryHolder = null;

        // 若這顆同時被另一隻手抓著，kinematic 由 LabGrabbable 管，不要動
        if (!IsHeld)
        {
            rb.isKinematic = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    // ---------- 鍵角排列 ----------

    /// <summary>
    /// 以 root 為基準重新排列整個分子的鍵角，並重建所有關節。
    /// 回傳是否真的重排了。
    /// </summary>
    bool LayoutAndRebuild(Atom root)
    {
        var members = new List<Atom>();
        root.GetMolecule(members);

        // 位置即將改變：先結束帶著走，之後再重新記錄結構
        foreach (var m in members)
        {
            m.needsLayout = false;
            m.EndCarry();
        }

        if (!MoleculeLayout.Apply(root)) return false;

        foreach (var m in members)
            foreach (var b in m.bonds)
                if (b.atomA == m) b.RebuildJoint();
        return true;
    }

    /// <summary>兩隻手抓著時成的鍵，等到剩下不超過一隻手抓著再補做鍵角排列。</summary>
    void TryDeferredLayout()
    {
        // 等待期間每個物理步都會呼叫，重用暫存清單避免產生垃圾
        GetMolecule(tmpLayoutMembers);

        int held = 0;
        Atom holder = null;
        foreach (var m in tmpLayoutMembers)
        {
            if (m.IsHeld) { held++; holder = m; }
        }
        if (held > 1) return;

        LayoutAndRebuild(holder != null ? holder : this);
    }

    /// <summary>
    /// 這顆原子被抓起時被瞬移（位置＋旋轉）了；
    /// 對分子內其他原子套用同一個剛體變換，維持原本的相對結構。
    /// 如果分子裡另一顆原子正被另一隻手抓著，代表是雙手各抓一顆，就不要搬動。
    /// </summary>
    void CarryMoleculeAlong()
    {
        GetMolecule(tmpMolecule);
        for (int i = 0; i < tmpMolecule.Count; i++)
        {
            Atom m = tmpMolecule[i];
            if (m != this && m.IsHeld) return;
        }

        Quaternion delta = rb.rotation * Quaternion.Inverse(lastRot);
        Vector3 oldPivot = lastPos;
        Vector3 newPivot = rb.position;

        for (int i = 0; i < tmpMolecule.Count; i++)
        {
            Atom m = tmpMolecule[i];
            if (m == this) continue;

            Rigidbody r = m.rb;
            r.position = newPivot + delta * (r.position - oldPivot);
            r.rotation = delta * r.rotation;
            if (!r.isKinematic)
            {
                r.linearVelocity = Vector3.zero;
                r.angularVelocity = Vector3.zero;
            }
        }
    }

    void TryFormBond()
    {
        GetMolecule(tmpMolecule);

        Atom bestA = null, bestB = null;
        float bestGap = bondRange;

        // 分子內每顆原子 × 場上不在此分子內的原子，找「表面距離」最近且合法的一對
        for (int i = 0; i < tmpMolecule.Count; i++)
        {
            Atom a = tmpMolecule[i];
            if (a.FreeValence <= 0) continue;

            for (int j = 0; j < All.Count; j++)
            {
                Atom b = All[j];
                if (tmpMolecule.Contains(b)) continue;
                if (!a.CanBondWith(b)) continue;

                float gap = Vector3.Distance(a.transform.position, b.transform.position)
                            - a.Radius - b.Radius;
                if (gap < bestGap)
                {
                    bestGap = gap;
                    bestA = a;
                    bestB = b;
                }
            }
        }

        if (bestA == null) return;

        // 鍵級 = 雙方剩餘價數的較小值（最多三鍵）：
        //   O + O → 雙鍵 (O2)；C + O → 雙鍵 (CO2 的 C=O)；H + 任何 → 單鍵
        int order = Mathf.Min(bestA.FreeValence, bestB.FreeValence, MaxBondOrder);
        Bond.Create(bestA, bestB, order);

        if (useVSEPR)
        {
            // 合併後的分子若有兩隻手抓著，現在不能移動任何一顆 → 先標記，放開一隻手後再排
            var union = new List<Atom>();
            GetMolecule(union);
            int held = 0;
            foreach (var m in union) if (m.IsHeld) held++;

            if (held <= 1)
            {
                // 以被抓著的這顆為基準排列鍵角，並重建關節鎖住新形狀
                if (LayoutAndRebuild(this)) return;
            }
            else
            {
                foreach (var m in union) m.needsLayout = true;
            }
        }

        // 沒有重排：只替新鍵建關節，維持目前的相對位置
        foreach (var b in bestA.bonds)
            if (b.Other(bestA) == bestB) b.RebuildJoint();
    }

    // ---------- 供 Bond 呼叫 ----------

    internal void AddBond(Bond b) { bonds.Add(b); }
    internal void RemoveBond(Bond b) { bonds.Remove(b); }

    internal void LockBonding(float seconds)
    {
        lockUntil = Mathf.Max(lockUntil, Time.time + seconds);
    }

    public void BreakAllBonds(float cooldown)
    {
        for (int i = bonds.Count - 1; i >= 0; i--)
        {
            if (bonds[i] != null) bonds[i].Break(cooldown);
        }
        bonds.Clear();
    }
}
