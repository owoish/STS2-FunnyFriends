using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace FunnyFriends;

public sealed class CoconutFanatic : FriendRelic
{
    protected override string Art => "coconut";
    public override RelicRarity Rarity => RelicRarity.Rare;
    public override List<(string, string)> Localization => new RelicLoc("椰子狂热者",
        "当你生成一张攻击牌时，有[blue]25%[/blue]的概率将其替换为一张[gold]椰子[/gold]。", "椰子！");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<Coconut>()];

    internal bool RollReplacement() => NextRng().NextInt(4) == 0;
}

[Pool(typeof(TokenCardPool))]
public sealed class Coconut() : CustomCardModel(1, CardType.Attack, CardRarity.Token, TargetType.AnyEnemy)
{
    private const int Amount = 15;
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/coconut-card.tres";
    public override int MaxUpgradeLevel => 0;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(Amount, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
    [
        HoverTipFactory.FromPower<PoisonPower>(), HoverTipFactory.FromPower<DoomPower>(),
        HoverTipFactory.FromPower<CoconutTurnEndDamage>(), HoverTipFactory.FromPower<CoconutDelayedDamage>()
    ];
    public override List<(string, string)> Localization => new CardLoc("椰子",
        "造成{Damage:diff()}点伤害。\n"
        + "目标在你的回合结束时受到[blue]15[/blue]点伤害。\n"
        + "目标在其下回合开始时受到[blue]15[/blue]点伤害。\n"
        + "给予[blue]15[/blue]层[gold]中毒[/gold]。\n给予[blue]15[/blue]层[gold]灾厄[/gold]。\n"
        + "目标回复[blue]15[/blue]点生命值。\n目标获得[blue]15[/blue]点[gold]格挡[/gold]。");

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        if (play.Target is not { IsAlive: true } target) return;

        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play).Targeting(target)
            .WithHitFx("vfx/vfx_attack_blunt").Execute(context);
        if (!target.IsAlive) return;

        await PowerCmd.Apply<CoconutTurnEndDamage>(context, target, Amount, Owner.Creature, this);
        await PowerCmd.Apply<CoconutDelayedDamage>(context, target, Amount, Owner.Creature, this);
        await PowerCmd.Apply<PoisonPower>(context, target, Amount, Owner.Creature, this);
        await PowerCmd.Apply<DoomPower>(context, target, Amount, Owner.Creature, this);
        await CreatureCmd.Heal(target, Amount);
        await CreatureCmd.GainBlock(target, Amount, ValueProp.Unpowered, play);
    }
}

public abstract class CoconutScheduledDamage : FriendPower
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;
    public override string CustomPackedIconPath => "res://FunnyFriends/images/coconut.png";
    protected async Task DealDamage(PlayerChoiceContext context)
    {
        var target = Owner;
        var applier = Applier;
        var amount = Amount;
        await PowerCmd.Remove(this);
        if (target.IsAlive)
            await CreatureCmd.Damage(context, target, amount, ValueProp.Unpowered, applier, cardSource: null, cardPlay: null);
    }
}

public sealed class CoconutTurnEndDamage : CoconutScheduledDamage
{
    public override List<(string, string)> Localization => new PowerLoc("椰子回合末余击",
        "在施加者的回合结束时受到伤害。", "在施加者的回合结束时受到[blue]{Amount}[/blue]点伤害。");

    public override Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
        => side == CombatSide.Player && Applier is { } applier && participants.Contains(applier)
            ? DealDamage(context) : Task.CompletedTask;
}

public sealed class CoconutDelayedDamage : CoconutScheduledDamage
{
    public override List<(string, string)> Localization => new PowerLoc("椰子余击",
        "在下回合开始时受到伤害。", "在下回合开始时受到[blue]{Amount}[/blue]点伤害。");

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
        => participants.Contains(Owner) ? DealDamage(new ThrowingPlayerChoiceContext()) : Task.CompletedTask;
}

// Replace before the native add and generation hooks so previews, history, and pile positions
// refer to the Coconut. Keep a redirect for generators that also return their original card.
internal static class CoconutGeneration
{
    private static readonly ConditionalWeakTable<CardModel, Coconut> Replacements = new();

    private static CoconutFanatic? FindRelic(Player? creator)
        => creator?.Relics.OfType<CoconutFanatic>().FirstOrDefault(relic => !relic.IsMelted);

    private static CardModel Replace(CardModel card, CoconutFanatic relic)
    {
        if (Replacements.TryGetValue(card, out var existing)) return existing;
        if (card.Type != CardType.Attack || card is Coconut || card.HasBeenRemovedFromState || card.Pile != null
            || card.Owner.Creature.CombatState is not { } combat || !relic.RollReplacement())
            return card;

        var coconut = combat.CreateCard<Coconut>(card.Owner);
        card.RemoveFromState();
        Replacements.Add(card, coconut);
        relic.Flash();
        return coconut;
    }

    private static CardModel Resolve(CardModel card)
        => Replacements.TryGetValue(card, out var replacement) ? replacement : card;

    [HarmonyPatch(typeof(CardPileCmd), nameof(CardPileCmd.AddGeneratedCardsToCombat))]
    private static class GeneratedCardsPatch
    {
        private static void Prefix(ref IEnumerable<CardModel> cards, PileType newPileType, Player? creator)
        {
            if (FindRelic(creator) is not { } fanatic
                || !newPileType.IsCombatPile() || CombatManager.Instance.IsOverOrEnding)
                return;

            var batch = cards.Select(Resolve).ToArray();
            cards = batch;
            if (batch.Any(card => card.Pile != null)) return;
            for (int index = 0; index < batch.Length; index++)
                batch[index] = Replace(batch[index], fanatic);
        }
    }

