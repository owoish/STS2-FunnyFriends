using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

[Pool(typeof(EventRelicPool))]
public abstract class PigRelic : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Event;

    public override bool TryModifyRestSiteOptions(Player player, ICollection<RestSiteOption> options)
    {
        if (player != Owner)
            return false;

        if (options.OfType<PigTransformRestSiteOption>().Any())
            return false;

        options.Add(new PigTransformRestSiteOption(player));
        return true;
    }
}

public sealed class PigTransformRestSiteOption : RestSiteOption
{
    internal const string PigIconPath = "res://FunnyFriends/images/piggy.png";
    public override string OptionId => "PIG_TRANSFORM";
    public override IEnumerable<string> AssetPaths => [PigIconPath];

    public PigTransformRestSiteOption(Player owner) : base(owner) { }

    public override async Task<bool> OnSelect()
    {
        var ownedPigs = Owner.Relics.OfType<PigRelic>().ToList();
        if (ownedPigs.Count == 0)
            return false;

        var allPigs = ModelDb.RelicPool<EventRelicPool>().AllRelics
            .OfType<PigRelic>()
            .OrderBy(r => r.Id.Entry, StringComparer.Ordinal)
            .ToList();
        if (allPigs.Count == 0)
            return false;

        var rng = new Rng(Owner, ownedPigs[0].Id, (ulong)Owner.RunState.TotalFloor ^ 0x5049475452414E53UL);
        var chosenIds = new HashSet<ModelId>();

        foreach (var oldPig in ownedPigs)
        {
            var candidates = allPigs
                .Where(r => r.Id != oldPig.Id && !chosenIds.Contains(r.Id))
                .ToList();
            if (candidates.Count == 0)
                candidates = allPigs.Where(r => r.Id != oldPig.Id).ToList();
            if (candidates.Count == 0)
                candidates = allPigs;

            var picked = rng.NextItem(candidates)!;
            chosenIds.Add(picked.Id);
            await RelicCmd.Replace(oldPig, picked.ToMutable());
        }

        return true;
    }

    public override Task DoRemotePostSelectVfx()
    {
        if (TestMode.IsOff && NRestSiteRoom.Instance is { } room)
        {
            var ch = room.Characters.FirstOrDefault(c => c.Player == Owner);
            var vfx = NRelicFlashVfx.Create(ModelDb.Relic<Piggy>());
            if (ch != null && vfx != null)
            {
                ch.AddChildSafely(vfx);
                vfx.Position = Vector2.Zero;
            }
        }
        return Task.CompletedTask;
    }
}

[HarmonyPatch(typeof(RestSiteOption), nameof(RestSiteOption.Icon), MethodType.Getter)]
internal static class PigTransformRestSiteIconPatch
{
    private static bool Prefix(RestSiteOption __instance, ref Texture2D __result)
    {
        if (__instance is not PigTransformRestSiteOption)
            return true;

        if (ResourceLoader.Exists(PigTransformRestSiteOption.PigIconPath))
        {
            __result = ResourceLoader.Load<Texture2D>(PigTransformRestSiteOption.PigIconPath);
            return false;
        }
        return true;
    }
}

// 1. 0分笨猪
public sealed class PigZeroScore : PigRelic
{
    protected override string Art => "pig_zero_score";
    public override List<(string, string)> Localization => new RelicLoc(
        "0分笨猪",
        "每当你打出耗能为[blue]0[/blue]的牌时，获得[blue]2[/blue]点[gold]格挡[/gold]；每场战斗第[blue]1[/blue]回合少抽[blue]1[/blue]张牌。可以在休息处进行[gold]猪变化[/gold]。",
        "卷子全红，脑袋空空。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];

    public override decimal ModifyHandDraw(Player player, decimal count)
        => player == Owner && player.PlayerCombatState?.TurnNumber == 1 ? Math.Max(0m, count - 1m) : count;

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner != Owner || cardPlay.Resources.EnergyValue != 0)
            return;

        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, 2m, ValueProp.Unpowered, null);
    }
}

