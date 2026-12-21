using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;

namespace FunnyFriends;

public sealed class Pressure() : FriendCard(0, "压力着你",
    "选择一个友方玩家，使其丢弃所有[gold]手牌[/gold]，然后将[blue]5[/blue]张随机的{IfUpgraded:show:升级过的|}攻击牌加入其[gold]手牌[/gold]（卡池为目标玩家的角色卡池）。",
    TargetType.AnyAlly)
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Retain, CardKeyword.Exhaust];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        // Combat actions are replayed on every peer. Never gate gameplay on LocalContext.IsMe.
        if (play.Target is not { IsAlive: true, Player: { } ally } || ally == Owner)
            return;

        var handCards = PileType.Hand.GetPile(ally).Cards.ToArray();
        if (handCards.Length > 0)
            await CardCmd.Discard(context, handCards);

        var attackPool = ally.Character.CardPool.AllCards.Where(c => c.Type == CardType.Attack).ToArray();
        if (attackPool.Length == 0)
            return;

        var generated = CardFactory.GetForCombat(ally, attackPool, 5, Owner.RunState.Rng.CombatCardGeneration).ToArray();
        if (IsUpgraded)
        {
            foreach (var card in generated)
            {
                if (card.IsUpgradable)
                    CardCmd.Upgrade(card);
            }
        }
        if (generated.Length > 0)
            CardAddPreview.Show(await CardPileCmd.AddGeneratedCardsToCombat(generated, PileType.Hand, ally));
    }
}

public sealed class SnakeDoesNotBite() : FriendCard(2, "蛇不咬", "")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Retain];
    protected override Task OnPlay(PlayerChoiceContext context, CardPlay play) => Task.CompletedTask;
}

[Pool(typeof(StatusCardPool))]
public sealed class StinkyCat() : CustomCardModel(-1, CardType.Status, CardRarity.Status, TargetType.None)
{
    public override int MaxUpgradeLevel => 0;
    public override bool CanBeGeneratedByModifiers => false;
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/stinky-cat.tres";
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Unplayable];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromKeyword(CardKeyword.Retain), HoverTipFactory.FromCard<Joy>()];
    public override List<(string, string)> Localization => new CardLoc("臭猫",
        "抽到时，抽[blue]1[/blue]张牌并在本回合获得[gold]保留[/gold]。每当这张牌被[gold]变化[/gold]或[gold]消耗[/gold]时，将[blue]3[/blue]张[gold]喜悦[/gold]加入你的[gold]手牌[/gold]。");

    protected override void OnUpgrade() { }

    public override async Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (card == this)
        {
            GiveSingleTurnRetain();
            await CardPileCmd.Draw(choiceContext, 1, Owner);
        }
    }

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card == this)
            await GrantThreeJoys(Owner);
    }

    internal static async Task GrantThreeJoys(Player owner)
    {
        if (owner.Creature.CombatState is not { } combat)
            return;
        var joys = Enumerable.Range(0, 3).Select(_ => combat.CreateCard<Joy>(owner)).ToArray();
        await CardPileCmd.AddGeneratedCardsToCombat(joys, PileType.Hand, owner);
    }
}

[HarmonyPatch(typeof(CardCmd), nameof(CardCmd.Transform),
    [typeof(IEnumerable<CardTransformation>), typeof(Rng), typeof(MegaCrit.Sts2.Core.Nodes.CommonUi.CardPreviewStyle)])]
internal static class StinkyCatTransformPatch
{
    private static void Prefix(ref IEnumerable<CardTransformation> transformations, out List<Player>? __state)
    {
        var arr = transformations as CardTransformation[] ?? transformations.ToArray();
        transformations = arr;
        List<Player>? owners = null;
        foreach (var t in arr)
        {
            if (t.Original is StinkyCat cat && cat.Pile?.Type.IsCombatPile() == true)
            {
                owners ??= [];
                owners.Add(cat.Owner);
            }
        }
        __state = owners;
    }

