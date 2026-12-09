using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>一種鍵的需求：例如 C–O 雙鍵 2 條。a、b 的先後順序不影響比對。</summary>
[Serializable]
public struct BondRequirement
{
    public AtomElement a;
    public AtomElement b;
    [Range(1, 3)] public int order;
    public int count;
}

/// <summary>一個目標分子的資料。新增分子只要在 Project 視窗 Create → Pauling → Molecule。</summary>
[CreateAssetMenu(menuName = "Pauling/Molecule", fileName = "Molecule_New")]
public class MoleculeData : ScriptableObject
{
    [Header("顯示")]
    public string displayName;
    public string formula;
    public Sprite structureImage;
    [TextArea(2, 5)] public string description;
    [TextArea(2, 5)] public string hint;

    [Header("原子數量")]
    public int hydrogen;
    public int carbon;
    public int nitrogen;
    public int oxygen;

    [Header("鍵的組成（區分同分異構物；留空代表不檢查）")]
    public List<BondRequirement> bonds = new List<BondRequirement>();

    public int CountOf(AtomElement e)
    {
        switch (e)
        {
            case AtomElement.Hydrogen: return hydrogen;
            case AtomElement.Carbon:   return carbon;
            case AtomElement.Nitrogen: return nitrogen;
            case AtomElement.Oxygen:   return oxygen;
            default: return 0;
        }
    }
}
