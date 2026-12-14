using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(-1000)]
public class OperationGuide : MonoBehaviour
{
    public OperationGuideView view;
    public PCSimulator simulator;
    public RoomAlignment alignment;
    public ElementCardRecognizer recognizer;
    public AtomSpawner spawner;
    public OVRCameraRig xrRig;
    public OVRPlayerController locomotion;
    public GameObject locomotionRoot;
    public LabController[] labControllers;
    public ControllerUIInteractor controllerUI;
    public ExhibitPlacementGuide exhibitGuide;
    public bool showOnStart = true;
    [Header("Fixed PaulingWorld station")]
    public Transform worldRoot;
    public Transform practiceSpawnPoint;
    public bool IsOpen { get; private set; }
    public int Page { get; private set; }
    public bool HasGrabbed { get; private set; }
    public bool HasBonded { get; private set; }
    public bool HasRecognized { get; private set; }
    public bool HasSpawned { get; private set; }
    public int PracticeCount => practiceAtoms.Count;
    readonly List<GameObject> practiceAtoms = new List<GameObject>();
    readonly List<Atom> molecule = new List<Atom>();
    float nextStatusTime;
    string notice = "選一組原子，開始組裝。";
    Transform cameraTransform;
    bool desktop;
    bool creatingPractice;
    LineRenderer guideRay;
    bool pendingOpen;
    bool panelWasAvailable;
    string practiceFormula;

    void Awake()
    {
        desktop = Application.isEditor ? alignment != null && alignment.simulationMode : !UnityEngine.XR.XRSettings.isDeviceActive;
#if UNITY_ANDROID && !UNITY_EDITOR
        desktop = false;
#endif
        if (desktop && locomotionRoot) locomotionRoot.SetActive(false);
    }

    void Start()
    {
        if (!view || !view.canvas) { enabled = false; return; }
        if (simulator) simulator.controllerUI = controllerUI;
        cameraTransform = FindCamera();
        ConfigureCanvas();
        if (!desktop && xrRig && xrRig.rightHandAnchor)
        {
            var pointer = new GameObject("GuidePointer");
            pointer.transform.SetParent(worldRoot, false);
            guideRay = pointer.AddComponent<LineRenderer>();
            guideRay.useWorldSpace = true;
            guideRay.positionCount = 2;
            guideRay.startWidth = guideRay.endWidth = .003f;
            guideRay.startColor = guideRay.endColor = OperationGuideView.Accent;
            if (simulator && simulator.rayMaterial) guideRay.sharedMaterial = simulator.rayMaterial;
            guideRay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            guideRay.receiveShadows = false;
        }
        for (int i = 0; i < view.tabs.Length; i++) { int page = i; view.tabs[i].onClick.AddListener(() => ShowPage(page)); }
        view.previous.onClick.AddListener(() => ShowPage(Page - 1));
        view.next.onClick.AddListener(() => ShowPage(Page + 1));
        view.close.onClick.AddListener(() => SetOpen(false));
        view.reopen.onClick.AddListener(() => SetOpen(true));
        if (view.resetAssembly) view.resetAssembly.onClick.AddListener(ResetAssembly);
        view.practiceHydrogen.onClick.AddListener(() => StartPractice(false));
        view.practiceWater.onClick.AddListener(() => StartPractice(true));
        view.clearPractice.onClick.AddListener(ClearPractice);
        if (recognizer) recognizer.OnElementConfirmed += Recognized;
        if (recognizer) recognizer.DebugOverlaySuppressed = true;
        if (spawner) spawner.OnAtomSpawned += Spawned;
        SetOpen(showOnStart);
        RefreshPage();
    }

    void OnDestroy()
    {
        if (recognizer) recognizer.OnElementConfirmed -= Recognized;
        if (recognizer) recognizer.DebugOverlaySuppressed = false;
        if (spawner) spawner.OnAtomSpawned -= Spawned;
        RestoreInputs();
        if (guideRay) Destroy(guideRay.gameObject);
    }

