using Godot;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace FunnyFriends;

public sealed class Sagittarius : ZodiacRelic
{
    public override bool AddsPet => true;
    public override bool SpawnsPets => true;
    protected override string Art => "sagittarius";
    public override List<(string, string)> Localization => new RelicLoc("射手座",
        "战斗开始时，召唤一个射手。", "百步穿杨。");

    public override Task AfterObtained()
        => CombatManager.Instance.IsInProgress ? SummonRandomShooter() : Task.CompletedTask;

    public override Task BeforeCombatStart() => SummonRandomShooter();

    internal async Task<Creature> SummonRandomShooter()
    {
        var rng = new Rng(Owner, Id, (ulong)Owner.RunState.TotalFloor ^ 0x534147495454UL);
        int pick = rng.NextInt(4);
        Flash();
        Creature pet = pick switch
        {
            0 => await PlayerCmd.AddPet<FoolShooter>(Owner),
            1 => await PlayerCmd.AddPet<PeaShooter>(Owner),
            2 => await PlayerCmd.AddPet<SnowPeaShooter>(Owner),
            _ => await PlayerCmd.AddPet<RepeaterShooter>(Owner),
        };
        if (pet.Monster is SagittariusShooter shooter)
            await shooter.ApplyDisplayPower(new ThrowingPlayerChoiceContext());
        return pet;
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

    public override Task AfterAddedToRoom() => ApplyDisplayPower(new ThrowingPlayerChoiceContext());

    public override Task AfterCreatureAddedToCombat(Creature creature)
        => creature == Creature ? ApplyDisplayPower(new ThrowingPlayerChoiceContext()) : Task.CompletedTask;

    public abstract Task ApplyDisplayPower(PlayerChoiceContext context);

    public override async Task BeforeDamageReceived(PlayerChoiceContext choiceContext, Creature target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (!CombatManager.Instance.IsInProgress || !Creature.IsAlive)
            return;

        if (Creature.PetOwner is not { } owner || target != owner.Creature)
            return;

        if (dealer is null || !dealer.IsEnemy || !props.IsPoweredAttack() || amount <= 0m)
            return;

        // Shooters take unblockable independent damage from enemy attacks:
        // they do not absorb damage for their owner, and the owner's Block cannot reduce or prevent it.
        await CreatureCmd.Damage(choiceContext, Creature, amount, ValueProp.Unblockable | ValueProp.Unpowered, dealer);
    }

    protected Creature? FindLowestHpEnemy()
        => CombatState.HittableEnemies
            .OrderBy(e => e.CurrentHp)
            .ThenBy(e => e.CombatId ?? 0)
            .FirstOrDefault();
}

public abstract class ShooterDisplayPower : FriendPower
{
    public override PowerType Type => PowerType.Buff;
    internal void Pulse() => Flash();
}

public sealed class FoolShooterPower : ShooterDisplayPower
{
    public override string CustomPackedIconPath => "res://FunnyFriends/images/sagittarius.png";
    public override List<(string, string)> Localization => new PowerLoc(
        "愚者射手",
        "每[blue]2[/blue]个回合或死亡时，将[blue]1[/blue]张随机[gold]塔罗牌[/gold]加入你的手牌。",
        "再过[blue]{Amount}[/blue]个回合或死亡时，将[blue]1[/blue]张随机[gold]塔罗牌[/gold]加入你的手牌。");
}

public sealed class PeaShooterPower : ShooterDisplayPower
{
    public override string CustomPackedIconPath => "res://FunnyFriends/shooters/peashooter.png";
    public override List<(string, string)> Localization => new PowerLoc(
        "豌豆射击",
        "回合结束时，对生命值最低的敌人造成[blue]8[/blue]点伤害。",
        "回合结束时，对生命值最低的敌人造成[blue]{Amount}[/blue]点伤害。");
}

public sealed class SnowPeaShooterPower : ShooterDisplayPower
{
    public override string CustomPackedIconPath => "res://FunnyFriends/shooters/snow_pea.png";
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<WeakPower>()];
    public override List<(string, string)> Localization => new PowerLoc(
        "寒冰射击",
        "回合结束时，对生命值最低的敌人造成[blue]4[/blue]点伤害并给予[blue]1[/blue]层[gold]虚弱[/gold]。",
        "回合结束时，对生命值最低的敌人造成[blue]{Amount}[/blue]点伤害并给予[blue]1[/blue]层[gold]虚弱[/gold]。");
}

public sealed class RepeaterShooterPower : ShooterDisplayPower
{
    public override string CustomPackedIconPath => "res://FunnyFriends/shooters/repeater.png";
    public override List<(string, string)> Localization => new PowerLoc(
        "双重射击",
        "回合结束时，对生命值最低的敌人造成[blue]6[/blue]点伤害[blue]2[/blue]次。",
        "回合结束时，对生命值最低的敌人造成[blue]{Amount}[/blue]点伤害[blue]2[/blue]次。");
}

public sealed class FoolShooter : SagittariusShooter
{
    private int _turnsElapsed;
    private int _tarotRolls;
    private bool _deathRewardGranted;

    public override string CustomVisualPath => "res://scenes/creature_visuals/fool.tscn";
    public override List<(string, string)> Localization => new MonsterLoc("愚者", [("NOTHING_MOVE", "待机")]);

