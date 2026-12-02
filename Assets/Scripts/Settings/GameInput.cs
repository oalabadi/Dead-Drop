using UnityEngine.InputSystem;

// The game's input actions (the project-wide InputSystem_Actions asset), for scripts that
// don't have the asset assigned. Using these instead of making their own actions means the
// keys follow what the player set in Settings > Keybinds.
public static class GameInput
{
    public static InputAction Find(string path) => InputSystem.actions != null ? InputSystem.actions.FindAction(path, true) : null;

    // The key bound to an action as shown in hints, e.g. "R" or "LMB".
    public static string Key(string path)
    {
        var a = InputSystem.actions != null ? InputSystem.actions.FindAction(path) : null;
        if (a == null) return "?";
        var s = a.GetBindingDisplayString(InputBinding.MaskByGroup("Keyboard&Mouse"), InputBinding.DisplayStringOptions.DontIncludeInteractions);
        return string.IsNullOrEmpty(s) ? "?" : s.ToUpperInvariant();
    }
}
