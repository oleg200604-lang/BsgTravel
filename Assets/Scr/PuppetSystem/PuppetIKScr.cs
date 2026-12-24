using UnityEngine;

// Two segment IK in the coordinate system of the visual root.
[System.Serializable]
public class PuppetIKScr
{
    public Transform upper, lower, tip;
    public Vector2 fallbackTip = new Vector2(0, -0.25f);
    public bool elbowPositive = true;
    private Quaternion upperRest, lowerRest;
    private bool ready;

    public void Initialize()
    {
        ready = upper && lower && lower.parent == upper;
        if (!ready) return;
        upperRest = upper.localRotation;
        lowerRest = lower.localRotation;
    }

    public void Restore()
    {
        if (!ready) return;
        upper.localRotation = upperRest;
        lower.localRotation = lowerRest;
    }

    public void Solve(Transform space, Transform target, float weight)
    {
        if (!ready || !space || !target) return;
        Restore();
        Vector2 a = space.InverseTransformPoint(upper.position);
        Vector2 b = space.InverseTransformPoint(lower.position);
        Vector2 c = space.InverseTransformPoint(tip ? tip.position : lower.TransformPoint(fallbackTip));
        Vector2 t = space.InverseTransformPoint(target.position);
        float l1 = Vector2.Distance(a,b), l2 = Vector2.Distance(b,c);
        if (l1 < 0.0001f || l2 < 0.0001f) return;
        Vector2 delta = t-a;
        Vector2 dir = delta.sqrMagnitude > 1e-10f ? delta.normalized : (b-a).normalized;
        float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(l1-l2)+0.00001f, l1+l2-0.00001f);
        float x = (l1*l1-l2*l2+d*d)/(2*d);
        float h = Mathf.Sqrt(Mathf.Max(0,l1*l1-x*x));
        Vector2 elbow = a + dir*x + new Vector2(-dir.y,dir.x)*h*(elbowPositive?1:-1);
        Vector2 end = a+dir*d;
        RotateInSpace(upper, space, b-a, elbow-a);
        b = space.InverseTransformPoint(lower.position);
        c = space.InverseTransformPoint(tip ? tip.position : lower.TransformPoint(fallbackTip));
        RotateInSpace(lower, space, c-b, end-b);
        upper.localRotation = Quaternion.Slerp(upperRest,upper.localRotation,weight);
        lower.localRotation = Quaternion.Slerp(lowerRest,lower.localRotation,weight);
    }

    private static void RotateInSpace(Transform joint, Transform space, Vector2 from, Vector2 to)
    {
        if (from.sqrMagnitude < 1e-10f || to.sqrMagnitude < 1e-10f) return;
        // Convert the desired direction into parent coordinates, including mirroring.
        Vector3 f = joint.parent.InverseTransformVector(space.TransformVector(from));
        Vector3 t = joint.parent.InverseTransformVector(space.TransformVector(to));
        float angle = Vector2.SignedAngle(f,t);
        joint.localRotation = Quaternion.AngleAxis(angle,Vector3.forward)*joint.localRotation;
    }
}
