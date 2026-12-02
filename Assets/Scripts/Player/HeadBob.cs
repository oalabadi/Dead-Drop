using UnityEngine;

// Local player: the view bobs gently while walking (more when sprinting). The camera shake in
// RideFeel adds this in; whatever you hold follows the camera, so it bobs along with it.
public class HeadBob : MonoBehaviour
{
    public static Vector3 Offset { get; private set; }
    public static float Roll { get; private set; }

    [SerializeField] private float walkAmount = 0.035f;
    [SerializeField] private float sprintAmount = 0.06f;
    [Tooltip("Steps per metre walked.")]
    [SerializeField] private float stepsPerMetre = 0.85f;
    [SerializeField] private float rollDegrees = 0.6f;

    private PlayerMovement movement;
    private float phase;
    private float strength;

    private void Awake() => movement = GetComponent<PlayerMovement>();

    private void OnDisable()
    {
        Offset = Vector3.zero;
        Roll = 0f;
    }

    private void Update()
    {
        float speed = 0f;
        bool walking = movement != null && movement.enabled && movement.IsGrounded && !PauseMenu.Blocked;
        if (walking)
        {
            var v = movement.Velocity; v.y = 0f;
            speed = v.magnitude;
        }
        float target = speed > 0.5f ? (movement.IsSprinting ? sprintAmount : walkAmount) * Mathf.Clamp01(speed / 3f) : 0f;
        strength = Mathf.Lerp(strength, target, 1f - Mathf.Exp(-8f * Time.deltaTime));
        phase += speed * stepsPerMetre * Mathf.PI * Time.deltaTime;
        if (strength < 0.0005f && speed < 0.5f) phase = 0f;

        // Up/down twice per stride, side to side once.
        Offset = new Vector3(Mathf.Cos(phase) * strength * 0.5f, Mathf.Abs(Mathf.Sin(phase)) * strength - strength * 0.5f, 0f);
        Roll = Mathf.Cos(phase) * rollDegrees * (strength / Mathf.Max(0.001f, sprintAmount));
    }
}
