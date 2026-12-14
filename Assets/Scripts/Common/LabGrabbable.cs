
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class LabGrabbable : MonoBehaviour
{
    public bool allowGrab = true;

    [Header("Experiment Boundary")]
    public BoxCollider zoneBounds;
    public float grabMargin = 0.1f;

    private Rigidbody rb;
    private Transform holder;
    private bool originalKinematic;

    private Vector3 homePosition;
    private Quaternion homeRotation;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    void Start()
    {
        if (zoneBounds != null)
        {
            Transform zone = zoneBounds.transform;

            homePosition =
                zone.InverseTransformPoint(rb.position);

            homeRotation =
                Quaternion.Inverse(zone.rotation) * rb.rotation;
        }
    }

    public bool IsHeld => holder != null;

    public Transform Holder => holder;

    public bool IsHeldBy(Transform point)
    {
        return holder == point;
    }

    public bool TryGrab(Transform point)
    {
        if (!allowGrab || holder != null)
            return false;

        if (!IsInside(point.position, grabMargin))
            return false;

        holder = point;
        originalKinematic = rb.isKinematic;

        StopMotion();
        rb.isKinematic = true;

        rb.position = point.position;
        rb.rotation = point.rotation;

        return true;
    }

    public void Release()
    {
        if (holder == null)
            return;

        holder = null;
        rb.isKinematic = originalKinematic;

        StopMotion();
    }

    void FixedUpdate()
    {
        if (holder != null)
        {
            if (!IsInside(holder.position, grabMargin))
            {
                Release();
                return;
            }

            rb.MovePosition(holder.position);
            rb.MoveRotation(holder.rotation);
        }
        else if (!IsInside(rb.position, 0f))
        {
            ResetPosition();
        }
    }

    bool IsInside(Vector3 worldPosition, float margin)
    {
        if (zoneBounds == null)
            return true;

        Vector3 p = zoneBounds.transform
            .InverseTransformPoint(worldPosition)
            - zoneBounds.center;

        Vector3 half = zoneBounds.size * 0.5f;

        return Mathf.Abs(p.x) <= half.x - margin
            && Mathf.Abs(p.y) <= half.y - margin
            && Mathf.Abs(p.z) <= half.z - margin;
    }

    void ResetPosition()
    {
        Transform zone = zoneBounds.transform;

        StopMotion();

        rb.position = zone.TransformPoint(homePosition);
        rb.rotation = zone.rotation * homeRotation;
    }

    void StopMotion()
    {
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    void OnDisable()
    {
        Release();
    }
}
