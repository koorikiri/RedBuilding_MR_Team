
using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public class LabController : MonoBehaviour
{
    public OVRInput.Controller controller =
        OVRInput.Controller.RTouch;

    public Transform grabPoint;

    public float rayDistance = 2.5f;
    public LayerMask rayMask = ~0;

    private LineRenderer line;
    private LabGrabbable heldObject;

    void Awake()
    {
        line = GetComponent<LineRenderer>();

        line.useWorldSpace = true;
        line.positionCount = 2;
        line.startWidth = 0.005f;
        line.endWidth = 0.005f;
    }

    void Update()
    {
        if (grabPoint == null)
            return;

        #if !UNITY_EDITOR
        if (!OVRInput.IsControllerConnected(controller) ||
            !OVRInput.GetControllerPositionTracked(controller))
        {
            ReleaseObject();
            line.enabled = false;
            return;
        }
        #endif

        if (heldObject != null &&
            !heldObject.IsHeldBy(grabPoint))
        {
            heldObject = null;
        }

        if (heldObject != null)
        {
            line.enabled = false;

            if (!OVRInput.Get(
                OVRInput.Button.PrimaryHandTrigger,
                controller))
            {
                ReleaseObject();
            }

            return;
        }

        line.enabled = true;

        Vector3 origin = transform.position;
        Vector3 direction = transform.forward;

        Vector3 end = origin + direction * rayDistance;

        LabGrabbable target = null;

        if (Physics.Raycast(
            origin,
            direction,
            out RaycastHit hit,
            rayDistance,
            rayMask,
            QueryTriggerInteraction.Ignore))
        {
            end = hit.point;

            target = hit.collider
                .GetComponentInParent<LabGrabbable>();
        }

        line.SetPosition(0, origin);
        line.SetPosition(1, end);

        if (OVRInput.GetDown(
            OVRInput.Button.PrimaryHandTrigger,
            controller))
        {
            if (target != null &&
                target.TryGrab(grabPoint))
            {
                heldObject = target;
                line.enabled = false;
            }
        }
    }

    void ReleaseObject()
    {
        if (heldObject != null)
        {
            heldObject.Release();
            heldObject = null;
        }
    }

    void OnDisable()
    {
        ReleaseObject();
    }
}
