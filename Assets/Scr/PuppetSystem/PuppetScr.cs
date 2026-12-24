using UnityEngine;

[DefaultExecutionOrder(1000)]
public class PuppetScr : MonoBehaviour
{
    // ========================================
    // REFERENCES
    // ========================================

    [Header("Visual Hierarchy")]
    public Transform visualRoot;
    public Transform pelvic;
    public Transform body;
    public Transform neck;
    public Transform head;
    public Transform aimOrigin;

    [Header("Weapon")]
    public WeaponPoseScr weapon;

    [Header("Arms IK")]
    public PuppetIKScr rightArm = new PuppetIKScr();
    public PuppetIKScr leftArm = new PuppetIKScr();

    // ========================================
    // SETTINGS
    // ========================================

    [Header("Orientation")]
    public bool faceAimTarget = true;
    public bool autoDetectMovement = true;
    public float movementDeadZone = 0.001f;

    [Header("Aim Response")]
    public AnimationCurve bodyCurve = new AnimationCurve(
        new Keyframe(-90, -25),
        new Keyframe(-60, 0),
        new Keyframe(60, 0),
        new Keyframe(90, 25)
    );

    [Range(0, 90)]
    public float neckLimit = 45;

    [Range(0, 90)]
    public float headLimit = 45;

    [Range(0, 1)]
    public float neckShare = 0.5f;

    public float poseSpeed = 15;

    [Header("Independent Additive Channels")]
    public float bodyOffset;
    public float neckOffset;
    public float headOffset;

    [Header("Preview / Runtime State")]
    public bool aiming;
    public bool moving;

    public Transform target;
    public Vector2 aimTarget;

    public int facing = 1;

    // ========================================
    // INTERNAL DATA
    // ========================================

    private Quaternion bodyRest;
    private Quaternion neckRest;
    private Quaternion headRest;

    private Vector3 rootScale;
    private Vector3 lastPosition;

    private Vector2 moveDirection;

    private bool initialized;
    private bool manualMoving;

    private float bodyAngle;
    private float neckAngle;
    private float headAngle;

    // ========================================
    // AUTOMATIC REFERENCES
    // ========================================

    [ContextMenu("Find Puppet References")]
    public void FindReferences()
    {
        if (!visualRoot)
            visualRoot = transform.Find("Soldiers");

        if (!visualRoot)
            return;

        foreach (Transform t in
                 visualRoot.GetComponentsInChildren<Transform>(true))
        {
            switch (t.name)
            {
                case "Pelvic":
                    pelvic = t;
                    break;

                case "Body":
                    body = t;
                    break;

                case "Neck":
                    neck = t;
                    break;

                case "Head":
                    head = t;
                    break;

                case "AimOrigin":
                    aimOrigin = t;
                    break;

                case "ArmR":
                    rightArm.upper = t;
                    break;

                case "ArmR1":
                    rightArm.lower = t;
                    break;

                case "ArmL":
                    leftArm.upper = t;
                    break;

                case "ArmL1":
                    leftArm.lower = t;
                    break;

                case "RightHandTip":
                    rightArm.tip = t;
                    break;

                case "LeftHandTip":
                    leftArm.tip = t;
                    break;
            }
        }

        if (!weapon)
        {
            weapon = visualRoot
                .GetComponentInChildren<WeaponPoseScr>(true);
        }
    }

    private void Reset()
    {
        FindReferences();
    }

    private void Awake()
    {
        Initialize();
    }

    // ========================================
    // INITIALIZATION
    // ========================================

    public void Initialize()
    {
        if (initialized)
            return;

        if (!visualRoot || visualRoot == transform)
        {
            Debug.LogError(
                "Puppet: assign a separate visual root.",
                this
            );

            enabled = false;
            return;
        }

        if (!body || !neck)
        {
            Debug.LogError(
                "Puppet: assign Body and Neck.",
                this
            );

            enabled = false;
            return;
        }

        // Prevent duplicated arm references.
        if ((rightArm.upper &&
             rightArm.upper == leftArm.upper) ||
            (rightArm.lower &&
             rightArm.lower == leftArm.lower))
        {
            Debug.LogError(
                "Puppet: Right Arm and Left Arm use the same bones.",
                this
            );

            enabled = false;
            return;
        }

        rootScale = visualRoot.localScale;
        rootScale.x = Mathf.Abs(rootScale.x);

        bodyRest = body.localRotation;
        neckRest = neck.localRotation;

        if (head)
            headRest = head.localRotation;

        rightArm.Initialize();
        leftArm.Initialize();

        lastPosition = transform.position;

        initialized = true;
    }

