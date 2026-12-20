using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace FunnyFriends;

public sealed class Sagittarius : ZodiacRelic
{
    public override bool AddsPet => true;
    public override bool SpawnsPets => true;
    protected override string Art => "sagittarius";
    public override List<(string, string)> Localization => new RelicLoc("射手座",
        "每场战斗开始时，召唤一个随机的射手协助你战斗。", "百步穿杨。");

    public override Task AfterObtained()
        => CombatManager.Instance.IsInProgress ? SummonRandomShooter() : Task.CompletedTask;

    public override Task BeforeCombatStart() => SummonRandomShooter();

    internal Task<Creature> SummonRandomShooter()
    {
        var rng = new Rng(Owner, Id, (ulong)Owner.RunState.TotalFloor ^ 0x534147495454UL);
        int pick = rng.NextInt(4);
        Flash();
        return pick switch
        {
            0 => PlayerCmd.AddPet<FoolShooter>(Owner),
            1 => PlayerCmd.AddPet<PeaShooter>(Owner),
            2 => PlayerCmd.AddPet<SnowPeaShooter>(Owner),
            _ => PlayerCmd.AddPet<RepeaterShooter>(Owner),
        };
    }
}

public abstract class SagittariusShooter : CustomMonsterModel, ILocalizationProvider
{
    public override int MinInitialHp => 60;
    public override int MaxInitialHp => 60;
    public override bool HasDeathSfx => false;
    public abstract List<(string, string)> Localization { get; }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var nothing = new MoveState("NOTHING_MOVE", _ => Task.CompletedTask);
        nothing.FollowUpState = nothing;
        return new MonsterMoveStateMachine([nothing], nothing);
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (!CombatManager.Instance.IsInProgress || !Creature.IsAlive)
            return;

        if (Creature.PetOwner is not { } owner || target != owner.Creature)
            return;

        if (dealer is null || !dealer.IsEnemy || !props.IsPoweredAttack() || result.TotalDamage <= 0)
            return;

        // Shooters take independent damage from enemy attacks without absorbing damage for the player.
        await CreatureCmd.Damage(choiceContext, Creature, result.TotalDamage, ValueProp.Unpowered, dealer);
    }

    protected Creature? FindLowestHpEnemy()
        => CombatState.HittableEnemies
            .OrderBy(e => e.CurrentHp)
            .ThenBy(e => e.CombatId ?? 0)
            .FirstOrDefault();
}

public sealed class FoolShooter : SagittariusShooter
{
    private int _turnsElapsed;
    private int _tarotRolls;
    private bool _deathRewardGranted;

    public override string CustomVisualPath => "res://scenes/creature_visuals/fool.tscn";
    public override List<(string, string)> Localization => new MonsterLoc("愚者", [("NOTHING_MOVE", "待机")]);

    public override CreatureAnimator GenerateAnimator(MegaSprite controller)
    {
        var idle = new AnimState("idle_loop", isLooping: true);
        var die = new AnimState("die");
        var cast = new AnimState("cast") { NextState = idle };
        var attack = new AnimState("attack") { NextState = idle };
        var hurt = new AnimState("hurt") { NextState = idle };
        var shoot = new AnimState("shoot") { NextState = idle };

        var animator = new CreatureAnimator(idle, controller);
        animator.AddAnyState("Idle", idle);
        animator.AddAnyState("Dead", die);
        animator.AddAnyState("Cast", cast);
        animator.AddAnyState("PowerUp", cast);
        animator.AddAnyState("Attack", attack);
        animator.AddAnyState("Hit", hurt);
        animator.AddAnyState("shootBow", shoot);
        return animator;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (!Creature.IsAlive || Creature.PetOwner != player)
            return;

        _turnsElapsed++;
        if (_turnsElapsed % 2 == 0)
        {
            await GrantRandomTarotCard(player);
        }
    }

    public override async Task AfterDeath(PlayerChoiceContext choiceContext, Creature creature, CardModel? cardSource, bool wasRemovalPrevented, float deathAnimLength)
    {
        if (_deathRewardGranted || creature != Creature || wasRemovalPrevented || Creature.PetOwner is not { } owner)
            return;

        _deathRewardGranted = true;
        await GrantRandomTarotCard(owner);
    }

    private async Task GrantRandomTarotCard(Player owner)
    {
        var tarotPool = TarotCards.All.OrderBy(c => c.Id.Entry, StringComparer.Ordinal).ToList();
        if (tarotPool.Count == 0)
            return;

        var rng = new Rng(owner, Id, ((ulong)owner.RunState.TotalFloor << 16) ^ (ulong)(++_tarotRolls) ^ 0x464F4F4C5452UL);
        var template = rng.NextItem(tarotPool)!;
        var card = CombatState.CreateCard(template, owner);
        if (Creature.IsAlive)
            await CreatureCmd.TriggerAnim(Creature, "Cast", 0f);
        await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, owner);
    }
}

public sealed class PeaShooter : SagittariusShooter
{
    public override string CustomVisualPath => "res://FunnyFriends/shooters/peashooter.tscn";
    public override List<(string, string)> Localization => new MonsterLoc("豌豆射手", [("NOTHING_MOVE", "射击")]);

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !Creature.IsAlive || Creature.PetOwner is not { } owner || !participants.Contains(owner.Creature))
            return;

        if (FindLowestHpEnemy() is { } target)
            await CreatureCmd.Damage(choiceContext, target, 8m, ValueProp.Unpowered, Creature);
    }
}

public sealed class SnowPeaShooter : SagittariusShooter
{
    public override string CustomVisualPath => "res://FunnyFriends/shooters/snow_pea.tscn";
    public override List<(string, string)> Localization => new MonsterLoc("寒冰射手", [("NOTHING_MOVE", "寒冰射击")]);

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !Creature.IsAlive || Creature.PetOwner is not { } owner || !participants.Contains(owner.Creature))
            return;

        if (FindLowestHpEnemy() is { } target)
        {
            await CreatureCmd.Damage(choiceContext, target, 4m, ValueProp.Unpowered, Creature);
            if (target.IsAlive)
                await PowerCmd.Apply<WeakPower>(choiceContext, target, 1m, Creature, null);
        }
    }
}

public sealed class RepeaterShooter : SagittariusShooter
{
    public override string CustomVisualPath => "res://FunnyFriends/shooters/repeater.tscn";
    public override List<(string, string)> Localization => new MonsterLoc("双发射手", [("NOTHING_MOVE", "双重射击")]);

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !Creature.IsAlive || Creature.PetOwner is not { } owner || !participants.Contains(owner.Creature))
            return;

        for (int i = 0; i < 2; i++)
        {
            if (FindLowestHpEnemy() is { } target)
                await CreatureCmd.Damage(choiceContext, target, 6m, ValueProp.Unpowered, Creature);
        }
    }
}
