using BaseLib.Extensions;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Dread;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace FunnyFriends;

public sealed class PinkBoss() : CustomEncounterModel(RoomType.Boss), ILocalizationProvider
{
    public override bool IsValidForAct(ActModel act) => act.ActNumber() == 2;
    protected override string ScenePath => "res://FunnyFriends/pink/encounter.tscn";
    public override bool HasScene => true;
    public override IReadOnlyList<string> Slots => ["pink", "ghost"];
    public override string BossNodePath => "res://FunnyFriends/pink/boss";
    // Top-bar uses GetCompressedTexture2D, so an ImageTexture is not compatible here.
    public override string CustomRunHistoryIconPath => ImageHelper.GetImagePath("ui/run_history/monster.png");
    public override string CustomRunHistoryIconOutlinePath => ImageHelper.GetImagePath("ui/run_history/monster_outline.png");
    public override string CustomBgm => PinkPresentation.MusicPath;
    public override DominionModel GetDominion() => ModelDb.Dominion<PinkDominion>();
    public override IEnumerable<MonsterModel> AllPossibleMonsters => [ModelDb.Monster<PinkGhost>(), ModelDb.Monster<Pink>()];
    protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters()
        => [(ModelDb.Monster<PinkGhost>().ToMutable(), "ghost"), (ModelDb.Monster<Pink>().ToMutable(), "pink")];
    public override BackgroundAssets CustomEncounterBackground(ActModel act, Rng rng)
        => new CustomBackgroundAssets("res://FunnyFriends/pink/background.tscn", [], null!);
    public List<(string, string)> Localization => new EncounterLoc("Pink", "Pink");
}

public abstract class PinkMonster : CustomMonsterModel, ILocalizationProvider
{
    public override string CustomVisualPath => $"res://FunnyFriends/pink/{(this is PinkGhost ? "ghost" : "pink")}.tscn";
    public override bool HasDeathSfx => false;
    public abstract List<(string, string)> Localization { get; }
}

public sealed class PinkGhost : PinkMonster
{
    private int _cycleStep;

    public override int MinInitialHp => AscensionHelper.GetValueIfAscension(AscensionLevel.ToughEnemies, 282, 267);
    public override int MaxInitialHp => MinInitialHp;
    public override List<(string, string)> Localization => new MonsterLoc(
        "Pink的鬼魂",
        [
            ("DEFEND", "幽影护盾"),
            ("WEAK_ATTACK", "虚弱打击"),
            ("STRENGTH_ATTACK", "鬼影强化"),
            ("HEAL_PINK", "幽影治愈"),
            ("SUMMON", "召唤Pink")
        ]);

    internal Creature? LivingPink => CombatState.Enemies.FirstOrDefault(c => c.Monster is Pink && c.IsAlive);

    public override async Task AfterAddedToRoom()
    {
        await SyncIntangible(new ThrowingPlayerChoiceContext());
    }

    internal async Task SyncIntangible(PlayerChoiceContext context)
    {
        if (Creature.IsDead) return;
        if (LivingPink != null)
        {
            if (!Creature.HasPower<PinkIntangiblePower>())
                await PowerCmd.Apply<PinkIntangiblePower>(context, Creature, 1, Creature, null);
        }
        else if (Creature.GetPower<PinkIntangiblePower>() is { } power)
        {
            await PowerCmd.Remove(power);
        }
    }

    public override async Task AfterDeath(PlayerChoiceContext context, Creature creature, CardModel? source, bool wasRemovalPrevented, float deathAnimLength)
    {
        if (creature.Monster is Pink && !wasRemovalPrevented)
            await SyncIntangible(context);
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var defend = new MoveState("DEFEND", DefendMove, new DefendIntent());
        var weakAttack = new MoveState("WEAK_ATTACK", WeakAttackMove, new SingleAttackIntent(7), new DebuffIntent());
        var strengthAttack = new MoveState("STRENGTH_ATTACK", StrengthAttackMove, new MultiAttackIntent(1, 3), new BuffIntent());
        var healPink = new MoveState("HEAL_PINK", HealPinkMove, new HealIntent());
        var summon = new MoveState("SUMMON", SummonPinkMove, new SummonIntent());

        var next = new ConditionalBranchState("NEXT");
        next.AddState(summon, () => LivingPink == null);
        next.AddState(defend, () => _cycleStep == 0);
        next.AddState(weakAttack, () => _cycleStep == 1);
        next.AddState(strengthAttack, () => _cycleStep == 2);
        next.AddState(healPink, () => true);

        defend.FollowUpState = next;
        weakAttack.FollowUpState = next;
        strengthAttack.FollowUpState = next;
        healPink.FollowUpState = next;
        summon.FollowUpState = next;

        return new MonsterMoveStateMachine([defend, weakAttack, strengthAttack, healPink, summon, next], defend);
    }

