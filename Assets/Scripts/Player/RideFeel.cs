using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Local player only. Makes it feel like the van is moving when you're inside it:
// a little road shake, a slightly wider view at speed, and motion blur that only shows up fast.
public class RideFeel : MonoBehaviour
{
    [SerializeField] private Transform shakeTarget;   // the camera (not the camera root)

    [Header("At this speed the effects are full strength")]
    [SerializeField] private float fullSpeedKmh = 90f;

    [Header("Shake")]
    [SerializeField] private float shakeAmount = 0.006f;   // metres
    [SerializeField] private float shakeRoll = 0.35f;      // degrees
    [SerializeField] private float shakeFrequency = 9f;
    [Tooltip("Small shake even while idling with the engine on.")]
    [SerializeField] private float idleRumble = 0.12f;

    [Header("View")]
    [SerializeField] private float extraFov = 6f;
    [SerializeField] private float maxMotionBlur = 0.3f;

    private Vector3 restPos;
    private Quaternion restRot;
    private MotionBlur blur;
    private float amount;   // 0..1 smoothed

    private void Start()
    {
        if (shakeTarget != null)
        {
            restPos = shakeTarget.localPosition;
            restRot = shakeTarget.localRotation;
        }
        FindBlur();
    }

    // Each map has its own volume; look again after moving to another map.
    private Volume volume;
    private void FindBlur()
    {
        blur = null;
        // Use this camera's own copy of the scene's volume so the asset isn't changed.
        volume = FindFirstObjectByType<Volume>();
        if (volume != null && volume.isGlobal && volume.profile.TryGet(out blur))
            blur.active = true;
    }

    private void OnDisable()
    {
        PlayerLook.ExtraFov = 0f;
        if (shakeTarget != null) shakeTarget.SetLocalPositionAndRotation(restPos, restRot);
        if (blur != null) blur.intensity.Override(0f);
    }

    private void LateUpdate()
    {
        if (volume == null && Time.frameCount % 30 == 0)
            FindBlur();

        var van = VanRider.Local != null ? VanRider.Local.Van : null;
        float speed01 = van != null ? Mathf.Clamp01(van.SpeedKmh / fullSpeedKmh) : 0f;
        float rumble = van != null && van.EngineOn ? idleRumble : 0f;
        amount = Mathf.Lerp(amount, Mathf.Max(speed01, rumble), 1f - Mathf.Exp(-4f * Time.deltaTime));

        if (shakeTarget != null)
        {
            float t = Time.time * shakeFrequency;
            var offset = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * 2f * shakeAmount * amount;
            float roll = (Mathf.PerlinNoise(t * 0.6f, 5.1f) - 0.5f) * 2f * shakeRoll * amount;
            shakeTarget.SetLocalPositionAndRotation(restPos + offset + HeadBob.Offset, restRot * Quaternion.Euler(0f, 0f, roll + HeadBob.Roll));
        }

        PlayerLook.ExtraFov = extraFov * speed01;
        if (blur != null)
            blur.intensity.Override(maxMotionBlur * Mathf.Clamp01((speed01 - 0.25f) / 0.75f));
    }
}
