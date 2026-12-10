using UnityEngine;

/// <summary>
/// 兩顆原子之間的一條共價鍵（單/雙/三鍵）。
/// 物理上用 FixedJoint 把兩顆原子鎖在一起（抓一顆，整個分子跟著動），
/// 外觀上用 1~3 根圓柱連接兩顆原子。
/// 用 Bond.Create 建立，不要手動 AddComponent。
/// </summary>
public class Bond : MonoBehaviour
{
    [Tooltip("兩根鍵之間的間距（公尺）")]
    public float lineSpacing = 0.012f;

    [Tooltip("兩原子表面距離超過此值（公尺）就斷鍵（用兩手把分子拉開）")]
    public float breakGap = 0.1f;

    [Tooltip("超過 breakGap 必須持續這麼久（秒）才會真的斷鍵")]
    public float breakTime = 0.25f;

    float stretchTimer;

    public Atom atomA { get; private set; }
    public Atom atomB { get; private set; }
    public int order { get; private set; }

    FixedJoint joint;
    Transform[] sticks;
    bool broken;

    public Atom Other(Atom a) => a == atomA ? atomB : (a == atomB ? atomA : null);

    // ---------- 建立 ----------

    public static Bond Create(Atom a, Atom b, int order)
    {
        // 放在原子的同一層父物件底下（PaulingWorld），才會受 MR 遮擋影響
        var go = new GameObject($"Bond_{Atom.SymbolOf(a.element)}{Atom.SymbolOf(b.element)}");
        go.transform.SetParent(a.transform.parent, false);

        var bond = go.AddComponent<Bond>();
        bond.Init(a, b, order);

        if (Application.isPlaying)
            BondAudio.PlayForm((a.transform.position + b.transform.position) * 0.5f, bond.order);
        return bond;
    }

    void Init(Atom a, Atom b, int bondOrder)
    {
        atomA = a;
        atomB = b;
        order = Mathf.Clamp(bondOrder, 1, Atom.MaxBondOrder);

        a.AddBond(this);
        b.AddBond(this);

        // 關節由 Atom 在排好鍵角後呼叫 RebuildJoint() 建立
        BuildSticks(a.bondVisualPrefab != null ? a.bondVisualPrefab : b.bondVisualPrefab);
        UpdateSticks();
    }

    /// <summary>
    /// 以兩顆原子「目前」的相對位置重建 FixedJoint（鎖住當下形狀）。m4
    /// 排列鍵角移動原子後必須呼叫，否則舊關節會把原子拉回原位。
    /// </summary>
    public void RebuildJoint()
    {
        if (broken || atomA == null || atomB == null) return;

        // 要立刻移除，不能等到影格結束，否則這一個物理步舊關節還會作用
        if (joint != null) DestroyImmediate(joint);

        joint = atomA.gameObject.AddComponent<FixedJoint>();
        joint.connectedBody = atomB.Body;
        joint.enableCollision = false;
        joint.enablePreprocessing = false;
    }

    // ---------- 外觀 ----------

    void BuildSticks(GameObject prefab)
    {
        sticks = new Transform[order];
        for (int i = 0; i < order; i++)
        {
            GameObject s;
            if (prefab != null)
            {
                s = Instantiate(prefab, transform);
            }
            else
            {
                s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                s.transform.SetParent(transform, false);
            }

            // 鍵只是外觀：拿掉 collider / rigidbody，免得擋到射線或被物理推走
            // （編輯模式的測試不能用 Destroy，所以分開處理）
            foreach (var c in s.GetComponentsInChildren<Collider>())
            {
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            foreach (var r in s.GetComponentsInChildren<Rigidbody>())
            {
                if (Application.isPlaying) Destroy(r); else DestroyImmediate(r);
            }

            sticks[i] = s.transform;
        }
    }

    void LateUpdate()
    {
        if (broken) return;
        if (atomA == null || atomB == null) { Break(0f); return; }

        float gap = Vector3.Distance(atomA.transform.position, atomB.transform.position)
                    - atomA.Radius - atomB.Radius;
        // 必須「持續」拉開超過距離才斷鍵；
        // 快速揮動時關節短暫落後造成的瞬間拉長不算。
        if (gap > breakGap)
        {
            stretchTimer += Time.deltaTime;
            if (stretchTimer >= breakTime)
            {
                // 玩家把分子拉開才播斷鍵音效（其他情況的 Break 保持安靜）
                BondAudio.PlayBreak((atomA.transform.position + atomB.transform.position) * 0.5f);
                Break(atomA.rebondCooldown);
                return;
            }
        }
        else
        {
            stretchTimer = 0f;
        }

        UpdateSticks();
    }

    void UpdateSticks()
    {
        Vector3 pa = atomA.transform.position;
        Vector3 pb = atomB.transform.position;
        Vector3 axis = pb - pa;
        float length = axis.magnitude;
        if (length < 1e-5f) return;
        Vector3 dir = axis / length;

        // 與鍵軸垂直的方向，用來把雙鍵/三鍵並排
        Vector3 side = Vector3.Cross(dir, Vector3.up);
        if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(dir, Vector3.right);
        side.Normalize();

        // 圓柱預設沿 Y 軸、高度 2；換算成「世界尺寸」再除以父物件縮放
        float parentScale = Mathf.Max(1e-5f, transform.lossyScale.x);
        float thickness = 0.006f / parentScale;
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir);

        for (int i = 0; i < sticks.Length; i++)
        {
            float offset = (i - (order - 1) * 0.5f) * lineSpacing;
            Transform t = sticks[i];
            t.SetPositionAndRotation((pa + pb) * 0.5f + side * offset, rot);
            t.localScale = new Vector3(thickness, length * 0.5f / parentScale, thickness);
        }
    }

    // ---------- 斷鍵 ----------

    public void Break(float cooldown)
    {
        if (broken) return;
        broken = true;

        if (atomA != null) { atomA.RemoveBond(this); atomA.LockBonding(cooldown); }
        if (atomB != null) { atomB.RemoveBond(this); atomB.LockBonding(cooldown); }

        if (joint != null) Destroy(joint);
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        // 被外部直接刪除時也要清掉登記
        if (!broken) Break(0f);
    }
}
