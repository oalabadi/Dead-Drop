using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// One keybind row. Click it, press a key, done. Esc cancels.
[RequireComponent(typeof(Button))]
public class RebindButton : MonoBehaviour
{
    public static bool IsRebinding { get; private set; }
    public static int LastRebindFrame { get; private set; } = -1;

    [SerializeField] private InputActionAsset inputActions;
    [Tooltip("Map/Action, e.g. Player/Jump")]
    [SerializeField] private string actionPath = "Player/Jump";
    [Tooltip("For composites like Move: up, down, left or right. Leave empty otherwise.")]
    [SerializeField] private string compositePart = "";
    [SerializeField] private TMP_Text keyText;

    private const string Group = "Keyboard&Mouse";

    private InputAction action;
    private int bindingIndex = -1;
    private InputActionRebindingExtensions.RebindingOperation operation;

    private void Awake()
    {
        action = inputActions.FindAction(actionPath, true);
        bindingIndex = FindBindingIndex();
        GetComponent<Button>().onClick.AddListener(StartRebind);
    }

    private void OnEnable() => Refresh();

    private void OnDisable()
    {
        if (operation != null)
            operation.Cancel();
    }

    public void Refresh()
    {
        if (keyText == null || action == null || bindingIndex < 0)
            return;
        keyText.text = action.GetBindingDisplayString(bindingIndex, InputBinding.DisplayStringOptions.DontIncludeInteractions).ToUpperInvariant();
    }

    private int FindBindingIndex()
    {
        for (int i = 0; i < action.bindings.Count; i++)
        {
            var b = action.bindings[i];
            if (b.groups == null || !b.groups.Contains(Group))
                continue;

            if (string.IsNullOrEmpty(compositePart) && !b.isPartOfComposite)
                return i;
            if (!string.IsNullOrEmpty(compositePart) && b.isPartOfComposite && b.name == compositePart)
                return i;
        }
        return -1;
    }

    private void StartRebind()
    {
        if (IsRebinding || bindingIndex < 0)
            return;

        IsRebinding = true;
        keyText.text = "...";

        bool wasEnabled = action.enabled;
        action.Disable();

        operation = action.PerformInteractiveRebinding(bindingIndex)
            .WithControlsExcluding("<Mouse>/position")
            .WithControlsExcluding("<Mouse>/delta")
            .WithControlsExcluding("<Gamepad>")
            .WithCancelingThrough("<Keyboard>/escape")
            .OnMatchWaitForAnother(0.1f)
            .OnComplete(_ => Finish(wasEnabled, true))
            .OnCancel(_ => Finish(wasEnabled, false))
            .Start();
    }

    private void Finish(bool reEnable, bool saved)
    {
        operation.Dispose();
        operation = null;

        if (reEnable)
            action.Enable();
        if (saved)
            GameSettings.SaveBindings(inputActions);

        IsRebinding = false;
        LastRebindFrame = Time.frameCount;
        Refresh();
    }
}
