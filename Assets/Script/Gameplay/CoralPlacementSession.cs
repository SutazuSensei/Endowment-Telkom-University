/// <summary>
/// Holds transient cross-scene state when a player buys a coral in Store
/// and transitions to Aquarium to place it on CoralRocks.
/// </summary>
public static class CoralPlacementSession
{
    public static bool HasPendingPurchase { get; private set; }
    public static string PendingCoralId { get; private set; }
    public static int PendingPurchasePrice { get; private set; }

    public static void SetPendingPurchase(string coralId, int purchasePrice)
    {
        HasPendingPurchase = !string.IsNullOrEmpty(coralId);
        PendingCoralId = coralId;
        PendingPurchasePrice = purchasePrice;
    }

    public static void ClearPendingPurchase()
    {
        HasPendingPurchase = false;
        PendingCoralId = null;
        PendingPurchasePrice = 0;
    }
}