    private static void Postfix(List<Player>? __state, ref Task<IEnumerable<CardPileAddResult>> __result)
    {
        if (__state is { Count: > 0 } owners)
            __result = AddJoysAfterTransform(__result, owners);
    }

    private static async Task<IEnumerable<CardPileAddResult>> AddJoysAfterTransform(
        Task<IEnumerable<CardPileAddResult>> transformTask, List<Player> owners)
    {
        var results = await transformTask;
        foreach (var owner in owners)
            await StinkyCat.GrantThreeJoys(owner);
        return results;
    }
}

public sealed class Fx() : FriendCard(1, "fx", "随机触发以下9种效果之一：\n将10张[gold]蛇不咬[/gold]加入[gold]抽牌堆[/gold]；下回合由瓦库接管；\n2回合内无法获得[gold]格挡[/gold]；[red]渎神[/red]并获得3点[gold]能量[/gold]、抽2张牌；\n将[gold]手牌[/gold]洗回并抽等量牌；将所有[gold]药水[/gold]替换为随机[gold]药水[/gold]；\n获得3点[gold]能量[/gold]并抽3张牌；获得100[gold]金币[/gold]；战后额外获得1件随机[gold]遗物[/gold]。")
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust, CardKeyword.Ethereal];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
    [
        HoverTipFactory.FromCard<SnakeDoesNotBite>(),
        HoverTipFactory.FromPower<VakuuNextTurnPower>(),
        HoverTipFactory.FromPower<BlasphemerPower>(),
        HoverTipFactory.Static(StaticHoverTip.Block),
        HoverTipFactory.Static(StaticHoverTip.Energy)
    ];
    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        var rng = Owner.RunState.Rng.CombatCardGeneration;
        int outcome = rng.NextInt(9);
        switch (outcome)
        {
            case 0:
                await CardPileCmd.AddToCombatAndPreview<SnakeDoesNotBite>(Owner.Creature, PileType.Draw, 10, Owner);
                break;
            case 1:
                await PowerCmd.Apply<VakuuNextTurnPower>(context, Owner.Creature, 1, Owner.Creature, this);
                break;
            case 2:
                await PowerCmd.Apply<FxNoBlockPower>(context, Owner.Creature, 2, Owner.Creature, this);
                break;
            case 3:
                await PowerCmd.Apply<BlasphemerPower>(context, Owner.Creature, 1, Owner.Creature, this);
                await PlayerCmd.GainEnergy(3, Owner);
                await CardPileCmd.Draw(context, 2, Owner);
                break;
            case 4:
                var hand = PileType.Hand.GetPile(Owner).Cards.ToArray();
                foreach (var card in hand) await CardPileCmd.Add(card, PileType.Draw);
                await CardPileCmd.Shuffle(context, Owner);
                await CardPileCmd.Draw(context, hand.Length, Owner);
                break;
            case 5:
                foreach (var potion in Owner.Potions.ToArray()) await PotionCmd.Discard(potion);
                for (int slot = 0; slot < Owner.MaxPotionCount; slot++)
                    await PotionCmd.TryToProcure(PotionFactory.CreateRandomPotionInCombat(Owner, rng).ToMutable(), Owner, slot);
                break;
            case 6:
                await PlayerCmd.GainEnergy(3, Owner);
                await CardPileCmd.Draw(context, 3, Owner);
                break;
            case 7:
                await PlayerCmd.GainGold(100, Owner);
                break;
            case 8:
                QueueRelicReward(rng);
                break;
        }
    }

    internal void QueueRelicReward(Rng rng)
    {
        if (Owner.RunState.CurrentRoom is not CombatRoom room)
            throw new InvalidOperationException("fx relic rewards require an active combat room.");
        // Reserve the same relic on every peer now, but obtain it only through the game's
        // post-combat reward pipeline. ExtraRewards is serialized with the combat room.
        var relic = RelicFactory.PullNextRelicFromFront(Owner, rng).ToMutable();
        room.AddExtraReward(Owner, new RelicReward(relic, Owner));
    }
}
