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
    public override List<(string, string)> Localization => new RelicLoc("阿尔斯特", "在你的回合开始时，获得[blue]2[/blue]点[gold]力量[/gold]。你每累计获得[blue]10[/blue]点[gold]力量[/gold]，使所有敌人获得[blue]1[/blue]点[gold]力量[/gold]。", "一起变强。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<StrengthPower>()];
    [SavedProperty] public int StrengthProgress { get; set; }
    public override Task BeforeCombatStart() { StrengthProgress = 0; return Task.CompletedTask; }
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player == Owner) await PowerCmd.Apply<StrengthPower>(context, Owner.Creature, 2, Owner.Creature, null);
    }
    public override async Task AfterPowerAmountChanged(PlayerChoiceContext context, PowerModel power, decimal amount, Creature? applier, CardModel? source)
    {
        if (power is not StrengthPower || power.Owner != Owner.Creature || amount <= 0) return;
        StrengthProgress += (int)amount;
        int gains = StrengthProgress / 10;
        StrengthProgress %= 10;
        if (gains == 0) return;
        foreach (var enemy in Owner.Creature.CombatState!.HittableEnemies.ToArray())
            await PowerCmd.Apply<StrengthPower>(context, enemy, gains, Owner.Creature, null);
    }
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
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override List<(string, string)> Localization => new RelicLoc("邦坠", "每场战斗开始时，将[blue]1[/blue]张具有[gold]虚无[/gold]和[gold]消耗[/gold]的[gold]星尘[/gold]加入你的[gold]抽牌堆[/gold]。", "星光坠落。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Stardust>(), HoverTipFactory.FromKeyword(CardKeyword.Ethereal), HoverTipFactory.FromKeyword(CardKeyword.Exhaust)];
    public override async Task BeforeCombatStart()
    {
        var card = GenerateStardustCard();
        CardAddPreview.Show(await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Draw, Owner));
    }
    internal CardModel GenerateStardustCard()
    {
        var card = Owner.Creature.CombatState!.CreateCard<Stardust>(Owner);
        CardCmd.ApplyKeyword(card, CardKeyword.Ethereal, CardKeyword.Exhaust);
        return card;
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

public sealed class PondFish : FriendRelic
{
    protected override string Art => "pondfish";
    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("池鱼", "拾起时，获得[blue]300[/blue][gold]金币[/gold]。进入[gold]商店[/gold]时，每个在售[gold]遗物[/gold]有[blue]75%[/blue]概率以[blue]1.5[/blue]倍价格被自动买下（可赊账）。每次赊账会将[blue]1[/blue]张[gold]债务[/gold]加入你的[gold]牌组[/gold]。", "先买再说。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Debt>()];
    public override Task AfterObtained() => PlayerCmd.GainGold(300, Owner);
    public override Task AfterRoomEntered(AbstractRoom room)
    {
        if (room is MerchantRoom merchant && Owner.RunState.GameMode != GameMode.Blitz)
            ShopDebt.StartRoom(merchant, Owner.RunState.Players
                .Select(RunManager.Instance.MerchantSynchronizer.GetInventoryFor).ToArray());
        // Like LordsParasol, never hold room loading/fade-in open while a pickup waits for input.
        return Task.CompletedTask;
    }
    public Rng ShopRng() => NextRng();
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
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override List<(string, string)> Localization => new RelicLoc("猫猫", "每场战斗开始时，随机给予一名敌人[blue]1[/blue]层[gold]萌化[/gold]。", "不许凶。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<CutenessPower>()];
    public override async Task BeforeCombatStart()
    {
        var enemies = Owner.Creature.CombatState!.HittableEnemies.ToArray();
        if (enemies.Length > 0)
            await PowerCmd.Apply<CutenessPower>(new ThrowingPlayerChoiceContext(), enemies[NextRng().NextInt(enemies.Length)], 1, Owner.Creature, null);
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

public sealed class LangLang : FriendRelic
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<HardToKillPower>()];
    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override List<(string, string)> Localization => new RelicLoc("螂螂？！", "每场战斗开始时，获得[blue]14[/blue]层[gold]难以杀灭[/gold]。", "螂螂？！");
    public override Task BeforeCombatStart()
        => PowerCmd.Apply<HardToKillPower>(new ThrowingPlayerChoiceContext(), Owner.Creature, 14, Owner.Creature, null);
}
