using UnityEngine;
using UnityEngine.InputSystem;


[RequireComponent(typeof(CharacterController))]
public class PlayerHandler : MonoBehaviour
{
    public enum PlayerState
    {
        Movement,
        Attack,
        Roll
    }

    private enum PlayerAnimation
    {
        Idle,
        Walk,
        Run,
        Attack1,
        Attack2,
        Attack3,
        Roll
    }

    [Header("References")]
    public Animator animator;
    public Camera playerCamera;
    public Transform boss;

    [Header("Input Actions")]
    public InputActionReference moveAction;
    public InputActionReference runAction;
    public InputActionReference rollAction;
    public InputActionReference attackAction;

    [Header("Movement")]
    public float walkSpeed = 2.5f;
    public float runSpeed = 5.5f;
    public float turnSpeed = 720f;
    public float gravity = -25f;

    [Header("Dodge Roll")]
    public float rollSpeed = 12f;
    public float rollAnimationSpeed = 3f;

    [Header("Attack")]
    [Range(0f, 0.95f)]
    public float comboBufferStart = 0.25f;

    [Header("Attack Damage")]
    public float firstAttackDamage = 20f;
    public float secondAttackDamage = 15f;
    public float thirdAttackDamage = 30f;
    [Range(0f, 1f)]
    public float attackHitTime = 0.4f;
    public float attackRange = 2.5f;
    public float attackHeight = 1f;
    [Range(1f, 360f)]
    public float attackAngle = 140f;
    public LayerMask attackHitLayers = ~0;
    public LayerMask attackBlockingLayers = ~0;

    [Header("Animation")]
    public float animationBlendTime = 0.1f;
    public float attackBlendTime = 0.03f;

    public string idleState = "Base Layer.rg_idle01";
    public string walkState = "Base Layer.rg_walk1";
    public string runState = "Base Layer.rg_run1";
    public string attack1State = "Base Layer.rg_attacks01";
    public string attack2State = "Base Layer.rg_attacks02";
    public string attack3State = "Base Layer.rg_attacks03";
    public string rollState = "Base Layer.rg_dodgeroll01";

    [Header("Camera Focus")]
    public Vector3 playerFocusOffset = new Vector3(0f, 1f, 0f);
    public Vector3 bossFocusOffset = new Vector3(0f, 1f, 0f);

    [Range(0.5f, 0.95f)]
    public float bossFocusWeight = 0.75f;

    [Header("Camera Movement")]
    [Range(10f, 70f)]
    public float cameraPitch = 10f;

    public float minimumCameraDistance = 6f;
    public float cameraSharpness = 8f;

    [Header("Camera Framing")]
    public float framingPadding = 0.4f;
    public float playerRadius = 1.2f;
    public float bossRadius = 2f;

    private CharacterController controller;
    private PlayerRootMotionRelay rootMotionRelay;


    private bool enabledMove;
    private bool enabledRun;
    private bool enabledRoll;
    private bool enabledAttack;

    private PlayerState currentState;

    private Vector2 moveInput;
    private Vector3 moveDirection;
    private Vector3 rollDirection;
    private Vector3 cameraFocus;

    private Quaternion comboStartRotation;

    private float verticalVelocity;
    private float previousRollProgress;
    private float cameraDistance;

    private int[] animationHash;
    private int requestedAnimationHash;
    private int actionAnimationHash;
    private int actionStartFrame;
    private int attackIndex;

    private bool initialized;
    private bool attackQueued;
    private bool attackHitChecked;
    private bool cameraInitialized;
    private bool originalRootMotion;

    private AnimatorCullingMode originalCullingMode;

    private Renderer[] playerRenderers;
    private Renderer[] bossRenderers;

    private Transform cachedBoss;

    public PlayerState CurrentState => currentState;