    [HarmonyPatch(typeof(CardTransformation), nameof(CardTransformation.GetReplacement))]
    private static class CombatTransformPatch
    {
        private static void Postfix(CardTransformation __instance, ref CardModel? __result)
        {
            if (__instance.IsInCombat && __instance.Original.Pile?.IsCombatPile == true
                && __result is { } generated && generated != __instance.Original
                && generated.Owner == __instance.Original.Owner
                && FindRelic(generated.Owner) is { } fanatic)
                __result = Replace(generated, fanatic);
        }
    }

    [HarmonyPatch(typeof(Shiv), nameof(Shiv.CreateInHand), [typeof(Player), typeof(int), typeof(ICombatState), typeof(Player)])]
    private static class ShivResultPatch
    {
        private static void Postfix(Player owner, Player? creator, ref Task<IEnumerable<CardModel>> __result)
        {
            if (FindRelic(creator ?? owner) != null) __result = ResolveCards(__result);
        }

        private static async Task<IEnumerable<CardModel>> ResolveCards(Task<IEnumerable<CardModel>> cards)
            => (await cards).Select(Resolve).ToArray();
    }

    [HarmonyPatch(typeof(CardCmd), nameof(CardCmd.AutoPlay))]
    private static class AutoPlayPatch
    {
        private static void Prefix(ref CardModel card, ref Creature? target)
        {
            if (!Replacements.TryGetValue(card, out var coconut)) return;

            card = coconut;
            if (target?.Side == card.Owner.Creature.Side) target = null;
        }
    }

    [HarmonyPatch(typeof(ForgeCmd))]
    private static class ForgePatch
    {
        // A Forge can now generate a Coconut, leaving no Sovereign Blade to preview.
        [HarmonyPrefix, HarmonyPatch("PreviewSovereignBlade")]
        private static bool PreviewPrefix(IReadOnlyCollection<SovereignBlade> blades) => blades.Count > 0;

        [HarmonyPostfix, HarmonyPatch(nameof(ForgeCmd.Forge))]
        private static void ForgePostfix(Player player, ref Task<IEnumerable<SovereignBlade>> __result)
        {
            if (FindRelic(player) != null) __result = KeepBlades(__result);
        }

        private static async Task<IEnumerable<SovereignBlade>> KeepBlades(Task<IEnumerable<SovereignBlade>> blades)
            => (await blades).Where(blade => !Replacements.TryGetValue(blade, out _)).ToArray();
    }
}

internal static class CoconutTargeting
{
    private static readonly MethodInfo GetCard = AccessTools.PropertyGetter(typeof(NCardPlay), "Card");
    private static NCardPlay? _activePlay;

    internal static bool IsTeammate(Player? owner, Creature? target)
        => owner != null && target is { IsAlive: true, IsPlayer: true }
            && target.Side == owner.Creature.Side && target != owner.Creature;

    internal static bool IsAllowedUiTeammate(Creature? creature)
        => creature is { IsAlive: true, IsPlayer: true } && !LocalContext.IsMe(creature.Player);

    private static void BeginTargeting(NCardPlay play)
    {
        if (GetCard.Invoke(play, null) is Coconut) _activePlay = play;
    }

    private static void EndTargeting(NCardPlay play, ref Task result)
    {
        if (_activePlay == play) result = ClearAfter(play, result);
    }

    private static async Task ClearAfter(NCardPlay play, Task task)
    {
        try { await task; }
        finally
        {
            if (_activePlay == play) _activePlay = null;
        }
    }

    [HarmonyPatch(typeof(CardModel), nameof(CardModel.IsValidTarget))]
    private static class ValidTargetPatch
    {
        private static void Postfix(CardModel __instance, Creature? target, ref bool __result)
        {
            if (__instance is Coconut && !__result && IsTeammate(__instance.Owner, target))
                __result = true;
        }
    }

    [HarmonyPatch(typeof(NMouseCardPlay), "SingleCreatureTargeting")]
    private static class MouseTargetingPatch
    {
        private static void Prefix(NMouseCardPlay __instance) => BeginTargeting(__instance);
        private static void Postfix(NMouseCardPlay __instance, ref Task __result) => EndTargeting(__instance, ref __result);
    }

    [HarmonyPatch(typeof(NControllerCardPlay), "SingleCreatureTargeting")]
    private static class ControllerTargetingPatch
    {
        private static void Prefix(NControllerCardPlay __instance) => BeginTargeting(__instance);
        private static void Postfix(NControllerCardPlay __instance, ref Task __result) => EndTargeting(__instance, ref __result);
    }

    [HarmonyPatch(typeof(NTargetManager), "AllowedToTargetCreature")]
    private static class TargetManagerPatch
    {
        private static void Postfix(Creature creature, ref bool __result)
        {
            if (_activePlay != null && !__result && IsAllowedUiTeammate(creature))
                __result = true;
        }
    }

    [HarmonyPatch(typeof(NCombatRoom), nameof(NCombatRoom.RestrictControllerNavigation), [typeof(IEnumerable<Control>)])]
    private static class ControllerNavigationPatch
    {
        private static void Prefix(NCombatRoom __instance, ref IEnumerable<Control> whitelist)
        {
            if (_activePlay == null) return;
            var teammates = __instance.CreatureNodes
                .Where(node => node.IsVisible() && node.Entity.IsHittable && IsAllowedUiTeammate(node.Entity))
                .Select(node => node.Hitbox);
            whitelist = whitelist.Concat(teammates).ToArray();
        }
    }
}
