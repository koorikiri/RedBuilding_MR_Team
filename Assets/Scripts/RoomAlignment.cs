
using System;
using UnityEngine;
using Meta.XR.MRUtilityKit;

public class RoomAlignment : MonoBehaviour
{
    [Header("Room Alignment")]
    public string floorAnchorUUID;
    public Transform contentRoot;

    [Header("Editor Simulation")]
    public bool simulationMode = true;
    public GameObject[] disableInSimulation;

    private MRUK mruk;

    void Awake()
    {
#if UNITY_EDITOR
        if (simulationMode)
        {
            if (disableInSimulation != null)
            {
                foreach (GameObject obj in disableInSimulation)
                {
                    if (obj != null)
                        obj.SetActive(false);
                }
            }
        }
#endif
    }

    void Start()
    {
        if (contentRoot == null)
        {
            Debug.LogError("[RoomAlignment] Missing Content Root.");
            return;
        }

        // Unity Editor 模擬模式
#if UNITY_EDITOR
        if (simulationMode)
        {
            contentRoot.gameObject.SetActive(true);

            Debug.Log("[RoomAlignment] Simulation Mode Enabled.");
            Debug.Log("[RoomAlignment] Skip real room alignment.");

            return;
        }
#endif

        // Quest 3 實機定位模式
        contentRoot.gameObject.SetActive(false);

        mruk = MRUK.Instance;

        if (mruk != null)
        {
            mruk.RegisterSceneLoadedCallback(AlignRoom);
        }
        else
        {
            Debug.LogError("[RoomAlignment] MRUK not found.");
        }
    }

    // 建立以地板為基準、Y 軸朝上的座標系
    public static Quaternion GetFloorRotation(Transform floor)
    {
        Vector3 right = Vector3.ProjectOnPlane(
            floor.right, Vector3.up
        ).normalized;

        Vector3 forward = Vector3.Cross(
            right, Vector3.up
        );

        return Quaternion.LookRotation(
            forward, Vector3.up
        );
    }

    public void AlignRoom()
    {
        var room = mruk.GetCurrentRoom();

        if (room == null || room.FloorAnchor == null)
        {
            Debug.LogError("[RoomAlignment] Floor not found.");
            return;
        }

        var floor = room.FloorAnchor;

        if (!Guid.TryParse(floorAnchorUUID, out Guid expected)
            || expected == Guid.Empty
            || floor.Anchor.Uuid != expected)
        {
            Debug.LogError("[RoomAlignment] Anchor UUID mismatch.");
            return;
        }

        contentRoot.SetPositionAndRotation(
            floor.transform.position,
            GetFloorRotation(floor.transform)
        );

        contentRoot.gameObject.SetActive(true);

        Debug.Log("[RoomAlignment] Root Position: " +
            contentRoot.position);

        Debug.Log("[RoomAlignment] Root Rotation: " +
            contentRoot.eulerAngles);

        Debug.Log("[RoomAlignment] Root Scale: " +
            contentRoot.lossyScale);

        foreach (Renderer r in
            contentRoot.GetComponentsInChildren<Renderer>(true))
        {
            Debug.Log(
                "[RoomAlignment] Object: " + r.gameObject.name +
                " | Local: " + r.transform.localPosition +
                " | World: " + r.transform.position +
                " | Active: " + r.gameObject.activeInHierarchy +
                " | Renderer: " + r.enabled +
                " | Layer: " + r.gameObject.layer
            );
        }

        Debug.Log("[RoomAlignment] Alignment successful.");
        Debug.Log("[RoomAlignment] UUID: " + floor.Anchor.Uuid);
    }

    void OnDestroy()
    {
        if (mruk != null)
            mruk.SceneLoadedEvent.RemoveListener(AlignRoom);
    }
}
