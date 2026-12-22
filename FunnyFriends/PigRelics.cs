using Godot;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

[Pool(typeof(EventRelicPool))]
public abstract class PigRelic : FriendRelic
{
    private int _pigIconScalePercent;

    public override RelicRarity Rarity => RelicRarity.Event;

    // STS2 [SavedProperty] does not support float (System.Single); store percentage 75..125 as int.
    [SavedProperty]
    public int PigIconScalePercent
    {
        get => _pigIconScalePercent;
        set
        {
            AssertMutable();
            _pigIconScalePercent = value;
        }
    }

    public float PigIconScale => _pigIconScalePercent > 0 ? _pigIconScalePercent / 100f : 1f;

    public override Task AfterObtained()
    {
        EnsurePigIconScale();
        return Task.CompletedTask;
    }

    internal int ComputePigIconScalePercent()
    {
        if (Owner is null)
            return 100;

        int idx = -1;
        for (int i = 0; i < Owner.Relics.Count; i++)
        {
            if (ReferenceEquals(Owner.Relics[i], this))
            {
                idx = i;
                break;
            }
        }
        int count = Owner.Relics.Count;
        ulong salt = ((ulong)Owner.RunState.TotalFloor << 20)
            ^ ((ulong)(idx + 1) << 10)
            ^ (ulong)(count + 1)
            ^ 0x5049475343414C45UL;
        var rng = new Rng(Owner, Id, salt);
        return 75 + rng.NextInt(51); // 75..125 -> 0.75x..1.25x
    }

    internal void EnsurePigIconScale()
    {
        if (!IsMutable || _pigIconScalePercent > 0 || Owner is null)
            return;

        _pigIconScalePercent = ComputePigIconScalePercent();
    }

    public override bool TryModifyRestSiteOptions(Player player, ICollection<RestSiteOption> options)
    {
        if (player != Owner)
            return false;

        bool added = false;
        if (!options.OfType<PigTransformRestSiteOption>().Any())
        {
            options.Add(new PigTransformRestSiteOption(player));
            added = true;
        }
        if (!options.OfType<PigSplitRestSiteOption>().Any())
        {
            options.Add(new PigSplitRestSiteOption(player));
            added = true;
        }
        return added;
    }
}

[HarmonyPatch(typeof(NRelic), "Reload")]
internal static class PigRelicIconScalePatch
{
    private static void Postfix(NRelic __instance, RelicModel? ____model)
    {
        if (!__instance.IsNodeReady() || ____model is null)
            return;

        float scale = 1f;
        if (____model is PigRelic pig && pig.IsMutable)
        {
            int pct = pig.PigIconScalePercent > 0
                ? pig.PigIconScalePercent
                : pig.ComputePigIconScalePercent();
            scale = pct / 100f;
        }

        // Scale the NRelic container rather than NRelic.Icon so holder hover/obtain tweens
        // (which tween Icon.scale to 1.25 / 1.0) compose multiplicatively instead of resetting the size.
        Vector2 size = __instance.Size;
        if (size == Vector2.Zero && __instance.Icon is not null)
            size = __instance.Icon.Size;
        __instance.PivotOffset = size * 0.5f;
        __instance.Scale = new Vector2(scale, scale);
    }
}

public sealed class PigTransformRestSiteOption : CustomRestSiteOption
{
    internal const string PigIconPath = "res://FunnyFriends/images/piggy.png";
    public override string OptionId => "PIG_TRANSFORM";
    public override string CustomIconPath => PigIconPath;
    public override IEnumerable<string> AssetPaths => NRelicFlashVfx.AssetPaths.Append(PigIconPath);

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

        foreach (var oldPig in ownedPigs)
        {
            // Pig relics may duplicate; each pig independently transforms into a random other pig relic.
            var candidates = allPigs.Where(r => r.Id != oldPig.Id).ToList();
            if (candidates.Count == 0)
                candidates = allPigs;

            var picked = rng.NextItem(candidates)!;
            var replacement = (PigRelic)picked.ToMutable();
            await RelicCmd.Replace(oldPig, replacement);
            replacement.EnsurePigIconScale();
        }

