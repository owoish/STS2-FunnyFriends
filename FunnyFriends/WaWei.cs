using System.Reflection.Emit;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace FunnyFriends;

[Pool(typeof(FoolCardPool))]
public sealed class WaWei() : CustomCardModel(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/wa-wei.tres";
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Retain];
    protected override HashSet<CardTag> CanonicalTags => [CardTag.Wah];
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(4, ValueProp.Move)];
    protected override IEnumerable<string> ExtraRunAssetPaths => NWahVfx.AssetPaths;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.Static(StaticHoverTip.WahMelody)];
    public override List<(string, string)> Localization => new CardLoc("哇 为",
        "造成{Damage:diff()}点伤害。\n本回合结束时，你不会失去[gold]旋律[/gold]。");

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        ArgumentNullException.ThrowIfNull(play.Target);
        await MelodyCmd.PlayMelodyVfx(Owner.Creature, CardTag.Wah);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play).Targeting(play.Target)
            .WithHitFx("vfx/vfx_attack_blunt").Execute(context);
        await PowerCmd.Apply<WaWeiMelodyPower>(context, Owner.Creature, 1, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2);
}

public sealed class WaWeiMelodyPower : FriendPower
{
    [SavedProperty] public int SourceTurn { get; set; }
    [SavedProperty] public int PreservedMelodyMask { get; set; }

    protected override bool IsVisibleInternal => false;
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    public override List<(string, string)> Localization => new PowerLoc("哇 为", "保留旋律。", "保留旋律。");

    public bool Preserves(Player player, CardTag tag)
    {
        if (player != Owner.Player || Owner.Player.PlayerCombatState == null) return false;
        int bit = tag switch
        {
            CardTag.Wah => 1,
            CardTag.Cho => 2,
            CardTag.Ki => 4,
            _ => 0
        };
        return SourceTurn > 0 && Owner.Player.PlayerCombatState.TurnNumber == SourceTurn + 1
            && (PreservedMelodyMask & bit) != 0;
    }

    public void AddPreservedMelodies(Player player, HashSet<CardTag> held)
    {
        if (player != Owner.Player || Owner.Player.PlayerCombatState == null) return;
        if (SourceTurn <= 0 || Owner.Player.PlayerCombatState.TurnNumber != SourceTurn + 1) return;
        if ((PreservedMelodyMask & 1) != 0) held.Add(CardTag.Wah);
        if ((PreservedMelodyMask & 2) != 0) held.Add(CardTag.Cho);
        if ((PreservedMelodyMask & 4) != 0) held.Add(CardTag.Ki);
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner)) return;
        int turn = Owner.Player!.PlayerCombatState!.TurnNumber;
        if (SourceTurn > 0 && turn > SourceTurn)
        {
            await PowerCmd.Remove(this);
            return;
        }
        SourceTurn = turn;
        PreservedMelodyMask = (MelodyCmd.HasWahMelody(Owner.Player) ? 1 : 0)
            | (MelodyCmd.HasChoMelody(Owner.Player) ? 2 : 0)
            | (MelodyCmd.HasKiMelody(Owner.Player) ? 4 : 0);
    }
}

[HarmonyPatch(typeof(MelodyCmd), "Walk")]
internal static class WaWeiMelodyRetention
{
    private static readonly System.Reflection.ConstructorInfo HashSetCtor = AccessTools.Constructor(typeof(HashSet<CardTag>));
    private static readonly System.Reflection.MethodInfo CreateMethod = AccessTools.Method(typeof(WaWeiMelodyRetention), nameof(CreateInitialMelodies));

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        bool replaced = false;
        foreach (var instruction in instructions)
        {
            if (!replaced && instruction.opcode == OpCodes.Newobj && Equals(instruction.operand, HashSetCtor))
            {
                replaced = true;
                var loadPlayer = new CodeInstruction(OpCodes.Ldarg_0);
                loadPlayer.MoveLabelsFrom(instruction);
                loadPlayer.MoveBlocksFrom(instruction);
                yield return loadPlayer;
                yield return new CodeInstruction(OpCodes.Call, CreateMethod);
                continue;
            }
            yield return instruction;
        }
        if (!replaced)
            throw new InvalidOperationException("Failed to patch MelodyCmd.Walk initial HashSet<CardTag> allocation.");
    }

    private static HashSet<CardTag> CreateInitialMelodies(Player player)
    {
        var held = new HashSet<CardTag>();
        player.Creature.GetPower<WaWeiMelodyPower>()?.AddPreservedMelodies(player, held);
        return held;
    }
}
