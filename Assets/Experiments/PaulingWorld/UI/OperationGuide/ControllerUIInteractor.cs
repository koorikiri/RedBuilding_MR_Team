using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>以虛擬／實體手把的世界射線操作固定 Canvas，不使用滑鼠游標座標。</summary>
public class ControllerUIInteractor : MonoBehaviour
{
    public OperationGuide guide;
    public float maxDistance = 4f;
    readonly Dictionary<Transform, UnityEngine.UI.Button> hovered = new Dictionary<Transform, UnityEngine.UI.Button>();
    readonly List<RaycastResult> hits = new List<RaycastResult>();

    public bool TryGetTarget(Transform hand, out UnityEngine.UI.Button target, out Vector3 point)
    {
        target = null;
        point = hand ? hand.position + hand.forward * maxDistance : Vector3.zero;
        if (!hand || !guide || !guide.view || !guide.view.gameObject.activeInHierarchy || !EventSystem.current) return false;
        var canvas = guide.view.canvas;
        var camera = canvas.worldCamera;
        if (!camera) return false;
        var ray = new Ray(hand.position, hand.forward);
        var plane = new Plane(guide.view.transform.forward, guide.view.transform.position);
        if (!plane.Raycast(ray, out float distance) || distance < 0 || distance > maxDistance) return false;
        point = ray.GetPoint(distance);
        if (Physics.Raycast(ray, Mathf.Max(0,distance-.002f), ~0, QueryTriggerInteraction.Ignore)) return false;
        var screenPoint = camera.WorldToScreenPoint(point);
        if (screenPoint.z <= 0) return false;
        var data = new PointerEventData(EventSystem.current) {position = new Vector2(screenPoint.x,screenPoint.y)};
        hits.Clear();
        guide.view.GetComponent<UnityEngine.UI.GraphicRaycaster>().Raycast(data,hits);
        foreach(var hit in hits)
        {
            var button=hit.gameObject.GetComponentInParent<UnityEngine.UI.Button>();
            if (button && button.IsActive() && button.interactable) {target=button; return true;}
        }
        return false;
    }

    public void UpdateHover(Transform hand)
    {
        if (!hand || !EventSystem.current) return;
        TryGetTarget(hand,out var current,out _);
        hovered.TryGetValue(hand,out var previous);
        if(previous==current) return;
        var data=new PointerEventData(EventSystem.current){pointerId=hand.GetInstanceID()};
        if(previous) ExecuteEvents.Execute(previous.gameObject,data,ExecuteEvents.pointerExitHandler);
        hovered[hand]=current;
        if(current) ExecuteEvents.Execute(current.gameObject,data,ExecuteEvents.pointerEnterHandler);
    }

    public bool TryPress(Transform hand)
    {
        if(!TryGetTarget(hand,out var button,out var worldPoint)) return false;
        var screen=guide.view.canvas.worldCamera.WorldToScreenPoint(worldPoint);
        var data=new PointerEventData(EventSystem.current){pointerId=hand.GetInstanceID(),position=new Vector2(screen.x,screen.y),button=PointerEventData.InputButton.Left};
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject,data,ExecuteEvents.pointerClickHandler);
        return true;
    }

    void OnDisable()
    {
        if(EventSystem.current)
            foreach(var pair in hovered) if(pair.Value) ExecuteEvents.Execute(pair.Value.gameObject,new PointerEventData(EventSystem.current),ExecuteEvents.pointerExitHandler);
        hovered.Clear();
    }
}
