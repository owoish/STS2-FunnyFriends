namespace FunnyFriends;

[Pool(typeof(ColorlessCardPool))]
public sealed class OverworldZealot() : ZealotCard<OverworldZealotPower>("主世界狂徒", "[gold]防御[/gold]", "overworld-zealot")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<DefendIronclad>()];
}

[Pool(typeof(NecrobinderCardPool))]
public sealed class EndZealot() : ZealotCard<EndZealotPower>("末地狂徒", "[gold]虚无牌[/gold]", "end-zealot")
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromKeyword(CardKeyword.Ethereal)];
}

[Pool(typeof(FoolCardPool))]
public sealed class SieveZealot() : ZealotCard<SieveZealotPower>("筛界狂徒", "[gold]发射牌[/gold]", "sieve-zealot");

public abstract class ZealotCard<TPower>(string title, string drawnCard, string portrait)
    : CustomCardModel(2, CardType.Power, CardRarity.Rare, TargetType.Self)
    where TPower : ZealotPower
{
    public override string CustomPortraitPath => $"res://FunnyFriends/portraits/{portrait}.tres";
    public override List<(string, string)> Localization => new CardLoc(title, ZealotPower.Describe(drawnCard));
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);

    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play)
        => PowerCmd.Apply<TPower>(context, Owner.Creature, 1, Owner.Creature, this);
}

public abstract class ZealotPower(string title, string drawnCard) : FriendPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    public override List<(string, string)> Localization => new PowerLoc(title, Describe(drawnCard), Describe(drawnCard));

    internal static string Describe(string drawnCard) => $"每当你抽到{drawnCard}时，将其打出。";

    public override Task AfterCardDrawnEarly(PlayerChoiceContext context, CardModel card, bool fromHandDraw)
        => card.Owner.Creature == Owner && card.Pile?.Type == PileType.Hand && Matches(card)
            ? CardCmd.AutoPlay(context, card, card.TargetType == TargetType.AnyPlayer ? Owner : null)
            : Task.CompletedTask;

    protected abstract bool Matches(CardModel card);
}

public sealed class OverworldZealotPower() : ZealotPower("主世界狂徒", "[gold]防御[/gold]")
{
    protected override bool Matches(CardModel card) => card.Tags.Contains(CardTag.Defend);
}

public sealed class EndZealotPower() : ZealotPower("末地狂徒", "[gold]虚无牌[/gold]")
{
    protected override bool Matches(CardModel card) => card.Keywords.Contains(CardKeyword.Ethereal);
}

public sealed class SieveZealotPower() : ZealotPower("筛界狂徒", "[gold]发射牌[/gold]")
{
    protected override bool Matches(CardModel card) => card.Tags.Contains(CardTag.Shoot);
}
