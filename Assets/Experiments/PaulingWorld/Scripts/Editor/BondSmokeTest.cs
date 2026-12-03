using System.Reflection;
using UnityEngine;
using UnityEditor;

public static class BondSmokeTest
{
    static void Call(object o, string m) =>
        o.GetType().GetMethod(m, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(o, null);

    static Atom Make(string prefabName, Vector3 pos, Transform parent)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Experiments/PaulingWorld/Prefabs/" + prefabName + ".prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = pos;
        var a = go.GetComponent<Atom>();
        Debug.Log($"SMOKE {prefabName}: Atom={(a != null)} bondPrefab={(a != null && a.bondVisualPrefab != null)} el={a?.element} val={a?.Valence}");
        Call(a, "Awake"); Call(a, "OnEnable");
        return a;
    }

    static void Step(params Atom[] atoms)
    {
        foreach (var a in atoms) Call(a, "FixedUpdate");
    }

    static void Hold(Atom a, bool h) { a.GetComponent<Rigidbody>().isKinematic = h; }

    static string Report(string name, params Atom[] atoms)
    {
        string s = name + ": ";
        foreach (var a in atoms) s += $"{Atom.SymbolOf(a.element)}(free {a.FreeValence}) ";
        s += "bonds:";
        foreach (var a in atoms) foreach (var b in a.Bonds) if (b.atomA == a) s += $" {Atom.SymbolOf(b.atomA.element)}-{Atom.SymbolOf(b.atomB.element)}x{b.order}";
        return s;
    }

    [MenuItem("Tools/Pauling/Bond Smoke Test")]
    public static void Run()
    {
        var root = new GameObject("root").transform;
        // H2O: O + 2H, then try a 3rd H (should fail)
        var o = Make("Oxygen", Vector3.zero, root);
        var h1 = Make("Hydrogen", new Vector3(0.04f, 0, 0), root);
        var h2 = Make("Hydrogen", new Vector3(-0.04f, 0, 0), root);
        var h3 = Make("Hydrogen", new Vector3(0, 0.04f, 0), root);
        Hold(h1, true); Step(o, h1, h2, h3); Hold(h1, false);
        Hold(h2, true); Step(o, h1, h2, h3); Hold(h2, false);
        Hold(h3, true); Step(o, h1, h2, h3); Hold(h3, false);
        Debug.Log("SMOKE " + Report("H2O+H", o, h1, h2, h3));

        // CO2
        var c = Make("Carbon", new Vector3(1, 0, 0), root);
        var o1 = Make("Oxygen", new Vector3(1.04f, 0, 0), root);
        var o2 = Make("Oxygen", new Vector3(0.96f, 0, 0), root);
        Hold(o1, true); Step(c, o1, o2); Hold(o1, false);
        Hold(o2, true); Step(c, o1, o2); Hold(o2, false);
        Debug.Log("SMOKE " + Report("CO2", c, o1, o2));

        // O2, far atoms must not bond
        var p = Make("Oxygen", new Vector3(2, 0, 0), root);
        var q = Make("Oxygen", new Vector3(2.04f, 0, 0), root);
        var far = Make("Nitrogen", new Vector3(5, 0, 0), root);
        Hold(p, true); Step(p, q, far); Hold(p, false);
        Debug.Log("SMOKE " + Report("O2", p, q, far));

        // CH4
        var c2 = Make("Carbon", new Vector3(3, 0, 0), root);
        var hs = new Atom[4];
        Vector3[] around = { new Vector3(0.04f, 0, 0), new Vector3(-0.04f, 0, 0), new Vector3(0, 0.04f, 0), new Vector3(0, -0.04f, 0) };
        for (int i = 0; i < 4; i++) hs[i] = Make("Hydrogen", new Vector3(3, 0, 0) + around[i], root);
        foreach (var h in hs) { Hold(h, true); Step(c2, h); Hold(h, false); }
        Debug.Log("SMOKE " + Report("CH4", c2, hs[0], hs[1], hs[2], hs[3]));
        foreach (var a in new[] { c2 }) { var l = new System.Collections.Generic.List<Atom>(); a.GetMolecule(l); Debug.Log("SMOKE CH4 molecule size " + l.Count); }
        int sticks = root.GetComponentsInChildren<Bond>().Length;
        Debug.Log("SMOKE bond objects: " + sticks);
        Debug.Log("SMOKE DONE");
    }
}
