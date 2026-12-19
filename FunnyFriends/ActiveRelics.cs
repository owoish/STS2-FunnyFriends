namespace FunnyFriends;

/// <summary>A relic that can be activated through the synchronized relic-bar action.</summary>
public interface IActivatableRelic
{
    bool IsReady { get; }
    Task Activate(PlayerChoiceContext context);
}

public abstract class ActiveFriendRelic : FriendRelic, IActivatableRelic
{
    internal abstract bool IsReady { get; }
    internal abstract Task Activate(PlayerChoiceContext context);

    bool IActivatableRelic.IsReady => IsReady;
    Task IActivatableRelic.Activate(PlayerChoiceContext context) => Activate(context);
}

public sealed class Abigail : ActiveFriendRelic
{
    protected override string Art => "abigail";
    public override RelicRarity Rarity => RelicRarity.Common;
    public override List<(string, string)> Localization => new RelicLoc("阿比盖尔",
        "战斗中右键使用后，所有敌人失去[blue]10[/blue]点生命并获得[blue]1[/blue]层[gold]易伤[/gold]，然后这场战斗中禁用这个遗物。", "她会保护你。");
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<VulnerablePower>()];

    internal override bool IsReady => Status != RelicStatus.Disabled;

    public override Task BeforeCombatStart()
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    internal override async Task Activate(PlayerChoiceContext context)
    {
        Status = RelicStatus.Disabled;
        Flash();
        var enemies = Owner.Creature.CombatState!.Enemies.Where(c => c.IsAlive).ToArray();
        await CreatureCmd.Damage(context, enemies, 10, ValueProp.Unblockable | ValueProp.Unpowered, Owner.Creature, null, null);
        foreach (var enemy in enemies.Where(c => c.IsAlive))
            await PowerCmd.Apply<VulnerablePower>(context, enemy, 1, Owner.Creature, null);
    }
}
