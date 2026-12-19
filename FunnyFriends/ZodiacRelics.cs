using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Rewards;

namespace FunnyFriends;

public abstract class ZodiacRelic : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Rare;
}

public sealed class Libra : ZodiacRelic
{
    protected override string Art => "libra";
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("天秤座",
        "拾起时，删除较多一方的[gold]打击[/gold]或[gold]防御[/gold]，直到两者数量相等。优先删除未附魔的牌，其次是未升级的牌。剩余的打击和防御获得[gold]天秤[/gold]附魔（[gold]永恒[/gold]），替换原有附魔。", "保持平衡。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromEnchantment<LibraEnchantment>();

    public override async Task AfterObtained()
    {
        var basicCards = Owner.Deck.Cards.Where(card => card.IsBasicStrikeOrDefend).ToArray();
        var strikes = basicCards.Where(card => card.Tags.Contains(CardTag.Strike)).ToArray();
        var defends = basicCards.Where(card => card.Tags.Contains(CardTag.Defend)).ToArray();
        var surplus = strikes.Length > defends.Length ? strikes : defends;
        var removed = surplus.OrderBy(card => card.Enchantment is not null)
            .ThenBy(card => card.CurrentUpgradeLevel > 0)
            .Take(Math.Abs(strikes.Length - defends.Length)).ToArray();

        await CardPileCmd.RemoveFromDeck(removed);
        foreach (var card in basicCards.Except(removed))
        {
            if (card.Enchantment is LibraEnchantment) continue;
            if (card.Enchantment is not null)
            {
                // Clearing the slot does not reset effects already applied to the card.
                int upgradeLevel = card.CurrentUpgradeLevel;
                CardCmd.ClearEnchantment(card);
                card.DowngradeInternal();
                for (int i = 0; i < upgradeLevel; i++) card.UpgradeInternal();
                card.FinalizeUpgradeInternal();
            }
            CardCmd.Enchant<LibraEnchantment>(card, 1);
        }
    }
}

public sealed class LibraEnchantment : CustomEnchantmentModel
{
    protected override string CustomIconPath => "res://FunnyFriends/images/libra.png";
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromKeyword(CardKeyword.Eternal)];
    protected override void OnEnchant() => Card.AddKeyword(CardKeyword.Eternal);
}

public sealed class Capricorn : ZodiacRelic
{
    protected override string Art => "capricorn";
    public override bool HasUponPickupEffect => true;
    public override List<(string, string)> Localization => new RelicLoc("魔蝎座",
        "拾起时，最大生命值提升[blue]5[/blue]，获得[blue]50[/blue]金币、[blue]1[/blue]瓶随机药水和[blue]1[/blue]次[gold]卡牌奖励[/gold]，然后随机升级牌组中的[blue]1[/blue]张牌。", "稳步向上。");

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.CardReward)];

    public override async Task AfterObtained()
    {
        // Remote reward replication runs the pickup effect again on the other peer.
        var rng = new Rng(Owner, Id, (ulong)Owner.RunState.TotalFloor);
        await CreatureCmd.GainMaxHp(Owner.Creature, 5);
        await PlayerCmd.GainGold(50, Owner);
        var potion = PotionFactory.CreateRandomPotionOutOfCombat(Owner, rng);
        await PotionCmd.TryToProcure(potion.ToMutable(), Owner);
        var options = CardCreationOptions.ForNonCombatWithUniformOdds([Owner.Character.CardPool]).WithRngOverride(rng);
        await RewardsCmd.OfferCustom(Owner, [new CardReward(options, 3, Owner)]);
        var eligible = Owner.Deck.Cards.Where(candidate => candidate.IsUpgradable).ToArray();
        if (eligible.Length > 0) CardCmd.Upgrade(rng.NextItem(eligible)!);
    }
}

public sealed class ZodiacWheel : FriendRelic
{
    private bool _spent;
    private bool _grantedOnThisInstance;
    private int _pickupAct = -1;

    protected override string Art => "zodiac-wheel";
    public override RelicRarity Rarity => RelicRarity.Rare;
    public override bool HasUponPickupEffect => true;
    public override bool IsUsedUp => Spent;
    public override List<(string, string)> Localization => new RelicLoc("黄道十二宫",
        "进入下一幕时，获得[blue]2[/blue]件随机的星座遗物。如果在第三幕拾取，则立即获得[blue]1[/blue]件。结算后禁用此遗物。", "周而复始。");

    [SavedProperty]
    public int PickupAct
    {
        get => _pickupAct;
        set => _pickupAct = value;
    }

    [SavedProperty]
    public bool Spent
    {
        get => _spent;
        set
        {
            _spent = value;
            Status = value ? RelicStatus.Disabled : RelicStatus.Normal;
        }
    }

    public override Task AfterObtained()
    {
        PickupAct = Owner.RunState.CurrentActIndex;
        // The reward message can carry the spent state from the player who picked it up.
        return PickupAct == 2 ? Grant(1) : Task.CompletedTask;
    }

