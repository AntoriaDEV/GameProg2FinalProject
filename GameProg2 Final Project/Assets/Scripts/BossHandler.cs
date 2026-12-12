using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;


[RequireComponent(typeof(NavMeshAgent))]
public class BossHandler : MonoBehaviour
{
    public enum BossState
    {
        Chase,
        Charge,
        Melee,
        Jump,
        Barrage,
        Recover,
        Dead
    }

    [Header("References")]
    public NavMeshAgent agent;
    public Transform player;
    public Transform arenaCenter;
    public Transform firePoint;
    public BossFireball fireballPrefab;
    public Animator animator;
    public Slider healthSlider;

    [Header("Health")]
    public float maxHealth = 1000f;

    [Header("Movement")]
    public float moveSpeed = 3f;
    public float turnSpeed = 360f;
    public float pathUpdateInterval = 0.2f;
    public float navigationSearchRadius = 2f;

    [Header("Melee")]
    public float meleeRange = 2.5f;
    public float meleeDamage = 15f;
    public float meleeWindupTime = 0.45f;
    public float meleeRecoveryTime = 1f;

    [Min(3)]
    public int meleeAttackCount = 3;
    public float meleeAnimationTimeout = 15f;

    [Header("Charge")]
    public float chargeRange = 12f;
    public float crouchHoldTime = 0.5f;
    public float chargeAnimationTimeout = 10f;
    public float chargeStoppingDistance = 1.5f;
    public float chargeSpeed = 12f;
    public float chargeDamage = 20f;
    public float chargeHitRadius = 0.8f;
    public float chargeRecoveryTime = 1.5f;
    public float chargeInterval = 6f;

    [Header("Barrage Chance")]
    public float barrageCooldown = 15f;
    public float barrageCheckInterval = 5f;

    [Range(1, 100)]
    public int startingBarrageChance = 10;

    [Range(1, 100)]
    public int barrageChanceIncrease = 10;

    [Header("Jump and Fireball Barrage")]
    public float jumpDuration = 1f;
    public float jumpHeight = 4f;
    public int barrageCount = 3;
    public float timeBetweenBarrages = 0.65f;
    public int fireballCount = 5;
    public float barrageAngleStep = 15f;
    public float barrageRecoveryTime = 2f;

    [Range(0f, 1f)]
    public float fireballReleaseTime = 0.35f;
    public float barrageAnimationTimeout = 10f;

    [Header("Fireballs")]
    public float fireballSpeed = 9f;
    public float fireballDamage = 10f;
    public float fireballLifetime = 6f;
    public Vector3 playerAimOffset = new Vector3(0f, 1f, 0f);
    public LayerMask hitLayers = ~0;

    [Header("Animation States")]
    public string chaseAnimation = "";

    public string[] meleeAnimations =
    {
        "Base Layer.weaponSwing",
        "Base Layer.weaponSwing01",
        "Base Layer.weaponSwing01B",
        "Base Layer.weaponSwing03"
    };

    public string standingToCrouchedAnimation;
    public string crouchingIdleAnimation;
    public string crouchedToSprintAnimation;
    public string sprintAnimation;
    public string jumpAnimation;
    public string barrageAnimation;
    public string recoverAnimation;
    public string deathAnimation;
    public float animationBlendTime;

    private const string meleeFinisherAnimation = "Base Layer.weaponSwing03";

    private PlayerHealth playerHealth;
    private Transform cachedPlayer;
    private Coroutine attackRoutine;

    private BossState currentState = BossState.Chase;
    private Vector3 jumpStartPosition;

    private float nextBarrageCheckTime;
    private float nextChargeTime;
    private float pathTimer;
    private float currentHealth;

    private int currentBarrageChance;

    private bool barrageQueued;
    private bool barrageInProgress;
    private bool jumping;
    private bool barrageCastFinished;
    private bool chargeAnimationReady;
    private bool meleeAttackFinished;
    private bool meleeComboFinished;
    private bool originalRootMotion;
    private bool originalUpdateRotation;
    private bool originalUpdatePosition;
    private bool deathHandled;

    public BossState CurrentState => currentState;
    public int CurrentBarrageChance => currentBarrageChance;
    public float CurrentHealth => currentHealth;
    public bool IsDead => currentHealth <= 0f;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        currentHealth = Mathf.Max(1f, maxHealth);

        UpdateHealthBar();

