namespace FunnyFriends;

public abstract class MoodFlowerRelic : FriendRelic
{
    private const int TurnsThreshold = 3;
    private bool _switchThisTurn;
    private int _turnsSeen;

    public override bool ShowCounter => true;
    public override int DisplayAmount => TurnsSeen;

    [SavedProperty]
    public int TurnsSeen
    {
        get => _turnsSeen;
        set
        {
            _turnsSeen = value;
            InvokeDisplayAmountChanged();
        }
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!participants.Contains(Owner.Creature))
            return Task.CompletedTask;

        TurnsSeen = (TurnsSeen + 1) % TurnsThreshold;
        Status = TurnsSeen == TurnsThreshold - 1 ? RelicStatus.Active : RelicStatus.Normal;
        _switchThisTurn = TurnsSeen == 0;
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || !_switchThisTurn)
            return;

        _switchThisTurn = false;
        Flash();
        await TransformAsync(choiceContext);
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    protected abstract Task TransformAsync(PlayerChoiceContext choiceContext);
}

public sealed class AngryFlower : MoodFlowerRelic
{
    protected override string Art => "angry-flower";
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override List<(string, string)> Localization => new RelicLoc(
        "愤怒小花",
        "造成的伤害翻倍，受到的伤害翻倍。每[blue]3[/blue]回合，变为[gold]冷静小花[/gold]。",
        "它现在很生气。");
    // Use the single HoverTip property instead of HoverTipFactory.FromRelic to avoid
    // infinite recursion between AngryFlower and CalmFlower.
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [ModelDb.Relic<CalmFlower>().HoverTip];

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
    {
        if (Owner == null || !props.IsPoweredAttack())
            return 1m;

        decimal multiplier = 1m;
        if (dealer == Owner.Creature) multiplier *= 2m;
        if (target == Owner.Creature) multiplier *= 2m;
        return multiplier;
    }

    protected override async Task TransformAsync(PlayerChoiceContext choiceContext)
    {
        var replacement = ModelDb.Relic<CalmFlower>().ToMutable();
        await RelicCmd.Replace(this, replacement);
    }
}

[Pool(typeof(EventRelicPool))]
public sealed class CalmFlower : MoodFlowerRelic
{
    protected override string Art => "calm-flower";
    public override RelicRarity Rarity => RelicRarity.Event;
    protected override bool IsAllowedInternal(IRunState run) => false;
    public override List<(string, string)> Localization => new RelicLoc(
        "冷静小花",
        "无效果。每[blue]3[/blue]回合，变为[gold]愤怒小花[/gold]并获得[blue]2[/blue]点[gold]能量[/gold]。",
        "呼……吸……");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [ModelDb.Relic<AngryFlower>().HoverTip, HoverTipFactory.Static(StaticHoverTip.Energy)];

    protected override async Task TransformAsync(PlayerChoiceContext choiceContext)
    {
        var owner = Owner;
        var replacement = ModelDb.Relic<AngryFlower>().ToMutable();
        await RelicCmd.Replace(this, replacement);
        await PlayerCmd.GainEnergy(2, owner);
    }
}

public sealed class DivineFlower : FriendRelic
{
    private const int TurnsThreshold = 25;
    private bool _grantThisTurn;
    private bool _tripleThisTurn;
    private int _turnsSeen;

    protected override string Art => "divine-flower";
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    public override bool ShowCounter => true;
    public override int DisplayAmount => _tripleThisTurn ? TurnsThreshold : TurnsSeen;

    [SavedProperty]
    public int TurnsSeen
    {
        get => _turnsSeen;
        set
        {
            _turnsSeen = value;
            InvokeDisplayAmountChanged();
        }
    }

    public override List<(string, string)> Localization => new RelicLoc(
        "神格小花",
        "每[blue]25[/blue]回合，获得[blue]3[/blue]点[gold]能量[/gold]并在本回合造成[blue]三倍[/blue]伤害。",
        "耐心……总有回报。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Energy)];

    public override Task BeforeCombatStart()
    {
        _grantThisTurn = false;
        _tripleThisTurn = false;
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!participants.Contains(Owner.Creature))
            return Task.CompletedTask;

        _tripleThisTurn = false;
        TurnsSeen = (TurnsSeen + 1) % TurnsThreshold;
        Status = TurnsSeen == TurnsThreshold - 1 ? RelicStatus.Active : RelicStatus.Normal;
        _grantThisTurn = TurnsSeen == 0;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || !_grantThisTurn)
            return;

        _grantThisTurn = false;
        _tripleThisTurn = true;
        Status = RelicStatus.Active;
        InvokeDisplayAmountChanged();
        Flash();
        await PlayerCmd.GainEnergy(3, Owner);
    }

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
        => _tripleThisTurn && Owner != null && props.IsPoweredAttack() && dealer == Owner.Creature ? 3m : 1m;

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _grantThisTurn = false;
        _tripleThisTurn = false;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }
}