    public override Task AfterActEntered()
        => !Spent && Owner.RunState.CurrentActIndex > PickupAct ? Grant(2) : Task.CompletedTask;

    private async Task Grant(int count)
    {
        if (_grantedOnThisInstance) return;
        _grantedOnThisInstance = true;
        Flash();
        var choices = ModelDb.RelicPool<SharedRelicPool>().AllRelics.OfType<ZodiacRelic>()
            .Where(relic => Owner.Relics.All(owned => owned.Id != relic.Id) && relic.IsAllowed(Owner.RunState))
            .OrderBy(relic => relic.Id.Entry, StringComparer.Ordinal).ToList();
        var rng = new Rng(Owner, Id, (ulong)Owner.RunState.TotalFloor);
        for (int i = 0; i < count && choices.Count > 0; i++)
        {
            var relic = rng.NextItem(choices)!;
            choices.Remove(relic);
            await RelicCmd.Obtain(relic.ToMutable(), Owner);
        }
        Spent = true;
    }
}

public sealed class Pisces : ZodiacRelic
{
    protected override string Art => "pisces";
    public override List<(string, string)> Localization => new RelicLoc("双鱼座",
        "在你的回合中，每打出[blue]1[/blue]张攻击牌，获得[blue]1[/blue]点临时[gold]力量[/gold]。", "随流而行。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<StrengthPower>()];

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Player != Owner || cardPlay.Card.Type != CardType.Attack
            || Owner.PlayerCombatState?.Phase is not (PlayerTurnPhase.AutoPrePlay or PlayerTurnPhase.Play or PlayerTurnPhase.AutoPostPlay)
            || !CombatManager.Instance.IsInProgress) return;

        Flash();
        await PowerCmd.Apply<PiscesStrengthPower>(choiceContext, Owner.Creature, 1, Owner.Creature, cardPlay.Card);
    }
}

public sealed class PiscesStrengthPower : TemporaryStrengthPower
{
    public override AbstractModel OriginModel => ModelDb.Relic<Pisces>();
}

public sealed class Aquarius : ZodiacRelic
{
    protected override string Art => "aquarius";
    public override List<(string, string)> Localization => new RelicLoc("宝瓶座",
        "使用药水后，有[blue]50%[/blue]概率获得[blue]1[/blue]瓶随机药水。", "瓶中总有余量。");

    public override async Task AfterPotionUsed(PotionModel potion, Creature? target)
    {
        if (potion.Owner != Owner) return;
        var rng = NextRng();
        if (rng.NextInt(2) != 0) return;

        var replacement = Owner.Creature.CombatState is not null
            ? PotionFactory.CreateRandomPotionInCombat(Owner, rng)
            : PotionFactory.CreateRandomPotionOutOfCombat(Owner, rng);
        if ((await PotionCmd.TryToProcure(replacement.ToMutable(), Owner)).success) Flash();
    }
}

public sealed class Taurus : ZodiacRelic
{
    private bool _playedAttack;
    private bool _doubleNextTurn;
    private bool _doubleThisTurn;

    protected override string Art => "taurus";
    public override List<(string, string)> Localization => new RelicLoc("金牛座",
        "如果你在本回合没有打出任何攻击牌，则下个自己的回合攻击伤害翻倍。", "蓄势待发。");

    public override Task BeforeCombatStart()
    {
        _playedAttack = _doubleNextTurn = _doubleThisTurn = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner.Creature)) return Task.CompletedTask;

        _playedAttack = false;
        _doubleThisTurn = _doubleNextTurn;
        _doubleNextTurn = false;
        Status = _doubleThisTurn ? RelicStatus.Active : RelicStatus.Normal;
        if (_doubleThisTurn) Flash();
        return Task.CompletedTask;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Player == Owner && cardPlay.Card.Type == CardType.Attack
            && Owner.PlayerCombatState is { Phase: not PlayerTurnPhase.None })
            _playedAttack = true;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner.Creature)) return Task.CompletedTask;

        _doubleNextTurn = !_playedAttack;
        _doubleThisTurn = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom room) => BeforeCombatStart();

    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => _doubleThisTurn && props.IsPoweredAttack() && dealer is not null
            && (dealer == Owner.Creature || dealer == Owner.Osty) ? 2 : 1;
}

public sealed class Virgo : ZodiacRelic
{
    private const int RewardLimit = 3;
    private int _rewardsModified;

    protected override string Art => "virgo";
    public override List<(string, string)> Localization => new RelicLoc("室女座",
        "接下来[blue]3[/blue]次卡牌奖励中，每张可以附魔的未附魔卡牌都会获得一种随机附魔。", "细心雕琢。");
    public override bool ShowCounter => !IsUsedUp;
    public override bool IsUsedUp => RewardsModified >= RewardLimit;
    public override int DisplayAmount => RewardLimit - RewardsModified;