    // ========================================
    // MAIN UPDATE
    // ========================================

    private void LateUpdate()
    {
        if (!initialized)
            return;

        float dt = Time.deltaTime;

        float blend = poseSpeed <= 0
            ? 1f
            : 1f - Mathf.Exp(-poseSpeed * dt);

        UpdateMovement(dt);

        Vector3 goal = target
            ? target.position
            : new Vector3(
                aimTarget.x,
                aimTarget.y,
                visualRoot.position.z
            );

        Transform origin = aimOrigin
            ? aimOrigin
            : visualRoot;

        UpdateOrientation(origin, goal);

        Vector2 delta =
            visualRoot.InverseTransformPoint(goal) -
            visualRoot.InverseTransformPoint(origin.position);

        float angle = delta.sqrMagnitude > 0.0000000001f
            ? Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg
            : 0f;

        UpdateBody(angle, blend);

        UpdateHead(goal, blend);

        if (!weapon)
        {
            rightArm.Restore();
            leftArm.Restore();
            return;
        }

        UpdateWeapon(origin, goal, angle, blend);

        UpdateArms();
    }

    // ========================================
    // MOVEMENT
    // ========================================

    private void UpdateMovement(float dt)
    {
        Vector3 displacement =
            transform.position - lastPosition;

        lastPosition = transform.position;

        if (autoDetectMovement && !manualMoving)
        {
            moveDirection = displacement;

            moving = dt > 0 &&
                     moveDirection.magnitude / dt >
                     movementDeadZone;
        }
    }

    // ========================================
    // ORIENTATION
    // ========================================

    private void UpdateOrientation(
        Transform origin,
        Vector3 goal)
    {
        Vector3 worldDelta = goal - origin.position;

        Vector3 parentDelta = visualRoot.parent
            ? visualRoot.parent.InverseTransformVector(worldDelta)
            : worldDelta;

        Vector3 parentMove = visualRoot.parent
            ? visualRoot.parent.InverseTransformVector(moveDirection)
            : (Vector3)moveDirection;

        parentDelta =
            Quaternion.Inverse(visualRoot.localRotation) *
            parentDelta;

        parentMove =
            Quaternion.Inverse(visualRoot.localRotation) *
            parentMove;

        if (aiming &&
            faceAimTarget &&
            Mathf.Abs(parentDelta.x) > 0.0001f)
        {
            SetFacing(parentDelta.x > 0 ? 1 : -1);
        }
        else if (!(aiming && faceAimTarget) &&
                 moving &&
                 Mathf.Abs(parentMove.x) > 0.0001f)
        {
            SetFacing(parentMove.x > 0 ? 1 : -1);
        }

        visualRoot.localScale = new Vector3(
            rootScale.x * facing,
            rootScale.y,
            rootScale.z
        );
    }

    // ========================================
    // BODY
    // ========================================

    private void UpdateBody(float angle, float blend)
    {
        float elevation = Mathf.Clamp(angle, -90f, 90f);

        float desiredBody = aiming
            ? bodyCurve.Evaluate(elevation)
            : 0f;

        bodyAngle = Mathf.LerpAngle(
            bodyAngle,
            desiredBody + bodyOffset,
            blend
        );

        body.localRotation =
            bodyRest *
            Quaternion.Euler(0, 0, bodyAngle);
    }

    // ========================================
    // NECK AND HEAD
    // ========================================