    Transform FindCamera()
    {
        if (desktop && simulator && simulator.playerCamera) return simulator.playerCamera.transform;
        if (xrRig && xrRig.centerEyeAnchor) return xrRig.centerEyeAnchor;
        return Camera.main ? Camera.main.transform : null;
    }

    void ConfigureCanvas()
    {
        view.canvas.renderMode = RenderMode.WorldSpace;
        view.canvas.worldCamera = cameraTransform ? cameraTransform.GetComponent<Camera>() : null;
        panelWasAvailable = view.gameObject.activeInHierarchy;
    }

    public void SetOpen(bool value)
    {
        if (!view) return;
        if (value && !view.gameObject.activeInHierarchy) { pendingOpen = true; return; }
        pendingOpen = false;
        IsOpen = value;
        if (simulator) simulator.InputSuppressed = false;
        if (desktop)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        view.SetPage(Page, value);
        view.PlayClick();
        nextStatusTime = 0;
    }

    void RestoreInputs()
    {
        if (simulator) simulator.InputSuppressed = false;
    }

    public void ShowPage(int page)
    {
        Page = Mathf.Clamp(page, 0, 7);
        RefreshPage();
        view.SetPage(Page, IsOpen);
        view.PlayClick();
    }

    void Update()
    {
        bool available = view && view.gameObject.activeInHierarchy;
        if (!available && panelWasAvailable && IsOpen) { SetOpen(false); pendingOpen = true; }
        if (available && !panelWasAvailable && pendingOpen) SetOpen(true);
        panelWasAvailable = available;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (desktop && kb != null)
        {
            if (kb.tabKey.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame) SetOpen(!IsOpen);
            if (IsOpen && kb.escapeKey.wasPressedThisFrame) SetOpen(false);
        }
#endif
        if (!desktop)
        {
            if (OVRInput.GetDown(OVRInput.Button.Start, OVRInput.Controller.LTouch)) SetOpen(!IsOpen);
            if (IsOpen && OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.LTouch)) ShowPage(Page + 1);
            if (IsOpen && OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.LTouch)) ShowPage(Page - 1);
            UpdateQuestPointer();
        }
        if (Time.unscaledTime >= nextStatusTime) { nextStatusTime = Time.unscaledTime + .2f; RefreshStatus(); }
    }

    void LateUpdate()
    {
        // The panel is authored in PaulingWorld. Only update its event camera;
        // walking, turning and reopening must never alter its transform.
        cameraTransform = FindCamera();
        if (view && cameraTransform) view.canvas.worldCamera = cameraTransform.GetComponent<Camera>();
    }

    void UpdateQuestPointer()
    {
        if (!xrRig || !controllerUI) return;
        var hand = GetControllerRay(OVRInput.Controller.RTouch);
        controllerUI.UpdateHover(hand);
        bool target = controllerUI.TryGetTarget(hand,out _,out Vector3 endpoint);
        if (guideRay)
        {
            guideRay.enabled = IsOpen || target;
            guideRay.SetPosition(0, hand.position);
            guideRay.SetPosition(1, endpoint);
        }
        if (OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch)) controllerUI.TryPress(hand);
        var left = GetControllerRay(OVRInput.Controller.LTouch);
        if (left)
        {
            controllerUI.UpdateHover(left);
            if (OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.LTouch)) controllerUI.TryPress(left);
        }
    }

    public Transform GetControllerRay(OVRInput.Controller controller)
    {
        if (labControllers != null)
            foreach (var lab in labControllers) if (lab && lab.controller == controller) return lab.transform;
        if (!xrRig) return null;
        return controller == OVRInput.Controller.LTouch ? xrRig.leftHandAnchor : xrRig.rightHandAnchor;
    }

    void Recognized(string element) { HasRecognized = true; notice = "已辨識 " + element + "，移開字卡再掃下一張。"; }
    void Spawned(string element, GameObject atom) { if (creatingPractice) return; HasSpawned = true; notice = "原子已出現，用 Grip 抓取。"; }

    public void StartPractice(bool water)
    {
        if (!spawner) { notice = "原子設定尚未就緒。"; return; }
        if (alignment && alignment.contentRoot && !alignment.contentRoot.gameObject.activeInHierarchy) { notice = "請先完成房間對位。"; return; }
        if (exhibitGuide && exhibitGuide.Slots != null)
        {
            var wanted = water ? "H2O" : "H2";
            foreach (var slot in exhibitGuide.Slots) if (slot.target && slot.target.formula == wanted && slot.IsCompleted) { notice = wanted + " 已展示完成，按「重新組裝」再練一次。"; return; }
        }
        ClearPractice();
        practiceFormula = water ? "H2O" : "H2";
        if (exhibitGuide) exhibitGuide.BeginPractice(water ? "H2O" : "H2");
        if (!practiceSpawnPoint || !worldRoot) { notice = "練習位置尚未就緒。"; return; }
        var right = practiceSpawnPoint.right;
        var center = practiceSpawnPoint.position;
        string[] elements = water ? new[] {"O", "H", "H"} : new[] {"H", "H"};
        creatingPractice = true;
        for (int i = 0; i < elements.Length; i++)
        {
            var atom = spawner.Spawn(elements[i]);
            if (!atom) continue;
            Vector3 pos = center + right * ((i - (elements.Length - 1) * .5f) * .24f);
            atom.transform.position = pos;
            var rb = atom.GetComponent<Rigidbody>();
            if (rb) { rb.position = pos; rb.useGravity = false; }
            practiceAtoms.Add(atom);
        }
        creatingPractice = false;
        HasGrabbed = HasBonded = false;
        notice = practiceAtoms.Count == elements.Length ? (water ? "把兩顆 H 接到 O。" : "把兩顆 H 接起來。") : "部分生成失敗：" + spawner.LastSpawnFailure;
        ShowPage(5);
        nextStatusTime = 0;
    }

    public void ClearPractice()
    {
        bool preserve = exhibitGuide && exhibitGuide.PracticeDelivered;
        foreach (var atom in practiceAtoms) if (atom && !(preserve && atom.GetComponent<Atom>() && atom.GetComponent<Atom>().IsDocked)) Destroy(atom);
        practiceAtoms.Clear();
        notice = "已清除練習，展示中的分子會保留。";
    }

    public bool CanResetAssembly()
    {
        if (!worldRoot || !worldRoot.gameObject.activeInHierarchy) return false;
        foreach (var atom in Atom.Registry) if (atom && atom.IsHeld) return true;
        if (practiceAtoms.Exists(a => a)) return true;
        return exhibitGuide && (exhibitGuide.CurrentMolecule || (exhibitGuide.CurrentTarget && exhibitGuide.CurrentTarget.OccupantCount > 0));
    }

    public void ResetAssembly()
    {
        if (!worldRoot || !worldRoot.gameObject.activeInHierarchy || !practiceSpawnPoint) return;
        var reset = new List<Atom>();
        Atom selected = null;
        foreach (var atom in Atom.Registry) if (atom && atom.IsHeld) { selected = atom; break; }
        bool owned = selected ? practiceAtoms.Contains(selected.gameObject) : practiceAtoms.Exists(a => a);
        string formula = exhibitGuide && exhibitGuide.CurrentTarget && exhibitGuide.CurrentTarget.target ? exhibitGuide.CurrentTarget.target.formula : null;
        if (owned)
        {
            foreach (var go in practiceAtoms) if (go && go.GetComponent<Atom>()) reset.Add(go.GetComponent<Atom>());
            formula = practiceFormula;
        }
        else if (selected) selected.GetMolecule(reset);
        else if (exhibitGuide && exhibitGuide.CurrentMolecule) exhibitGuide.CurrentMolecule.GetMolecule(reset);
        else if (exhibitGuide && exhibitGuide.CurrentTarget && exhibitGuide.CurrentTarget.OccupantCount > 0)
        {
            reset.AddRange(exhibitGuide.CurrentTarget.TakeForReassembly());
            owned = !string.IsNullOrEmpty(practiceFormula) && formula == practiceFormula;
        }
        if (reset.Count == 0) { notice = "先選一組練習，或抓住要重組的分子。"; view.tip.text = notice; return; }
        if (exhibitGuide && exhibitGuide.Slots != null)
            foreach (var slot in exhibitGuide.Slots)
                if (slot.ContainsAny(reset))
                    foreach (var atom in slot.TakeForReassembly()) if (!reset.Contains(atom)) reset.Add(atom);
        foreach (var atom in reset)
        {
            atom.GetComponent<LabGrabbable>().Release();
            atom.Undock();
            atom.BreakAllBonds(.5f);
        }
        for (int i = 0; i < reset.Count; i++)
        {
            var atom = reset[i];
            var position = practiceSpawnPoint.position + practiceSpawnPoint.right * ((i - (reset.Count - 1) * .5f) * .24f);
            atom.transform.SetParent(worldRoot, true);
            atom.Body.isKinematic = false;
            atom.Body.useGravity = false;
            atom.Body.linearVelocity = Vector3.zero;
            atom.Body.angularVelocity = Vector3.zero;
            atom.Body.position = position;
            atom.Body.rotation = practiceSpawnPoint.rotation;
            atom.transform.SetPositionAndRotation(position, practiceSpawnPoint.rotation);
            atom.GetComponent<LabGrabbable>().allowGrab = true;
        }
        if (owned)
        {
            practiceAtoms.Clear();
            foreach (var atom in reset) practiceAtoms.Add(atom.gameObject);
        }
        Physics.SyncTransforms();
        HasGrabbed = HasBonded = false;
        if (exhibitGuide) exhibitGuide.BeginPractice(formula);
        notice = "已拆開並放回原位，重新組裝吧！";
        view.tip.text = notice;
        view.PlayClick();
        nextStatusTime = 0;
    }

    public bool PracticeComplete()
    {
        practiceAtoms.RemoveAll(a => !a);
        if (practiceAtoms.Count < 2) return false;
        var first = practiceAtoms[0].GetComponent<Atom>();
        if (!first) return false;
        first.GetMolecule(molecule);
        if (molecule.Count != practiceAtoms.Count) return false;
        foreach (var go in practiceAtoms)
            if (!molecule.Contains(go.GetComponent<Atom>())) return false;
        return MoleculeRecognizer.IsSaturated(molecule);
    }

    void RefreshStatus()
    {
        if (!view) return;
        int atoms = 0, bonds = 0, held = 0;
        foreach (var atom in Atom.Registry)
        {
            if (!atom) continue;
            atoms++;
            if (atom.IsHeld) { held++; if (atom.Bonds.Count > 0) HasBonded = true; }
            foreach (var bond in atom.Bonds) if (bond && bond.atomA == atom) bonds++;
        }
        if (held > 0) HasGrabbed = true;
        bool complete = PracticeComplete();
        if (complete) { HasBonded = true; notice = exhibitGuide && (exhibitGuide.PracticeDelivered || exhibitGuide.LastSubmissionFailed) ? exhibitGuide.Feedback : "接好了！放進「" + (exhibitGuide ? exhibitGuide.TargetLabel : "對應展區") + "」，再放開雙手。"; }
        var sb = new StringBuilder();
        bool ready = !alignment || !alignment.contentRoot || alignment.contentRoot.gameObject.activeInHierarchy;
        if (view.resetAssembly) view.resetAssembly.interactable = CanResetAssembly();
        if (recognizer && (Page == 4 || Page == 7))
        {
            sb.AppendLine("相機：" + recognizer.CameraStatus);
            sb.AppendLine("字卡：" + (string.IsNullOrEmpty(recognizer.StableElement) ? "請對準字卡" : recognizer.StableElement));
            sb.AppendLine("保持清楚、不要晃動。");
            view.cameraPreview.texture = recognizer.CropTexture;
        }
        else if (exhibitGuide)
        {
            sb.AppendLine("送往");
            sb.AppendLine(exhibitGuide.TargetLabel);
            sb.AppendLine();
            sb.AppendLine("下一步");
            sb.AppendLine(!ready ? "先完成房間對位" : exhibitGuide.PracticeDelivered ? "完成！可重新組裝" : complete ? "放進展區，鬆開雙手" : CanResetAssembly() ? "抓取原子，接成分子" : "掃描字卡，或選一組練習");
        }
        view.status.text = sb.ToString();
        view.progress.text = $"{Page + 1} / 8    {Mark(HasGrabbed)} 抓取    {Mark(HasBonded)} 成鍵    {Mark(exhibitGuide && exhibitGuide.PracticeDelivered)} 展示";
        view.compactText.text = "左手選單鍵：操作引導\n食指扳機點 UI  ·  Grip 抓取";
        if (Page == 5) view.tip.text = notice;
        if (Page == 6 && exhibitGuide) view.tip.text = exhibitGuide.Feedback;
        if (Page == 7 && recognizer) view.tip.text = recognizer.CameraMessage + (spawner && !string.IsNullOrEmpty(spawner.LastSpawnFailure) ? "\n生成：" + spawner.LastSpawnFailure : "");
    }

    static string Mark(bool value) => value ? "<color=#4EE1CA>完成</color>" : "待做";

    void RefreshPage()
    {
        string[] titles = {"一起組裝分子", "手把怎麼用", "抓住原子", "把原子接起來", "掃描字卡", "選一組練習", "放到對應展區", "遇到問題？"};
        view.title.text = titles[Page];
        view.subtitle.text = "食指扳機：點選  ·  Grip：抓取  ·  選單鍵：開關說明";
        string body = "", hint = "";
        switch (Page)
        {
            case 0:
                body = "1  掃描字卡，產生原子。\n2  按住 Grip，抓起原子。\n3  讓原子靠近，接成分子。\n4  放進同名展區，再放開雙手。";
                hint = "想重來？按右上角「重新組裝」。";
                break;
            case 1:
                body = "左搖桿：移動。\n右搖桿：轉向。\n食指扳機：點 UI。\nGrip：按住抓取，放開鬆手。";
                hint = "選單鍵開關說明，X / Y 切換頁面。";
                break;
            case 2:
                body = "1  用射線瞄準原子。\n2  按住 Grip 抓取。\n3  移動手，把原子帶走。\n4  放開 Grip，原子就會鬆開。";
                hint = "抓住分子中的一顆，就能搬動整個分子。";
                break;
            case 3:
                body = "1  抓住一顆原子。\n2  慢慢靠近另一顆。\n3  出現連接線，就接好了。\n4  雙手都抓著時，先鬆開一隻手。";
                hint = "接不起來？換一顆還有空位的原子。";
                break;
            case 4:
                body = "1  把字卡放在畫面中央。\n2  保持清楚、不要晃動。\n3  辨識成功後，原子會出現。\n4  移開字卡，再掃下一張。";
                hint = "請先允許相機權限。手動確認模式按 A 生成。";
                break;
            case 5:
                body = "氫氣 H₂：把兩顆 H 接起來。\n\n水 H₂O：把兩顆 H 接到 O。\n\n完成後，放進同名展區。";
                hint = notice;
                break;
            case 6:
                body = "看化學式，找到相同標籤：\n\nH₂ 氫氣          O₂ 氧氣\nH₂O 水           CO₂ 二氧化碳\nNH₃ 氨           CH₄ 甲烷\n\n放進框中央，再放開雙手。";
                hint = exhibitGuide ? exhibitGuide.Feedback : "框變綠、分子開始旋轉，就完成了！";
                break;
            case 7:
                body = "點不到：瞄準按鈕，按食指扳機。\n抓不到：靠近原子，按住 Grip。\n放錯區：看清化學式後再試。\n想重來：按「重新組裝」。";
                hint = "掃不到字卡？確認相機已開啟，並讓字卡保持清楚。";
                break;
        }
        body=body.Replace("H₂O","H<sub>2</sub>O").Replace("H₂","H<sub>2</sub>").Replace("O₂","O<sub>2</sub>").Replace("CO₂","CO<sub>2</sub>").Replace("NH₃","NH<sub>3</sub>").Replace("CH₄","CH<sub>4</sub>");
        view.instructions.text=body;
        view.tip.text=hint;
    }

}
