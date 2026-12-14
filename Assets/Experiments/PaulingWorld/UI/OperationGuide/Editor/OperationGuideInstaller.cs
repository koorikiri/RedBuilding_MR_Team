using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

public static class OperationGuideInstaller
{
    [MenuItem("Tools/Pauling/操作引導/安裝至目前場景")]
    public static void Install()
    {
        if (EditorApplication.isPlaying) throw new System.InvalidOperationException("請先退出 Play Mode。");
        if (Object.FindFirstObjectByType<OperationGuide>(FindObjectsInactive.Include)) return;
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Experiments/PaulingWorld/UI/OperationGuide/OperationGuideChinese.asset");
        if (!font) font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Experiments/PaulingWorld/Font/NotoSansTC-VF SDF.asset");
        if (!font) throw new System.InvalidOperationException("找不到 NotoSansTC 中文 TMP 字型。");
        var scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path)) throw new System.InvalidOperationException("請先儲存場景。");
        var obj = new GameObject("OperationGuide", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(obj, "Install Operation Guide");
        var view = obj.AddComponent<OperationGuideView>();
        view.Build(font);
        var manager = new GameObject("OperationGuideManager");
        Undo.RegisterCreatedObjectUndo(manager, "Install Operation Guide Manager");
        var guide = manager.AddComponent<OperationGuide>();
        guide.view = view;
        guide.simulator = Object.FindFirstObjectByType<PCSimulator>(FindObjectsInactive.Include);
        guide.alignment = Object.FindFirstObjectByType<RoomAlignment>(FindObjectsInactive.Include);
        guide.recognizer = Object.FindFirstObjectByType<ElementCardRecognizer>(FindObjectsInactive.Include);
        guide.spawner = Object.FindFirstObjectByType<AtomSpawner>(FindObjectsInactive.Include);
        guide.xrRig = Object.FindFirstObjectByType<OVRCameraRig>(FindObjectsInactive.Include);
        guide.locomotion = Object.FindFirstObjectByType<OVRPlayerController>(FindObjectsInactive.Include);
        if (guide.locomotion) guide.locomotionRoot = guide.locomotion.gameObject;
        guide.labControllers = Object.FindObjectsByType<LabController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        ConfigureStation(guide);
        guide.controllerUI = manager.AddComponent<ControllerUIInteractor>();
        guide.controllerUI.guide = guide;
        if (guide.simulator) { guide.simulator.controllerUI = guide.controllerUI; guide.simulator.showDebugOverlay = false; }
        guide.exhibitGuide = manager.AddComponent<ExhibitPlacementGuide>();
        guide.exhibitGuide.guide = guide;
        guide.exhibitGuide.worldRoot = guide.worldRoot;
        guide.exhibitGuide.font = font;
        if (guide.simulator) guide.exhibitGuide.lineMaterial = guide.simulator.rayMaterial;
        if (guide.spawner && !guide.spawner.spawnParent)
        {
            var parent = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "PaulingWorld" && t.gameObject.scene == scene);
            if (parent) { Undo.RecordObject(guide.spawner, "Wire Spawn Parent"); guide.spawner.spawnParent = parent; EditorUtility.SetDirty(guide.spawner); }
        }
        var events = Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (events.Length > 1) throw new System.InvalidOperationException("場景有多個 EventSystem，請先確認使用哪一個。");
        var eventSystem = events.Length == 1 ? events[0] : new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
        if (!eventSystem.GetComponent<InputSystemUIInputModule>()) eventSystem.gameObject.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        foreach (var module in eventSystem.GetComponents<BaseInputModule>()) module.enabled = false;
        eventSystem.sendNavigationEvents = false;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = obj;
    }

    public static void ConfigureStation(OperationGuide guide)
    {
        var world = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.name == "PaulingWorld" && t.parent && t.parent.name == "ScienceLab_Root" && t.gameObject.scene == guide.gameObject.scene);
        if (!world) throw new System.InvalidOperationException("找不到 ScienceLab_Root/PaulingWorld。");
        guide.worldRoot = world;
        var panel = (RectTransform)guide.view.transform;
        Undo.SetTransformParent(panel, world, "Place fixed lab UI");
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
        panel.sizeDelta = new Vector2(1160,760);
        panel.localPosition = new Vector3(.15f, 1.8f, 1.4f);
        panel.localRotation = Quaternion.identity;
        panel.localScale = Vector3.one * .0014f;
        guide.view.canvas.renderMode = RenderMode.WorldSpace;
        guide.view.canvas.sortingOrder = 0;
        var scaler = panel.GetComponent<UnityEngine.UI.CanvasScaler>();
        if (scaler) { scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize; scaler.dynamicPixelsPerUnit = 2; }
        var raycaster = panel.GetComponent<UnityEngine.UI.GraphicRaycaster>();
        raycaster.blockingObjects = UnityEngine.UI.GraphicRaycaster.BlockingObjects.ThreeD;
        raycaster.blockingMask = ~0;
        guide.view.compact.anchorMin = guide.view.compact.anchorMax = guide.view.compact.pivot = new Vector2(.5f,.5f);
        guide.view.compact.anchoredPosition = Vector2.zero;
        var station = world.Find("PracticeSpawnPoint");
        if (!station)
        {
            station = new GameObject("PracticeSpawnPoint").transform;
            Undo.RegisterCreatedObjectUndo(station.gameObject, "Create fixed atom station");
            station.SetParent(world,false);
        }
        station.localPosition = new Vector3(.15f, 1f, .65f);
        station.localRotation = Quaternion.identity;
        guide.practiceSpawnPoint = station;
        if (guide.spawner) { guide.spawner.spawnParent = world; guide.spawner.spawnAnchor = station; EditorUtility.SetDirty(guide.spawner); }
        EditorUtility.SetDirty(guide);
        EditorUtility.SetDirty(guide.view);
    }

    [MenuItem("Tools/Pauling/操作引導/顯示操作手冊")]
    public static void OpenGuide()
    {
        var guide = Object.FindFirstObjectByType<OperationGuide>();
        if (guide && EditorApplication.isPlaying) guide.SetOpen(true);
        else if (guide) Selection.activeGameObject = guide.gameObject;
    }

    [MenuItem("Tools/Pauling/操作引導/練習 H2（Play Mode）")]
    public static void PracticeH2()
    {
        var guide = Object.FindFirstObjectByType<OperationGuide>();
        if (guide && EditorApplication.isPlaying) { guide.SetOpen(true); guide.StartPractice(false); }
    }

    [MenuItem("Tools/Pauling/操作引導/練習 H2O（Play Mode）")]
    public static void PracticeWater()
    {
        var guide = Object.FindFirstObjectByType<OperationGuide>();
        if (guide && EditorApplication.isPlaying) { guide.SetOpen(true); guide.StartPractice(true); }
    }
}
