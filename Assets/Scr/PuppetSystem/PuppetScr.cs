using UnityEngine;

[DefaultExecutionOrder(1000)]
public class PuppetScr : MonoBehaviour
{
    [Header("Visual hierarchy (not gameplay root)")]
    public Transform visualRoot, pelvic, body, neck, head, aimOrigin;
    public WeaponPoseScr weapon;
    public PuppetIKScr rightArm = new PuppetIKScr();
    public PuppetIKScr leftArm = new PuppetIKScr();
    [Header("Orientation")]
    public bool faceAimTarget = true;
    public bool autoDetectMovement = true;
    public float movementDeadZone = 0.001f;
    [Header("Aim response")]
    public AnimationCurve bodyCurve = new AnimationCurve(new Keyframe(-90,-25),new Keyframe(-60,0),new Keyframe(60,0),new Keyframe(90,25));
    [Range(0,90)] public float neckLimit = 45;
    [Range(0,90)] public float headLimit = 45;
    [Range(0,1)] public float neckShare = 0.5f;
    public float poseSpeed = 15;
    [Header("Independent additive channels")]
    public float bodyOffset, neckOffset, headOffset;
    [Header("Preview / runtime state")]
    public bool aiming, moving;
    public Transform target;
    public Vector2 aimTarget;
    public int facing = 1;
    private Quaternion bodyRest, neckRest, headRest;
    private Vector3 rootScale, lastPosition;
    private Vector2 moveDirection;
    private bool initialized, manualMoving;
    private float bodyAngle, neckAngle, headAngle;

    [ContextMenu("Find Puppet References")]
    public void FindReferences()
    {
        if (!visualRoot) visualRoot = transform.Find("Soldiers");
        if (!visualRoot) return;
        foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
        {
            switch (t.name)
            {
                case "Pelvic": pelvic=t; break;
                case "Body": body=t; break;
                case "Neck": neck=t; break;
                case "Head": head=t; break;
                case "ArmR": rightArm.upper=t; break;
                case "ArmR1": rightArm.lower=t; break;
                case "ArmL": leftArm.upper=t; break;
                case "ArmL1": leftArm.lower=t; break;
                case "RightHandTip": rightArm.tip=t; break;
                case "LeftHandTip": leftArm.tip=t; break;
            }
        }
        if (!weapon) weapon=visualRoot.GetComponentInChildren<WeaponPoseScr>(true);
    }
    private void Reset() { FindReferences(); }
    private void Awake() { Initialize(); }
    public void Initialize()
    {
        if (initialized) return;
        if (!visualRoot || visualRoot == transform) { Debug.LogError("Puppet: assign a separate visual root.",this); enabled=false; return; }
        if (!body || !neck) { Debug.LogError("Puppet: assign Body and Neck.",this); enabled=false; return; }
        rootScale = visualRoot.localScale;
        rootScale.x = Mathf.Abs(rootScale.x);
        bodyRest = body.localRotation; neckRest = neck.localRotation;
        if (head) headRest = head.localRotation;
        rightArm.Initialize(); leftArm.Initialize();
        lastPosition = transform.position;
        initialized = true;
    }
    public void SetWeapon(WeaponPoseScr value) { weapon=value; }
    public void SetAimTarget(Vector2 value) { target=null; aimTarget=value; }
    public void SetAimTarget(Transform value) { target=value; }
    public void SetAiming(bool value) { aiming=value; }
    public void SetMoving(bool value) { manualMoving=true; moving=value; }
    public void SetMoveDirection(Vector2 value) { manualMoving=true; moveDirection=value; moving=value.sqrMagnitude>0.000001f; }
    public void UseAutomaticMovement() { manualMoving=false; }
    public void SetFacing(int value) { if(value!=0) facing=value>0?1:-1; }
    public void SetBodyAngle(float value) { bodyOffset=value; }
    public void SetNeckAngle(float value) { neckOffset=value; }
    public void SetHeadAngle(float value) { headOffset=value; }

