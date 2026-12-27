namespace BachAta.Input
{
    /// <summary>
    /// While something over the game (the cheat menu) takes the fingers and keys, the ship lets go and the game's keys
    /// do nothing.
    /// </summary>
    internal static class InputHold
    {
        internal static bool Active { get; set; }
    }
}