// 2. 叉烧…
public sealed class PigCharSiu : PigRelic
{
    protected override string Art => "pig_char_siu";
    public override List<(string, string)> Localization => new RelicLoc(
        "叉烧…",
        "每场战斗第[blue]1[/blue]回合开始时失去[blue]2[/blue]点生命；每场战斗胜利后恢复[blue]8[/blue]点生命。可以在休息处进行[gold]猪变化[/gold]。",
        "蜜汁焦香，令人落泪。");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        Flash();
        await CreatureCmd.Damage(context, Owner.Creature, 2m, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
    }

    public override async Task AfterCombatVictory(CombatRoom room)
    {
        if (Owner.Creature.IsDead)
            return;

        Flash();
        await CreatureCmd.Heal(Owner.Creature, 8m);
    }
}

// 3. 移动猪厂
public sealed class PigFactory : PigRelic
{
    protected override string Art => "pig_factory";
    public override List<(string, string)> Localization => new RelicLoc(
        "移动猪厂",
        "每[blue]3[/blue]个自己的回合开始时，将[blue]1[/blue]张随机攻击牌加入手牌，其本回合耗能变为[blue]0[/blue]。可以在休息处进行[gold]猪变化[/gold]。",
        "全自动流水线，包您满意。");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState is not { } pcs || pcs.TurnNumber <= 0 || pcs.TurnNumber % 3 != 0)
            return;

        var pool = Owner.Character.CardPool.AllCards
            .Where(c => c.Type == CardType.Attack && c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare)
            .OrderBy(c => c.Id.Entry, StringComparer.Ordinal)
            .ToList();
        if (pool.Count == 0)
            return;

        var rng = new Rng(Owner, Id, ((ulong)Owner.RunState.TotalFloor << 12) ^ (ulong)pcs.TurnNumber);
        var card = Owner.Creature.CombatState!.CreateCard(rng.NextItem(pool)!, Owner);
        card.EnergyCost.SetThisTurn(0, reduceOnly: true);
        Flash();
        await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, Owner);
    }
}

// 4. 织猪侠
public sealed class PigSpider : PigRelic
{
    protected override string Art => "pig_spider";
    public override List<(string, string)> Localization => new RelicLoc(
        "织猪侠",
        "战斗开始时，给予所有敌人[blue]2[/blue]层[gold]虚弱[/gold]和[blue]2[/blue]层[gold]易伤[/gold]，但你也获得[blue]1[/blue]层[gold]虚弱[/gold]。可以在休息处进行[gold]猪变化[/gold]。",
        "能力越大，猪瘾越大。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromPower<WeakPower>(), HoverTipFactory.FromPower<VulnerablePower>()];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        Flash();
        foreach (var enemy in Owner.Creature.CombatState!.HittableEnemies.ToList())
        {
            await PowerCmd.Apply<WeakPower>(context, enemy, 2m, Owner.Creature, null);
            await PowerCmd.Apply<VulnerablePower>(context, enemy, 2m, Owner.Creature, null);
        }
        await PowerCmd.Apply<WeakPower>(context, Owner.Creature, 1m, Owner.Creature, null);
    }
}

// 5. 抽搐猪
public sealed class PigTwitch : PigRelic
{
    private int _procsThisTurn;
    private int _drawRolls;

    protected override string Art => "pig_twitch";
    public override List<(string, string)> Localization => new RelicLoc(
        "抽搐猪",
        "每当你抽牌时，有[blue]15%[/blue]概率额外抽[blue]1[/blue]张牌，每回合最多触发[blue]3[/blue]次。可以在休息处进行[gold]猪变化[/gold]。",
        "抖得停不下来了！");

    public override Task BeforeCombatStart()
    {
        _procsThisTurn = 0;
        _drawRolls = 0;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == Owner.Creature.Side && participants.Contains(Owner.Creature))
            _procsThisTurn = 0;
        return Task.CompletedTask;
    }

    public override async Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (card.Owner != Owner || _procsThisTurn >= 3)
            return;

        var rng = new Rng(Owner, Id, ((ulong)Owner.RunState.TotalFloor << 16) ^ (ulong)(++_drawRolls));
        if (rng.NextFloat() < 0.15f)
        {
            _procsThisTurn++;
            Flash();
            await CardPileCmd.Draw(choiceContext, 1, Owner);
        }
    }
}

