using System.Collections.Generic;
using UnityEngine;

public enum MoleculeCheckResult
{
    Correct,          // 完全符合
    Incomplete,       // 還有原子的價數沒填滿
    WrongAtoms,       // 原子種類或數量不對
    WrongStructure    // 原子對了，但鍵的組成不同（同分異構物）
}

/// <summary>
/// 分子辨識（純邏輯）。傳入的 atoms 必須是同一個分子的全部原子（Atom.GetMolecule 的結果）。
/// 限制：只比對「鍵的種類與數量」，鍵種類相同、但接的位置不同的異構物分不出來。
/// </summary>
public static class MoleculeRecognizer
{
    /// <summary>所有原子的價數都填滿了嗎。</summary>
    public static bool IsSaturated(IReadOnlyList<Atom> atoms)
    {
        for (int i = 0; i < atoms.Count; i++)
            if (atoms[i].FreeValence != 0) return false;
        return true;
    }

    public static int CountElement(IReadOnlyList<Atom> atoms, AtomElement element)
    {
        int n = 0;
        for (int i = 0; i < atoms.Count; i++)
            if (atoms[i].element == element) n++;
        return n;
    }

    /// <summary>分子中「元素 a 與元素 b 之間、鍵級 order」的鍵有幾條。</summary>
    public static int CountBonds(IReadOnlyList<Atom> atoms, AtomElement a, AtomElement b, int order)
    {
        int n = 0;
        for (int i = 0; i < atoms.Count; i++)
        {
            foreach (var bond in atoms[i].Bonds)
            {
                // 每條鍵只在 atomA 那一端算一次
                if (bond.atomA != atoms[i] || bond.order != order) continue;
                if (SamePair(bond.atomA.element, bond.atomB.element, a, b)) n++;
            }
        }
        return n;
    }

    static bool SamePair(AtomElement x, AtomElement y, AtomElement a, AtomElement b)
    {
        return (x == a && y == b) || (x == b && y == a);
    }

    public static int TotalBonds(IReadOnlyList<Atom> atoms)
    {
        int n = 0;
        for (int i = 0; i < atoms.Count; i++)
            foreach (var bond in atoms[i].Bonds)
                if (bond.atomA == atoms[i]) n++;
        return n;
    }

    public static bool MatchesElements(IReadOnlyList<Atom> atoms, MoleculeData data)
    {
        foreach (AtomElement e in System.Enum.GetValues(typeof(AtomElement)))
            if (CountElement(atoms, e) != data.CountOf(e)) return false;
        return true;
    }

    public static bool MatchesBonds(IReadOnlyList<Atom> atoms, MoleculeData data)
    {
        if (data.bonds == null || data.bonds.Count == 0) return true;

        int required = 0;
        foreach (var r in data.bonds)
        {
            if (CountBonds(atoms, r.a, r.b, r.order) != r.count) return false;
            required += r.count;
        }
        // 不能有清單以外的鍵
        return TotalBonds(atoms) == required;
    }

    public static MoleculeCheckResult Check(IReadOnlyList<Atom> atoms, MoleculeData data)
    {
        if (!IsSaturated(atoms)) return MoleculeCheckResult.Incomplete;
        if (!MatchesElements(atoms, data)) return MoleculeCheckResult.WrongAtoms;
        if (!MatchesBonds(atoms, data)) return MoleculeCheckResult.WrongStructure;
        return MoleculeCheckResult.Correct;
    }

    /// <summary>從清單中找出這個分子是哪一個；找不到回傳 null。</summary>
    public static MoleculeData Identify(IReadOnlyList<Atom> atoms, IEnumerable<MoleculeData> candidates)
    {
        foreach (var data in candidates)
            if (data != null && Check(atoms, data) == MoleculeCheckResult.Correct) return data;
        return null;
    }
}
