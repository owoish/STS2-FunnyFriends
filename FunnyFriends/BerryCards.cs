namespace FunnyFriends;

public abstract class BerryCard(string title, string description)
    : FriendCard(0, title, description, TargetType.AnyAlly)
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        if (play.Target is not { IsAlive: true, Player: { } ally } target || ally == Owner) return;

        await CreatureCmd.GainBlock(target, 8, ValueProp.Move, play);
        await ApplyToAlly(context, ally);
        await CardPileCmd.Draw(context, 2, Owner);
    }

    protected abstract Task ApplyToAlly(PlayerChoiceContext context, Player ally);
}

public sealed class GreenBerry() : BerryCard("绿脆莓", "给予一位其他玩家8点[gold]格挡[/gold]和3层[gold]中毒[/gold]。\n抽2张牌。")
{
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/green-berry.tres";
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<PoisonPower>()];
    protected override async Task ApplyToAlly(PlayerChoiceContext context, Player ally)
        => await PowerCmd.Apply<PoisonPower>(context, ally.Creature, 3, Owner.Creature, this);
}

public sealed class RipeGreenBerry() : BerryCard("熟绿脆莓", "给予一位其他玩家8点[gold]格挡[/gold]并回复其3点生命。\n你和该玩家各抽2张牌。")
{
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/ripe-green-berry.tres";
    protected override async Task ApplyToAlly(PlayerChoiceContext context, Player ally)
    {
        await CreatureCmd.Heal(ally.Creature, 3);
        await CardPileCmd.Draw(context, 2, ally);
    }
}