// 6. ⑨猪猪
public sealed class PigCirno : PigRelic
{
    private int _cardsPlayedThisTurn;

    protected override string Art => "pig_cirno";
    public override bool ShowCounter => CombatManager.Instance.IsInProgress;
    public override int DisplayAmount => _cardsPlayedThisTurn;
    public override List<(string, string)> Localization => new RelicLoc(
        "⑨猪猪",
        "每当你在一回合内恰好打出第[blue]9[/blue]张牌时，对所有敌人造成[blue]29[/blue]点伤害并获得[blue]9[/blue]点[gold]格挡[/gold]。可以在休息处进行[gold]猪变化[/gold]。",
        "老子最强！（指算数）");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];

    public override Task BeforeCombatStart()
    {
        _cardsPlayedThisTurn = 0;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == Owner.Creature.Side && participants.Contains(Owner.Creature))
        {
            _cardsPlayedThisTurn = 0;
            InvokeDisplayAmountChanged();
        }
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner != Owner)
            return;

        _cardsPlayedThisTurn++;
        InvokeDisplayAmountChanged();
        if (_cardsPlayedThisTurn == 9)
        {
            Flash();
            var enemies = Owner.Creature.CombatState!.HittableEnemies.ToList();
            if (enemies.Count > 0)
                await CreatureCmd.Damage(choiceContext, enemies, 29m, ValueProp.Unpowered, Owner.Creature);
            await CreatureCmd.GainBlock(Owner.Creature, 9m, ValueProp.Unpowered, null);
        }
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _cardsPlayedThisTurn = 0;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }
}

// 7. 大胃袋
public sealed class PigBigStomach : PigRelic
{
    protected override string Art => "pig_big_stomach";
    public override List<(string, string)> Localization => new RelicLoc(
        "大胃袋",
        "每当你使用药水时，恢复[blue]10[/blue]点生命，若在战斗中则额外抽[blue]2[/blue]张牌。可以在休息处进行[gold]猪变化[/gold]。",
        "炫完这瓶还有下一瓶。");

    public override async Task AfterPotionUsed(PotionModel potion, Creature? target)
    {
        if (potion.Owner != Owner || Owner.Creature.IsDead)
            return;

        Flash();
        await CreatureCmd.Heal(Owner.Creature, 10m);
        if (CombatManager.Instance.IsInProgress)
            await CardPileCmd.Draw(new ThrowingPlayerChoiceContext(), 2, Owner);
    }
}

// 8. 你这吃白饭的猪
public sealed class PigFreeload : PigRelic
{
    protected override string Art => "pig_freeload";
    public override List<(string, string)> Localization => new RelicLoc(
        "你这吃白饭的猪",
        "你的回合开始时获得[blue]1[/blue]点[gold]能量[/gold]；回合结束时若仍有未用完的[gold]能量[/gold]，失去[blue]3[/blue]点生命。可以在休息处进行[gold]猪变化[/gold]。",
        "不吃完饭碗里的能量就挨揍。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Energy)];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner)
            return;

        Flash();
        await PlayerCmd.GainEnergy(1m, Owner);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != Owner.Creature.Side || !participants.Contains(Owner.Creature))
            return;

        if ((Owner.PlayerCombatState?.Energy ?? 0) > 0)
        {
            Flash();
            await CreatureCmd.Damage(choiceContext, Owner.Creature, 3m, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
        }
    }
}

// 9. 挡路猪
public sealed class PigBlocker : PigRelic
{
    private bool _playedAttackThisTurn;

