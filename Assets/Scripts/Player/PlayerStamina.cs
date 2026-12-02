using UnityEngine;

// Local player's stamina. Sprinting drains it; it refills a moment after you stop.
// Run it dry and you can't sprint again until it has come back up a bit.
public class PlayerStamina : MonoBehaviour
{
    [SerializeField] private float max = 100f;
    [SerializeField] private float drainPerSecond = 18f;
    [SerializeField] private float regenPerSecond = 14f;
    [Tooltip("Seconds after sprinting before it starts refilling.")]
    [SerializeField] private float regenDelay = 1f;
    [Tooltip("After running dry, sprinting is allowed again from this much.")]
    [SerializeField] private float recoverAt = 25f;

    private PlayerMovement movement;
    private float value;
    private float lastUse;
    private bool exhausted;

    // Base stamina times the team's Stamina upgrade.
    public float Max => max * UpgradeManager.StaminaMultiplier;
    public float Value01 => Max > 0f ? value / Max : 0f;
    public bool CanSprint => !exhausted && value > 0f;

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        value = max;
    }

    private void Update()
    {
        bool sprinting = movement != null && movement.enabled && movement.IsSprinting && movement.IsGrounded &&
                         new Vector2(movement.Velocity.x, movement.Velocity.z).sqrMagnitude > 1f;
        if (sprinting)
        {
            value = Mathf.Max(0f, value - drainPerSecond * Time.deltaTime);
            lastUse = Time.time;
            if (value <= 0f) exhausted = true;
        }
        else if (Time.time - lastUse > regenDelay)
        {
            value = Mathf.Min(Max, value + regenPerSecond * UpgradeManager.StaminaMultiplier * Time.deltaTime);   // a bigger tank refills just as fast
        }
        if (exhausted && value >= recoverAt) exhausted = false;
    }
}
