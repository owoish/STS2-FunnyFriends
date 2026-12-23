using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Rewards;

namespace FunnyFriends;

public sealed class Ed : FriendRelic
{
    protected override string Art => "ed";
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    protected override bool IsAllowedInternal(IRunState run) => run.Players.Count > 1;
    public override List<(string, string)> Localization => new RelicLoc("ed",
        "[gold]仅限多人。[/gold]每场战斗开始时，将[blue]3[/blue]张[gold]绿脆莓[/gold]洗入你的[gold]抽牌堆[/gold]。如果上一个房间是[gold]休息处[/gold]，则改为洗入[blue]3[/blue]张[gold]熟绿脆莓[/gold]。", "火候刚好。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<GreenBerry>(), HoverTipFactory.FromCard<RipeGreenBerry>()];

    [SavedProperty] public bool BerriesRipened { get; set; }

    public override Task AfterRoomEntered(AbstractRoom room)
    {
        // Track rest-site visits like Venerable Tea Set, but reset on an intervening room.
        if (room is not CombatRoom) BerriesRipened = room is RestSiteRoom;
        return Task.CompletedTask;
    }

    public override async Task BeforeCombatStart()
    {
        bool ripe = BerriesRipened;
        BerriesRipened = false;
        if (Owner.RunState.Players.Count <= 1) return;

        var combat = Owner.Creature.CombatState!;
        var cards = Enumerable.Range(0, 3).Select(_ => ripe
            ? (CardModel)combat.CreateCard<RipeGreenBerry>(Owner)
            : combat.CreateCard<GreenBerry>(Owner)).ToArray();
        CardAddPreview.Show(await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Draw, Owner, CardPilePosition.Random));
    }
}

public sealed class Alster : FriendRelic
{
    protected override string Art => "alster";
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override List<(string, string)> Localization => new RelicLoc("阿尔斯特",
        "每场战斗开始时，获得[blue]2[/blue]层[gold]仪式[/gold]。你受到来自敌人的伤害提高[blue]25%[/blue]。", "一起变强。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<RitualPower>()];

    public override Task BeforeCombatStart()
        => PowerCmd.Apply<RitualPower>(new ThrowingPlayerChoiceContext(), Owner.Creature, 2, Owner.Creature, null);

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, CardPlay? play)
        => Owner != null && target == Owner.Creature && dealer is { Side: CombatSide.Enemy } && props.IsPoweredAttack()
            ? 1.25m : 1m;
}

public sealed class SweetFish : FriendRelic
{
    protected override string Art => "sweetfish";
    public override RelicRarity Rarity => RelicRarity.Ancient;
    protected override bool IsAllowedInternal(IRunState run) => run.Players.Count > 1;
    public override List<(string, string)> Localization => new RelicLoc("甜鱼", "[gold]仅限多人。[/gold]每场战斗开始时，将[blue]1[/blue]张[gold]压力着你[/gold]置入你的[gold]手牌[/gold]。", "甜鱼");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Pressure>()];
    public override Task BeforeCombatStart() => CardPileCmd.AddToCombatAndPreview<Pressure>(Owner.Creature, PileType.Hand, 1, Owner);
}

[Pool(typeof(RegentRelicPool))]
public sealed class Bangzhui : FriendRelic
{
    protected override string Art => "bangzhui";
    public override RelicRarity Rarity => RelicRarity.Rare;
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("邦坠",
        "拾起时，将[blue]1[/blue]张[gold]下去！[/gold]加入你的[gold]牌组[/gold]。战斗开始时，将[blue]1[/blue]张[gold]臭猫[/gold]洗入你的[gold]抽牌堆[/gold]。", "星光坠落。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromCard<Begone>(), HoverTipFactory.FromCard<StinkyCat>()];

    public override async Task AfterObtained()
    {
        var begone = Owner.RunState.CreateCard<Begone>(Owner);
        CardAddPreview.Show(await CardPileCmd.Add([begone], PileType.Deck), 2f);
    }

    public override async Task BeforeCombatStart()
    {
        var combat = Owner.Creature.CombatState!;
        var cat = combat.CreateCard<StinkyCat>(Owner);
        Flash();
        CardAddPreview.Show(
            await CardPileCmd.AddGeneratedCardsToCombat([cat], PileType.Draw, Owner, CardPilePosition.Random),
            2f, CardPreviewStyle.MessyLayout);
    }
}

public sealed class Sanhua : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("散华", "拾起时，将你的[gold]牌组[/gold]重置为初始牌组。在你的回合开始时，获得[blue]37[/blue]点[gold]格挡[/gold]。你无法从卡牌中获得[gold]格挡[/gold]。", "重头再来。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];
    public override decimal ModifyBlockMultiplicative(Creature target, decimal block, ValueProp props, CardModel? cardSource, CardPlay? cardPlay)
        => target == Owner.Creature && cardSource != null ? 0 : 1;
    public override async Task AfterObtained()
    {
        await CardPileCmd.RemoveFromDeck(Owner.Deck.Cards.ToArray(), false);
        var starters = Owner.Character.StartingDeck.Select(card => Owner.RunState.CreateCard(card, Owner)).ToArray();
        CardAddPreview.Show(await CardPileCmd.Add(starters, PileType.Deck), 2f, CardPreviewStyle.GridLayout);
    }
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player == Owner) await CreatureCmd.GainBlock(Owner.Creature, 37, ValueProp.Unpowered, null);
    }
}

