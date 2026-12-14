
using UnityEngine;
using Meta.XR.MRUtilityKit;
using System.IO;
using System.Collections.Generic;

public class RoomExporter : MonoBehaviour
{
    private MRUK mruk;

    void Start()
    {
        mruk = MRUK.Instance;

        if (mruk == null)
        {
            Debug.LogError("[RoomExporter] MRUK not found.");
            return;
        }

        mruk.RegisterSceneLoadedCallback(ExportRoom);
    }

    public void ExportRoom()
    {
        var room = mruk.GetCurrentRoom();

        if (room == null)
        {
            Debug.LogError("[RoomExporter] No room found.");
            return;
        }

        try
        {
            string json = mruk.SaveSceneToJsonString(
                SerializationHelpers.CoordinateSystem.Unity,
                true,
                new List<MRUKRoom> { room }
            );

            string path = Path.Combine(
                Application.persistentDataPath,
                "RoomScan.json"
            );

            File.WriteAllText(path, json);

            Debug.Log("[RoomExporter] Export successful!");
            Debug.Log("[RoomExporter] Path: " + path);
            Debug.Log("[RoomExporter] Size: " +
                new FileInfo(path).Length + " bytes");
        }
        catch (System.Exception e)
        {
            Debug.LogError("[RoomExporter] " + e.Message);
        }
    }

    void OnDestroy()
    {
        if (mruk != null)
            mruk.SceneLoadedEvent.RemoveListener(ExportRoom);
    }
}
