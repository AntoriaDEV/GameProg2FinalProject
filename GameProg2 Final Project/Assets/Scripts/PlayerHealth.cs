using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;


[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour
{
    [Header("References")]
    public Slider healthSlider;

    [Header("Health")]
    public float maxHealth = 100f;

    [Header("Events")]
    public UnityEvent onDamaged = new UnityEvent();
    public UnityEvent onDeath = new UnityEvent();

    private PlayerHandler playerHandler;

    private float currentHealth;
    private bool disabledPlayer;

    public float CurrentHealth => currentHealth;
    public bool IsDead => currentHealth <= 0f;

    private void Awake()
    {
        playerHandler = GetComponent<PlayerHandler>();
        currentHealth = Mathf.Max(1f, maxHealth);

        UpdateHealthBar();
    }

    private void OnEnable()
    {
        UpdateHealthBar();
    }

    public void TakeDamage(float damage)
    {
        if (IsDead || damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage))
        {
            return;
        }

        currentHealth = Mathf.Max(0f, currentHealth - damage);

        UpdateHealthBar();
        onDamaged.Invoke();

        if (IsDead)
        {
            if (playerHandler != null && playerHandler.enabled)
            {
                disabledPlayer = true;
                playerHandler.enabled = false;
            }

            onDeath.Invoke();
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

    public void ResetHealth()
    {
        currentHealth = Mathf.Max(1f, maxHealth);

        UpdateHealthBar();

        if (disabledPlayer && playerHandler != null)
        {
            playerHandler.enabled = true;
        }

        disabledPlayer = false;
    }

}