    private void UpdateHead(Vector3 goal, float blend)
    {
        Vector2 look =
            visualRoot.InverseTransformPoint(goal) -
            visualRoot.InverseTransformPoint(neck.position);

        float lookAngle = look.sqrMagnitude > 0.0000000001f
            ? Mathf.Atan2(look.y, look.x) * Mathf.Rad2Deg
            : 0f;

        float residual = aiming
            ? Mathf.DeltaAngle(bodyAngle, lookAngle)
            : 0f;

        float desiredNeck = Mathf.Clamp(
            residual * (head ? neckShare : 1f),
            -neckLimit,
            neckLimit
        );

        neckAngle = Mathf.LerpAngle(
            neckAngle,
            desiredNeck + neckOffset,
            blend
        );

        neck.localRotation =
            neckRest *
            Quaternion.Euler(0, 0, neckAngle);

        if (!head)
            return;

        float desiredHead = aiming
            ? Mathf.Clamp(
                Mathf.DeltaAngle(
                    bodyAngle + neckAngle,
                    lookAngle
                ),
                -headLimit,
                headLimit
            )
            : 0f;

        headAngle = Mathf.LerpAngle(
            headAngle,
            desiredHead + headOffset,
            blend
        );

        head.localRotation =
            headRest *
            Quaternion.Euler(0, 0, headAngle);
    }

    // ========================================
    // WEAPON
    // ========================================

    private void UpdateWeapon(
        Transform origin,
        Vector3 goal,
        float angle,
        float blend)
    {
        Transform w = weapon.transform;

        if (w.parent != visualRoot)
            return;

        // Select weapon pose.

        WeaponPoseScr.Pose pose;

        if (aiming)
            pose = weapon.aimPose;
        else if (moving)
            pose = weapon.movingPose;
        else
            pose = weapon.idlePose;

        // Calculate weapon position.

        Vector3 offset = pose.position;

        if (aiming && weapon.orbitAimPosition)
        {
            offset =
                Quaternion.Euler(0, 0, angle) * offset;
        }

        Vector3 desiredPosition =
            origin.position +
            visualRoot.TransformVector(offset);

        w.position = Vector3.Lerp(
            w.position,
            desiredPosition,
            blend
        );

        // Fix weapon local Z depth.

        Vector3 localPosition = w.localPosition;

        localPosition.z = weapon.depthZ;

        w.localPosition = localPosition;

        // Calculate weapon rotation.

        float rotationZ = pose.angle;

        if (aiming)
        {
            Vector2 direction =
                visualRoot.InverseTransformPoint(goal) -
                visualRoot.InverseTransformPoint(w.position);

            if (direction.sqrMagnitude > 0.0000000001f)
            {
                rotationZ =
                    Mathf.Atan2(direction.y, direction.x) *
                    Mathf.Rad2Deg -
                    weapon.barrelAngle;
            }
        }

        w.localRotation = Quaternion.Slerp(
            w.localRotation,
            Quaternion.Euler(0, 0, rotationZ),
            blend
        );
    }

    // ========================================
    // ARMS IK
    // ========================================

    private void UpdateArms()
    {
        if (weapon.rightGrip)
        {
            rightArm.Solve(
                visualRoot,
                weapon.rightGrip,
                1f
            );
        }
        else
        {
            rightArm.Restore();
        }

        if (weapon.twoHanded && weapon.leftGrip)
        {
            leftArm.Solve(
                visualRoot,
                weapon.leftGrip,
                1f
            );
        }
        else
        {
            leftArm.Restore();
        }
    }

    // ========================================
    // PUBLIC API
    // ========================================

    public void SetWeapon(WeaponPoseScr value)
    {
        weapon = value;
    }

    public void SetAimTarget(Vector2 value)
    {
        target = null;
        aimTarget = value;
    }

    public void SetAimTarget(Transform value)
    {
        target = value;
    }

    public void SetAiming(bool value)
    {
        aiming = value;
    }

    public void SetMoving(bool value)
    {
        manualMoving = true;
        moving = value;
    }

    public void SetMoveDirection(Vector2 value)
    {
        manualMoving = true;

        moveDirection = value;

        moving = value.sqrMagnitude > 0.000001f;
    }

    public void UseAutomaticMovement()
    {
        manualMoving = false;
    }

    public void SetFacing(int value)
    {
        if (value != 0)
            facing = value > 0 ? 1 : -1;
    }

    public void SetBodyAngle(float value)
    {
        bodyOffset = value;
    }

    public void SetNeckAngle(float value)
    {
        neckOffset = value;
    }

    public void SetHeadAngle(float value)
    {
        headOffset = value;
    }
}