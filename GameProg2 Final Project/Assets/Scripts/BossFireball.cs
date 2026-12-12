using UnityEngine;


[RequireComponent(typeof(Rigidbody))]
public class BossFireball : MonoBehaviour
{
    [Header("Collision")]
    public float hitRadius = 0.15f;

    private Transform owner;
    private Rigidbody body;

    private Vector3 direction;
    private LayerMask hitLayers;

    private float damage;
    private float speed;
    private float remainingLifetime;

    private bool initialized;
    private bool spent;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();

        body.useGravity = false;
        body.isKinematic = true;

        Collider[] projectileColliders = GetComponentsInChildren<Collider>(true);

        foreach (Collider projectileCollider in projectileColliders)
        {
            projectileCollider.isTrigger = true;
        }
    }

    public void Initialize(Transform projectileOwner, Vector3 travelDirection, float attackDamage, float moveSpeed, float lifetime, LayerMask collisionLayers)
    {
        owner = projectileOwner;
        direction = travelDirection.normalized;

        damage = Mathf.Max(0f, attackDamage);
        speed = Mathf.Max(0f, moveSpeed);
        remainingLifetime = Mathf.Max(0f, lifetime);

        hitLayers = collisionLayers;

        initialized = true;
        spent = false;
    }

    private void Update()
    {
        if (!initialized || spent || Time.timeScale <= 0f)
        {
            return;
        }

        if (remainingLifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        MoveFireball();
    }

    private void MoveFireball()
    {
        float stepTime = Mathf.Min(Time.deltaTime, remainingLifetime);
        float radius = Mathf.Max(0.01f, hitRadius);

        Collider[] overlaps = Physics.OverlapSphere(transform.position, radius, hitLayers, QueryTriggerInteraction.Collide);

        foreach (Collider overlap in overlaps)
        {
            if (ShouldIgnore(overlap))
            {
                continue;
            }

            HitTarget(overlap);
            return;
        }

        float travelDistance = speed * stepTime;

        if (travelDistance > 0f)
        {
            RaycastHit[] hits = Physics.SphereCastAll(
                transform.position,
                radius,
                direction,
                travelDistance,
                hitLayers,
                QueryTriggerInteraction.Collide
            );

            Collider nearestCollider = null;
            float nearestDistance = float.PositiveInfinity;

            foreach (RaycastHit hit in hits)
            {
                if (ShouldIgnore(hit.collider))
                {
                    continue;
                }

                if (hit.distance < nearestDistance)
                {
                    nearestCollider = hit.collider;
                    nearestDistance = hit.distance;
                }
            }

            if (nearestCollider != null)
            {
                transform.position += direction * nearestDistance;

                HitTarget(nearestCollider);
                return;
            }

            transform.position += direction * travelDistance;
        }

        remainingLifetime -= stepTime;

        if (remainingLifetime <= 0f)
        {
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!initialized || spent || Time.timeScale <= 0f)
        {
            return;
        }

        if (ShouldIgnore(other))
        {
            return;
        }

        HitTarget(other);
    }

    private bool ShouldIgnore(Collider target)
    {
        if (target == null)
        {
            return true;
        }

        if ((hitLayers.value & (1 << target.gameObject.layer)) == 0)
        {
            return true;
        }

        if (target.transform.IsChildOf(transform))
        {
            return true;
        }

        if (owner != null && target.transform.IsChildOf(owner))
        {
            return true;
        }

        if (target.GetComponentInParent<BossFireball>() != null)
        {
            return true;
        }

        PlayerHealth playerHealth = target.GetComponentInParent<PlayerHealth>();


        if (target.isTrigger && playerHealth == null)
        {
            return true;
        }

        return false;
    }

    private void HitTarget(Collider target)
    {
        if (spent)
        {
            return;
        }

        spent = true;

        PlayerHealth playerHealth = target.GetComponentInParent<PlayerHealth>();

        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage);
        }

        Destroy(gameObject);
    }

}