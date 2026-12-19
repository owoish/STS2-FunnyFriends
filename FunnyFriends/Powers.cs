using MegaCrit.Sts2.Core.Models.Relics;

namespace FunnyFriends;

public sealed class CutenessPower : FriendPower
{
    public override PowerType Type => PowerType.Debuff;
    public override List<(string, string)> Localization => new PowerLoc("萌化", "在具有攻击意图的回合，[gold]力量[/gold]视为减少[blue]999[/blue]。", "[blue]{Amount}[/blue]回合内，在具有攻击意图的回合，[gold]力量[/gold]视为减少[blue]999[/blue]。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<StrengthPower>()];
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? source, CardPlay? play)
        => dealer == Owner && Owner.Monster?.IntendsToAttack == true && props.IsPoweredAttack() ? -999 : 0;
    public override async Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner)) await PowerCmd.Decrement(this);
    }
}

public sealed class FxNoBlockPower : FriendPower
{
    public override PowerType Type => PowerType.Debuff;
    public override List<(string, string)> Localization => new PowerLoc("无法获得格挡", "你无法从任何来源获得[gold]格挡[/gold]。", "[blue]{Amount}[/blue]回合内，你无法从任何来源获得[gold]格挡[/gold]。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];
    public override decimal ModifyBlockMultiplicative(Creature target, decimal amount, ValueProp props, CardModel? source, CardPlay? play) => target == Owner ? 0 : 1;
    public override async Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner)) await PowerCmd.Decrement(this);
    }
}

public sealed class BlasphemerPower : FriendPower
{
    public override PowerType Type => PowerType.Buff;
    [SavedProperty] public int AppliedTurn { get; set; }
    public override List<(string, string)> Localization => new PowerLoc("渎神者", "本回合你的攻击造成[blue]3[/blue]倍伤害。[red]下回合开始时死亡。[/red]", "本回合你的攻击造成[blue]3[/blue]倍伤害。[red]下回合开始时死亡。[/red]");
    public override Task AfterApplied(Creature? applier, CardModel? source)
    {
        AppliedTurn = Owner.Player!.PlayerCombatState!.TurnNumber;
        return Task.CompletedTask;
    }
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? source, CardPlay? play)
        => dealer == Owner && Owner.Player!.PlayerCombatState!.TurnNumber == AppliedTurn && props.IsPoweredAttack() ? 3 : 1;
    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player != Owner.Player || player.PlayerCombatState!.TurnNumber <= AppliedTurn) return;
        await PowerCmd.Remove(this);
        await CreatureCmd.Damage(context, Owner, 99999, ValueProp.Unblockable | ValueProp.Unpowered, null, null, null);
    }
}

public sealed class VakuuNextTurnPower : FriendPower
{
    public override PowerType Type => PowerType.Debuff;
    [SavedProperty] public int AppliedTurn { get; set; }
    public override List<(string, string)> Localization => new PowerLoc("瓦库接管", "[red]瓦库将接管你的下个回合。[/red]", "[red]瓦库将接管你的下个回合。[/red]");
    public override Task AfterApplied(Creature? applier, CardModel? source)
    {
        AppliedTurn = Owner.Player!.PlayerCombatState!.TurnNumber;
        return Task.CompletedTask;
    }
    public override async Task AfterAutoPrePlayPhaseEnteredLate(PlayerChoiceContext context, Player player)
    {
        if (player != Owner.Player || player.PlayerCombatState!.TurnNumber <= AppliedTurn) return;
        await PowerCmd.Remove(this);
        int turn = player.PlayerCombatState.TurnNumber;
        // Same selector and spending order as the vanilla Whispering Earring.
        using (RunManager.Instance.CardSelectorStack.PushSelector(player, new VakuuCardSelector()))
        {
            for (int i = 0; i < 13; i++)
            {
                if (CombatManager.Instance.IsOverOrEnding || CombatManager.Instance.IsPlayerReadyToEndTurn(player) || player.PlayerCombatState.TurnNumber != turn) break;
                var card = PileType.Hand.GetPile(player).Cards.FirstOrDefault(c => c.CanPlay());
                if (card == null) break;
                var state = player.Creature.CombatState!;
                Creature? target = card.TargetType switch
                {
                    TargetType.AnyEnemy => state.HittableEnemies.FirstOrDefault(),
                    TargetType.AnyAlly => RandomAlly(player),
                    TargetType.AnyPlayer => player.Creature,
                    _ => null
                };
                if (card.TargetType == TargetType.AnyAlly && target == null) break;
                await card.SpendResources();
                await CardCmd.AutoPlay(context, card, target, AutoPlayType.Default, skipXCapture: true);
            }
        }
    }
    private static Creature? RandomAlly(Player player)
    {
        var allies = player.RunState.Players.Where(p => p != player && p.Creature.IsAlive).Select(p => p.Creature).ToArray();
        return allies.Length == 0 ? null : allies[player.RunState.Rng.CombatTargets.NextInt(allies.Length)];
    }
}
