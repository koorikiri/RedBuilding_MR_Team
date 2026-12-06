using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// VSEPR（價層電子對互斥）鍵角排列。
/// 成鍵後，以「被抓著的原子」為基準點，沿著鍵結樹重新計算每顆原子的理想位置：
///   H2O 104.5°、NH3 107°、CH4 109.5°（正四面體）、CO2 180°（直線）、C=O 的 C 若連三個原子則 120°（平面）。
/// 每個中心原子的子原子會挑選「離目前實際方向最近」的理想方位，所以只會輕輕吸附，不會亂轉。
/// </summary>
public static class MoleculeLayout
{
    const float TetraAngle = 109.47f;

    static readonly Vector3[] Tetra =
    {
        new Vector3( 1,  1,  1).normalized,
        new Vector3( 1, -1, -1).normalized,
        new Vector3(-1,  1, -1).normalized,
        new Vector3(-1, -1,  1).normalized,
    };

    static readonly Dictionary<int, List<int[]>> permCache = new Dictionary<int, List<int[]>>();

    // 每次 Apply 使用的暫存
    static Dictionary<Atom, Vector3> oldPos;
    static Dictionary<Atom, Vector3> newPos;

    /// <summary>
    /// 以 root 所在的整個分子重新排列位置，root 本身不動。
    /// 回傳 false 表示沒有做（例如分子裡另一顆原子正被另一隻手抓著）。
    /// </summary>
    public static bool Apply(Atom root)
    {
        var members = new List<Atom>();
        root.GetMolecule(members);
        if (members.Count < 2) return false;

        foreach (var m in members)
            if (m != root && m.IsHeld) return false;

        oldPos = new Dictionary<Atom, Vector3>();
        newPos = new Dictionary<Atom, Vector3>();
        foreach (var m in members) oldPos[m] = m.Body.position;
        newPos[root] = oldPos[root];

        Place(root, null);

        foreach (var m in members)
        {
            if (m == root) continue;
            Vector3 p = newPos[m];
            m.transform.position = p;
            m.Body.position = p;
            if (!m.Body.isKinematic)
            {
                m.Body.linearVelocity = Vector3.zero;
                m.Body.angularVelocity = Vector3.zero;
            }
        }
        Physics.SyncTransforms();

        oldPos = null;
        newPos = null;
        return true;
    }

    // ---------- 遞迴排列 ----------

    static void Place(Atom n, Atom parent)
    {
        var nbrs = new List<Atom>();
        foreach (var b in n.Bonds)
        {
            Atom o = b.Other(n);
            if (o != null && o != parent) nbrs.Add(o);
        }
        if (nbrs.Count == 0) return;

        int k = nbrs.Count + (parent != null ? 1 : 0);
        Vector3[] set = BuildSet(k, AngleFor(n, k));
        Vector3 np = newPos[n];

        var assigned = new List<KeyValuePair<Atom, Vector3>>();
        Vector3 d0;
        List<Atom> children;

        if (parent != null)
        {
            // 第 0 個方位固定指向父原子
            d0 = (newPos[parent] - np).normalized;
            children = nbrs;
        }
        else
        {
            // 基準原子：第 0 個方位固定為它目前指向第一個鄰居的實際方向
            Atom c0 = nbrs[0];
            d0 = Hint(n, c0);
            assigned.Add(new KeyValuePair<Atom, Vector3>(c0, d0));
            children = nbrs.GetRange(1, nbrs.Count - 1);
        }

        int m = children.Count;
        if (m > 0)
        {
            Quaternion r0 = Quaternion.FromToRotation(set[0], d0);

            var hints = new Vector3[m];
            for (int i = 0; i < m; i++) hints[i] = Hint(n, children[i]);

            // 候選的「繞鍵軸旋轉」角度：讓某個子原子的實際方向對上某個理想方位
            var rolls = new List<Quaternion> { r0 };
            for (int i = 0; i < m; i++)
            {
                Vector3 h = Vector3.ProjectOnPlane(hints[i], d0);
                if (h.sqrMagnitude < 1e-6f) continue;
                for (int s = 1; s <= m; s++)
                {
                    Vector3 sd = Vector3.ProjectOnPlane(r0 * set[s], d0);
                    if (sd.sqrMagnitude < 1e-6f) continue;
                    float ang = Vector3.SignedAngle(sd, h, d0);
                    rolls.Add(Quaternion.AngleAxis(ang, d0) * r0);
                }
            }

            // 在所有「旋轉 × 子原子對方位的指派」中找總偏移角度最小的
            float bestCost = float.MaxValue;
            Quaternion bestQ = r0;
            int[] bestPerm = null;
            List<int[]> perms = Perms(m);
            foreach (var q in rolls)
            {
                foreach (var perm in perms)
                {
                    float cost = 0f;
                    for (int i = 0; i < m; i++)
                        cost += Vector3.Angle(q * set[1 + perm[i]], hints[i]);
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        bestQ = q;
                        bestPerm = perm;
                    }
                }
            }

            for (int i = 0; i < m; i++)
                assigned.Add(new KeyValuePair<Atom, Vector3>(children[i], bestQ * set[1 + bestPerm[i]]));
        }

