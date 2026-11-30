using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Plain text button for the main menu: brightens and nudges right when hovered.
[RequireComponent(typeof(Button))]
public class MenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private TMP_Text label;
    [SerializeField] private Graphic icon;
    [SerializeField] private Color normal = new Color(0.86f, 0.86f, 0.82f);
    [SerializeField] private Color hover = Color.white;
    [SerializeField] private float hoverNudge = 14f;
    [SerializeField] private float speed = 14f;

    private RectTransform content;
    private Vector2 home;
    private bool over;

    private void Awake()
    {
        content = label != null ? label.rectTransform : (icon != null ? icon.rectTransform : null);
        if (content != null) home = content.anchoredPosition;
    }

    private void OnDisable()
    {
        over = false;
        if (content != null) content.anchoredPosition = home;
        SetColor(normal);
    }

    public void OnPointerEnter(PointerEventData e) => over = true;
    public void OnPointerExit(PointerEventData e) => over = false;

    private void Update()
    {
        if (content == null) return;
        float k = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
        var target = home + Vector2.right * (over ? hoverNudge : 0f);
        content.anchoredPosition = Vector2.Lerp(content.anchoredPosition, target, k);
        SetColor(Color.Lerp(CurrentColor(), over ? hover : normal, k));
    }

    private Color CurrentColor() => label != null ? label.color : icon != null ? icon.color : normal;

    private void SetColor(Color c)
    {
        if (label != null) label.color = c;
        if (icon != null) icon.color = c;
    }
}