    protected override string Art => "pig_blocker";
    public override List<(string, string)> Localization => new RelicLoc(
        "挡路猪",
        "回合结束时，若你本回合未打出任何攻击牌，获得[blue]14[/blue]点[gold]格挡[/gold]。可以在休息处进行[gold]猪变化[/gold]。",
        "往过道中间一躺，谁也别想过。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];

    public override Task BeforeCombatStart()
    {
        _playedAttackThisTurn = false;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == Owner.Creature.Side && participants.Contains(Owner.Creature))
        {
            _playedAttackThisTurn = false;
            Status = RelicStatus.Active;
        }
        return Task.CompletedTask;
    }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner == Owner && cardPlay.Card.Type == CardType.Attack)
        {
            _playedAttackThisTurn = true;
            Status = RelicStatus.Normal;
        }
        return Task.CompletedTask;
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != Owner.Creature.Side || !participants.Contains(Owner.Creature) || _playedAttackThisTurn)
            return;

        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, 14m, ValueProp.Unpowered, null);
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _playedAttackThisTurn = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

// 10. 苯猪
public sealed class PigBenzene : PigRelic
{
    protected override string Art => "pig_benzene";
    public override List<(string, string)> Localization => new RelicLoc(
        "苯猪",
        "战斗开始时，给予所有敌人[blue]6[/blue]层[gold]中毒[/gold]，同时给予自己[blue]1[/blue]层[gold]中毒[/gold]。可以在休息处进行[gold]猪变化[/gold]。",
        "六元环芳香烃，闻起来有点上头。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<PoisonPower>()];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        Flash();
        foreach (var enemy in Owner.Creature.CombatState!.HittableEnemies.ToList())
            await PowerCmd.Apply<PoisonPower>(context, enemy, 6m, Owner.Creature, null);
        await PowerCmd.Apply<PoisonPower>(context, Owner.Creature, 1m, Owner.Creature, null);
    }
}

// 11. 不接电话猪
public sealed class PigNoAnswer : PigRelic
{
    private bool _usedThisCombat;

    protected override string Art => "pig_no_answer";
    public override List<(string, string)> Localization => new RelicLoc(
        "不接电话猪",
        "每场战斗中，你受到的第[blue]1[/blue]次来自敌人的攻击伤害降低至[blue]1[/blue]。可以在休息处进行[gold]猪变化[/gold]。",
        "您拨打的猪猪已关机。");

    public override Task BeforeCombatStart()
    {
        _usedThisCombat = false;
        Status = RelicStatus.Active;
        return Task.CompletedTask;
    }

    public override decimal ModifyDamageCap(Creature? target, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (!_usedThisCombat && target == Owner.Creature && dealer is not null && dealer.IsEnemy && props.IsPoweredAttack())
            return 1m;
        return decimal.MaxValue;
    }

    public override Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (!_usedThisCombat && target == Owner.Creature && dealer is not null && dealer.IsEnemy && props.IsPoweredAttack() && result.TotalDamage > 0)
        {
            _usedThisCombat = true;
            Status = RelicStatus.Normal;
            Flash();
        }
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _usedThisCombat = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

// 12. 404猪
public sealed class Pig404 : PigRelic
{
    protected override string Art => "pig_404";
    public override List<(string, string)> Localization => new RelicLoc(
        "404猪",
        "每场战斗第[blue]4[/blue]回合开始时，所有敌人失去[blue]40[/blue]点生命；其他回合你的攻击伤害降低[blue]1[/blue]。可以在休息处进行[gold]猪变化[/gold]。",
        "Not Found，但伤害到了。");

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (dealer == Owner.Creature && props.IsPoweredAttack() && Owner.PlayerCombatState?.TurnNumber != 4)
            return -1m;
        return 0m;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 4)
            return;

        Flash();
        var enemies = Owner.Creature.CombatState!.HittableEnemies.ToList();
        if (enemies.Count > 0)
            await CreatureCmd.Damage(context, enemies, 40m, ValueProp.Unblockable | ValueProp.Unpowered, Owner.Creature);
    }
}

