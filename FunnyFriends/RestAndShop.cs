using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

internal static class ShopDebt
{
    private sealed class PurchasePlan
    {
        public readonly List<(MerchantRelicEntry Entry, RelicModel Model, int Cost)> Purchases = [];
        public readonly AsyncSettlement Settlement = new();
    }
    private static readonly ConditionalWeakTable<MerchantInventory, PurchasePlan> Plans = new();
    private static readonly ConditionalWeakTable<MerchantRoom, AsyncSettlement> RoomSettlements = new();
    private static readonly System.Reflection.MethodInfo Clear = AccessTools.Method(typeof(MerchantRelicEntry), "ClearAfterPurchase");

    public static void StartRoom(MerchantRoom room, IReadOnlyList<MerchantInventory> inventories)
    {
        var settlement = RoomSettlements.GetValue(room, _ => new AsyncSettlement());
        TaskHelper.RunSafely(settlement.Run(() => SettleRoom(inventories)));
    }

    private static async Task SettleRoom(IReadOnlyList<MerchantInventory> inventories)
    {
        bool uiBlocked = false;
        try
        {
            if (TestMode.IsOff)
            {
                // LordsParasol's lifecycle: detach from AfterRoomEntered, yield a frame and let
                // room entry continue. A pickup such as Orrery must not await selection behind
                // a fade that is itself waiting for AfterRoomEntered to finish.
                if (NRun.Instance != null) await NRun.Instance.AwaitProcessFrame();
                uiBlocked = true;
                NRun.Instance?.GlobalUi.TopBar.Map.Disable();
                NRun.Instance?.GlobalUi.TopBar.Deck.Disable();
                NMapScreen.Instance?.SetTravelEnabled(enabled: false);
                NMerchantRoom.Instance?.Inventory.BlockInput();
                await Cmd.Wait(0.75f);
                NMerchantRoom.Instance?.Inventory.Open();
                await Cmd.Wait(1f);
            }
            // One task per room, in slot order on every peer. Do not launch separate players'
            // purchases concurrently, and do not restrict gameplay mutations to the local player.
            foreach (var inventory in inventories)
            {
                if (inventory.Player.GetRelic<PondFish>() is { } relic) await AutoBuy(relic, inventory);
            }
        }
        finally
        {
            if (uiBlocked)
            {
                NMerchantRoom.Instance?.Inventory.UnblockInput();
                NRun.Instance?.GlobalUi.TopBar.Map.Enable();
                NRun.Instance?.GlobalUi.TopBar.Deck.Enable();
                NMapScreen.Instance?.SetTravelEnabled(enabled: true);
            }
        }
    }
    public static void Prepare(PondFish relic, MerchantInventory inventory)
    {
        if (Plans.TryGetValue(inventory, out _)) return;
        var plan = new PurchasePlan();
        Plans.Add(inventory, plan);
        var rng = relic.ShopRng();
        foreach (var entry in inventory.RelicEntries.ToArray())
        {
            if (!entry.IsStocked || rng.NextInt(4) == 0) continue;
            plan.Purchases.Add((entry, entry.Model!, (int)Math.Ceiling(entry.Cost * 1.5m)));
        }
        // Reserve every selected slot synchronously, before the shop becomes interactive or any pickup
        // effect opens a reward screen. Otherwise a local click can clear a slot that is still stocked remotely.
        foreach (var purchase in plan.Purchases) Clear.Invoke(purchase.Entry, null);
    }
    public static bool IsPending(Player player)
    {
        return player.RunState.CurrentRoom is MerchantRoom room
            && RoomSettlements.TryGetValue(room, out var settlement) && !settlement.IsCompleted;
    }
    public static Task AutoBuy(PondFish relic, MerchantInventory inventory)
    {
        var player = relic.Owner;
        Prepare(relic, inventory);
        var plan = Plans.GetValue(inventory, _ => throw new InvalidOperationException("Missing shop plan"));
        return plan.Settlement.Run(() => AutoBuyCore(player, inventory, plan));
    }

