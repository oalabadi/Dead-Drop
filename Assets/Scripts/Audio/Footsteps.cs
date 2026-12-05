using UnityEngine;

// Steps for every player (worked out on each machine from how the body moves, so nothing extra
// goes over the network). Walk/run clips: Assets/Sounds/Footstep_Walk_XX, Footstep_Run_XX.
public class Footsteps : MonoBehaviour
{
    [SerializeField] private float walkStride = 1.25f;
    [SerializeField] private float runStride = 1.75f;
    [Tooltip("Faster than this (m/s) counts as running.")]
    [SerializeField] private float runSpeed = 4.3f;
    [SerializeField] private float walkVolume = 0.45f;
    [SerializeField] private float runVolume = 0.7f;

    private PlayerAnimator anim;
    private PlayerMovement movement;
    private PlayerHealth health;
    private Unity.Netcode.NetworkObject net;
    private float dist;
    private readonly RaycastHit[] hits = new RaycastHit[8];

    private void Awake()
    {
        anim = GetComponent<PlayerAnimator>();
        movement = GetComponent<PlayerMovement>();
        health = GetComponent<PlayerHealth>();
        net = GetComponent<Unity.Netcode.NetworkObject>();
    }

    private void Update()
    {
        if (anim == null || net == null || !net.IsSpawned) return;
        float v = anim.Speed;
        bool run = v > runSpeed && !anim.Crouching;
        float stride = run ? runStride : walkStride;
        if (v < 0.6f || anim.Seat != null || (health != null && health.IsDead) || !Grounded())
        {
            dist = stride * 0.6f;   // the first step comes quickly once moving again
            return;
        }
        dist += v * Time.deltaTime;
        if (dist < stride) return;
        dist -= stride;
        float vol = run ? runVolume : walkVolume;
        if (anim.Crouching) vol *= 0.35f;
        Sfx.PlayAt(run ? "Footstep_Run" : "Footstep_Walk", transform.position + Vector3.up * 0.05f, vol, 1.5f, run ? 22f : 16f, 0.07f);
    }

    private bool Grounded()
    {
        if (net.IsOwner && movement != null) return movement.IsGrounded;
        int n = Physics.RaycastNonAlloc(transform.position + Vector3.up * 0.3f, Vector3.down, hits, 0.55f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (!hits[i].transform.IsChildOf(transform)) return true;
        return false;
    }
}