    public override async Task ApplyDisplayPower(PlayerChoiceContext context)
    {
        if (!Creature.HasPower<FoolShooterPower>())
            await PowerCmd.Apply<FoolShooterPower>(context, Creature, 2m, Creature, null);
    }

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
            Creature.GetPower<FoolShooterPower>()?.Pulse();
            await GrantRandomTarotCard(player);
            if (Creature.GetPower<FoolShooterPower>() is { } power)
                power.SetAmount(2, silent: true);
        }
        else if (Creature.GetPower<FoolShooterPower>() is { } power)
        {
            power.SetAmount(1, silent: true);
        }
    }

    public override async Task AfterDeath(PlayerChoiceContext choiceContext, Creature creature, CardModel? cardSource, bool wasRemovalPrevented, float deathAnimLength)
    {
        if (_deathRewardGranted || creature != Creature || wasRemovalPrevented || Creature.PetOwner is not { } owner)
            return;

        _deathRewardGranted = true;
        Creature.GetPower<FoolShooterPower>()?.Pulse();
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

    public override async Task ApplyDisplayPower(PlayerChoiceContext context)
    {
        if (!Creature.HasPower<PeaShooterPower>())
            await PowerCmd.Apply<PeaShooterPower>(context, Creature, 8m, Creature, null);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !Creature.IsAlive || Creature.PetOwner is not { } owner || !participants.Contains(owner.Creature))
            return;

        if (FindLowestHpEnemy() is { } target)
        {
            Creature.GetPower<PeaShooterPower>()?.Pulse();
            await CreatureCmd.Damage(choiceContext, target, 8m, ValueProp.Unpowered, Creature);
        }
    }
}

public sealed class SnowPeaShooter : SagittariusShooter
{
    public override string CustomVisualPath => "res://FunnyFriends/shooters/snow_pea.tscn";
    public override List<(string, string)> Localization => new MonsterLoc("寒冰射手", [("NOTHING_MOVE", "寒冰射击")]);

    public override async Task ApplyDisplayPower(PlayerChoiceContext context)
    {
        if (!Creature.HasPower<SnowPeaShooterPower>())
            await PowerCmd.Apply<SnowPeaShooterPower>(context, Creature, 4m, Creature, null);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !Creature.IsAlive || Creature.PetOwner is not { } owner || !participants.Contains(owner.Creature))
            return;

        if (FindLowestHpEnemy() is { } target)
        {
            Creature.GetPower<SnowPeaShooterPower>()?.Pulse();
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

    public override async Task ApplyDisplayPower(PlayerChoiceContext context)
    {
        if (!Creature.HasPower<RepeaterShooterPower>())
            await PowerCmd.Apply<RepeaterShooterPower>(context, Creature, 6m, Creature, null);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !Creature.IsAlive || Creature.PetOwner is not { } owner || !participants.Contains(owner.Creature))
            return;

        Creature.GetPower<RepeaterShooterPower>()?.Pulse();
        for (int i = 0; i < 2; i++)
        {
            if (FindLowestHpEnemy() is { } target)
                await CreatureCmd.Damage(choiceContext, target, 6m, ValueProp.Unpowered, Creature);
        }
    }
}

internal static class SagittariusVisualLayout
{
    public const float FoolScale = 0.75f;

    public static void ArrangeShooters(IEnumerable<NCreature> allNodes)
    {
        var nodes = allNodes.ToList();
        var byOwner = nodes
            .Where(n => n.Entity.PetOwner is not null && n.Entity.Monster is SagittariusShooter)
            .GroupBy(n => n.Entity.PetOwner!);

        foreach (var group in byOwner)
        {
            var ownerNode = nodes.FirstOrDefault(n => n.Entity == group.Key.Creature);
            if (ownerNode is null)
                continue;

            int index = 0;
            foreach (var shooterNode in group)
            {
                if (shooterNode.Entity.Monster is FoolShooter)
                    shooterNode.SetScaleAndHue(FoolScale, 0f);

                // Place shooters in front of their owner (to the right, facing enemies), offset cleanly from the player and Osty.
                shooterNode.Position = ownerNode.Position + new Vector2(165f + index * 95f, 20f);
                index++;
            }
        }
    }
}

[HarmonyPatch(typeof(NCombatRoom), nameof(NCombatRoom.PositionPlayersAndPets))]
internal static class SagittariusPositionPlayersAndPetsPatch
{
    private static void Postfix(List<NCreature> creatureNodes)
        => SagittariusVisualLayout.ArrangeShooters(creatureNodes);
}

[HarmonyPatch(typeof(NCombatRoom), "AddCreature")]
internal static class SagittariusAddCreaturePatch
{
    private static readonly System.Reflection.FieldInfo CreatureNodesField =
        AccessTools.Field(typeof(NCombatRoom), "_creatureNodes")!;

    private static void Postfix(NCombatRoom __instance, Creature creature)
    {
        if (creature.Monster is SagittariusShooter
            && CreatureNodesField.GetValue(__instance) is IEnumerable<NCreature> nodes)
        {
            SagittariusVisualLayout.ArrangeShooters(nodes);
        }
    }
}
