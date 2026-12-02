using UnityEngine;

// The MISSING poster in the van. It only shows up when someone has died, with the face of the
// last player who died (wearing their costume) in the photo square. Gone again once nobody's dead.
public class MissingPoster : MonoBehaviour
{
    [Tooltip("The poster (paper, frame, texts). Its renderers are shown/hidden.")]
    [SerializeField] private GameObject poster;
    [Tooltip("Quad over the black photo square.")]
    [SerializeField] private Renderer face;

    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private MaterialPropertyBlock block;

    private void Awake() => block = new MaterialPropertyBlock();

    private void OnEnable()
    {
        PlayerHealth.Died += OnDied;
        PlayerHealth.Revived += OnRevived;
        Refresh(null);
    }

    private void OnDisable()
    {
        PlayerHealth.Died -= OnDied;
        PlayerHealth.Revived -= OnRevived;
    }

    private void OnDied(PlayerHealth who, Texture photo) => Refresh(photo);
    private void OnRevived(PlayerHealth who) { Refresh(null); Invoke(nameof(RefreshLater), 0.5f); }
    private void RefreshLater() => Refresh(null);

    private void Refresh(Texture newest)
    {
        PlayerHealth lastDead = null;
        foreach (var p in PlayerHealth.All)
            if (p != null && p.IsSpawned && p.IsDead) lastDead = p;
        bool show = lastDead != null || newest != null;

        if (poster != null)
            foreach (var r in poster.GetComponentsInChildren<Renderer>(true)) r.enabled = show;

        var photo = newest != null ? newest : lastDead != null ? lastDead.Portrait : null;
        if (face != null)
        {
            face.enabled = show && photo != null;
            face.GetPropertyBlock(block);
            if (photo != null) block.SetTexture(BaseMap, photo);
            face.SetPropertyBlock(block);
        }
    }
}
