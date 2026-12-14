using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>將已組裝的分子引導到場景原有的正確 DisplaySlot。</summary>
public class ExhibitPlacementGuide : MonoBehaviour
{
    public OperationGuide guide;
    public Transform worldRoot;
    public Material lineMaterial;
    public TMP_FontAsset font;
    public DisplaySlot CurrentTarget { get; private set; }
    public bool HasExhibited { get; private set; }
    public bool PracticeDelivered { get; private set; }
    public bool LastSubmissionFailed { get; private set; }
    public string Feedback { get; private set; } = "把分子放進同名展區，再放開雙手。";
    public string TargetLabel => CurrentTarget && CurrentTarget.target ? CurrentTarget.target.formula + " · " + CurrentTarget.target.displayName + "展區" : "依照分子化學式選擇展區";
    public DisplaySlot[] Slots { get; private set; }
    public Atom CurrentMolecule => source ? source.GetComponent<Atom>() : null;
    readonly List<Atom> members = new List<Atom>();
    readonly List<UnityAction> successes = new List<UnityAction>();
    readonly List<UnityAction> failures = new List<UnityAction>();
    LineRenderer route;
    TMP_Text marker;
    Transform source;

    void Start()
    {
        Slots = worldRoot ? worldRoot.GetComponentsInChildren<DisplaySlot>(true) : new DisplaySlot[0];
        foreach (var slot in Slots)
        {
            var captured = slot;
            UnityAction success = () => Submitted(captured);
            UnityAction fail = () => Rejected(captured);
            slot.onSuccess.AddListener(success);
            slot.onFail.AddListener(fail);
            successes.Add(success);
            failures.Add(fail);
        }
        if (!worldRoot) return;
        var ray = new GameObject("ExhibitGuideLine");
        ray.transform.SetParent(worldRoot, false);
        route = ray.AddComponent<LineRenderer>();
        route.sharedMaterial = lineMaterial;
        route.useWorldSpace = true;
        route.positionCount = 3;
        route.startWidth = route.endWidth = .006f;
        route.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        route.receiveShadows = false;
        route.enabled = false;
        var label = new GameObject("ExhibitTargetMarker", typeof(RectTransform), typeof(Canvas));
        label.transform.SetParent(worldRoot, false);
        label.transform.localScale = Vector3.one * .0018f;
        var canvas = label.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        ((RectTransform)label.transform).sizeDelta = new Vector2(420, 64);
        var text = new GameObject("TargetText", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(label.transform, false);
        var rect = (RectTransform)text.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        text.font = font;
        text.fontSize = 26;
        text.fontStyle = FontStyles.Bold;
        text.color = OperationGuideView.Accent;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        marker = text;
        label.SetActive(false);
    }

    public void BeginPractice(string formula)
    {
        CurrentTarget = Slots == null ? null : Slots.FirstOrDefault(s => s.target && s.target.formula == formula);
        PracticeDelivered = false;
        LastSubmissionFailed = false;
        Feedback = CurrentTarget ? "完成後放進「" + TargetLabel + "」，再放開雙手。" : "找不到對應展區。";
        source = null;
    }

    void Submitted(DisplaySlot slot)
    {
        HasExhibited = true;
        LastSubmissionFailed = false;
        if (slot == CurrentTarget) PracticeDelivered = true;
        Feedback = "展示成功！已放入「" + slot.target.displayName + "展區」。";
        source = null;
    }

    void Rejected(DisplaySlot slot)
    {
        LastSubmissionFailed = true;
        string reason = slot.LastResult == MoleculeCheckResult.Incomplete ? "價鍵尚未填滿" : slot.LastResult == MoleculeCheckResult.WrongAtoms ? "原子種類或數量不符" : "化學鍵結構不符";
        Feedback = "這裡需要 " + slot.target.formula + "，目前" + reason + "。退回後再試。";
    }

    void Update()
    {
        foreach (var atom in Atom.Registry)
        {
            if (!atom || !atom.IsHeld || atom.Bonds.Count == 0) continue;
            atom.GetMolecule(members);
            var data = MoleculeRecognizer.Identify(members, Slots.Where(s=>s.target).Select(s=>s.target));
            if (!data) continue;
            var found = Slots.FirstOrDefault(s => s.target == data);
            if (found != CurrentTarget) { CurrentTarget = found; PracticeDelivered = false; }
            source = atom.transform;
            break;
        }
        bool visible = CurrentTarget && !CurrentTarget.IsCompleted;
        if (marker)
        {
            marker.transform.parent.gameObject.SetActive(visible);
            if (visible)
            {
                var center = CurrentTarget.snapPoint ? CurrentTarget.snapPoint.position : CurrentTarget.transform.position;
                marker.transform.parent.position = center + worldRoot.up * .42f;
                var facing = Vector3.ProjectOnPlane(center - worldRoot.TransformPoint(new Vector3(.15f,1.5f,0)),worldRoot.up);
                marker.transform.parent.rotation = Quaternion.LookRotation(facing.normalized,worldRoot.up);
                marker.text = "本次目標：" + TargetLabel;
            }
        }
        if (route)
        {
            route.enabled = visible && source;
            if (route.enabled)
            {
                var destination = CurrentTarget.snapPoint ? CurrentTarget.snapPoint.position : CurrentTarget.transform.position;
                route.SetPosition(0, source.position);
                route.SetPosition(1, Vector3.Lerp(source.position, destination, .5f) + worldRoot.up * .25f);
                route.SetPosition(2, destination);
            }
        }
    }

    void OnDestroy()
    {
        if (Slots != null)
            for (int i=0;i<Slots.Length;i++) if (Slots[i]) { Slots[i].onSuccess.RemoveListener(successes[i]); Slots[i].onFail.RemoveListener(failures[i]); }
        if (route) Destroy(route.gameObject);
        if (marker) Destroy(marker.transform.parent.gameObject);
    }
}