        return true;
    }

    public override Task DoRemotePostSelectVfx()
    {
        if (TestMode.IsOff && NRestSiteRoom.Instance is { } room)
        {
            try
            {
                var ch = room.Characters.FirstOrDefault(c => c.Player == Owner);
                var vfx = NRelicFlashVfx.Create(ModelDb.Relic<Piggy>());
                if (ch != null && vfx != null)
                {
                    ch.AddChildSafely(vfx);
                    vfx.Position = Vector2.Zero;
                }
            }
            catch (Exception ex)
            {
                Main.Log.Warn($"PigTransform remote VFX failed: {ex.Message}");
            }
        }
        return Task.CompletedTask;
    }
}

public sealed class PigSplitRestSiteOption : CustomRestSiteOption
{
    public override string OptionId => "PIG_SPLIT";
    public override string CustomIconPath => PigTransformRestSiteOption.PigIconPath;
    public override IEnumerable<string> AssetPaths => NRelicFlashVfx.AssetPaths.Append(PigTransformRestSiteOption.PigIconPath);

    public PigSplitRestSiteOption(Player owner) : base(owner) { }

    public override async Task<bool> OnSelect()
    {
        if (!Owner.Relics.OfType<PigRelic>().Any())
            return false;

        int count = 1;
        if (Owner.Relics.OfType<Pig404>().FirstOrDefault() is { } pig404)
        {
            pig404.Flash();
            count += 1;
        }

        for (int i = 0; i < count; i++)
            await RelicCmd.Obtain<Piggy>(Owner);

        return true;
    }

    public override Task DoRemotePostSelectVfx()
    {
        if (TestMode.IsOff && NRestSiteRoom.Instance is { } room)
        {
            try
            {
                var ch = room.Characters.FirstOrDefault(c => c.Player == Owner);
                var vfx = NRelicFlashVfx.Create(ModelDb.Relic<Piggy>());
                if (ch != null && vfx != null)
                {
                    ch.AddChildSafely(vfx);
                    vfx.Position = Vector2.Zero;
                }
            }
            catch (Exception ex)
            {
                Main.Log.Warn($"PigSplit remote VFX failed: {ex.Message}");
            }
        }
        return Task.CompletedTask;
    }
}

// 1. 0分笨猪
public sealed class PigZeroScore : PigRelic
{
    private bool _triggeredThisTurn;

    protected override string Art => "pig_zero_score";
    public override List<(string, string)> Localization => new RelicLoc(
        "0分笨猪",
        "每回合首次打出耗能为[blue]0[/blue]的牌时，获得[blue]4[/blue]点[gold]格挡[/gold]。",
        "卷子全红，脑袋空空。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];

    public override Task BeforeCombatStart()
    {
        _triggeredThisTurn = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == Owner.Creature.Side && participants.Contains(Owner.Creature))
        {
            _triggeredThisTurn = false;
            Status = RelicStatus.Active;
        }
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (_triggeredThisTurn || cardPlay.Card.Owner != Owner || cardPlay.Resources.EnergyValue != 0)
            return;

        _triggeredThisTurn = true;
        Status = RelicStatus.Normal;
        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, 4m, ValueProp.Unpowered, null);
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _triggeredThisTurn = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

// 2. 叉烧…
public sealed class PigCharSiu : PigRelic
{
    private int _hpLostThisCombat;

    protected override string Art => "pig_char_siu";
    public override bool ShowCounter => CombatManager.Instance.IsInProgress;
    public override int DisplayAmount => _hpLostThisCombat;
    public override List<(string, string)> Localization => new RelicLoc(
        "叉烧…",
        "战斗结束后，如果你这场战斗失去的生命值超过[blue]20[/blue]点，回复[blue]5[/blue]点生命值。",
        "蜜汁焦香，令人落泪。");

