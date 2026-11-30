using System;
using UnityEngine;
using UnityEngine.InputSystem;

// On-screen cursor for the controller's computer (placeholder image for now).
// The real mouse stays locked; moving the mouse moves this cursor around the screen
// instead of turning your head. Left click fires Clicked with the cursor's screen position.
public class ScreenCursor : MonoBehaviour
{
    public static bool IsActive { get; private set; }
    public static ScreenCursor Current { get; private set; }

    [SerializeField] private InputActionAsset inputActions;
    [Tooltip("The cursor image. Its pivot is the tip (top-left for an arrow).")]
    [SerializeField] private RectTransform cursor;
    [SerializeField] private float mouseSpeed = 1f;
    [Tooltip("Pixels per second with a full stick.")]
    [SerializeField] private float gamepadSpeed = 900f;
    [Tooltip("Hidden while the cursor is in use (the crosshair).")]
    [SerializeField] private GameObject[] hideWhileActive;

    private InputAction look, click;
    private Canvas canvas;

    // Pixels, (0,0) = bottom-left of the screen.
    public Vector2 ScreenPosition { get; private set; }
    public event Action<Vector2> Clicked;
    // True on the frame the player clicks while using the cursor.
    public bool ClickedThisFrame => Current == this && !PauseMenu.IsOpen && click != null && click.WasPressedThisFrame();

    private void Awake()
    {
        look = inputActions.FindAction("Player/Look", true);
        click = inputActions.FindAction("Player/Attack", true);
        canvas = GetComponentInParent<Canvas>();
        if (cursor != null)
            cursor.gameObject.SetActive(false);
    }

    public void Show()
    {
        IsActive = true;
        Current = this;
        ScreenPosition = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Place();
        SetOthers(false);
    }

    private void SetOthers(bool on)
    {
        if (hideWhileActive == null)
            return;
        foreach (var go in hideWhileActive)
        {
            if (go != null)
                go.SetActive(on);
        }
    }

    public void Hide()
    {
        if (Current == this)
        {
            IsActive = false;
            Current = null;
            SetOthers(true);
        }
        if (cursor != null)
            cursor.gameObject.SetActive(false);
    }

    private void OnDisable() => Hide();

    private void Update()
    {
        if (Current != this)
            return;

        // Hidden while the pause menu is up (it uses the real mouse).
        bool visible = !PauseMenu.IsOpen;
        if (cursor != null && cursor.gameObject.activeSelf != visible)
            cursor.gameObject.SetActive(visible);
        if (!visible)
            return;

        Vector2 delta = look.ReadValue<Vector2>();
        bool fromMouse = look.activeControl != null && look.activeControl.device is Mouse;
        delta *= fromMouse ? mouseSpeed * GameSettings.Sensitivity : gamepadSpeed * Time.unscaledDeltaTime;

        var p = ScreenPosition + delta;
        p.x = Mathf.Clamp(p.x, 0f, Screen.width);
        p.y = Mathf.Clamp(p.y, 0f, Screen.height);
        ScreenPosition = p;
        Place();

        if (click.WasPressedThisFrame())
            Clicked?.Invoke(ScreenPosition);
    }

    private void Place()
    {
        if (cursor == null)
            return;
        var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle((RectTransform)cursor.parent, ScreenPosition, cam, out var world))
            cursor.position = world;
        cursor.SetAsLastSibling();
    }
}
