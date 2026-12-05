using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// In game: each player wears what they picked in the locker. The owner sends it once; everyone dresses
// that player's body. (Ragdolls and portraits copy the dressed body, so they match.)
public class PlayerOutfit : NetworkBehaviour
{
    [Tooltip("The player's visual model (the object with the rig and the Cloth_* parts).")]
    [SerializeField] private Transform body;

    private readonly NetworkVariable<FixedString128Bytes> outfit = new NetworkVariable<FixedString128Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private OutfitApplier applier;

    public override void OnNetworkSpawn()
    {
        if (body == null) body = transform.Find("Player");
        if (body == null) return;
        applier = body.GetComponent<OutfitApplier>();
        if (applier == null) applier = body.gameObject.AddComponent<OutfitApplier>();
        if (IsOwner) outfit.Value = new FixedString128Bytes(SaveSystem.LoadCostumes().outfit ?? "");
        outfit.OnValueChanged += (_, now) => applier.Apply(now.ToString());
        applier.Apply(outfit.Value.ToString());
    }
}
