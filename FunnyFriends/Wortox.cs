namespace FunnyFriends;

[Pool(typeof(NecrobinderRelicPool))]
public sealed class Wortox : FriendRelic
{
    protected override string Art => "wortox";
    public override RelicRarity Rarity => RelicRarity.Common;
    public override List<(string, string)> Localization => new RelicLoc("沃托克斯", "每当你打出一张[gold]灵魂[/gold]，召唤[blue]2[/blue]。", "灵魂的妙用。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Soul>(), HoverTipFactory.Static(StaticHoverTip.SummonStatic)];

    public override async Task AfterCardPlayed(PlayerChoiceContext context, CardPlay play)
    {
        if (play.Card is not Soul || play.Card.Owner != Owner) return;

        Flash();
        await OstyCmd.Summon(context, Owner, 2, this);
    }
}
