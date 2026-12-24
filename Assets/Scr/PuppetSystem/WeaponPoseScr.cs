using UnityEngine;

public class WeaponPoseScr : MonoBehaviour
{
    [System.Serializable]
    public struct Pose
    {
        public Vector2 position;
        public float angle;
    }
    public Transform rightGrip, leftGrip, muzzle;
    public bool twoHanded = true;
    public Pose idlePose, movingPose, aimPose;
    [Tooltip("Local angle of barrel relative to +X.")]
    public float barrelAngle;
    [Tooltip("Rotate the aim position around the aim origin as elevation changes.")]
    public bool orbitAimPosition = true;
    [ContextMenu("Find Grip References")]
    public void FindReferences()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Fastening AR") rightGrip = t;
            if (t.name == "Fastening LR") leftGrip = t;
            if (t.name == "Muzzle") muzzle = t;
        }
    }
    private void Reset() { FindReferences(); }
}
