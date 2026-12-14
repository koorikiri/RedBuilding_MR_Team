
using UnityEngine;
using UnityEditor;
using Meta.XR.MRUtilityKit;

public static class RoomBaker
{
    [MenuItem("Tools/MR Room/Bake Room")]
    public static void BakeRoom()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("Please enter Play Mode first.");
            return;
        }

        var mruk = MRUK.Instance;

        if (mruk == null || mruk.Rooms.Count == 0)
        {
            Debug.LogError("No MRUK room loaded.");
            return;
        }

        var room = mruk.Rooms[0];
        var floor = room.FloorAnchor;

        if (floor == null)
        {
            Debug.LogError("No floor anchor found.");
            return;
        }

        var effect = Object.FindObjectOfType<EffectMesh>();

        if (effect == null)
        {
            Debug.LogError("EffectMesh not found.");
            return;
        }

        string folderName = "RoomBake_" +
            System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");

        AssetDatabase.CreateFolder("Assets", folderName);
        string folder = "Assets/" + folderName;

        GameObject root = new GameObject("RoomPreview");

        Vector3 origin = floor.transform.position;
        Quaternion rotation =
            RoomAlignment.GetFloorRotation(floor.transform);

        Quaternion inverse = Quaternion.Inverse(rotation);

        Shader shader = Shader.Find(
            "Universal Render Pipeline/Lit"
        );

        if (shader == null)
            shader = Shader.Find("Standard");

        Material material = new Material(shader);
        material.color = new Color(0.6f, 0.7f, 0.8f);

        AssetDatabase.CreateAsset(
            material, folder + "/RoomMaterial.mat"
        );

        int count = 0;

        foreach (var item in effect.EffectMeshObjects)
        {
            if (item.Key.Room != room)
                continue;

            GameObject source = item.Value.effectMeshGO;

            if (source == null)
                continue;

            MeshFilter filter =
                source.GetComponent<MeshFilter>();

            if (filter == null || filter.sharedMesh == null)
                continue;

            Mesh mesh = Object.Instantiate(filter.sharedMesh);

            AssetDatabase.CreateAsset(
                mesh,
                folder + "/Mesh_" + count + ".asset"
            );

            GameObject part = new GameObject(source.name);
            part.transform.SetParent(root.transform, false);

            part.transform.localPosition =
                inverse * (source.transform.position - origin);

            part.transform.localRotation =
                inverse * source.transform.rotation;

            part.transform.localScale =
                source.transform.lossyScale;

            part.AddComponent<MeshFilter>().sharedMesh = mesh;

            part.AddComponent<MeshRenderer>().sharedMaterial =
                material;

            count++;
        }

        if (count == 0)
        {
            Object.Destroy(root);
            Debug.LogError("No meshes were baked.");
            return;
        }

        PrefabUtility.SaveAsPrefabAsset(
            root,
            folder + "/RoomPreview.prefab"
        );

        AssetDatabase.SaveAssets();

        Debug.Log("[RoomBaker] Saved " + count + " meshes.");
        Debug.Log("[RoomBaker] Prefab: " + folder);
        Debug.Log("[RoomBaker] Floor UUID: " + floor.Anchor.Uuid);

        Object.Destroy(root);
    }
}
