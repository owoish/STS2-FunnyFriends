using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Rewards;

namespace FunnyFriends;

[Pool(typeof(ColorlessCardPool))]
public sealed class AngryUser() : CustomCardModel(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
{
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/angry-user.tres";
    public override List<(string, string)> Localization => new CardLoc("卧槽，用户彻底怒了",
        "将一张[gold]{IfUpgraded:show:愤怒+|愤怒}[/gold]加入所有玩家的[gold]手牌[/gold]。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Anger>(IsUpgraded)];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        if (CombatState is not { } combat) return;

        foreach (var player in combat.Players.Where(player => player.Creature.IsAlive))
        {
            var anger = combat.CreateCard<Anger>(player);
            if (IsUpgraded) CardCmd.Upgrade(anger, CardPreviewStyle.None);
            CardAddPreview.Show(await CardPileCmd.AddGeneratedCardToCombat(anger, PileType.Hand, Owner));
        }
    }
}

[Pool(typeof(CurseCardPool))]
public sealed class AnthonyCurse() : CustomCardModel(-1, CardType.Curse, CardRarity.Curse, TargetType.None)
{
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/anthony-curse.tres";
    public override int MaxUpgradeLevel => 0;
    public override bool CanBeGeneratedInCombat => false;
    private bool _wasInHandAtTurnEnd;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Unplayable, CardKeyword.Eternal];
    public override List<(string, string)> Localization => new CardLoc("咒·安东尼",
        "该牌在你手牌中时，你的[gold]格挡[/gold]在回合结束时不会超过[blue]15[/blue]。");

    public override Task BeforeFlushLate(PlayerChoiceContext context, Player player)
    {
        if (player == Owner) _wasInHandAtTurnEnd = Pile?.Type == PileType.Hand;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !_wasInHandAtTurnEnd || !participants.Contains(Owner.Creature))
            return Task.CompletedTask;

        _wasInHandAtTurnEnd = false;
        int excess = Owner.Creature.Block - 15;
        return excess > 0 ? CreatureCmd.LoseBlock(context, Owner.Creature, excess, null) : Task.CompletedTask;
    }
}

[Pool(typeof(TokenCardPool))]
public sealed class Homework() : CustomCardModel(3, CardType.Power, CardRarity.Token, TargetType.Self)
{
    private const int InitialHpLoss = 7;
    private const int HpLossIncrease = 3;
    [SavedProperty] public int ExtraHpLoss { get; set; }

    public override string CustomPortraitPath => "res://FunnyFriends/portraits/homework.tres";
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Ethereal];
    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Ethereal);
    protected override IEnumerable<DynamicVar> CanonicalVars => [new HpLossVar(InitialHpLoss)];
    public override List<(string, string)> Localization => new CardLoc("作业",
        "失去{HpLoss:diff()}点生命值。\n本场战斗结束时额外获得一件[gold]遗物[/gold]奖励。\n永久增加这张牌扣除的生命值[blue]3[/blue]点。");

    protected override void AfterDeserialized() => UpdateHpLoss();

    internal void UpdateHpLoss() => DynamicVars.HpLoss.BaseValue = InitialHpLoss + ExtraHpLoss;

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        if (Owner.RunState.CurrentRoom is not CombatRoom room) return;

        var permanentCard = DeckVersion as Homework;
        int currentHpLoss = permanentCard?.ExtraHpLoss ?? ExtraHpLoss;
        await CreatureCmd.Damage(context, Owner.Creature, InitialHpLoss + currentHpLoss, DamageProps.cardHpLoss, this, play);

        var relic = MegaCrit.Sts2.Core.Factories.RelicFactory.PullNextRelicFromFront(Owner, Owner.RunState.Rng.CombatCardGeneration);
        room.AddExtraReward(Owner, new RelicReward(relic.ToMutable(), Owner));

        ExtraHpLoss = currentHpLoss + HpLossIncrease;
        UpdateHpLoss();
        if (permanentCard is null) return;

        permanentCard.ExtraHpLoss = ExtraHpLoss;
        permanentCard.UpdateHpLoss();
        foreach (var copy in Owner.PlayerCombatState!.AllCards.OfType<Homework>()
                     .Where(card => card != this && card.DeckVersion == permanentCard))
        {
            copy.ExtraHpLoss = ExtraHpLoss;
            copy.UpdateHpLoss();
        }
    }
}

[Pool(typeof(ColorlessCardPool))]
public sealed class PoisonBall() : CustomCardModel(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    private const string IncreaseKey = "Increase";
    private decimal _extraPoisonFromPlays;

    public override string CustomPortraitPath => "res://FunnyFriends/portraits/poison-ball.tres";
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<string> ExtraRunAssetPaths => [MegaCrit.Sts2.Core.Nodes.Vfx.NPoisonImpactVfx.scenePath];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<PoisonPower>()];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<PoisonPower>(5m),
        new DynamicVar(IncreaseKey, 5m)
    ];
    public override List<(string, string)> Localization => new CardLoc("毒球",
        "给予{PoisonPower:diff()}层[gold]中毒[/gold]。\n将这张牌在本场战斗中的[gold]中毒[/gold]增加{Increase:diff()}，然后将其交给一名随机盟友。\n抽到时，获得[blue]1[/blue]层[gold]中毒[/gold]。");

    private decimal ExtraPoisonFromPlays
    {
        get => _extraPoisonFromPlays;
        set
        {
            AssertMutable();
            _extraPoisonFromPlays = value;
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        ArgumentNullException.ThrowIfNull(play.Target, nameof(play.Target));
        var vfx = MegaCrit.Sts2.Core.Nodes.Vfx.NPoisonImpactVfx.Create(play.Target);
        if (vfx is not null)
            MegaCrit.Sts2.Core.Nodes.Rooms.NCombatRoom.Instance?.CombatVfxContainer.AddChildSafely(vfx);
        await CreatureCmd.TriggerAnim(Owner.Creature, "Cast", Owner.Character.CastAnimDelay);
        await PowerCmd.Apply<PoisonPower>(context, play.Target, DynamicVars.Poison.BaseValue, Owner.Creature, this);
        decimal increase = DynamicVars[IncreaseKey].BaseValue;
        DynamicVars.Poison.BaseValue += increase;
        ExtraPoisonFromPlays += increase;
    }

    protected override CardLocation GetResultLocationForCardPlay()
    {
        var resultLocation = base.GetResultLocationForCardPlay();
        if (CombatState is null) return resultLocation;

        var allies = CombatState.GetTeammatesOf(Owner.Creature)
            .Where(creature => creature != null && creature.IsAlive && creature.IsPlayer && creature.Player != Owner)
            .ToList();
        if (allies.Count == 0) return resultLocation;

        resultLocation.player = Owner.RunState.Rng.CombatTargets.NextItem(allies)!.Player!;
        if (resultLocation.pileType == PileType.Discard)
        {
            resultLocation.pileType = PileType.Draw;
            resultLocation.position = CardPilePosition.Random;
        }
        return resultLocation;
    }

    public override Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
        => card == this
            ? PowerCmd.Apply<PoisonPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this)
            : Task.CompletedTask;

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        DynamicVars.Poison.BaseValue += ExtraPoisonFromPlays;
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Poison.UpgradeValueBy(2m);
        DynamicVars[IncreaseKey].UpgradeValueBy(2m);
    }
}