[Pool(typeof(EventRelicPool))]
public sealed class Anthony : FriendRelic
{
    protected override string Art => "anthony";
    public override RelicRarity Rarity => RelicRarity.Event;
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("安东尼", "拾起时，从[blue]15[/blue]张完全随机的牌中选择[blue]10[/blue]张加入你的[gold]牌组[/gold]——包括衍生牌、诅咒，乃至其他角色和模组的卡牌。", "什么都来一点。");
    public override async Task AfterObtained()
    {
        // Pickup can be replicated from a serialized relic that already ran AfterObtained locally.
        // Do not increment saved counters here; both sides must use the same immutable pickup seed.
        var rng = new Rng(Owner, Id, (ulong)Owner.RunState.TotalFloor);
        var candidates = Enumerable.Range(0, 15).Select(_ => Owner.RunState.CreateCard(RollCard(rng), Owner)).ToArray();
        var prefs = new CardSelectorPrefs(new LocString("static_hover_tips", "FUNNYFRIENDS-ANTHONY_CHOOSE"), 10)
        {
            Cancelable = false,
            RequireManualConfirmation = true
        };
        var selected = (await CardSelectCmd.FromSimpleGrid(new BlockingPlayerChoiceContext(), candidates, Owner, prefs)).ToArray();
        var selectedSet = selected.ToHashSet();
        foreach (var card in candidates)
        {
            if (!selectedSet.Contains(card))
                card.RemoveFromState();
        }
        if (selected.Length > 0)
            CardAddPreview.Show(await CardPileCmd.Add(selected, PileType.Deck), 2f, CardPreviewStyle.GridLayout);
    }

    private static CardModel[]? _randomCards;

    internal static CardModel RollCard(Rng rng)
    {
        _randomCards ??= ModelDb.AllCards.Where(card => card is not AnthonyCurse)
            .OrderBy(card => card.Id.ToString(), StringComparer.Ordinal).ToArray();
        return _randomCards[rng.NextInt(_randomCards.Length)];
    }
}

[Pool(typeof(IroncladRelicPool))]
public sealed class PerfectCard : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override List<(string, string)> Localization => new RelicLoc("完美的牌", "[gold]痛击[/gold]少花费1{energyPrefix:energyIcons(1)}。", "完美。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Bash>()];

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (card is not Bash || card.Owner != Owner || originalCost <= 0) return false;

        modifiedCost = Math.Max(0, originalCost - 1);
        return true;
    }
}

public sealed class FxEasy : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override List<(string, string)> Localization => new RelicLoc("fx简单", "在每个偶数回合开始时，将[blue]1[/blue]张[gold]fx[/gold]加入你的[gold]手牌[/gold]。", "这很简单。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Fx>()];
    public override Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player) => player == Owner && Owner.PlayerCombatState!.TurnNumber % 2 == 0
        ? CardPileCmd.AddToCombatAndPreview<Fx>(Owner.Creature, PileType.Hand, 1, Owner) : Task.CompletedTask;
}

public sealed class Kitty : FriendRelic
{
    private bool _usedThisCombat;
    private bool _wasOwnerPartOfLastPlayerTurn = true;
    private bool _eligibleForExtraTurn;
    private bool _retainBlockForExtraTurn;

