using UnityEngine;

// Placeholder explosion: a fireball that swells and fades, plus a light flash. Plays when enabled.
public class ExplosionFlash : MonoBehaviour
{
    [SerializeField] private Renderer ball;
    [SerializeField] private Light flash;
    [SerializeField] private float duration = 1.6f;
    [SerializeField] private float startSize = 0.5f;
    [SerializeField] private float endSize = 7f;
    [SerializeField] private Color color = new Color(1f, 0.55f, 0.15f, 1f);

    private float t;
    private float lightIntensity;
    private MaterialPropertyBlock block;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (flash != null) lightIntensity = flash.intensity;
    }

    private void OnEnable() => t = 0f;

    private void Update()
    {
        t += Time.deltaTime;
        float k = Mathf.Clamp01(t / duration);
        float grow = 1f - (1f - Mathf.Clamp01(t / (duration * 0.3f))) * (1f - Mathf.Clamp01(t / (duration * 0.3f)));

        if (ball != null)
        {
            ball.transform.localScale = Vector3.one * Mathf.Lerp(startSize, endSize, grow);
            var c = color;
            c.a = 1f - k;
            block.SetColor("_BaseColor", c);
            ball.SetPropertyBlock(block);
        }
        if (flash != null)
            flash.intensity = lightIntensity * (1f - k);

        if (t >= duration)
            gameObject.SetActive(false);
    }
}
