using UnityEngine;

[DefaultExecutionOrder(1000)]
public class PuppetScr : MonoBehaviour
{
    // ========================================
    // REFERENCES
    // ========================================
    [Header("Leg References")]
    public Transform rightLeg;
    public Transform rightShin;

    public Transform leftLeg;
    public Transform leftShin;

    [Header("Walk Animation")]
    public float walkFrequency = 2f;
    public float walkStride = 30f;
    public float kneeBend = 40f;
    public float pelvicBob = 0.025f;
    public float walkBlendSpeed = 12f;

    private Quaternion rightLegRest;
    private Quaternion rightShinRest;

    private Quaternion leftLegRest;
    private Quaternion leftShinRest;

    private Vector3 pelvicRestPosition;

    private float walkPhase;
    private float walkWeight;

    private ChapterReactionScr reaction;

    private bool effectiveAiming;

    [Header("Vision")]

    public SpriteRenderer visionSilhouette;

    private SpriteRenderer[] visionRenderers;

    private bool[] originalRendererStates;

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

    public void InitializeVision()
    {
        Transform root =
            visualRoot != null
                ? visualRoot
                : transform;

        visionRenderers =
            root.GetComponentsInChildren<SpriteRenderer>(
                true
            );

        originalRendererStates =
            new bool[visionRenderers.Length];

        for (int i = 0; i < visionRenderers.Length; i++)
        {
            originalRendererStates[i] =
                visionRenderers[i].enabled;
        }

        if (visionSilhouette != null)
            visionSilhouette.enabled = false;
    }

    public void SetVision(
    BattleVisionScr.Visibility visibility)
    {
        if (visionRenderers == null)
            InitializeVision();

        bool visible =
            visibility ==
            BattleVisionScr.Visibility.Visible;

        bool detected =
            visibility ==
            BattleVisionScr.Visibility.Detected;

        for (int i = 0; i < visionRenderers.Length; i++)
        {
            SpriteRenderer renderer =
                visionRenderers[i];

            if (renderer == null ||
                renderer == visionSilhouette)
                continue;

            renderer.enabled =
                visible && originalRendererStates[i];
        }

        if (visionSilhouette != null)
        {
            visionSilhouette.enabled = detected;
        }
    }

    private void InitializeWalk()
    {
        reaction = GetComponentInParent<ChapterReactionScr>();

        // Automatically find leg bones.
        foreach (Transform t in
                 visualRoot.GetComponentsInChildren<Transform>(true))
        {
            switch (t.name)
            {
                case "LegR":
                    if (!rightLeg)
                        rightLeg = t;
                    break;

                case "LegR1":
                    if (!rightShin)
                        rightShin = t;
                    break;

                case "LegL":
                    if (!leftLeg)
                        leftLeg = t;
                    break;

                case "LegL1":
                    if (!leftShin)
                        leftShin = t;
                    break;
            }
        }

        // Validate references.
        if (!rightLeg || !rightShin ||
            !leftLeg || !leftShin)
        {
            Debug.LogError(
                "Puppet: Missing leg bones.",
                this
            );
        }

        // Save default rotations.
        if (rightLeg)
            rightLegRest = rightLeg.localRotation;

        if (rightShin)
            rightShinRest = rightShin.localRotation;

        if (leftLeg)
            leftLegRest = leftLeg.localRotation;

        if (leftShin)
            leftShinRest = leftShin.localRotation;

        if (pelvic)
            pelvicRestPosition = pelvic.localPosition;
    }