    public override RelicRarity Rarity => RelicRarity.Shop;
    public override List<(string, string)> Localization => new RelicLoc("猫猫",
        "回合结束时，如果你的[gold]手牌[/gold]中没有[blue]罕见[/blue]或[gold]稀有[/gold]牌，获得一个额外回合，并在该回合保留当前[gold]格挡[/gold]。每场战斗只能触发一次。", "不许凶。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];

    private bool HasNoUncommonOrRareInHand()
        => !PileType.Hand.GetPile(Owner).Cards.Any(c => c.Rarity is CardRarity.Uncommon or CardRarity.Rare);

    private void RefreshStatus()
    {
        bool active = !_usedThisCombat
            && _wasOwnerPartOfLastPlayerTurn
            && Owner?.Creature.CombatState is not null
            && HasNoUncommonOrRareInHand();
        Status = active ? RelicStatus.Active : RelicStatus.Normal;
    }

    public override Task AfterObtained()
    {
        _wasOwnerPartOfLastPlayerTurn = CombatManager.Instance.IsPartOfPlayerTurn(Owner);
        return Task.CompletedTask;
    }

    public override Task BeforeCombatStart()
    {
        _usedThisCombat = false;
        _wasOwnerPartOfLastPlayerTurn = true;
        _eligibleForExtraTurn = false;
        _retainBlockForExtraTurn = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side != Owner.Creature.Side)
            return Task.CompletedTask;

        bool isParticipant = participants.Contains(Owner.Creature);
        if (isParticipant)
        {
            _retainBlockForExtraTurn = false;
            _eligibleForExtraTurn = false;
        }

        _wasOwnerPartOfLastPlayerTurn = isParticipant;
        RefreshStatus();
        return Task.CompletedTask;
    }

    public override Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == Owner)
            RefreshStatus();
        return Task.CompletedTask;
    }

    public override Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (card.Owner == Owner)
            RefreshStatus();
        return Task.CompletedTask;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner)
            RefreshStatus();
        return Task.CompletedTask;
    }

    // ShouldTakeExtraTurnEarly runs in SwitchFromPlayerToEnemySide AFTER FlushPlayerHand has already
    // emptied the hand, so snapshot end-of-turn hand rarities right before flushing.
    public override Task BeforeFlushLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner)
            return Task.CompletedTask;

        _eligibleForExtraTurn = !_usedThisCombat
            && _wasOwnerPartOfLastPlayerTurn
            && HasNoUncommonOrRareInHand();
        Status = _eligibleForExtraTurn ? RelicStatus.Active : RelicStatus.Normal;
        return Task.CompletedTask;
    }

    public override bool ShouldTakeExtraTurnEarly(Player player)
    {
        if (_usedThisCombat || !_wasOwnerPartOfLastPlayerTurn || player != Owner)
            return false;

        return _eligibleForExtraTurn;
    }

    public override Task AfterTakingExtraTurn(Player player)
    {
        if (player != Owner)
            return Task.CompletedTask;

        Flash();
        Status = RelicStatus.Normal;
        _usedThisCombat = true;
        _eligibleForExtraTurn = false;
        _retainBlockForExtraTurn = true;
        return Task.CompletedTask;
    }

    public override bool ShouldClearBlock(Creature creature)
    {
        if (creature == Owner.Creature && _retainBlockForExtraTurn)
            return false;
        return true;
    }

    public override Task AfterPreventingBlockClear(AbstractModel preventer, Creature creature)
    {
        if (preventer == this && creature == Owner.Creature)
            Flash();
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _usedThisCombat = false;
        _eligibleForExtraTurn = false;
        _retainBlockForExtraTurn = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

public sealed class Lianxi : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("涟西", "拾起时，立刻获得[blue]3[/blue]次储君的[gold]卡牌奖励[/gold]。", "王的恩赐。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.CardReward)];
    public override async Task AfterObtained()
    {
        var options = CardCreationOptions.ForNonCombatWithUniformOdds([ModelDb.CardPool<RegentCardPool>()])
            .WithRngOverride(new Rng(Owner, Id, (ulong)Owner.RunState.TotalFloor));
        if (!CombatManager.Instance.IsInProgress)
        {
            await RewardsCmd.OfferCustom(Owner, Enumerable.Range(0, 3).Select(_ => (Reward)new CardReward(options, 3, Owner)).ToList());
            return;
        }
        // Defensive fallback for console/other mods that grant this relic during combat.
        // Our own fx effect now defers all relic pickups to the post-combat reward pipeline.
        for (int i = 0; i < 3; i++)
        {
            var cards = MegaCrit.Sts2.Core.Factories.CardFactory.CreateForReward(Owner, 3, options).Select(c => c.Card).ToArray();
            var chosen = await CardSelectCmd.FromChooseACardScreen(new BlockingPlayerChoiceContext(), cards, Owner, canSkip: true);
            if (chosen != null) CardAddPreview.Show(await CardPileCmd.Add(chosen, PileType.Deck), 2f);
        }
    }
}