        if (string.IsNullOrWhiteSpace(barrageAnimation))
        {
            barrageAnimation = "Base Layer.spellCast";
        }

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (player == null)
        {
            PlayerHandler playerHandler = FindFirstObjectByType<PlayerHandler>();

            if (playerHandler != null)
            {
                player = playerHandler.transform;
            }
        }

        CachePlayer();

        agent.speed = Mathf.Max(0f, moveSpeed);

        originalUpdateRotation = agent.updateRotation;
        originalUpdatePosition = agent.updatePosition;

        if (animator != null)
        {
            originalRootMotion = animator.applyRootMotion;
        }
    }

    private void OnEnable()
    {
        if (IsDead)
        {
            currentState = BossState.Dead;
            StopMoving();
            return;
        }

        currentState = BossState.Chase;
        agent.updateRotation = false;

        pathTimer = 0f;
        barrageInProgress = false;

        ResetBarrageChance();

        nextChargeTime = Time.time + Mathf.Max(0.1f, chargeInterval);

        if (animator != null)
        {
            animator.applyRootMotion = false;
        }
    }

    private void Start()
    {
        PlayAnimation(chaseAnimation);
    }

    private void Update()
    {
        if (Time.timeScale <= 0f || IsDead)
        {
            return;
        }

        if (cachedPlayer != player)
        {
            CancelAttack();
            CachePlayer();
        }

        if (player == null || (playerHealth != null && playerHealth.IsDead))
        {
            CancelAttack();
            StopMoving();
            return;
        }

        CheckBarrageChance();

        if (currentState != BossState.Chase || !agent.enabled || !agent.isOnNavMesh)
        {
            return;
        }

        FacePlayer();

        float distance = Vector3.Distance(transform.position, player.position);

        if (barrageQueued && arenaCenter != null && firePoint != null && fireballPrefab != null)
        {
            attackRoutine = StartCoroutine(FireballBarrage());
        }
        else if (distance <= Mathf.Max(0.1f, meleeRange))
        {
            attackRoutine = StartCoroutine(CloseMeleeAttack());
        }
        else if (Time.time >= nextChargeTime && distance <= Mathf.Max(meleeRange, chargeRange))
        {
            attackRoutine = StartCoroutine(ChargingAttack());
        }
        else
        {
            ChasePlayer();
        }
    }

    public void TakeDamage(float damage)
    {
        if (IsDead || damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage))
        {
            return;
        }

        currentHealth = Mathf.Max(0f, currentHealth - damage);

        UpdateHealthBar();

        if (IsDead)
        {
            Die();
        }
    }

    private void UpdateHealthBar()
    {
        if (healthSlider == null)
        {
            return;
        }

        healthSlider.minValue = 0f;
        healthSlider.maxValue = Mathf.Max(1f, maxHealth);
        healthSlider.wholeNumbers = false;
        healthSlider.interactable = false;

        healthSlider.SetValueWithoutNotify(currentHealth);
    }

    private void Die()
    {
        if (deathHandled)
        {
            return;
        }

        deathHandled = true;

        CancelAttack();
        StopMoving();

        currentState = BossState.Dead;

        PlayAnimation(deathAnimation);
    }

    private void ResetBarrageChance()
    {
        currentBarrageChance = Mathf.Clamp(startingBarrageChance, 1, 100);
        nextBarrageCheckTime = Time.time + Mathf.Max(0f, barrageCooldown);
        barrageQueued = false;
    }

    private void CheckBarrageChance()
    {
        if (barrageQueued || barrageInProgress || arenaCenter == null || firePoint == null || fireballPrefab == null)
        {
            return;
        }

        while (Time.time >= nextBarrageCheckTime)
        {
            nextBarrageCheckTime += Mathf.Max(0.1f, barrageCheckInterval);

            if (Random.Range(0, 100) < currentBarrageChance)
            {
                barrageQueued = true;
                return;
            }

            currentBarrageChance = Mathf.Min(100, currentBarrageChance + Mathf.Max(1, barrageChanceIncrease));
        }
    }

    private void ChasePlayer()
    {
        agent.speed = Mathf.Max(0f, moveSpeed);
        agent.stoppingDistance = Mathf.Max(0f, meleeRange * 0.8f);
        agent.isStopped = false;

        pathTimer -= Time.deltaTime;

        if (pathTimer > 0f)
        {
            return;
        }

        pathTimer = Mathf.Max(0.05f, pathUpdateInterval);

        if (NavMesh.SamplePosition(player.position, out NavMeshHit hit, Mathf.Max(0.1f, navigationSearchRadius), GetNavigationFilter()))
        {
            agent.SetDestination(hit.position);
        }
        else
        {
            agent.ResetPath();
        }
    }

    private IEnumerator CloseMeleeAttack()
    {
        currentState = BossState.Melee;
        meleeComboFinished = false;

        StopMoving();

        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null || !animator.HasState(0, Animator.StringToHash(meleeFinisherAnimation)))
        {
            yield return AbortMeleeCombo();
            yield break;
        }

        int attackCount = Mathf.Max(3, meleeAttackCount);

        for (int i = 0; i < attackCount; i++)
        {
            if (!IsPlayerInMeleeRange())
            {
                ResumeChaseAfterMelee();
                yield break;
            }

            string meleeAnimation = i == attackCount - 1 ? meleeFinisherAnimation : GetRandomMeleeAnimation();

            if (string.IsNullOrEmpty(meleeAnimation))
            {
                Debug.LogWarning("Melee interrupted: no valid non-finisher animation is assigned.", this);

                yield return AbortMeleeCombo();
                yield break;
            }

            FacePlayer();

            yield return PlayMeleeAttack(meleeAnimation);

            if (!meleeAttackFinished)
            {
                yield return AbortMeleeCombo();
                yield break;
            }
        }

        meleeComboFinished = true;

        if (!IsPlayerInMeleeRange())
        {
            ResumeChaseAfterMelee();
            yield break;
        }

        yield return Recover(meleeRecoveryTime);
    }

    private bool IsPlayerInMeleeRange()
    {
        if (player == null || (playerHealth != null && playerHealth.IsDead))
        {
            return false;
        }

        float distance = Vector3.Distance(transform.position, player.position);

        return distance <= Mathf.Max(0f, meleeRange);
    }

    private void ResumeChaseAfterMelee()
    {
        meleeComboFinished = false;
        meleeAttackFinished = false;

        currentState = BossState.Chase;
        attackRoutine = null;
        pathTimer = 0f;

        PlayAnimation(chaseAnimation);

        if (player != null && (playerHealth == null || !playerHealth.IsDead) && agent.enabled && agent.isOnNavMesh)
        {
            ChasePlayer();
        }
        else
        {
            StopMoving();
        }
    }

    private IEnumerator AbortMeleeCombo()
    {
        meleeComboFinished = false;

        StopMoving();

        yield return new WaitForSeconds(Mathf.Max(0f, meleeRecoveryTime));

        currentState = BossState.Chase;
        attackRoutine = null;
        pathTimer = 0f;

        PlayAnimation(chaseAnimation);
    }

    private IEnumerator PlayMeleeAttack(string stateName)
    {
        meleeAttackFinished = false;

        bool damageChecked = false;
        int stateHash = Animator.StringToHash(stateName);

        animator.Play(stateHash, 0, 0f);
        animator.Update(0f);

        AnimatorStateInfo initialState = animator.GetCurrentAnimatorStateInfo(0);

        bool playbackStarted = initialState.fullPathHash == stateHash && initialState.normalizedTime < 1f;

        yield return null;

        float elapsedTime = 0f;
        float stalledTime = 0f;
        float previousProgress = -1f;

        while (stalledTime < Mathf.Max(1f, meleeAnimationTimeout))
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            {
                break;
            }

            AnimatorStateInfo animationState = animator.GetCurrentAnimatorStateInfo(0);

            if (!animator.IsInTransition(0) && animationState.fullPathHash == stateHash)
            {
                if (animationState.normalizedTime < 1f)
                {
                    playbackStarted = true;
                }

                if (playbackStarted && animationState.normalizedTime > previousProgress)
                {
                    stalledTime = 0f;
                    previousProgress = animationState.normalizedTime;
                }

                bool finished = playbackStarted && animationState.normalizedTime >= 1f;

                if (playbackStarted && !damageChecked && (elapsedTime >= Mathf.Max(0f, meleeWindupTime) || finished))
                {
                    DamagePlayerInMelee();
                    damageChecked = true;
                }

                if (finished)
                {
                    meleeAttackFinished = true;
                    yield break;
                }
            }

            elapsedTime += Time.deltaTime;
            stalledTime += Time.deltaTime;

            yield return null;
        }
    }

    private void DamagePlayerInMelee()
    {
        if (player == null || playerHealth == null || playerHealth.IsDead)
        {
            return;
        }

        float distance = Vector3.Distance(transform.position, player.position);

        if (distance <= Mathf.Max(0.1f, meleeRange) && CanHitPlayer())
        {
            playerHealth.TakeDamage(meleeDamage);
        }
    }

    private string GetRandomMeleeAnimation()
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null || meleeAnimations == null)
        {
            return null;
        }

        string selectedAnimation = null;
        int validAnimations = 0;

        foreach (string stateName in meleeAnimations)
        {
            if (stateName == meleeFinisherAnimation || stateName == "weaponSwing03")
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(stateName) || !animator.HasState(0, Animator.StringToHash(stateName)))
            {
                continue;
            }

            validAnimations++;

            if (Random.Range(0, validAnimations) == 0)
            {
                selectedAnimation = stateName;
            }
        }

        return selectedAnimation;
    }

    private IEnumerator ChargingAttack()
    {
        currentState = BossState.Charge;
        nextChargeTime = Time.time + Mathf.Max(0.1f, chargeInterval);

        StopMoving();

        if (!HasChargeAnimations())
        {
            yield return Recover(chargeRecoveryTime);
            yield break;
        }

        yield return PlayChargeAnimation(standingToCrouchedAnimation, true);

        if (!chargeAnimationReady)
        {
            yield return Recover(chargeRecoveryTime);
            yield break;
        }

        yield return PlayChargeAnimation(crouchingIdleAnimation, false);

        if (!chargeAnimationReady)
        {
            yield return Recover(chargeRecoveryTime);
            yield break;
        }

        float elapsedTime = 0f;

        while (elapsedTime < Mathf.Max(0f, crouchHoldTime))
        {
            FacePlayer();

            elapsedTime += Time.deltaTime;
            yield return null;
        }

        yield return PlayChargeAnimation(crouchedToSprintAnimation, true);

        if (!chargeAnimationReady || player == null || !agent.enabled || !agent.isOnNavMesh)
        {
            yield return Recover(chargeRecoveryTime);
            yield break;
        }

        Vector3 targetPosition = player.position;

        if (!NavMesh.SamplePosition(targetPosition, out NavMeshHit targetHit, Mathf.Max(0.1f, navigationSearchRadius), GetNavigationFilter()))
        {
            yield return Recover(chargeRecoveryTime);
            yield break;
        }

        targetPosition = targetHit.position;

        Vector3 chargeDirection = targetPosition - transform.position;
        chargeDirection.y = 0f;

        float startingDistance = chargeDirection.magnitude;
        float stoppingDistance = Mathf.Max(0f, chargeStoppingDistance);

        if (startingDistance <= stoppingDistance)
        {
            yield return Recover(chargeRecoveryTime);
            yield break;
        }

        transform.rotation = Quaternion.LookRotation(chargeDirection.normalized);

        PlayAnimation(sprintAnimation);

        float speed = Mathf.Max(0.1f, chargeSpeed);
        float safetyTimeout = startingDistance / speed + 2f;

        elapsedTime = 0f;

        bool hitPlayer = false;

        while (agent.enabled && agent.isOnNavMesh && elapsedTime < safetyTimeout)
        {
            Vector3 startPosition = agent.nextPosition;

            Vector3 remainingDirection = targetPosition - startPosition;
            remainingDirection.y = 0f;

            float remainingDistance = remainingDirection.magnitude;

            if (remainingDistance <= stoppingDistance + 0.01f)
            {
                break;
            }

            float moveDistance = Mathf.Min(speed * Time.deltaTime, remainingDistance - stoppingDistance);

            Vector3 endPosition = startPosition + remainingDirection.normalized * moveDistance;

            bool blocked = agent.Raycast(endPosition, out NavMeshHit obstacleHit);

            if (blocked)
            {
                endPosition = Vector3.MoveTowards(obstacleHit.position, startPosition, agent.radius);
            }

            agent.Move(endPosition - startPosition);

            if (!hitPlayer)
            {
                hitPlayer = DamagePlayerInCharge(startPosition, agent.nextPosition);
            }

            elapsedTime += Time.deltaTime;

            if (blocked)
            {
                break;
            }

            yield return null;
        }

        StopMoving();

        yield return Recover(chargeRecoveryTime);
    }

    private bool HasChargeAnimations()
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
        {
            return false;
        }

        string[] stateNames =
        {
            standingToCrouchedAnimation,
            crouchingIdleAnimation,
            crouchedToSprintAnimation,
            sprintAnimation
        };

        foreach (string stateName in stateNames)
        {
            if (string.IsNullOrWhiteSpace(stateName) || !animator.HasState(0, Animator.StringToHash(stateName)))
            {
                return false;
            }
        }

        return true;
    }

    private IEnumerator PlayChargeAnimation(string stateName, bool waitForCompletion)
    {
        chargeAnimationReady = false;

        int stateHash = Animator.StringToHash(stateName);

        PlayAnimation(stateName);

        yield return null;

        float elapsedTime = 0f;

        while (elapsedTime < Mathf.Max(1f, chargeAnimationTimeout))
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            {
                break;
            }

            FacePlayer();

            AnimatorStateInfo animationState = animator.GetCurrentAnimatorStateInfo(0);

            if (!animator.IsInTransition(0) && animationState.fullPathHash == stateHash)
            {
                if (!waitForCompletion || animationState.normalizedTime >= 1f)
                {
                    chargeAnimationReady = true;
                    yield break;
                }
            }

            elapsedTime += Time.deltaTime;

            yield return null;
        }
    }

    private IEnumerator FireballBarrage()
    {
        currentState = BossState.Jump;
        barrageInProgress = true;

        ResetBarrageChance();
        StopMoving();

        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null || !animator.HasState(0, Animator.StringToHash(barrageAnimation)))
        {
            yield return Recover(barrageRecoveryTime);
            yield break;
        }

        if (arenaCenter == null || !NavMesh.SamplePosition(arenaCenter.position, out NavMeshHit landingHit, Mathf.Max(0.1f, navigationSearchRadius), GetNavigationFilter()))
        {
            yield return Recover(barrageRecoveryTime);
            yield break;
        }

        jumpStartPosition = transform.position;

        jumping = true;
        agent.updatePosition = false;

        PlayAnimation(jumpAnimation);

        float elapsedTime = 0f;
        float duration = Mathf.Max(0.1f, jumpDuration);

        while (elapsedTime < duration)
        {
            elapsedTime = Mathf.Min(duration, elapsedTime + Time.deltaTime);

            float progress = elapsedTime / duration;

            Vector3 position = Vector3.Lerp(jumpStartPosition, landingHit.position, progress);
            position.y += 4f * Mathf.Max(0f, jumpHeight) * progress * (1f - progress);

            transform.position = position;

            yield return null;
        }

        bool landed = agent.enabled && agent.Warp(landingHit.position);

        if (!landed)
        {
            if (agent.enabled)
            {
                agent.Warp(jumpStartPosition);
            }

            transform.position = jumpStartPosition;
        }

        agent.updatePosition = originalUpdatePosition;
        jumping = false;

        if (!landed)
        {
            yield return Recover(barrageRecoveryTime);
            yield break;
        }

        currentState = BossState.Barrage;

        float startAngle = Random.Range(0f, 360f);

        for (int i = 0; i < Mathf.Max(0, barrageCount); i++)
        {
            if (player == null || (playerHealth != null && playerHealth.IsDead))
            {
                break;
            }

            FacePlayer();

            yield return CastFireballs(startAngle + i * barrageAngleStep);

            if (!barrageCastFinished)
            {
                break;
            }

            if (i + 1 < barrageCount)
            {
                yield return new WaitForSeconds(Mathf.Max(0f, timeBetweenBarrages));
            }
        }

        yield return Recover(barrageRecoveryTime);
    }

    private IEnumerator CastFireballs(float volleyAngle)
    {
        barrageCastFinished = false;

        bool fireballsReleased = false;
        int stateHash = Animator.StringToHash(barrageAnimation);

        animator.Play(stateHash, 0, 0f);

        yield return null;

        float elapsedTime = 0f;

        while (elapsedTime < Mathf.Max(1f, barrageAnimationTimeout))
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            {
                break;
            }

            FacePlayer();

            AnimatorStateInfo animationState = animator.GetCurrentAnimatorStateInfo(0);

            if (!animator.IsInTransition(0) && animationState.fullPathHash == stateHash)
            {
                if (!fireballsReleased && animationState.normalizedTime >= Mathf.Clamp01(fireballReleaseTime))
                {
                    SpawnFireballs(volleyAngle);
                    fireballsReleased = true;
                }

                if (animationState.normalizedTime >= 1f)
                {
                    barrageCastFinished = true;
                    yield break;
                }
            }

            elapsedTime += Time.deltaTime;

            yield return null;
        }
    }

    private void SpawnFireballs(float volleyAngle)
    {
        if (firePoint == null || fireballPrefab == null)
        {
            return;
        }

        int projectileCount = Mathf.Max(1, fireballCount);
        float angleSpacing = 360f / projectileCount;

        Vector3 spawnPosition = transform.position;
        spawnPosition.y = firePoint.position.y;

        for (int i = 0; i < projectileCount; i++)
        {
            float angle = volleyAngle + i * angleSpacing;

            Vector3 fireDirection = Quaternion.AngleAxis(angle, Vector3.up) * Vector3.forward;

            BossFireball fireball = Instantiate(fireballPrefab, spawnPosition, Quaternion.LookRotation(fireDirection));
            fireball.Initialize(transform, fireDirection, fireballDamage, fireballSpeed, fireballLifetime, hitLayers);
        }
    }

    private IEnumerator Recover(float duration)
    {
        if (currentState == BossState.Melee && !meleeComboFinished)
        { 
            yield return AbortMeleeCombo();
            yield break;
        }

        currentState = BossState.Recover;

        StopMoving();
        PlayAnimation(recoverAnimation);

        yield return new WaitForSeconds(Mathf.Max(0f, duration));

        currentState = BossState.Chase;
        attackRoutine = null;

        barrageInProgress = false;
        pathTimer = 0f;

        PlayAnimation(chaseAnimation);
    }

    private void FacePlayer()
    {
        if (player == null)
        {
            return;
        }

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
        {
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(direction);

        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, Mathf.Max(0f, turnSpeed) * Time.deltaTime);
    }

    private bool DamagePlayerInCharge(Vector3 startPosition, Vector3 endPosition)
    {
        Vector3 heightOffset = Vector3.up * Mathf.Max(0.1f, agent.height * 0.5f);

        Collider[] hits = Physics.OverlapCapsule(startPosition + heightOffset, endPosition + heightOffset, Mathf.Max(0.1f, chargeHitRadius), hitLayers, QueryTriggerInteraction.Ignore);

        foreach (Collider hit in hits)
        {
            PlayerHealth health = hit.GetComponentInParent<PlayerHealth>();

            if (health != null && health == playerHealth && !health.IsDead && CanHitPlayer())
            {
                health.TakeDamage(chargeDamage);
                return true;
            }
        }

        return false;
    }

    private bool CanHitPlayer()
    {
        Vector3 start = transform.position + Vector3.up * Mathf.Max(0.1f, agent.height * 0.5f);
        Vector3 direction = player.position + playerAimOffset - start;

        RaycastHit[] hits = Physics.RaycastAll(start, direction.normalized, direction.magnitude, hitLayers, QueryTriggerInteraction.Ignore);

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<PlayerHealth>() == playerHealth)
            {
                continue;
            }

            return false;
        }

        return true;
    }

    private void StopMoving()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
    }

    private NavMeshQueryFilter GetNavigationFilter()
    {
        return new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };
    }

    private void CachePlayer()
    {
        cachedPlayer = player;
        playerHealth = player != null ? player.GetComponentInParent<PlayerHealth>() : null;
    }

    private void PlayAnimation(string stateName)
    {
        if (animator == null || animator.runtimeAnimatorController == null || string.IsNullOrWhiteSpace(stateName))
        {
            return;
        }

        int stateHash = Animator.StringToHash(stateName);

        if (animator.HasState(0, stateHash))
        {
            animator.CrossFadeInFixedTime(stateHash, Mathf.Max(0f, animationBlendTime), 0, 0f);
        }
    }

    private void CancelAttack()
    {
        if (attackRoutine != null)
        {
            StopCoroutine(attackRoutine);
            attackRoutine = null;
        }

        if (jumping)
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(jumpStartPosition);
            }

            transform.position = jumpStartPosition;

            agent.updatePosition = originalUpdatePosition;
            jumping = false;
        }
        barrageInProgress = false;
        barrageQueued = false;
        meleeComboFinished = false;

        currentState = BossState.Chase;
    }

    private void OnDisable()
    {
        CancelAttack();
        StopMoving();

        agent.updateRotation = originalUpdateRotation;

        if (animator != null)
        {
            animator.applyRootMotion = originalRootMotion;
        }
    }

}