    public bool IsAttacking => currentState == PlayerState.Attack;
    public bool IsRolling => currentState == PlayerState.Roll;
    public int ComboStep => IsAttacking ? attackIndex + 1 : 0;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }
    }


    private void OnEnable()
    {

        originalRootMotion = animator.applyRootMotion;
        originalCullingMode = animator.cullingMode;

        if (animator.gameObject != gameObject)
        {
            rootMotionRelay = animator.GetComponent<PlayerRootMotionRelay>();

            if (rootMotionRelay == null)
            {
                rootMotionRelay = animator.gameObject.AddComponent<PlayerRootMotionRelay>();
            }

            rootMotionRelay.Initialize(this, animator);
        }

        animator.applyRootMotion = true;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        enabledMove = EnableAction(moveAction);
        enabledRun = EnableAction(runAction);
        enabledRoll = EnableAction(rollAction);
        enabledAttack = EnableAction(attackAction);

        currentState = PlayerState.Movement;

        attackQueued = false;
        cameraInitialized = false;
        verticalVelocity = 0f;

        playerRenderers = GetComponentsInChildren<Renderer>();
        CacheBossRenderers();

        requestedAnimationHash = animationHash[(int)PlayerAnimation.Idle];
        animator.Play(requestedAnimationHash, 0, 0f);

        initialized = true;
    }

    private void OnDisable()
    {
        DisableAction(moveAction, enabledMove);
        DisableAction(runAction, enabledRun);
        DisableAction(rollAction, enabledRoll);
        DisableAction(attackAction, enabledAttack);

        enabledMove = false;
        enabledRun = false;
        enabledRoll = false;
        enabledAttack = false;

        if (initialized && animator != null)
        {
            animator.applyRootMotion = originalRootMotion;
            animator.cullingMode = originalCullingMode;
        }

        if (rootMotionRelay != null)
        {
            rootMotionRelay.Release(this);
        }

        initialized = false;
        attackQueued = false;
        currentState = PlayerState.Movement;
    }

    private bool EnableAction(InputActionReference inputAction)
    {
        if (inputAction == null || inputAction.action == null || inputAction.action.enabled)
        {
            return false;
        }

        inputAction.action.Enable();
        return true;
    }

    private void DisableAction(InputActionReference inputAction, bool enabledHere)
    {
        if (inputAction != null && inputAction.action != null && enabledHere)
        {
            inputAction.action.Disable();
        }
    }

    private void Update()
    {
        if (!initialized || Time.timeScale <= 0f || Time.deltaTime <= 0f)
        {
            return;
        }

        moveInput = moveAction.action.ReadValue<Vector2>();
        moveInput = Vector2.ClampMagnitude(moveInput, 1f);

        moveDirection = GetMoveDirection();

        HandleRollInput();
        HandleAttackInput();
        HandleMovement();
    }

    private void LateUpdate()
    {
        if (!initialized || Time.timeScale <= 0f)
        {
            return;
        }

        // Finish actions after this frame's Animator movement has been applied.
        HandleAttackHit();
        CompleteAction();

        if (playerCamera != null)
        {
            UpdateCamera();
        }
    }

    private void OnAnimatorMove()
    {
        if (animator != null && animator.gameObject == gameObject)
        {
            ApplyAttackRootMotion(animator);
        }
    }

    public void ApplyAttackRootMotion(Animator source)
    {
        if (!initialized || !isActiveAndEnabled || !IsAttacking || source != animator || !controller.enabled)
        {
            return;
        }

        Vector3 movement = source.deltaPosition;
        movement.y = 0f;

        controller.Move(movement);

        Vector3 forward = transform.rotation * source.deltaRotation * Vector3.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(forward);
        }
    }

    

    private Vector3 GetMoveDirection()
    {
        Vector3 forward = Vector3.forward;

        if (playerCamera != null)
        {
            forward = playerCamera.transform.forward;
        }

        forward.y = 0f;

        if (forward.sqrMagnitude < 0.001f)
        {
            forward = Vector3.forward;
        }

        forward.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, forward);

        return forward * moveInput.y + right * moveInput.x;
    }

    private void HandleMovement()
    {
        Vector3 displacement = Vector3.zero;

        if (currentState == PlayerState.Movement)
        {
            bool moving = moveInput.sqrMagnitude > 0.01f;
            bool running = moving && runAction.action.IsPressed();

            float moveSpeed = running ? runSpeed : walkSpeed;
            displacement = moveDirection * moveSpeed * Time.deltaTime;

            if (moving)
            {
                FaceDirection(moveDirection);
            }

            if (!moving)
            {
                PlayAnimation(PlayerAnimation.Idle);
            }
            else if (running)
            {
                PlayAnimation(PlayerAnimation.Run);
            }
            else
            {
                PlayAnimation(PlayerAnimation.Walk);
            }
        }
        else if (currentState == PlayerState.Roll)
        {
            displacement = GetRollMovement();
        }

        if (controller.isGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }

        verticalVelocity += gravity * Time.deltaTime;
        displacement.y = verticalVelocity * Time.deltaTime;

        CollisionFlags collisions = controller.Move(displacement);

        if ((collisions & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
        {
            verticalVelocity = 0f;
        }

        if ((collisions & CollisionFlags.Below) != 0 && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }
    }

    private void FaceDirection(Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.001f)
        {
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(direction);

        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnSpeed * Time.deltaTime);
    }

    private void HandleRollInput()
    {
        if (currentState != PlayerState.Movement)
        {
            return;
        }

        if (moveInput.sqrMagnitude <= 0.01f || !rollAction.action.WasPressedThisFrame())
        {
            return;
        }

        currentState = PlayerState.Roll;
        attackQueued = false;
        previousRollProgress = 0f;

        rollDirection = moveDirection.normalized;
        transform.rotation = Quaternion.LookRotation(rollDirection);

        animator.SetFloat("RollSpeed", Mathf.Max(0.1f, rollAnimationSpeed));

        StartActionAnimation(PlayerAnimation.Roll);
    }

    private Vector3 GetRollMovement()
    {
        if (!TryGetActionProgress(out float progress))
        {
            return Vector3.zero;
        }

        float currentProgress = Mathf.Clamp01(progress);
        float progressDifference = Mathf.Max(0f, currentProgress - previousRollProgress);

        if (progressDifference <= 0f)
        {
            return Vector3.zero;
        }

        float remainingProgress = Mathf.Max(0f, 1f - previousRollProgress);

        float movementFraction = Mathf.Clamp01(remainingProgress / progressDifference);
        float movementTime = Time.deltaTime * movementFraction;

        previousRollProgress = currentProgress;

        return rollDirection * rollSpeed * progressDifference;
    }

    private void HandleAttackInput()
    {
        if (!attackAction.action.WasPressedThisFrame() || IsRolling)
        {
            return;
        }

        if (currentState == PlayerState.Movement)
        {
            StartAttack(0);
            return;
        }

        if (attackIndex >= 2)
        {
            return;
        }

        if (TryGetActionProgress(out float progress) && progress >= comboBufferStart)
        {
            attackQueued = true;
        }
    }

    private void StartAttack(int index)
    {
        if (index == 0)
        {
            comboStartRotation = transform.rotation;
        }

        currentState = PlayerState.Attack;

        attackIndex = index;
        attackQueued = false;
        attackHitChecked = false;

        transform.rotation = comboStartRotation;

        PlayerAnimation animation = (PlayerAnimation)((int)PlayerAnimation.Attack1 + index);
        StartActionAnimation(animation);
    }

    private void HandleAttackHit()
    {
        if (!IsAttacking || attackHitChecked || !TryGetActionProgress(out float progress))
        {
            return;
        }

        if (progress < Mathf.Clamp01(attackHitTime))
        {
            return;
        }

        attackHitChecked = true;
        TryDamageBoss(GetAttackDamage());
    }

    private float GetAttackDamage()
    {
        switch (attackIndex)
        {
            case 0:
                return Mathf.Max(0f, firstAttackDamage);
            case 1:
                return Mathf.Max(0f, secondAttackDamage);
            case 2:
                return Mathf.Max(0f, thirdAttackDamage);
            default:
                return 0f;
        }
    }

    private void TryDamageBoss(float damage)
    {
        if (boss == null)
        {
            return;
        }

        BossHandler target = boss.GetComponentInParent<BossHandler>();

        if (target == null)
        {
            target = boss.GetComponentInChildren<BossHandler>();
        }

        if (target == null || target.IsDead)
        {
            return;
        }

        Vector3 origin = transform.position + Vector3.up * attackHeight;
        Vector3 forward = comboStartRotation * Vector3.forward;
        forward.y = 0f;
        forward.Normalize();

        Collider[] hits = Physics.OverlapSphere(origin, Mathf.Max(0f, attackRange), attackHitLayers, QueryTriggerInteraction.Collide);

        foreach (Collider hit in hits)
        {
            if (hit.GetComponentInParent<BossHandler>() != target)
            {
                continue;
            }

            Vector3 hitPoint = hit.ClosestPoint(origin);
            Vector3 direction = hitPoint - origin;
            direction.y = 0f;

            if (direction.sqrMagnitude > 0.001f && Vector3.Angle(forward, direction) > Mathf.Clamp(attackAngle, 1f, 360f) * 0.5f)
            {
                continue;
            }

            if (!CanHitBoss(origin, hitPoint, target))
            {
                continue;
            }

            target.TakeDamage(damage);
            return;
        }
    }

    private bool CanHitBoss(Vector3 origin, Vector3 hitPoint, BossHandler target)
    {
        Vector3 direction = hitPoint - origin;

        if (direction.sqrMagnitude < 0.001f)
        {
            return true;
        }

        RaycastHit[] obstacles = Physics.RaycastAll(origin, direction.normalized, direction.magnitude, attackBlockingLayers, QueryTriggerInteraction.Ignore);

        foreach (RaycastHit obstacle in obstacles)
        {
            if (obstacle.transform.IsChildOf(transform) || obstacle.transform.IsChildOf(target.transform))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    private void StartActionAnimation(PlayerAnimation animation)
    {
        actionAnimationHash = animationHash[(int)animation];
        actionStartFrame = Time.frameCount;

        PlayAnimation(animation, true);
    }

    private void PlayAnimation(PlayerAnimation animation, bool restart = false)
    {
        int animationHash = this.animationHash[(int)animation];

        if (!restart && requestedAnimationHash == animationHash)
        {
            return;
        }

        requestedAnimationHash = animationHash;

        float blendTime = IsAttacking ? attackBlendTime : animationBlendTime;
        animator.CrossFadeInFixedTime(animationHash, Mathf.Max(0f, blendTime), 0, 0f);
    }

    private bool TryGetActionProgress(out float progress)
    {
        progress = 0f;

        if (Time.frameCount == actionStartFrame)
        {
            return false;
        }

        if (animator.IsInTransition(0))
        {
            AnimatorStateInfo nextState = animator.GetNextAnimatorStateInfo(0);

            if (nextState.fullPathHash == actionAnimationHash)
            {
                progress = nextState.normalizedTime;
                return true;
            }
        }

        AnimatorStateInfo currentState = animator.GetCurrentAnimatorStateInfo(0);

        if (currentState.fullPathHash != actionAnimationHash)
        {
            return false;
        }

        progress = currentState.normalizedTime;
        return true;
    }

    private void CompleteAction()
    {
        if (currentState == PlayerState.Movement)
        {
            return;
        }

        if (!TryGetActionProgress(out float progress) || progress < 1f)
        {
            return;
        }

        if (IsAttacking)
        {
            transform.rotation = comboStartRotation;
        }

        if (IsAttacking && attackQueued && attackIndex < 2)
        {
            StartAttack(attackIndex + 1);
        }
        else
        {
            currentState = PlayerState.Movement;
            attackQueued = false;
        }
    }

    private void UpdateCamera()
    {
        if (boss != cachedBoss)
        {
            CacheBossRenderers();
        }

        Vector3 playerPosition = transform.position + playerFocusOffset;
        Vector3 bossPosition = playerPosition;

        if (boss != null)
        {
            bossPosition = boss.position + bossFocusOffset;
        }

        Vector3 direction = bossPosition - playerPosition;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.01f)
        {
            direction = playerCamera.transform.forward;
            direction.y = 0f;

            if (direction.sqrMagnitude < 0.01f)
            {
                direction = Vector3.forward;
            }
        }

        Quaternion targetRotation = Quaternion.LookRotation(direction.normalized) * Quaternion.Euler(cameraPitch, 0f, 0f);
        Quaternion cameraRotation = targetRotation;

        float blend = 1f - Mathf.Exp(-cameraSharpness * Time.deltaTime);

        if (cameraInitialized)
        {
            cameraRotation = Quaternion.Slerp(playerCamera.transform.rotation, targetRotation, blend);
        }

        Vector3 targetFocus = playerPosition;

        if (boss != null)
        {
            targetFocus = Vector3.Lerp(playerPosition, bossPosition, bossFocusWeight);
        }

        if (cameraInitialized)
        {
            cameraFocus = Vector3.Lerp(cameraFocus, targetFocus, blend);
        }
        else
        {
            cameraFocus = targetFocus;
        }

        float playerSize = GetFramingRadius(playerPosition, playerRenderers, playerRadius) + framingPadding;
        float bossSize = playerSize;

        if (boss != null)
        {
            bossSize = GetFramingRadius(bossPosition, bossRenderers, bossRadius) + framingPadding;
        }

        float requiredDistance = Mathf.Max(minimumCameraDistance, GetCameraDistance(playerPosition, playerSize, cameraRotation));

        if (boss != null)
        {
            requiredDistance = Mathf.Max(requiredDistance, GetCameraDistance(bossPosition, bossSize, cameraRotation));
        }

        if (cameraInitialized)
        {
            float smoothedDistance = Mathf.Lerp(cameraDistance, requiredDistance, blend);

            cameraDistance = Mathf.Max(requiredDistance, smoothedDistance);
        }
        else
        {
            cameraDistance = requiredDistance;
        }

        Vector3 cameraPosition = cameraFocus - cameraRotation * Vector3.forward * cameraDistance;
        playerCamera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);

        float playerDistance = Vector3.Distance(cameraPosition, playerPosition) + playerSize;
        float bossDistance = Vector3.Distance(cameraPosition, bossPosition) + bossSize;
        float farthestDistance = Mathf.Max(playerDistance, bossDistance);

        playerCamera.farClipPlane = Mathf.Max(playerCamera.farClipPlane, farthestDistance + 10f);

        cameraInitialized = true;
    }

    private float GetCameraDistance(Vector3 position, float radius, Quaternion rotation)
    {
        Vector3 localPosition = Quaternion.Inverse(rotation) * (position - cameraFocus);

        float aspect = Mathf.Max(0.01f, playerCamera.aspect);

        if (playerCamera.orthographic)
        {
            float verticalSize = Mathf.Abs(localPosition.y) + radius;
            float horizontalSize = (Mathf.Abs(localPosition.x) + radius) / aspect;

            playerCamera.orthographicSize = Mathf.Max(playerCamera.orthographicSize, verticalSize, horizontalSize);

            return playerCamera.nearClipPlane + radius - localPosition.z;
        }

        float verticalAngle = Mathf.Clamp(playerCamera.fieldOfView, 1f, 179f) * Mathf.Deg2Rad * 0.5f;
        float horizontalAngle = Mathf.Atan(Mathf.Tan(verticalAngle) * aspect);

        float verticalDistance = (Mathf.Abs(localPosition.y) + radius / Mathf.Cos(verticalAngle)) / Mathf.Tan(verticalAngle);
        float horizontalDistance = (Mathf.Abs(localPosition.x) + radius / Mathf.Cos(horizontalAngle)) / Mathf.Tan(horizontalAngle);
        float nearDistance = playerCamera.nearClipPlane + radius;

        return Mathf.Max(verticalDistance, horizontalDistance, nearDistance) - localPosition.z;
    }

    private float GetFramingRadius(Vector3 position, Renderer[] renderers, float minimumRadius)
    {
        float radius = minimumRadius;

        foreach (Renderer characterRenderer in renderers)
        {
            if (characterRenderer == null || !characterRenderer.enabled || !characterRenderer.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (characterRenderer is ParticleSystemRenderer || characterRenderer is TrailRenderer)
            {
                continue;
            }

            Bounds bounds = characterRenderer.bounds;

            float requiredRadius = Vector3.Distance(position, bounds.center) + bounds.extents.magnitude;
            radius = Mathf.Max(radius, requiredRadius);
        }

        return radius;
    }

    private void CacheBossRenderers()
    {
        cachedBoss = boss;

        if (boss != null)
        {
            bossRenderers = boss.GetComponentsInChildren<Renderer>();
        }
        else
        {
            bossRenderers = new Renderer[0];
        }
    }

}

