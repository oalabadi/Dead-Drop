using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Local player's HUD: health (red arc, + icon) and stamina (blue arc, lightning icon) at the
// bottom left, drawn like the van's engine gauge; bullets left in the gun at the bottom right
// while you hold it.
public class PlayerVitalsUI : MonoBehaviour
{
    [SerializeField] private PlayerHealth health;
    [SerializeField] private PlayerStamina stamina;
    [SerializeField] private Image healthArc;
    [SerializeField] private Image staminaArc;
    [SerializeField] private GameObject ammoGroup;
    [SerializeField] private TMP_Text ammoText;
    [Tooltip("How much of a full circle the arc covers when full.")]
    [SerializeField, Range(0.1f, 1f)] private float arcLength = 0.75f;
    [SerializeField] private float smoothing = 12f;

    private float shownHealth = 1f, shownStamina = 1f;

    private void LateUpdate()
    {
        float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        if (health != null) shownHealth = Mathf.Lerp(shownHealth, health.Health01, k);
        if (stamina != null) shownStamina = Mathf.Lerp(shownStamina, stamina.Value01, k);
        if (healthArc != null) healthArc.fillAmount = arcLength * Mathf.Clamp01(shownHealth);
        if (staminaArc != null) staminaArc.fillAmount = arcLength * Mathf.Clamp01(shownStamina);

        // Ammo: only while the gun is in your hands.
        var carried = ItemCarrier.Local != null ? ItemCarrier.Local.Carried : null;
        var gun = carried != null ? carried.GetComponent<Pistol>() : null;
        if (ammoGroup != null && ammoGroup.activeSelf != (gun != null)) ammoGroup.SetActive(gun != null);
        if (gun != null && ammoText != null)
        {
            ammoText.text = gun.Ammo.ToString();
            ammoText.color = gun.Ammo > 0 ? Color.white : new Color(1f, 0.35f, 0.3f);
        }
    }
}