    private void LateUpdate()
    {
        if (!initialized) return;
        float dt=Time.deltaTime;
        float blend=poseSpeed<=0?1:1-Mathf.Exp(-poseSpeed*dt);
        Vector3 displacement=transform.position-lastPosition;
        lastPosition=transform.position;
        if(autoDetectMovement && !manualMoving)
        {
            moveDirection=displacement;
            moving=dt>0 && moveDirection.magnitude/dt>movementDeadZone;
        }
        Vector3 goal=target?target.position:new Vector3(aimTarget.x,aimTarget.y,visualRoot.position.z);
        Transform origin=aimOrigin?aimOrigin:visualRoot;
        Vector3 worldDelta=goal-origin.position;
        Vector3 parentDelta=visualRoot.parent?visualRoot.parent.InverseTransformVector(worldDelta):worldDelta;
        Vector3 parentMove=visualRoot.parent?visualRoot.parent.InverseTransformVector(moveDirection):(Vector3)moveDirection;
        // Account for the visual root's fixed local rotation before deciding facing.
        parentDelta=Quaternion.Inverse(visualRoot.localRotation)*parentDelta;
        parentMove=Quaternion.Inverse(visualRoot.localRotation)*parentMove;
        if(aiming && faceAimTarget && Mathf.Abs(parentDelta.x)>0.0001f) SetFacing(parentDelta.x>0?1:-1);
        else if(!(aiming && faceAimTarget) && moving && Mathf.Abs(parentMove.x)>0.0001f) SetFacing(parentMove.x>0?1:-1);
        visualRoot.localScale=new Vector3(rootScale.x*facing,rootScale.y,rootScale.z);
        Vector2 delta=visualRoot.InverseTransformPoint(goal)-visualRoot.InverseTransformPoint(origin.position);
        float angle=delta.sqrMagnitude>1e-10f?Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg:0;
        float elevation=Mathf.Clamp(angle,-90,90);
        float desiredBody=aiming?bodyCurve.Evaluate(elevation):0;
        bodyAngle=Mathf.LerpAngle(bodyAngle,desiredBody+bodyOffset,blend);
        body.localRotation=bodyRest*Quaternion.Euler(0,0,bodyAngle);
        // Distribute the remaining look angle across neck and head.
        Vector2 look=visualRoot.InverseTransformPoint(goal)-visualRoot.InverseTransformPoint(neck.position);
        float lookAngle=look.sqrMagnitude>1e-10f?Mathf.Atan2(look.y,look.x)*Mathf.Rad2Deg:0;
        float residual=aiming?Mathf.DeltaAngle(bodyAngle,lookAngle):0;
        float n=Mathf.Clamp(residual*(head?neckShare:1),-neckLimit,neckLimit);
        neckAngle=Mathf.LerpAngle(neckAngle,n+neckOffset,blend);
        neck.localRotation=neckRest*Quaternion.Euler(0,0,neckAngle);
        if(head)
        {
            float h=aiming?Mathf.Clamp(Mathf.DeltaAngle(bodyAngle+neckAngle,lookAngle),-headLimit,headLimit):0;
            headAngle=Mathf.LerpAngle(headAngle,h+headOffset,blend);
            head.localRotation=headRest*Quaternion.Euler(0,0,headAngle);
        }
        if(!weapon) { rightArm.Restore(); leftArm.Restore(); return; }
        UpdateWeapon(origin,goal,angle,blend);
        if(weapon.rightGrip) rightArm.Solve(visualRoot,weapon.rightGrip,1); else rightArm.Restore();
        if(weapon.twoHanded && weapon.leftGrip) leftArm.Solve(visualRoot,weapon.leftGrip,1); else leftArm.Restore();
    }

    private void UpdateWeapon(Transform origin,Vector3 goal,float angle,float blend)
    {
        Transform w=weapon.transform;
        if(w.parent != visualRoot) return;
        WeaponPoseScr.Pose pose=aiming?weapon.aimPose:moving?weapon.movingPose:weapon.idlePose;
        Vector3 offset=pose.position;
        if(aiming && weapon.orbitAimPosition) offset=Quaternion.Euler(0,0,angle)*offset;
        Vector3 desired=origin.position+visualRoot.TransformVector(offset);
        w.position=Vector3.Lerp(w.position,desired,blend);
        float z=pose.angle;
        if(aiming)
        {
            Vector2 d=visualRoot.InverseTransformPoint(goal)-visualRoot.InverseTransformPoint(w.position);
            if(d.sqrMagnitude>1e-10f) z=Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg-weapon.barrelAngle;
        }
        // Weapon must be a direct child of visualRoot.
        w.localRotation=Quaternion.Slerp(w.localRotation,Quaternion.Euler(0,0,z),blend);
    }
}