    [SavedProperty]
    public int RewardsModified
    {
        get => _rewardsModified;
        set
        {
            _rewardsModified = value;
            Status = IsUsedUp ? RelicStatus.Disabled : RelicStatus.Normal;
            InvokeDisplayAmountChanged();
        }
    }

    public override bool TryModifyCardRewardOptionsLate(Player player, List<CardCreationResult> cardRewards, CardCreationOptions options)
    {
        if (player != Owner || cardRewards.Count == 0 || VirgoRewardScope.Current is not { } reward
            || !options.Flags.HasFlag(CardCreationFlags.IsCardReward)) return false;

        if (!VirgoRewardScope.Charges.TryGetValue(reward, out var charge))
        {
            if (IsUsedUp) return false;
            charge = new(this, RewardsModified + 1);
            VirgoRewardScope.Charges.Add(reward, charge);
            RewardsModified++;
        }
        if (charge.Relic != this) return false;

        var rng = new Rng(Owner, Id, (ulong)charge.Number);
        var pool = new EnchantmentModel[]
        {
            ModelDb.Enchantment<Adroit>(), ModelDb.Enchantment<Glam>(), ModelDb.Enchantment<Imbued>(),
            ModelDb.Enchantment<Instinct>(), ModelDb.Enchantment<Momentum>(), ModelDb.Enchantment<Nimble>(),
            ModelDb.Enchantment<Sharp>(), ModelDb.Enchantment<Steady>(), ModelDb.Enchantment<Swift>(),
            ModelDb.Enchantment<Vigorous>()
        };
        bool modified = false;
        foreach (var result in cardRewards)
        {
            if (result.Card.Enchantment is not null) continue;
            var compatible = pool.Where(enchantment => enchantment.CanEnchant(result.Card)).ToArray();
            if (compatible.Length == 0) continue;
            var card = player.RunState.CloneCard(result.Card);
            CardCmd.Enchant(rng.NextItem(compatible)!.ToMutable(), card, 1);
            result.ModifyCard(card, this);
            modified = true;
        }
        return modified;
    }
}

[HarmonyPatch(typeof(CardReward), nameof(CardReward.Populate))]
internal static class VirgoRewardScope
{
    internal sealed record Charge(Virgo Relic, int Number);

    [ThreadStatic]
    internal static CardReward? Current;
    internal static readonly ConditionalWeakTable<CardReward, Charge> Charges = new();

    private static void Prefix(CardReward __instance, out CardReward? __state)
    {
        __state = Current;
        Current = __instance;
    }

    private static void Finalizer(CardReward? __state) => Current = __state;
}

public sealed class Aries : ZodiacRelic
{
    protected override string Art => "aries";
    public override List<(string, string)> Localization => new RelicLoc("白羊座",
        "战斗中失去生命时，使你在战斗结束时获得等量[gold]金币[/gold]。", "以痛生财。");

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (CombatManager.Instance.IsInProgress && target == Owner.Creature && result.UnblockedDamage > 0)
        {
            Flash();
            await PowerCmd.Apply<RoyaltiesPower>(choiceContext, Owner.Creature, result.UnblockedDamage, Owner.Creature, null);
        }
    }
}

public sealed class Cancer : ZodiacRelic
{
    protected override string Art => "cancer";
    public override List<(string, string)> Localization => new RelicLoc("巨蟹座",
        "每当你以任何途径恢复生命时（获得最大生命值除外），额外获得[blue]1[/blue]点最大生命值。", "愈合生机。");
}

[HarmonyPatch(typeof(CreatureCmd))]
internal static class CancerHealHook
{
    private static readonly AsyncLocal<int> GainMaxHpDepth = new();

    [HarmonyPatch(nameof(CreatureCmd.GainMaxHp))]
    [HarmonyPrefix]
    private static void BeforeGainMaxHp(out int __state)
    {
        __state = GainMaxHpDepth.Value;
        GainMaxHpDepth.Value = __state + 1;
    }

    [HarmonyPatch(nameof(CreatureCmd.GainMaxHp))]
    [HarmonyFinalizer]
    private static void AfterGainMaxHp(int __state) => GainMaxHpDepth.Value = __state;

    [HarmonyPatch(nameof(CreatureCmd.Heal))]
    [HarmonyPrefix]
    private static void BeforeHeal(out bool __state) => __state = GainMaxHpDepth.Value > 0;

    [HarmonyPatch(nameof(CreatureCmd.Heal))]
    [HarmonyPostfix]
    private static void AfterHeal(Creature creature, decimal amount, bool __state, ref Task __result)
    {
        if (__state || amount <= 0m || creature.Player is null) return;
        __result = GrantMaxHp(__result, creature);
    }

    private static async Task GrantMaxHp(Task healTask, Creature creature)
    {
        await healTask;
        if (creature.Player is not { } player || creature.IsDead) return;

        foreach (var relic in player.Relics.OfType<Cancer>().Where(relic => !relic.IsMelted).ToArray())
        {
            relic.Flash();
            await CreatureCmd.GainMaxHp(creature, 1m);
        }
    }
}