    public override Task BeforeCombatStart()
    {
        _hpLostThisCombat = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (!CombatManager.Instance.IsInProgress || target != Owner.Creature || result.UnblockedDamage <= 0)
            return Task.CompletedTask;

        _hpLostThisCombat += result.UnblockedDamage;
        if (_hpLostThisCombat > 20)
            Status = RelicStatus.Active;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override async Task AfterCombatVictory(CombatRoom room)
    {
        bool shouldHeal = _hpLostThisCombat > 20 && !Owner.Creature.IsDead;
        _hpLostThisCombat = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        if (shouldHeal)
        {
            Flash();
            await CreatureCmd.Heal(Owner.Creature, 5m);
        }
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _hpLostThisCombat = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }
}

// 3. 移动猪厂
public sealed class PigFactory : PigRelic
{
    protected override string Art => "pig_factory";
    public override List<(string, string)> Localization => new RelicLoc(
        "移动猪厂",
        "每[blue]3[/blue]个自己的回合开始时，将[blue]1[/blue]张随机攻击牌加入手牌，其本回合耗能变为[blue]0[/blue]。",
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
        "战斗开始时，给予所有敌人[blue]2[/blue]层[gold]虚弱[/gold]和[blue]2[/blue]层[gold]易伤[/gold]，但你也获得[blue]1[/blue]层[gold]虚弱[/gold]。",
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
        "在你的回合内抽牌时，有[blue]15%[/blue]概率额外抽[blue]1[/blue]张牌，每回合最多触发[blue]3[/blue]次。",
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
        // Match SpeedsterPower: only trigger on in-turn draws (excluding start-of-turn hand draw).
        if (fromHandDraw || card.Owner != Owner || Owner.Creature.CombatState?.CurrentSide != Owner.Creature.Side || _procsThisTurn >= 3)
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
        "每当你在一回合内恰好打出第[blue]9[/blue]张牌时，对所有敌人造成[blue]29[/blue]点伤害并获得[blue]9[/blue]点[gold]格挡[/gold]。",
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
        "使用药水时，为你回复[blue]4[/blue]点生命值。",
        "炫完这瓶还有下一瓶。");

    public override async Task AfterPotionUsed(PotionModel potion, Creature? target)
    {
        if (potion.Owner != Owner || Owner.Creature.IsDead)
            return;

        Flash();
        await CreatureCmd.Heal(Owner.Creature, 4m);
    }
}

// 8. 你这吃白饭的猪
public sealed class PigFreeload : PigRelic
{
    protected override string Art => "pig_freeload";
    public override List<(string, string)> Localization => new RelicLoc(
        "你这吃白饭的猪",
        "你的回合开始时获得[blue]1[/blue]点[gold]能量[/gold]；回合结束时若仍有未用完的[gold]能量[/gold]，失去[blue]5[/blue]点生命。",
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
            await CreatureCmd.Damage(choiceContext, Owner.Creature, 5m, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
        }
    }
}

// 9. 挡路猪
public sealed class PigBlocker : PigRelic
{
    protected override string Art => "pig_blocker";
    public override List<(string, string)> Localization => new RelicLoc(
        "挡路猪",
        "哼哼！",
        "往过道中间一躺，谁也别想过。");
}

// 10. 苯猪
public sealed class PigBenzene : PigRelic
{
    protected override string Art => "pig_benzene";
    public override List<(string, string)> Localization => new RelicLoc(
        "苯猪",
        "战斗开始时，给予所有敌人[blue]6[/blue]层[gold]中毒[/gold]，同时给予自己[blue]1[/blue]层[gold]中毒[/gold]。",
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
    protected override string Art => "pig_no_answer";
    public override List<(string, string)> Localization => new RelicLoc(
        "不接电话猪",
        "回合开始的抽牌结束后，如果你的[gold]手牌[/gold]中只有单一类型的牌，则再抽[blue]2[/blue]张牌。",
        "您拨打的猪猪已关机。");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner)
            return;