    private async Task DefendMove(IReadOnlyList<Creature> targets)
    {
        _cycleStep = 1;
        await CreatureCmd.GainBlock(Creature, 22, ValueProp.Move, null);
        if (LivingPink is { } pink)
            await CreatureCmd.GainBlock(pink, 22, ValueProp.Move, null);
    }

    private async Task WeakAttackMove(IReadOnlyList<Creature> targets)
    {
        _cycleStep = 2;
        await DamageCmd.Attack(7).FromMonster(this).WithNoAttackerAnim().Execute(null);
        var livingTargets = targets.Where(t => t.IsAlive).ToArray();
        if (livingTargets.Length > 0)
            await PowerCmd.Apply<WeakPower>(new ThrowingPlayerChoiceContext(), livingTargets, 2m, Creature, null);
    }

    private async Task StrengthAttackMove(IReadOnlyList<Creature> targets)
    {
        _cycleStep = 3;
        await DamageCmd.Attack(1).FromMonster(this).WithHitCount(3).WithNoAttackerAnim().Execute(null);
        var context = new ThrowingPlayerChoiceContext();
        await PowerCmd.Apply<StrengthPower>(context, Creature, 1m, Creature, null);
        if (LivingPink is { } pink)
            await PowerCmd.Apply<StrengthPower>(context, pink, 1m, Creature, null);
    }

    private async Task HealPinkMove(IReadOnlyList<Creature> targets)
    {
        _cycleStep = 0;
        if (LivingPink is { } pink)
            await CreatureCmd.Heal(pink, 30 * CombatState.Players.Count);
    }

    private async Task SummonPinkMove(IReadOnlyList<Creature> targets)
    {
        if (LivingPink != null || !CombatState.IsLiveCombat()) return;
        var summoned = await CreatureCmd.Add<Pink>(CombatState, "pink");
        await CreatureCmd.SetCurrentHp(summoned, (int)Math.Ceiling(summoned.MaxHp / 2m));
        await SyncIntangible(new ThrowingPlayerChoiceContext());
    }
}

public sealed class Pink : PinkMonster
{
    public override int MinInitialHp => AscensionHelper.GetValueIfAscension(AscensionLevel.ToughEnemies, 142, 137);
    public override int MaxInitialHp => MinInitialHp;
    public override List<(string, string)> Localization => new MonsterLoc(
        "Pink",
        [
            ("STRIKE", "重击"),
            ("CROSS_BOMB", "十字炸弹"),
            ("TRIPLE_ATTACK", "三连击")
        ]);

    public override async Task AfterAddedToRoom()
    {
        var context = new ThrowingPlayerChoiceContext();
        await PowerCmd.Apply<MinionPower>(context, Creature, 1, Creature, null);
        foreach (var ghost in CombatState.Enemies.Select(c => c.Monster).OfType<PinkGhost>().Where(g => g.Creature.IsAlive).ToArray())
            await ghost.SyncIntangible(context);
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var strike = new MoveState("STRIKE", _ => Attack(16, 1), new SingleAttackIntent(16));
        var crossBomb = new MoveState("CROSS_BOMB", CrossBombMove, new StatusIntent(1));
        var triple = new MoveState("TRIPLE_ATTACK", _ => Attack(3, 3), new MultiAttackIntent(3, 3));

        strike.FollowUpState = crossBomb;
        crossBomb.FollowUpState = triple;
        triple.FollowUpState = strike;

        return new MonsterMoveStateMachine([strike, crossBomb, triple], strike);
    }

    private async Task CrossBombMove(IReadOnlyList<Creature> targets)
    {
        var livingPlayers = targets.Where(t => t.IsPlayer && t.IsAlive).ToArray();
        if (livingPlayers.Length > 0)
            await CardPileCmd.AddToCombatAndPreview<CrossBomb>(livingPlayers, PileType.Hand, 1, null);
    }

    private Task Attack(int damage, int hits)
        => MonsterActions.Attack(this, damage, hits).WithAttackerAnim("Attack", 0)
            .OnlyPlayAnimOnce().AfterAttackerAnim(() => PinkAnimationPatch.WaitForAttack(Creature)).Execute(null);
}
