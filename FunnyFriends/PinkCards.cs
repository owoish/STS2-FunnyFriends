using MegaCrit.Sts2.Core.Localization.DynamicVars;

namespace FunnyFriends;

[Pool(typeof(StatusCardPool))]
public sealed class CrossBomb() : CustomCardModel(-1, CardType.Status, CardRarity.Status, TargetType.None)
{
    public override int MaxUpgradeLevel => 0;
    public override bool CanBeGeneratedByModifiers => false;
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/cross_bomb.tres";
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Unplayable];
    public override bool HasTurnEndInHandEffect => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(4m, ValueProp.Unpowered | ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips
    {
        get
        {
            List<IHoverTip> tips = [HoverTipFactory.FromPower<PinkStasisPower>()];
            var stasis = CombatState?.Enemies
                .FirstOrDefault(c => c.Monster is Pink && c.IsAlive)?
                .GetPower<PinkStasisPower>();
            if (stasis != null)
                tips.AddRange(stasis.StasisedCards.Where(c => c.Owner == Owner).Select(c => (IHoverTip)new StasisCardHoverTip(c)));
            return tips;
        }
    }
    public override List<(string, string)> Localization => new CardLoc(
        "十字炸弹",
        "回合结束时，若[gold]Pink[/gold]不存在或已有被[gold]凝滞[/gold]的牌，对自己造成[blue]{Damage:diff()}[/blue]点伤害；否则[gold]凝滞[/gold]你手牌中最左侧和最右侧的牌。");

    protected override void OnUpgrade() { }

    protected override async Task OnTurnEndInHand(PlayerChoiceContext choiceContext)
    {
        var pink = CombatState?.Enemies.FirstOrDefault(c => c.Monster is Pink && c.IsAlive);
        var existingStasis = pink?.GetPower<PinkStasisPower>();
        if (pink == null || existingStasis?.HasCardsFor(Owner) == true)
        {
            await CreatureCmd.Damage(choiceContext, Owner.Creature, DynamicVars.Damage, this, null);
            return;
        }

        var candidates = PileType.Hand.GetPile(Owner).Cards.Where(c => c != this).ToList();
        if (candidates.Count == 0) return;

        List<CardModel> toStasis = candidates.Count == 1
            ? [candidates[0]]
            : [candidates[0], candidates[^1]];

        var stasis = await PowerCmd.Apply<PinkStasisPower>(choiceContext, pink, toStasis.Count, pink, null);
        if (stasis != null) await stasis.StasisCards(toStasis);
    }
}