        var hand = PileType.Hand.GetPile(Owner).Cards;
        if (hand.Count > 0 && hand.Select(c => c.Type).Distinct().Count() == 1)
        {
            Flash();
            await CardPileCmd.Draw(context, 2, Owner);
        }
    }
}

// 12. 404猪
public sealed class Pig404 : PigRelic
{
    protected override string Art => "pig_404";
    public override List<(string, string)> Localization => new RelicLoc(
        "404猪",
        "进行[gold]猪分裂[/gold]时，多获得[blue]1[/blue]头[gold]猪猪[/gold]（重复拥有只生效一次）。",
        "404：单头猪未找到，已自动补发一头。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [ModelDb.Relic<Piggy>().HoverTip];
}

// 13. +1猪
public sealed class PigPlusOne : PigRelic
{
    protected override string Art => "pig_plus_one";
    public override List<(string, string)> Localization => new RelicLoc(
        "+1猪",
        "战斗开始时，获得[blue]1[/blue]点[gold]力量[/gold]、[blue]1[/blue]点[gold]敏捷[/gold]、[blue]1[/blue]点[gold]能量[/gold]并抽[blue]1[/blue]张牌。",
        "+1，复读机启动。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.FromPower<StrengthPower>(), HoverTipFactory.FromPower<DexterityPower>(), HoverTipFactory.Static(StaticHoverTip.Energy)];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        Flash();
        await PowerCmd.Apply<StrengthPower>(context, Owner.Creature, 1m, Owner.Creature, null);
        await PowerCmd.Apply<DexterityPower>(context, Owner.Creature, 1m, Owner.Creature, null);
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
        "战斗开始时，对所有敌人造成[blue]3[/blue]点伤害。你每拥有一只[gold]猪遗物[/gold]，就额外造成[blue]3[/blue]点伤害。",
        "空投重磅猪猪，请勿站在落点下方。");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        int pigCount = Owner.Relics.OfType<PigRelic>().Count();
        decimal totalDamage = 3m + 3m * pigCount;
        var enemies = Owner.Creature.CombatState!.HittableEnemies.ToList();
        if (enemies.Count > 0)
        {
            Flash();
            await CreatureCmd.Damage(context, enemies, totalDamage, ValueProp.Unpowered, Owner.Creature);
        }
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
        "每场战斗累计失去至少[blue]15[/blue]点生命后，获得[blue]2[/blue]点[gold]力量[/gold]与[blue]1[/blue]点[gold]敏捷[/gold]。每场战斗限一次。",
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
            await PowerCmd.Apply<StrengthPower>(choiceContext, Owner.Creature, 2m, Owner.Creature, null);
            await PowerCmd.Apply<DexterityPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, null);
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
        "每当你单次受到至少[blue]15[/blue]点未被格挡的伤害时，获得[blue]15[/blue]点[gold]格挡[/gold]并给予攻击者[blue]2[/blue]层[gold]易伤[/gold]。",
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
        "从第[blue]3[/blue]回合开始，每回合开始时失去[blue]2[/blue]点生命并获得[blue]1[/blue]点[gold]能量[/gold]。",
        "再打一把就睡，真的。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Energy)];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState is not { } pcs || pcs.TurnNumber < 3)
            return;

        Flash();
        await CreatureCmd.Damage(context, Owner.Creature, 2m, ValueProp.Unblockable | ValueProp.Unpowered, null, null);
        if (!Owner.Creature.IsDead)
            await PlayerCmd.GainEnergy(1m, Owner);
    }
}

// 18. 幽灵猪
public sealed class PigGhost : PigRelic
{
    public const int TriggerTurns = 8;
    private int _turnsSeen;

