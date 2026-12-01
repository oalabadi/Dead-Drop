using UnityEngine;

// Exhaust smoke (more when revving) and dust kicked up behind the wheels when driving.
// Runs on every machine from the van's synced engine state and speed.
public class VanParticles : MonoBehaviour
{
    [SerializeField] private VanController van;
    [SerializeField] private ParticleSystem exhaust;
    [SerializeField] private ParticleSystem[] wheelDust;

    [Header("Exhaust (puffs per second)")]
    [SerializeField] private float idleSmoke = 5f;
    [SerializeField] private float revSmoke = 35f;

    [Header("Dust")]
    [Tooltip("No dust below this speed.")]
    [SerializeField] private float dustStartKmh = 8f;
    [SerializeField] private float dustPerKmh = 0.8f;
    [SerializeField] private float maxDust = 60f;

    private void LateUpdate()
    {
        if (van == null) return;

        if (exhaust != null)
        {
            var em = exhaust.emission;
            em.rateOverTime = van.EngineOn ? Mathf.Lerp(idleSmoke, revSmoke, van.Rpm01) : 0f;
        }

        float speed = van.SpeedKmh;
        float dust = speed > dustStartKmh ? Mathf.Min(maxDust, (speed - dustStartKmh) * dustPerKmh) : 0f;
        foreach (var ps in wheelDust)
        {
            if (ps == null) continue;
            var em = ps.emission;
            em.rateOverTime = dust;
        }
    }
}
