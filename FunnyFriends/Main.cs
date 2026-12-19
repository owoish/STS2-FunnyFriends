using System.Reflection;
using MegaCrit.Sts2.Core.Modding;

namespace FunnyFriends;

[ModInitializer(nameof(Initialize))]
public static class Main
{
    public static MegaCrit.Sts2.Core.Logging.Logger Log { get; } = new("FunnyFriends", MegaCrit.Sts2.Core.Logging.LogType.Generic);
    public static void Initialize()
    {
        CircletAppearance.RegisterSaveField();
        new Harmony("FunnyFriends").PatchAll(Assembly.GetExecutingAssembly());
    }
}

[Pool(typeof(SharedRelicPool))]
public abstract class FriendRelic : CustomRelicModel
{
    protected virtual string Art => "placeholder";
    public override string PackedIconPath => $"res://FunnyFriends/images/{Art}.png";
    protected override string PackedIconOutlinePath => PackedIconPath;
    protected override string BigIconPath => PackedIconPath;
    // Dedicated deterministic stream; never share a mutable RNG between independently resolving players.
    [SavedProperty] public int RollIndex { get; set; }
    protected Rng NextRng() => new(Owner, Id, (ulong)++RollIndex);
}

[Pool(typeof(TokenCardPool))]
public abstract class FriendCard(int cost, string title, string description, TargetType target = TargetType.Self)
    : CustomCardModel(cost, CardType.Skill, CardRarity.Token, target)
{
    public override string CustomPortraitPath => "res://FunnyFriends/portraits/placeholder.tres";
    public override List<(string, string)> Localization => new CardLoc(title, description);
    protected override void OnUpgrade() { }
}

public abstract class FriendPower : CustomPowerModel
{
    public override string CustomPackedIconPath => "res://FunnyFriends/images/placeholder.png";
    public override string CustomBigIconPath => CustomPackedIconPath;
    public override PowerStackType StackType => PowerStackType.Counter;
}