// 13. +1猪
public sealed class PigPlusOne : PigRelic
{
    protected override string Art => "pig_plus_one";
    public override List<(string, string)> Localization => new RelicLoc(
        "+1猪",
        "你的攻击伤害[blue]+1[/blue]，从卡牌获得的[gold]格挡[/gold][blue]+1[/blue]；第[blue]1[/blue]回合开始时获得[blue]1[/blue]点[gold]能量[/gold]并抽[blue]1[/blue]张牌。可以在休息处进行[gold]猪变化[/gold]。",
        "+1，复读机启动。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block), HoverTipFactory.Static(StaticHoverTip.Energy)];

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
        => dealer == Owner.Creature && props.IsPoweredAttack() ? 1m : 0m;

    public override decimal ModifyBlockAdditive(Creature target, decimal block, ValueProp props, CardModel? cardSource, CardPlay? cardPlay)
        => target == Owner.Creature && cardSource is not null ? 1m : 0m;

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        Flash();
        await PlayerCmd.GainEnergy(1m, Owner);
        await CardPileCmd.Draw(context, 1, Owner);
    }
}

// 14. 500吨小猪对地冲击
public sealed class Pig500Ton : PigRelic
{
    protected override string Art => "pig_500ton";
    public override List<(string, string)> Localization => new RelicLoc(
        "500吨小猪对地冲击",
        "战斗开始时，对所有敌人造成[blue]25[/blue]点无视[gold]格挡[/gold]的伤害，但第[blue]1[/blue]回合开始时失去[blue]1[/blue]点[gold]能量[/gold]。可以在休息处进行[gold]猪变化[/gold]。",
        "空投重磅猪猪，请勿站在落点下方。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Energy)];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        Flash();
        var enemies = Owner.Creature.CombatState!.HittableEnemies.ToList();
        if (enemies.Count > 0)
            await CreatureCmd.Damage(context, enemies, 25m, ValueProp.Unblockable | ValueProp.Unpowered, Owner.Creature);
        await PlayerCmd.LoseEnergy(1m, Owner);
    }
}

// 15. 超级赛亚猪
public sealed class PigSuperSaiyan : PigRelic
{
    private int _hpLostThisCombat;
    private bool _transformed;

    protected override string Art => "pig_super_saiyan";
    public override bool ShowCounter => CombatManager.Instance.IsInProgress && !_transformed;
    public override int DisplayAmount => Math.Max(0, 15 - _hpLostThisCombat);
    public override List<(string, string)> Localization => new RelicLoc(
        "超级赛亚猪",
        "每场战斗累计失去至少[blue]15[/blue]点生命后，获得[blue]4[/blue]点[gold]力量[/gold]与[blue]2[/blue]点[gold]敏捷[/gold]。每场战斗限一次。可以在休息处进行[gold]猪变化[/gold]。",
        "我生气了！！哼啊啊啊啊——");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromPower<StrengthPower>(), HoverTipFactory.FromPower<DexterityPower>()];

    public override Task BeforeCombatStart()
    {
        _hpLostThisCombat = 0;
        _transformed = false;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (_transformed || !CombatManager.Instance.IsInProgress || target != Owner.Creature || result.UnblockedDamage <= 0)
            return;

        _hpLostThisCombat += result.UnblockedDamage;
        InvokeDisplayAmountChanged();
        if (_hpLostThisCombat >= 15)
        {
            _transformed = true;
            Status = RelicStatus.Active;
            Flash();
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner.Creature, 4m, Owner.Creature, null);
            await PowerCmd.Apply<DexterityPower>(choiceContext, Owner.Creature, 2m, Owner.Creature, null);
        }
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _hpLostThisCombat = 0;
        _transformed = false;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }
}

// 16. 防爆猪
public sealed class PigBombProof : PigRelic
{
    protected override string Art => "pig_bomb_proof";
    public override List<(string, string)> Localization => new RelicLoc(
        "防爆猪",
        "每当你单次受到至少[blue]15[/blue]点未被格挡的伤害时，获得[blue]15[/blue]点[gold]格挡[/gold]并给予攻击者[blue]2[/blue]层[gold]易伤[/gold]。可以在休息处进行[gold]猪变化[/gold]。",
        "全套防爆服已穿戴完毕。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block), HoverTipFactory.FromPower<VulnerablePower>()];

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (!CombatManager.Instance.IsInProgress || target != Owner.Creature || result.UnblockedDamage < 15)
            return;

        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, 15m, ValueProp.Unpowered, null);
        if (dealer is not null && dealer.IsEnemy && dealer.IsAlive)
            await PowerCmd.Apply<VulnerablePower>(choiceContext, dealer, 2m, Owner.Creature, null);
    }
}