    private void UpdateWalk(float dt)
    {
        float desiredWeight = moving ? 1f : 0f;

        walkWeight = Mathf.MoveTowards(
            walkWeight,
            desiredWeight,
            walkBlendSpeed * dt
        );

        if (moving || walkWeight > 0.001f)
        {
            walkPhase += dt * walkFrequency * Mathf.PI * 2f;
            walkPhase = Mathf.Repeat(walkPhase, Mathf.PI * 2f);
        }
        else
        {
            walkPhase = 0f;
        }

        float cycle = Mathf.Sin(walkPhase);

        float rightAngle =
            cycle * walkStride * walkWeight;

        float leftAngle =
            -cycle * walkStride * walkWeight;

        float rightKnee =
            Mathf.Max(0f, -cycle) *
            kneeBend * walkWeight;

        float leftKnee =
            Mathf.Max(0f, cycle) *
            kneeBend * walkWeight;

        if (rightLeg)
        {
            rightLeg.localRotation =
                rightLegRest *
                Quaternion.Euler(0, 0, rightAngle);
        }

        if (leftLeg)
        {
            leftLeg.localRotation =
                leftLegRest *
                Quaternion.Euler(0, 0, leftAngle);
        }

        if (rightShin)
        {
            rightShin.localRotation =
                rightShinRest *
                Quaternion.Euler(0, 0, -rightKnee);
        }

        if (leftShin)
        {
            leftShin.localRotation =
                leftShinRest *
                Quaternion.Euler(0, 0, -leftKnee);
        }

        if (pelvic)
        {
            float height =
                Mathf.Abs(cycle) *
                pelvicBob *
                walkWeight;

            pelvic.localPosition =
                pelvicRestPosition +
                Vector3.up * height;
        }
    }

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

        // Initialize legs, pelvic and reaction.
        InitializeWalk();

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

        effectiveAiming = aiming;

        // Reaction has lower priority than manual attack.
        if (!aiming && !moving && reaction != null)
        {
            if (reaction.TryGetPuppetAim(
                    out Vector2 reactionTarget))
            {
                effectiveAiming = true;

                goal = new Vector3(
                    reactionTarget.x,
                    reactionTarget.y,
                    visualRoot.position.z
                );
            }
        }

        Transform origin = aimOrigin
            ? aimOrigin
            : visualRoot;

        UpdateOrientation(origin, goal);

        UpdateWalk(dt);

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

    private void UpdateOrientation(Transform origin, Vector3 goal)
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

        if (effectiveAiming &&
            faceAimTarget &&
            Mathf.Abs(parentDelta.x) > 0.0001f)
        {
            SetFacing(parentDelta.x > 0 ? 1 : -1);
        }
        else if (!(effectiveAiming && faceAimTarget) &&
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

        float desiredBody = effectiveAiming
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

        float residual = effectiveAiming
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

        float desiredHead = effectiveAiming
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

    private void UpdateWeapon(Transform origin, Vector3 goal, float angle, float blend)
    {
        Transform w = weapon.transform;

        if (w.parent != visualRoot)
            return;

        WeaponPoseScr.Pose pose;

        if (effectiveAiming)
            pose = weapon.aimPose;
        else if (moving)
            pose = weapon.movingPose;
        else
            pose = weapon.idlePose;

        Vector3 offset = pose.position;

        if (effectiveAiming && weapon.orbitAimPosition)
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

        Vector3 localPosition = w.localPosition;

        localPosition.z = weapon.depthZ;

        w.localPosition = localPosition;

        float rotationZ = pose.angle;

        if (effectiveAiming)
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



    private void UpdatePuppetAim(
    GameObject unit,
    Vector3 targetPosition)
    {
        if (!unit)
            return;

        PuppetScr puppet =
            unit.GetComponentInChildren<PuppetScr>();

        if (!puppet)
            return;

        puppet.SetMoving(false);
        puppet.SetAimTarget((Vector2)targetPosition);
        puppet.SetAiming(true);
    }

    private void StopPuppetAim(GameObject unit)
    {
        if (!unit)
            return;

        PuppetScr puppet =
            unit.GetComponentInChildren<PuppetScr>();

        if (!puppet)
            return;

        puppet.SetAiming(false);
        puppet.UseAutomaticMovement();
    }

    private void StartPuppetMovement(
    GameObject unit,
    Vector3 destination)
    {
        if (!unit)
            return;

        PuppetScr puppet =
            unit.GetComponentInChildren<PuppetScr>();

        if (!puppet)
            return;

        Vector2 direction =
            destination - unit.transform.position;

        puppet.SetAiming(false);
        puppet.SetMoveDirection(direction);
    }

    private void StopPuppetMovement(GameObject unit)
    {
        if (!unit)
            return;

        PuppetScr puppet =
            unit.GetComponentInChildren<PuppetScr>();

        if (!puppet)
            return;

        puppet.SetMoving(false);
        puppet.UseAutomaticMovement();
    }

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