    private static async Task AutoBuyCore(Player player, MerchantInventory inventory, PurchasePlan plan)
    {
        // Snapshot slots: a Courier restock is not another automatic purchase opportunity.
        foreach (var (entry, model, cost) in plan.Purchases)
        {
            Main.Log.Info($"PondFish auto-buy: player={player.NetId}, relic={model.Id}, cost={cost}, goldBefore={player.Gold}");
            // This room hook runs for every player's inventory on every peer. Do not invoke the
            // local-only purchase wrapper: it broadcasts reward messages and would double-obtain remotely.
            int balance = checked(player.Gold - cost);
            int debtBeforeObtain = balance;
            await DebtGoldLoss.Apply(cost, player, GoldLossType.Spent);
            player.RunState.CurrentMapPointHistoryEntry?.GetEntry(player.NetId).BoughtRelics.Add(model.Id);
            // Parasol enables deck/map inspection while an acquired relic presents its choices;
            // travel and merchant inputs remain blocked until the complete room task finishes.
            bool localUi = TestMode.IsOff && LocalContext.IsMe(player);
            if (localUi)
            {
                NRun.Instance?.GlobalUi.TopBar.Map.Enable();
                NRun.Instance?.GlobalUi.TopBar.Deck.Enable();
            }
            try
            {
                await RelicCmd.Obtain(model, player);
            }
            finally
            {
                if (localUi)
                {
                    NRun.Instance?.GlobalUi.TopBar.Map.Disable();
                    NRun.Instance?.GlobalUi.TopBar.Deck.Disable();
                }
            }
            if (debtBeforeObtain < 0) await CardPileCmd.AddCurseToDeck<Debt>(player);
            await Hook.AfterItemPurchased(player.RunState, player, entry, cost);
            // Reserved entries were empty when the shop UI was constructed. Its native success
            // callback therefore caches a null relic; invoking it here can throw in animation patches
            // (including RitsuLib) and abort room entry. Obtain already animates the actual relic.
            // Refresh the inventory directly, matching MerchantInventory.UpdateEntries instead.
            foreach (var item in inventory.AllEntries) item.OnMerchantInventoryUpdated();
        }
    }
}

[HarmonyPatch(typeof(MerchantInventory), nameof(MerchantInventory.CreateForNormalMerchant))]
internal static class ReserveAutomaticPurchasesPatch
{
    private static void Postfix(MerchantInventory __result, Player player)
    {
        if (player.GetRelic<PondFish>() is { } relic) ShopDebt.Prepare(relic, __result);
    }
}

[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.PurchaseLocalEntry))]
internal static class WaitForAutomaticPurchasesPatch
{
    private static bool Prefix(MerchantEntry entry, ref Task<bool> __result)
    {
        if (!ShopDebt.IsPending(entry.Player)) return true;
        __result = Task.FromResult(false);
        return false;
    }
}

// Once in debt, ordinary gold-loss messages must not erase the debt on a remote peer.
[HarmonyPatch(typeof(PlayerCmd), nameof(PlayerCmd.LoseGold))]
internal static class PreserveNegativeGoldPatch
{
    private static bool Prefix(ref decimal amount, Player player, GoldLossType goldLossType, ref Task __result)
    {
        // Vanilla callers may pass Min(cost, Gold), or Gold itself for "lose all".
        // Those expressions become negative in debt. A non-positive loss cannot forgive debt
        // or create a negative loss-history entry; zero losses must also preserve a negative balance.
        amount = Math.Max(0m, amount);
        if (player.Gold >= 0) return true;
        __result = DebtGoldLoss.Apply(amount, player, goldLossType);
        return false;
    }
}

internal static class DebtGoldLoss
{
    public static Task Apply(decimal amount, Player player, GoldLossType goldLossType)
    {
        amount = Math.Max(0m, amount);
        int loss = (int)amount;
        int balance = checked(player.Gold - loss);
        // Mirror the native loss bookkeeping, omitting only its zero clamp. A postfix correction
        // would publish a transient zero via GoldChanged before restoring the negative balance.
        SfxCmd.Play("event:/sfx/ui/gold/gold_1");
        var history = player.RunState.CurrentMapPointHistoryEntry?.GetEntry(player.NetId);
        if (history != null)
        {
            switch (goldLossType)
            {
                case GoldLossType.Spent: history.GoldSpent += loss; break;
                case GoldLossType.Lost: history.GoldLost += loss; break;
                case GoldLossType.Stolen:
                    history.GoldStolen += loss;
                    history.MarkLootStolen(loss);
                    break;
            }
        }
        player.Gold = balance;
        return Task.CompletedTask;
    }
}

[HarmonyPatch(typeof(Debt), "OnTurnEndInHand")]
internal static class DebtNegativeBalancePatch
{
    private static bool Prefix(Debt __instance, ref Task __result)
    {
        if (__instance.Owner.Gold >= 0) return true;
        // Debt's vanilla Min(10, Gold) assumes Gold >= 0. Use its actual dynamic amount
        // when already indebted, so this curse charges 10 instead of forgiving the balance.
        __result = PlayerCmd.LoseGold(__instance.DynamicVars.Gold.IntValue, __instance.Owner);
        return false;
    }
}