        foreach (var kv in assigned)
            newPos[kv.Key] = np + kv.Value * BondLength(n, kv.Key);

        foreach (var kv in assigned)
            Place(kv.Key, n);
    }

    static float BondLength(Atom a, Atom b)
    {
        return a.Radius + b.Radius + Mathf.Max(a.bondGap, b.bondGap);
    }

    static Vector3 Hint(Atom from, Atom to)
    {
        Vector3 d = oldPos[to] - oldPos[from];
        return d.sqrMagnitude < 1e-8f ? Vector3.up : d.normalized;
    }

    // ---------- 價層電子對幾何 ----------

    /// <summary>中心原子 n 有 k 個鄰居時，鍵與鍵之間的理想夾角（度）。</summary>
    public static float AngleFor(Atom n, int k)
    {
        switch (n.element)
        {
            case AtomElement.Oxygen:   return 104.5f; // 2 鍵 + 2 孤對 → 彎曲
            case AtomElement.Nitrogen: return 107f;   // 3 鍵 + 1 孤對 → 三角錐
            case AtomElement.Carbon:
                // 價數已滿才能確定最終形狀；未滿時先當四面體（之後還會再接）
                if (n.FreeValence == 0)
                {
                    if (k <= 2) return 180f; // 例如 O=C=O
                    if (k == 3) return 120f; // 例如 H2C=O
                }
                return TetraAngle;
            default:
                return TetraAngle;
        }
    }

    /// <summary>
    /// 產生 k 個單位向量，彼此夾角為 phi（k=4 時為正四面體）。
    /// 第 0 個向量代表「指向父原子」的方位。
    /// </summary>
    static Vector3[] BuildSet(int k, float phiDeg)
    {
        var set = new Vector3[Mathf.Max(k, 1)];

        if (k <= 1)
        {
            set[0] = Vector3.forward;
            return set;
        }

        float phi = phiDeg * Mathf.Deg2Rad;

        if (k == 2)
        {
            set[0] = Vector3.forward;
            set[1] = new Vector3(Mathf.Sin(phi), 0f, Mathf.Cos(phi));
            return set;
        }

        if (k == 4)
        {
            for (int i = 0; i < 4; i++) set[i] = Tetra[i];
            return set;
        }

        // k=3（或 >4 的備援）：全部在以 z 軸為中心的圓錐上，方位角平均分佈
        // 圓錐上兩向量夾角 phi 滿足 cos(phi) = z² + (1 - z²)·cos(Δaz)
        float dAz = 360f / k;
        float cosD = Mathf.Cos(dAz * Mathf.Deg2Rad);
        float z2 = (Mathf.Cos(phi) - cosD) / (1f - cosD);
        float z = Mathf.Sqrt(Mathf.Clamp01(z2));
        float s = Mathf.Sqrt(1f - z * z);
        for (int i = 0; i < k; i++)
        {
            float az = i * dAz * Mathf.Deg2Rad;
            set[i] = new Vector3(s * Mathf.Cos(az), s * Mathf.Sin(az), z);
        }
        return set;
    }

    // ---------- 排列組合 ----------

    static List<int[]> Perms(int m)
    {
        if (permCache.TryGetValue(m, out var cached)) return cached;

        var result = new List<int[]>();
        var cur = new int[m];
        var used = new bool[m];
        Recurse(0);
        permCache[m] = result;
        return result;

        void Recurse(int pos)
        {
            if (pos == m)
            {
                result.Add((int[])cur.Clone());
                return;
            }
            for (int i = 0; i < m; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                cur[pos] = i;
                Recurse(pos + 1);
                used[i] = false;
            }
        }
    }
}
