using TMPro;
using UnityEngine;

// The drop sign by a house's pad. While this house has the current delivery it shows how many of
// the ordered boxes are on the pad ("1/3"), and right-clicking it submits the delivery.
// Built by DeliveryHouse at runtime around the house's number plate on the sign.
public class DropSign : MonoBehaviour
{
    private DeliveryHouse house;
    private Interactable interactable;
    private TextMeshPro counter;

    public static DropSign Create(DeliveryHouse house, Transform plate)
    {
        var go = new GameObject("Drop Sign", typeof(BoxCollider));
        go.transform.SetParent(house.transform, true);
        go.transform.position = plate.position + Vector3.down * 0.25f;
        go.transform.rotation = plate.rotation;
        var box = go.GetComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(0.5f, 1.0f, 0.5f);

        var sign = go.AddComponent<DropSign>();
        sign.house = house;
        sign.interactable = go.AddComponent<Interactable>();
        sign.interactable.PromptText = "SUBMIT DELIVERY";
        sign.interactable.RightClick = true;
        sign.interactable.CanInteract = false;
        sign.interactable.OnInteract.AddListener(() => { if (MissionManager.Instance != null) MissionManager.Instance.Submit(); });

        var t = new GameObject("Counter");
        t.transform.SetParent(go.transform, false);
        t.transform.position = plate.position + Vector3.up * 0.45f;
        sign.counter = t.AddComponent<TextMeshPro>();
        sign.counter.fontSize = 2.2f;
        sign.counter.fontStyle = FontStyles.Bold;
        sign.counter.alignment = TextAlignmentOptions.Center;
        sign.counter.textWrappingMode = TextWrappingModes.NoWrap;
        sign.counter.rectTransform.sizeDelta = new Vector2(2f, 0.6f);
        sign.counter.outlineWidth = 0.2f;
        sign.counter.outlineColor = new Color32(0, 0, 0, 220);
        t.SetActive(false);
        return sign;
    }

    private void LateUpdate()
    {
        var missions = MissionManager.Instance;
        bool mine = missions != null && missions.IsSpawned && missions.HasActive
                    && missions.Active.Type == MissionType.Deliver && missions.Active.House == house.Number;
        interactable.CanInteract = mine;
        if (counter.gameObject.activeSelf != mine) counter.gameObject.SetActive(mine);
        if (!mine) return;

        int have = missions.DoneCount, need = missions.Active.PackageCount;
        string text = have + "/" + need;
        if (counter.text != text) counter.text = text;
        counter.color = have >= need ? new Color(0.45f, 1f, 0.45f) : Color.white;
        var cam = Camera.main;
        if (cam != null) counter.transform.rotation = Quaternion.LookRotation(counter.transform.position - cam.transform.position);
    }
}
