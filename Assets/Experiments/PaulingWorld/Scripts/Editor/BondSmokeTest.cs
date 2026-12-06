using System.Reflection;
using UnityEngine;
using UnityEditor;

/// <summary>臨時測試：在編輯模式驗證價鍵規則與 VSEPR 鍵角。測完可刪除。</summary>
public static class BondSmokeTest
{
    static void Call(object o, string m) =>
        o.GetType().GetMethod(m, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(o, null);

    static void SetPos(Atom a, Vector3 p)
    {
        a.transform.position = p;
        a.GetComponent<Rigidbody>().position = p; // 編輯模式下兩者不會自動同步，這裡手動對齊
    }

    static Atom Make(string prefabName, Vector3 pos, Transform parent)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Experiments/PaulingWorld/Prefabs/" + prefabName + ".prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        var a = go.GetComponent<Atom>();
        SetPos(a, pos);
        Call(a.GetComponent<LabGrabbable>(), "Awake");
        Call(a, "Awake"); Call(a, "OnEnable");
        return a;
    }

    static Transform hand;

    // 模擬「抓著 a，移到 target 旁邊 dir 方向 5 公分處」：透過 LabGrabbable 抓起、跑一次 FixedUpdate、放開
    static void Bring(Atom a, Atom target, Vector3 dir)
    {
        if (hand == null) hand = new GameObject("SMOKE_hand").transform;
        Vector3 p = target.transform.position + dir.normalized * 0.05f;
        hand.position = p;

        var g = a.GetComponent<LabGrabbable>();
        g.TryGrab(hand);
        SetPos(a, p);
        Call(a, "FixedUpdate");
        g.Release();
    }

    static float Angle(Atom c, Atom a, Atom b) =>
        Vector3.Angle(a.transform.position - c.transform.position, b.transform.position - c.transform.position);

    static string Bonds(params Atom[] atoms)
    {
        string s = "";
        foreach (var a in atoms)
            foreach (var b in a.Bonds)
                if (b.atomA == a) s += $" {Atom.SymbolOf(b.atomA.element)}-{Atom.SymbolOf(b.atomB.element)}x{b.order}";
        return s;
    }

    [MenuItem("Tools/Pauling/Bond Smoke Test")]
    public static void Run()
    {
        var root = new GameObject("SMOKE_root").transform;

        // H2O：期望 H-O-H ≈ 104.5°，第三顆 H 接不上
        var o = Make("Oxygen", new Vector3(0, 0, 0), root);
        var h1 = Make("Hydrogen", new Vector3(1, 0, 0), root);
        var h2 = Make("Hydrogen", new Vector3(-1, 0, 0), root);
        var h3 = Make("Hydrogen", new Vector3(0, 1, 0), root);
        Bring(h1, o, Vector3.right);
        Bring(h2, o, Vector3.left);
        Bring(h3, o, Vector3.up);
        Debug.Log($"SMOKE H2O:{Bonds(o, h1, h2, h3)}  angle H-O-H = {Angle(o, h1, h2):F1} (期望 104.5)  第三顆H free={h3.FreeValence} (期望 1)");

        // CO2：期望 O=C=O = 180°
        var c = Make("Carbon", new Vector3(10, 0, 0), root);
        var o1 = Make("Oxygen", new Vector3(11, 0, 0), root);
        var o2 = Make("Oxygen", new Vector3(9, 0, 0), root);
        Bring(o1, c, Vector3.right);
        Bring(o2, c, new Vector3(-1, 0.4f, 0.2f));
        Debug.Log($"SMOKE CO2:{Bonds(c, o1, o2)}  angle O-C-O = {Angle(c, o1, o2):F1} (期望 180)");

        // NH3：期望 H-N-H ≈ 107°
        var n = Make("Nitrogen", new Vector3(20, 0, 0), root);
        var nh = new Atom[3];
        for (int i = 0; i < 3; i++) nh[i] = Make("Hydrogen", new Vector3(21 + i, 1, 0), root);
        Bring(nh[0], n, Vector3.right);
        Bring(nh[1], n, new Vector3(-1, 0.3f, 0));
        Bring(nh[2], n, new Vector3(0, 1, 0.5f));
        Debug.Log($"SMOKE NH3:{Bonds(n, nh[0], nh[1], nh[2])}  angles = {Angle(n, nh[0], nh[1]):F1}, {Angle(n, nh[0], nh[2]):F1}, {Angle(n, nh[1], nh[2]):F1} (期望 107)");

        // CH4：期望 6 個 H-C-H 都 ≈ 109.5°
        var c2 = Make("Carbon", new Vector3(30, 0, 0), root);
        var hs = new Atom[4];
        for (int i = 0; i < 4; i++) hs[i] = Make("Hydrogen", new Vector3(31 + i, 1, 0), root);
        Bring(hs[0], c2, Vector3.right);
        Bring(hs[1], c2, new Vector3(-1, 0.3f, 0));
        Bring(hs[2], c2, new Vector3(0, 1, 0.5f));
        Bring(hs[3], c2, new Vector3(0.2f, -1, 0));
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 4; i++) for (int j = i + 1; j < 4; j++) sb.Append($"{Angle(c2, hs[i], hs[j]):F1} ");
        Debug.Log($"SMOKE CH4:{Bonds(c2, hs[0], hs[1], hs[2], hs[3])}  angles = {sb} (期望 109.5)  C free={c2.FreeValence} (期望 0)");

        // O2：雙鍵
        var p = Make("Oxygen", new Vector3(40, 0, 0), root);
        var q = Make("Oxygen", new Vector3(41, 0, 0), root);
        Bring(q, p, Vector3.right);
        Debug.Log($"SMOKE O2:{Bonds(p, q)}");

        // 兩個多原子分子結合：CH3 + OH → CH3-OH（甲醇），檢查 O 的角度仍是 104.5°
        var mc = Make("Carbon", new Vector3(50, 0, 0), root);
        var mh = new Atom[3];
        for (int i = 0; i < 3; i++) { mh[i] = Make("Hydrogen", new Vector3(51 + i, 1, 0), root); }
        Bring(mh[0], mc, Vector3.right);
        Bring(mh[1], mc, new Vector3(-1, 0.3f, 0));
        Bring(mh[2], mc, new Vector3(0, 1, 0.5f));
        var mo = Make("Oxygen", new Vector3(55, 0, 0), root);
        var moh = Make("Hydrogen", new Vector3(56, 0, 0), root);
        Bring(moh, mo, Vector3.right);
        Bring(mo, mc, new Vector3(0.3f, -1, 0.2f)); // 抓著 OH 的 O 靠近 CH3 的 C
        Debug.Log($"SMOKE CH3OH: C free={mc.FreeValence} O free={mo.FreeValence}  angle C-O-H = {Angle(mo, mc, moh):F1} (期望 104.5)  angle H-C-O = {Angle(mc, mh[0], mo):F1}, {Angle(mc, mh[1], mo):F1}, {Angle(mc, mh[2], mo):F1} (期望 109.5)");

        Debug.Log("SMOKE DONE（測完請刪除場景中的 SMOKE_root，不要存檔）");
    }
}
