using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Nodes.Relics;

namespace FunnyFriends;

public struct NetActivateFriendRelic : INetAction
{
    private ModelId _relicId;
    private int _turn;
    private int _slot;

    public NetActivateFriendRelic(ModelId relicId, int turn, int slot)
    {
        _relicId = relicId;
        _turn = turn;
        _slot = slot;
    }

    public void Serialize(PacketWriter writer)
    {
        writer.WriteString(_relicId.Entry);
        writer.WriteInt(_turn);
        writer.WriteInt(_slot);
    }

    public void Deserialize(PacketReader reader)
    {
        _relicId = new ModelId("RELIC", reader.ReadString());
        _turn = reader.ReadInt();
        _slot = reader.ReadInt();
    }

    public GameAction ToGameAction(Player player) => new ActivateFriendRelicAction(player, _relicId, _turn, _slot);
}

internal sealed class ActivateFriendRelicAction(Player player, ModelId relicId, int turn, int slot) : GameAction
{
    public override ulong OwnerId => player.NetId;
    public override GameActionType ActionType => GameActionType.CombatPlayPhaseOnly;

    internal static bool CanActivate(Player player)
        => CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding
            && player.Creature is { IsAlive: true, CombatState.CurrentSide: CombatSide.Player }
            && player.PlayerCombatState?.Phase == PlayerTurnPhase.Play
            && !CombatManager.Instance.IsPlayerReadyToEndTurn(player);

    protected override async Task ExecuteAction()
    {
        // The click is only a request. Recheck on every peer at execution, including after
        // queued clicks that have already exhausted a use or raised petrification to 100.
        if (!CanActivate(player) || player.PlayerCombatState!.TurnNumber != turn) return;
        if (slot < 0 || slot >= player.Relics.Count) return;
        var displayed = player.Relics[slot];
        if (displayed.Id == relicId && GetActivation(displayed) is { IsReady: true } relic)
            await relic.Activate(new GameActionPlayerChoiceContext(this));
    }

    internal static IActivatableRelic? GetActivation(RelicModel relic)
    {
        if (relic.IsMelted || relic.HasBeenRemovedFromState) return null;
        return relic as IActivatableRelic;
    }

    public override INetAction ToNetAction() => new NetActivateFriendRelic(relicId, turn, slot);
}

[HarmonyPatch(typeof(NRelicInventoryHolder), nameof(NRelicInventoryHolder._Ready))]
internal static class ActiveRelicInputPatch
{
    private static void Postfix(NRelicInventoryHolder __instance)
    {
        __instance.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }
                || __instance.Relic?.Model is not { } relic
                || !LocalContext.IsMe(relic.Owner)
                || ActivateFriendRelicAction.GetActivation(relic) is not { } activation) return;

            __instance.AcceptEvent();
            int slot = relic.Owner.Relics.IndexOf(relic);
            if (slot >= 0 && ActivateFriendRelicAction.CanActivate(relic.Owner) && activation.IsReady)
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(
                    new ActivateFriendRelicAction(relic.Owner, relic.Id, relic.Owner.PlayerCombatState!.TurnNumber, slot));
        };
    }
}
