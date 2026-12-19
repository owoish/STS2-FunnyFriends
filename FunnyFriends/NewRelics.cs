using MegaCrit.Sts2.Core.Nodes.CommonUi;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Rewards;

namespace FunnyFriends;

[Pool(typeof(EventRelicPool))]
public sealed class SpiritAnthony : FriendRelic
{
    protected override string Art => "anthony";
    public override RelicRarity Rarity => RelicRarity.Event;
    public override List<(string, string)> Localization => new RelicLoc("灵·安东尼",
        "每场战斗开始时，向你的[gold]抽牌堆[/gold]洗入[blue]10[/blue]张完全随机的牌。", "什么都来一点。");

    public override async Task BeforeCombatStart()
    {
        var combat = Owner.Creature.CombatState!;
        var rng = NextRng();
        var cards = Enumerable.Range(0, 10).Select(_ => combat.CreateCard(Anthony.RollCard(rng), Owner)).ToArray();
        CardAddPreview.Show(await CardPileCmd.AddGeneratedCardsToCombat(cards, PileType.Draw, Owner, CardPilePosition.Random),
            2f, CardPreviewStyle.MessyLayout);
    }
}

[Pool(typeof(EventRelicPool))]
public sealed class DivineAnthony : FriendRelic
{
    protected override string Art => "anthony";
    public override RelicRarity Rarity => RelicRarity.Event;
    public override bool ShowCounter => true;
    public override int DisplayAmount => RewardScore;

    [SavedProperty] public int RewardScore { get; set; }

    public override List<(string, string)> Localization => new RelicLoc("神·安东尼",
        "每接受一次卡牌奖励，计数+1。每放弃一次卡牌奖励，计数-1。每场战斗开始时，计数为正则将等量的[gold]喜悦[/gold]洗入你的[gold]抽牌堆[/gold]，为负则洗入等量的[gold]悲伤[/gold]。", "有喜有悲。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Joy>(), HoverTipFactory.FromCard<Sadness>()];

    internal void Record(int delta)
    {
        RewardScore += delta;
        InvokeDisplayAmountChanged();
    }

    public override async Task BeforeCombatStart()
    {
        if (RewardScore == 0) return;

        var combat = Owner.Creature.CombatState!;
        var canonical = RewardScore > 0 ? (CardModel)ModelDb.Card<Joy>() : ModelDb.Card<Sadness>();
        var cards = Enumerable.Range(0, Math.Abs(RewardScore)).Select(_ => combat.CreateCard(canonical, Owner));
        CardAddPreview.Show(await CardPileCmd.AddGeneratedCardsToCombat(cards.ToArray(), PileType.Draw, Owner, CardPilePosition.Random),
            2f, CardPreviewStyle.MessyLayout);
    }
}

internal static class AnthonyRewardTracking
{
    private sealed class RewardScore
    {
        public int Applied { get; set; }
        public DivineAnthony[]? Relics { get; set; }
    }

    private static readonly ConditionalWeakTable<Reward, RewardScore> Counted = new();

    private static void Count(Reward reward, int score)
    {
        var state = Counted.GetValue(reward, _ => new RewardScore());
        if (state.Applied == score || state.Applied == 1) return;

        // A remote skip can arrive while a taken card is still settling.
        state.Relics ??= reward.Player.Relics.OfType<DivineAnthony>().Where(relic => !relic.IsMelted).ToArray();
        int adjustment = score - state.Applied;
        state.Applied = score;
        foreach (var relic in state.Relics)
            relic.Record(adjustment);
    }

    [HarmonyPatch(typeof(CardReward), "OnSelect")]
    private static class CardTaken
    {
        private static void Prefix(CardReward __instance, out int __state)
            => __state = __instance.Player.RunState.CurrentMapPointHistoryEntry?.GetEntry(__instance.Player.NetId).CardChoices.Count ?? 0;

        private static void Postfix(CardReward __instance, int __state, ref Task<bool> __result)
            => __result = RecordSelection(__instance, __state, __result);

        private static async Task<bool> RecordSelection(CardReward reward, int before, Task<bool> selection)
        {
            var choices = reward.Player.RunState.CurrentMapPointHistoryEntry?.GetEntry(reward.Player.NetId).CardChoices;
            bool completed = await selection;
            if (choices?.Skip(before).Any(choice => choice.wasPicked) == true)
                Count(reward, 1);
            return completed;
        }
    }

    [HarmonyPatch(typeof(SpecialCardReward), "OnSelect")]
    private static class SpecialCardTaken
    {
        private static void Postfix(SpecialCardReward __instance, ref Task<bool> __result)
            => __result = RecordSelection(__instance, __result);

        private static async Task<bool> RecordSelection(SpecialCardReward reward, Task<bool> selection)
        {
            bool completed = await selection;
            if (completed) Count(reward, 1);
            return completed;
        }
    }

    [HarmonyPatch]
    private static class CardSkipped
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(CardReward), nameof(CardReward.OnSkipped));
            yield return AccessTools.DeclaredMethod(typeof(SpecialCardReward), nameof(SpecialCardReward.OnSkipped));
        }

        private static void Postfix(Reward __instance) => Count(__instance, -1);
    }
}

[Pool(typeof(NecrobinderRelicPool))]
public sealed class SuperNecrobinder : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    protected override bool IsAllowedInternal(IRunState run) => run.Players.Count > 1;
    public override List<(string, string)> Localization => new RelicLoc("假如我是超级骨妹？！",
        "[gold]仅限多人。[/gold]每个玩家回合开始时，所有玩家[gold]召唤[/gold][blue]1[/blue]。", "一起召唤。");

    public override async Task BeforeSideTurnStart(PlayerChoiceContext context, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side != CombatSide.Player || combatState.Players.Count <= 1) return;

        foreach (var player in combatState.Players.Where(player => player.Creature.IsAlive))
            await OstyCmd.Summon(context, player, 1, this);
    }
}

public sealed class StudyApp : FriendRelic
{
    protected override string Art => "xuexitong";
    public override RelicRarity Rarity => RelicRarity.Rare;
    public override bool HasUponPickupEffect => true;
    [SavedProperty] public bool HomeworkAdded { get; set; }
    // Retain the previous save field to migrate previously generated copies' HP loss.
    [SavedProperty] public int HomeworkExtraHpLoss { get; set; }

    public override List<(string, string)> Localization => new RelicLoc("学习通",
        "拾取时，将一张带有[gold]蛇行[/gold]附魔的[gold]作业[/gold]加入你的[gold]牌组[/gold]。", "请按时提交。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Homework>()];

    public override Task AfterObtained() => AddHomework();

    public override Task BeforeRoomEntered(AbstractRoom room)
        => HomeworkAdded ? Task.CompletedTask : AddHomework();

    private async Task AddHomework()
    {
        var card = Owner.RunState.CreateCard<Homework>(Owner);
        card.ExtraHpLoss = HomeworkExtraHpLoss;
        card.UpdateHpLoss();
        CardCmd.Enchant<Slither>(card, 1);
        var result = await CardPileCmd.Add(card, PileType.Deck);
        HomeworkAdded = result.success;
        CardAddPreview.Show(result, 2f);
    }
}
