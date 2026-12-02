using UnityEngine;

// A capsule on its own layer that weapons (axe, shovel, gun) and the van can hit. It doesn't
// collide with anything (players walk with their CharacterController as before), it's only there
// to be found by the host's hit checks.
public class PlayerHitbox : MonoBehaviour
{
    public const string LayerName = "PlayerHitbox";
    public static int Layer => LayerMask.NameToLayer(LayerName);
    public static int Mask => Layer >= 0 ? 1 << Layer : 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void IgnoreAllCollisions()
    {
        int l = Layer;
        if (l < 0) return;
        for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(l, i, true);
    }
}
