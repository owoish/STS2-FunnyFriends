using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Acts;

namespace FunnyFriends;

public sealed class FriendshipBuffet : CustomEventModel
{
    private const int CommonHpCost = 3;
    private const int UncommonHpCost = 6;
    private const int RareHpCost = 10;

    public override ActModel[] Acts => [ModelDb.Act<Hive>()];

    public override string CustomInitialPortraitPath => "res://FunnyFriends/images/friendship-buffet.png";

    public override bool IsAllowed(IRunState runState) => runState.Players.Count > 1;

    public override List<(string, string)> Localization => new EventLoc(
        "友谊自助餐",
        new EventPageLoc(
            "INITIAL",
            "蜂巢深处不知何时摆起了一张铺着金边桌布的长桌，烛光摇曳，热气腾腾。\n桌上的菜牌写着一行歪歪扭扭的小字：\n[gold]“本店只卖给朋友——你来买单，同伴享用。”[/gold]",
            new EventOptionLoc(
                "COMMON",
                "开胃小菜",
                "[red]失去[blue]3[/blue]点生命。[/red]从[blue]3[/blue]张随机的[gold]普通[/gold]牌中选择[blue]1[/blue]张，并将其给予所有队友（不包括自己）。"),
            new EventOptionLoc(
                "UNCOMMON",
                "精选主菜",
                "[red]失去[blue]6[/blue]点生命。[/red]从[blue]3[/blue]张随机的[blue]罕见[/blue]牌中选择[blue]1[/blue]张，并将其给予所有队友（不包括自己）。"),
            new EventOptionLoc(
                "RARE",
                "压轴盛宴",
                "[red]失去[blue]10[/blue]点生命。[/red]从[blue]3[/blue]张随机的[gold]稀有[/gold]牌中选择[blue]1[/blue]张，并将其给予所有队友（不包括自己）。"),
            new EventOptionLoc(
                "LEAVE",
                "礼貌离席",
                "什么也不做，就这么离开。")),
        new EventPageLoc(
            "DONE",
            "你轻轻敲了敲铃铛，桌上的银盖齐刷刷掀开，温热的卡牌化作光点飞向了你的队友们。"),
        new EventPageLoc(
            "LEAVE",
            "你婉拒了这场慷慨的邀请，转身继续前行。"));

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        return
        [
            MakePaidOption("COMMON", CommonHpCost, CardRarity.Common),
            MakePaidOption("UNCOMMON", UncommonHpCost, CardRarity.Uncommon),
            MakePaidOption("RARE", RareHpCost, CardRarity.Rare),
            MakeOption("LEAVE", Leave)
        ];
    }

    private EventOption MakeOption(string key, Func<Task>? onChosen)
    {
        string locKey = $"{Id.Entry}.pages.INITIAL.options.{key}";
        return new EventOption(
            this,
            onChosen,
            new LocString(LocTable, $"{locKey}.title"),
            new LocString(LocTable, $"{locKey}.description"),
            locKey,
            []);
    }

    private EventOption MakePaidOption(string key, int hpCost, CardRarity rarity)
    {
        bool canAfford = Owner != null && Owner.Creature.CurrentHp > hpCost;
        if (!canAfford)
            return MakeOption(key, null);

        return MakeOption(key, () => ChooseAndShare(hpCost, rarity))
            .ThatDoesDamage(hpCost);
    }

    private async Task ChooseAndShare(int hpLoss, CardRarity rarity)
    {
        var owner = Owner!;
        await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(), owner.Creature, hpLoss,
            ValueProp.Unblockable | ValueProp.Unpowered, null, null);

        // Deterministic per-run, per-player-slot seed so all multiplayer peers offer the same 3 cards.
        var rng = new Rng(owner, Id, (ulong)owner.RunState.TotalFloor * 100UL + (ulong)hpLoss);
        var pool = owner.Character.CardPool.AllCards
            .Where(c => c.Rarity == rarity
                && c.Type is CardType.Attack or CardType.Skill or CardType.Power
                && c.MultiplayerConstraint != CardMultiplayerConstraint.SingleplayerOnly)
            .OrderBy(c => c.Id.ToString(), StringComparer.Ordinal)
            .ToList();

        if (pool.Count == 0)
        {
            SetEventFinished(PageDescription("DONE"));
            return;
        }

        var choices = pool.UnstableShuffle(rng)
            .Take(3)
            .Select(canonical => owner.RunState.CreateCard(canonical, owner))
            .ToArray();

        var chosen = await CardSelectCmd.FromChooseACardScreen(
            new BlockingPlayerChoiceContext(), choices, owner, canSkip: false);

        foreach (var card in choices)
        {
            if (card != chosen)
                card.RemoveFromState();
        }

        if (chosen != null)
        {
            var chosenId = chosen.Id;
            chosen.RemoveFromState();
            var canonical = ModelDb.GetById<CardModel>(chosenId);
            foreach (var ally in owner.RunState.Players.Where(p => p != owner))
            {
                var gift = owner.RunState.CreateCard(canonical, ally);
                var result = await CardPileCmd.Add(gift, PileType.Deck);
                if (ally.NetId == LocalContext.NetId)
                    CardAddPreview.Show(result, 2f);
            }
        }

        SetEventFinished(PageDescription("DONE"));
    }

    private Task Leave()
    {
        SetEventFinished(PageDescription("LEAVE"));
        return Task.CompletedTask;
    }
}
