
using UnityEngine;

public class RoomOcclusion : MonoBehaviour
{
    [Header("References")]
    public RoomAlignment roomAlignment;
    public GameObject roomModel;

    [Header("MR Occlusion")]
    public Material occlusionMaterial;

    [Header("Debug")]
    public bool enableOcclusion = true;

    void Start()
    {
        if (roomModel == null ||
            occlusionMaterial == null)
        {
            Debug.LogWarning(
                "[RoomOcclusion] Missing references.");
            return;
        }

        if (!enableOcclusion)
            return;

#if UNITY_EDITOR
        // PC 模擬模式：保留原本材質
        if (roomAlignment != null &&
            roomAlignment.simulationMode)
        {
            Debug.Log(
                "[RoomOcclusion] PC simulation mode.");

            return;
        }
#endif

        // MR 實機模式：套用遮擋材質
        ApplyOcclusion();
    }

    void ApplyOcclusion()
    {
        MeshRenderer[] renderers =
            roomModel.GetComponentsInChildren
            <MeshRenderer>(true);

        foreach (MeshRenderer r in renderers)
        {
            Material[] materials = r.sharedMaterials;

            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = occlusionMaterial;
            }

            r.sharedMaterials = materials;

            r.enabled = true;

            r.shadowCastingMode =
                UnityEngine.Rendering
                .ShadowCastingMode.Off;

            r.receiveShadows = false;
        }

        Debug.Log(
            "[RoomOcclusion] Applied to " +
            renderers.Length + " renderers.");
    }
}
