// Things you can do with the item in your hands (the local player's interact key).
public interface ICarriedUse
{
    bool CanUse { get; }
    string UseText { get; }
    void Use();
}

// A line shown at the bottom of the prompt while holding the item (e.g. "[LMB] SHOOT (3)").
public interface IHeldHint
{
    string Hint { get; }
}