    protected override string Art => "pig_ghost";
    public override bool ShowCounter => true;
    public override int DisplayAmount => TurnsSeen;
    public override List<(string, string)> Localization => new RelicLoc(
        "幽灵猪",
        "每[blue]8[/blue]回合，获得[blue]1[/blue]层[gold]无实体[/gold]。",
        "飘在半空中的透明哼哼声。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<IntangiblePower>()];

    [SavedProperty]
    public int TurnsSeen
    {
        get => _turnsSeen;
        set
        {
            AssertMutable();
            _turnsSeen = value;
            UpdateDisplay();
        }
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == Owner.Creature.Side && participants.Contains(Owner.Creature))
            TurnsSeen = (TurnsSeen + 1) % TriggerTurns;
        return Task.CompletedTask;
    }

    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == Owner && TurnsSeen == 0)
        {
            Flash();
            await PowerCmd.Apply<IntangiblePower>(choiceContext, Owner.Creature, 1m, Owner.Creature, null);
        }
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        UpdateDisplay();
        return Task.CompletedTask;
    }

    private void UpdateDisplay()
    {
        Status = (CombatManager.Instance.IsInProgress && TurnsSeen == TriggerTurns - 1)
            ? RelicStatus.Active
            : RelicStatus.Normal;
        InvokeDisplayAmountChanged();
    }
}

// 19. 龟猪
public sealed class PigTurtle : PigRelic
{
    private bool _triggeredThisCombat;
    private bool _retainNextTurnBlock;

    protected override string Art => "pig_turtle";
    public override List<(string, string)> Localization => new RelicLoc(
        "龟猪",
        "战斗中首次失去生命值时，获得[blue]15[/blue]点[gold]格挡[/gold]，且你的[gold]格挡[/gold]不会在下回合开始前被移除。",
        "缩进壳里，稳如老猪。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.Block)];

    public override Task BeforeCombatStart()
    {
        _triggeredThisCombat = false;
        _retainNextTurnBlock = false;
        Status = RelicStatus.Active;
        return Task.CompletedTask;
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (_triggeredThisCombat || !CombatManager.Instance.IsInProgress || target != Owner.Creature || result.UnblockedDamage <= 0)
            return;

        _triggeredThisCombat = true;
        _retainNextTurnBlock = true;
        Status = RelicStatus.Normal;
        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, 15m, ValueProp.Unpowered, null);
    }

    public override bool ShouldClearBlock(Creature creature)
    {
        if (creature == Owner.Creature && _retainNextTurnBlock)
            return false;
        return true;
    }

    public override Task AfterPreventingBlockClear(AbstractModel preventer, Creature creature)
    {
        if (preventer == this && creature == Owner.Creature)
            Flash();
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == Owner.Creature.Side && participants.Contains(Owner.Creature))
            _retainNextTurnBlock = false;
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _triggeredThisCombat = false;
        _retainNextTurnBlock = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
}

// 20. 猪变圆
public sealed class PigRound : PigRelic
{
    protected override string Art => "pig_round";
    public override List<(string, string)> Localization => new RelicLoc(
        "猪变圆",
        "你的牌组中每有[blue]15[/blue]张牌，战斗开始时获得[blue]3[/blue]点[gold]格挡[/gold]和[blue]1[/blue]点[gold]敏捷[/gold]（敏捷上限[blue]3[/blue]点）。",
        "球体是自然界最稳定的形状。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        [HoverTipFactory.Static(StaticHoverTip.Block), HoverTipFactory.FromPower<DexterityPower>()];

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || player.PlayerCombatState?.TurnNumber != 1)
            return;

        int stacks = Owner.Deck.Cards.Count / 15;
        if (stacks <= 0)
            return;

        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, stacks * 3m, ValueProp.Unpowered, null);
        int dex = Math.Min(3, stacks);
        if (dex > 0)
            await PowerCmd.Apply<DexterityPower>(context, Owner.Creature, dex, Owner.Creature, null);
    }
}
