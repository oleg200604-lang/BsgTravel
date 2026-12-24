using UnityEngine;

public class WeaponPoseScr : MonoBehaviour
{
    [System.Serializable]
    public struct Pose
    {
        public Vector2 position;
        public float angle;
    }

    [Header("Grip References")]
    public Transform rightGrip;
    public Transform leftGrip;
    public Transform muzzle;

    public bool twoHanded = true;

    [Header("Weapon Poses")]
    public Pose idlePose;
    public Pose movingPose;
    public Pose aimPose;

    [Header("Aim Settings")]
    [Tooltip("Local angle of barrel relative to +X.")]
    public float barrelAngle;

    [Tooltip("Rotate the aim position around the aim origin.")]
    public bool orbitAimPosition = true;

    [Header("Depth")]
    public float depthZ = -0.05f;

    [ContextMenu("Find Grip References")]
    public void FindReferences()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Fastening AR")
                rightGrip = t;

            if (t.name == "Fastening LR")
                leftGrip = t;

            if (t.name == "Muzzle")
                muzzle = t;
        }
    }

    private void Reset()
    {
        FindReferences();
    }
}