// 17. 猪熬夜
public sealed class PigStayUpLate : PigRelic
{
    protected override string Art => "pig_stay_up_late";
    public override List<(string, string)> Localization => new RelicLoc(
        "猪熬夜",
        "战斗第[blue]1[/blue]回合开始时获得[blue]2[/blue]点[gold]力量[/gold]和[blue]2[/blue]点[gold]能量[/gold]；从第[blue]4[/blue]回合起每回合开始失去[blue]3[/blue]点生命。可以在休息处进行[gold]猪变化[/gold]。",
        "再打一把就睡，真的。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromPower<StrengthPower>(), HoverTipFactory.Static(StaticHoverTip.Energy)];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState is not { } pcs)
            return;

        if (pcs.TurnNumber == 1)
        {
            Flash();
            await PowerCmd.Apply<StrengthPower>(context, Owner.Creature, 2m, Owner.Creature, null);
            await PlayerCmd.GainEnergy(2m, Owner);
        }
        else if (pcs.TurnNumber >= 4)
        {
            Flash();
            await CreatureCmd.Damage(context, Owner.Creature, 3m, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
        }
    }
}

// 18. 幽灵猪
public sealed class PigGhost : PigRelic
{
    protected override string Art => "pig_ghost";
    public override List<(string, string)> Localization => new RelicLoc(
        "幽灵猪",
        "每场战斗第[blue]2[/blue]回合开始时，获得[blue]1[/blue]层[gold]无实体[/gold]。可以在休息处进行[gold]猪变化[/gold]。",
        "飘在半空中的透明哼哼声。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<IntangiblePower>()];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 2)
            return;

        Flash();
        await PowerCmd.Apply<IntangiblePower>(context, Owner.Creature, 1m, Owner.Creature, null);
    }
}

// 19. 龟猪
public sealed class PigTurtle : PigRelic
{
    private int _carriedBlock;

    protected override string Art => "pig_turtle";
    public override List<(string, string)> Localization => new RelicLoc(
        "龟猪",
        "若你的[gold]格挡[/gold]在回合开始时被清空，改为保留其一半（向下取整）。可以在休息处进行[gold]猪变化[/gold]。",
        "缩进壳里，稳如老猪。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];

    public override Task BeforeCombatStart()
    {
        _carriedBlock = 0;
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == Owner.Creature.Side && participants.Contains(Owner.Creature))
            _carriedBlock = Owner.Creature.Block / 2;
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner)
            return;

        int restore = _carriedBlock;
        _carriedBlock = 0;
        if (restore > 0 && Owner.Creature.Block < restore)
        {
            Flash();
            await CreatureCmd.GainBlock(Owner.Creature, restore - Owner.Creature.Block, ValueProp.Unpowered, null);
        }
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _carriedBlock = 0;
        return Task.CompletedTask;
    }
}

// 20. 猪变圆
public sealed class PigRound : PigRelic
{
    protected override string Art => "pig_round";
    public override List<(string, string)> Localization => new RelicLoc(
        "猪变圆",
        "你的牌组中每有[blue]5[/blue]张牌，战斗开始时获得[blue]3[/blue]点[gold]格挡[/gold]和[blue]1[/blue]点[gold]敏捷[/gold]（敏捷上限[blue]3[/blue]点）。可以在休息处进行[gold]猪变化[/gold]。",
        "球体是自然界最稳定的形状。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block), HoverTipFactory.FromPower<DexterityPower>()];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        int stacks = Owner.Deck.Cards.Count / 5;
        if (stacks <= 0)
            return;

        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, stacks * 3m, ValueProp.Unpowered, null);
        int dex = Math.Min(3, stacks);
        if (dex > 0)
            await PowerCmd.Apply<DexterityPower>(context, Owner.Creature, dex, Owner.Creature, null);
    }
}
