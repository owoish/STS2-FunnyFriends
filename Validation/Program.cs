using System.Reflection;
using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.ValueProps;
using MegaCrit.Sts2.Core.Entities.Merchant;

// Run against the real installed game DLL. Stub only engine/UI entry points, never gameplay commands.
var harness = new Harmony("FunnyFriends.Validation.EngineStubs");
harness.Patch(AccessTools.Method(typeof(Godot.OS), nameof(Godot.OS.GetCmdlineArgs)), prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Args)));
harness.Patch(AccessTools.Method(typeof(Godot.OS), nameof(Godot.OS.HasFeature)), prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.No)));
TestMode.IsOn = true;
harness.Patch(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Logging.ConsoleLogPrinter), "Print"), prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Log)));
harness.Patch(AccessTools.PropertyGetter(typeof(MegaCrit.Sts2.Core.Saves.SaveManager), "Instance"), prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.NoSaveManager)));
harness.Patch(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Localization.LocString), "Exists", [typeof(string), typeof(string)]), prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.No)));
harness.Patch(AccessTools.PropertyGetter(typeof(RelicModel), "HoverTipsExcludingRelic"), prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.HoverTips)));
harness.Patch(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Localization.LocString), "GetFormattedText"), prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Text)));
AccessTools.Field(typeof(ReflectionHelper), "_modTypes").SetValue(null, typeof(Ed).Assembly.GetTypes());
AccessTools.Property(typeof(MegaCrit.Sts2.Core.Modding.ModManager), "State").SetValue(null, MegaCrit.Sts2.Core.Modding.ModManagerState.Initialized);
FunnyFriends.Main.Initialize();
// Exercise BaseLib's real act catalogue patch without initializing its Godot UI.
harness.CreateClassProcessor(typeof(BaseLib.Abstracts.CustomActModel).Assembly
    .GetType("BaseLib.Patches.Content.ModelDbCustomActsPatch", throwOnError: true)!).Patch();
harness.CreateClassProcessor(typeof(BaseLib.Abstracts.CustomCharacterModel).Assembly
    .GetType("BaseLib.Patches.Content.AddCustomCharacters", throwOnError: true)!).Patch();
Console.WriteLine("PASS: all mod Harmony patches resolve against installed game API");
var types = typeof(Ed).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(AbstractModel).IsAssignableFrom(t)).ToArray();
ModelDb.Init();
Console.WriteLine($"PASS: instantiated {types.Length} content models with BaseLib registration");
foreach (var type in types)
{
    var model = ModelDb.GetById<AbstractModel>(ModelDb.GetId(type));
    if (model is BaseLib.Abstracts.ILocalizationProvider provider && provider.Localization?.Count < 2) throw new Exception($"Missing localization: {type.Name}");
}
Console.WriteLine("PASS: content localization exists");
MegaCrit.Sts2.Core.Modding.AssemblyInfo.Init();
MegaCrit.Sts2.Core.Modding.AssemblyInfo.MockTypes = types.ToDictionary(t => t, _ => ((MegaCrit.Sts2.Core.Modding.Mod?)null, true));
var savedSpireFieldPatch = typeof(BaseLib.Utils.SavedSpireField<RelicModel, string>).Assembly
    .GetType("BaseLib.Patches.Utils.SavedSpireFieldPatch", throwOnError: true)!;
harness.CreateClassProcessor(savedSpireFieldPatch).Patch();
MegaCrit.Sts2.Core.Multiplayer.Serialization.ModelIdSerializationCache.Init();
AccessTools.Method(savedSpireFieldPatch, "AddFieldsSorted").Invoke(null, null);
ModelDb.InitIds();
Assert(ModelDb.CardPool<TokenCardPool>().AllCards.OfType<BaseLib.Abstracts.CustomCardModel>().Count(c => c.GetType().Assembly == typeof(Ed).Assembly) == 7, "7 mod cards registered in vanilla token pool");
Assert(ModelDb.CardPool<StatusCardPool>().AllCards.OfType<CrossBomb>().Count() == 1
    && ModelDb.CardPool<StatusCardPool>().AllCards.OfType<StinkyCat>().Count() == 1,
    "CrossBomb and StinkyCat registered in vanilla status pool");
Assert(ModelDb.RelicPool<SharedRelicPool>().AllRelics.OfType<FriendRelic>().Count() == 27, "27 relics in shared pool");
Assert(ModelDb.RelicPool<RegentRelicPool>().AllRelics.OfType<Bangzhui>().Count() == 1, "Bangzhui only in Regent pool");
Assert(ModelDb.RelicPool<IroncladRelicPool>().AllRelics.OfType<PerfectCard>().Count() == 1, "PerfectCard only in Ironclad pool");

// Potion procurement plays a debug cue even in test mode. Keep the real inventory mutation.
var procurePotion = AccessTools.Method(typeof(PotionCmd), nameof(PotionCmd.TryToProcure), [typeof(PotionModel), typeof(Player), typeof(int)]);
var procureMoveNext = AccessTools.Method(procurePotion.GetCustomAttribute<System.Runtime.CompilerServices.AsyncStateMachineAttribute>()!.StateMachineType, "MoveNext");
harness.Patch(procureMoveNext, transpiler: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.SuppressDebugAudio)));
await ZodiacChecks.Run(Assert);
Assert(ModelDb.CardPool<ColorlessCardPool>().AllCards.Contains(ModelDb.Card<AngryUser>()), "Angry User is in the colorless pool");
Assert(ModelDb.CardPool<ColorlessCardPool>().AllCards.Contains(ModelDb.Card<PoisonBall>())
    && ModelDb.Card<PoisonBall>().Rarity == CardRarity.Uncommon
    && ModelDb.Card<PoisonBall>().Type == CardType.Skill
    && ModelDb.Card<PoisonBall>().EnergyCost.GetAmountToSpend() == 1
    && ModelDb.Card<PoisonBall>().MultiplayerConstraint == CardMultiplayerConstraint.MultiplayerOnly
    && ModelDb.Card<PoisonBall>().CustomPortraitPath == "res://FunnyFriends/portraits/poison-ball.tres",
    "Poison Ball is a 1-cost colorless uncommon multiplayer skill with its custom portrait");
Assert(ModelDb.CardPool<CurseCardPool>().AllCards.Contains(ModelDb.Card<AnthonyCurse>())
    && ModelDb.Card<AnthonyCurse>().CanonicalKeywords.ToHashSet().SetEquals([CardKeyword.Unplayable, CardKeyword.Eternal]),
    "Anthony Curse is Eternal and Unplayable in the curse pool");
Assert(ModelDb.RelicPool<NecrobinderRelicPool>().AllRelics.Contains(ModelDb.Relic<SuperNecrobinder>()),
    "Super Necrobinder is in the Necrobinder relic pool");

var circletRun = NewRun(1);
var circletOwner = circletRun.Players[0];
var savedPenNib = (PenNib)ModelDb.Relic<PenNib>().ToMutable();
AccessTools.Property(typeof(PenNib), nameof(PenNib.AttacksPlayed)).SetValue(savedPenNib, 4);
var legacyCirclet = (GoldenCirclet)ModelDb.Relic<GoldenCirclet>().ToMutable();
legacyCirclet.HiddenRelicSave = System.Text.Json.JsonSerializer.Serialize(savedPenNib.ToSerializable(),
    new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
var migrated = (PenNib)RelicModel.FromSerializable(legacyCirclet.ToSerializable());
var circletWriter = new MegaCrit.Sts2.Core.Multiplayer.Serialization.PacketWriter();
migrated.ToSerializable().Serialize(circletWriter);
var circletReader = new MegaCrit.Sts2.Core.Multiplayer.Serialization.PacketReader();
circletReader.Reset(circletWriter.Buffer);
var circletPacket = new MegaCrit.Sts2.Core.Saves.Runs.SerializableRelic();
circletPacket.Deserialize(circletReader);
var restoredEffect = (PenNib)RelicModel.FromSerializable(circletPacket);
circletOwner.AddRelicInternal(restoredEffect);
var regularPenNib = ModelDb.Relic<PenNib>().ToMutable();
circletOwner.AddRelicInternal(regularPenNib);
Assert(restoredEffect.AttacksPlayed == 4 && restoredEffect.Owner == circletOwner
    && ReferenceEquals(restoredEffect, circletOwner.GetRelic<PenNib>())
    && circletRun.IterateHookListeners(null).Count(relic => ReferenceEquals(relic, restoredEffect)) == 1,
    "Legacy Circlet becomes one real Pen Nib and keeps its native counter through the network packet");
Assert(restoredEffect.HoverTip.CanonicalModel is GoldenCirclet && regularPenNib.HoverTip.CanonicalModel is PenNib,
    "A disguised relic displays a Circlet tooltip without affecting another instance of the same relic");

var getCircletPool = AccessTools.Method(typeof(GoldenCirclet), "EligibleEffects");
var circletPool = (RelicModel[])getCircletPool.Invoke(null, [circletRun])!;
int strawberryIndex = Array.FindIndex(circletPool, relic => relic is Strawberry);
var secondPool = circletPool.Where(relic => relic is not Strawberry).ToArray();
Assert(strawberryIndex >= 0 && circletPool.Any(relic => relic is PaperPhrog),
    "Golden Circlet pool includes native pickups and relics that require direct inventory lookups");
ulong circletSeed = 0;
while (true)
{
    var rolls = new MegaCrit.Sts2.Core.Random.Rng(circletSeed);
    if (rolls.NextInt(circletPool.Length) == strawberryIndex
        && secondPool[rolls.NextInt(secondPool.Length)] is PaperPhrog or Anchor or PenNib) break;
    if (++circletSeed > 100_000) throw new Exception("Could not find a reproducible Circlet pickup sequence.");
}
ModelId? secondPick = null;
for (int peer = 0; peer < 2; peer++)
{
    var pickupRun = NewRun(1);
    var owner = pickupRun.Players[0];
    var rng = owner.PlayerRng.NonCombatGeneration;
    rng.LoadFromSerializable(new MegaCrit.Sts2.Core.Random.Rng(circletSeed).ToSerializable());
    int hp = owner.Creature.MaxHp;
    var firstEffect = await RelicCmd.Obtain(ModelDb.Relic<GoldenCirclet>().ToMutable(), owner);
    Assert(owner.Creature.MaxHp == hp + 7 && firstEffect is Strawberry
        && ReferenceEquals(owner.GetRelic<Strawberry>(), firstEffect)
        && firstEffect.HoverTip.CanonicalModel is GoldenCirclet,
        "Golden Circlet grants the actual Strawberry and executes its native pickup exactly once");
    var nextEffect = await RelicCmd.Obtain(ModelDb.Relic<GoldenCirclet>().ToMutable(), owner);
    secondPick ??= nextEffect.Id;
    Assert(rng.ToSerializable().counter == 2 && nextEffect.Id == secondPick && nextEffect is not Strawberry,
        "Golden Circlet draws again on the same floor in each peer's matching state");
    var replaced = ModelDb.Relic<Anchor>().ToMutable();
    await RelicCmd.Replace(nextEffect, replaced);
    Assert(replaced.HoverTip.CanonicalModel is GoldenCirclet,
        "The Circlet appearance survives native relic replacement");
}

async Task<string> NativePickupOrder(bool reversed)
{
    var run = NewRun(2);
    foreach (var player in run.Players)
    {
        for (int i = 0; i < 6; i++)
            await CardPileCmd.Add(run.CreateCard<StrikeIronclad>(player), PileType.Deck);
    }

    int sharedCounter = run.Rng.Niche.ToSerializable().counter;
    foreach (var player in reversed ? run.Players.Reverse() : run.Players)
    {
        var whetstone = ModelDb.Relic<Whetstone>().ToMutable();
        whetstone.Owner = player;
        await whetstone.AfterObtained();
    }

    Assert(run.Rng.Niche.ToSerializable().counter == sharedCounter,
        "Installed Whetstone uses each player's RNG, not the shared run RNG");
    return string.Join(";", run.Players.Select(player => string.Concat(player.Deck.Cards.Select(card => card.CurrentUpgradeLevel))));
}
Assert(await NativePickupOrder(false) == await NativePickupOrder(true),
    "Installed Whetstone gives both peers matching upgrades in opposite pickup orders");

var rewardCounterMethod = AccessTools.Method(typeof(DivineAnthony).Assembly.GetType("FunnyFriends.AnthonyRewardTracking")!, "Count");
foreach (bool skipFirst in new[] { false, true })
{
    var counterRun = NewRun(1);
    var owner = counterRun.Players[0];
    var divine = (DivineAnthony)ModelDb.Relic<DivineAnthony>().ToMutable();
    owner.AddRelicInternal(divine);
    var reward = (MegaCrit.Sts2.Core.Rewards.Reward)System.Runtime.CompilerServices.RuntimeHelpers
        .GetUninitializedObject(typeof(MegaCrit.Sts2.Core.Rewards.SpecialCardReward));
    AccessTools.Field(typeof(MegaCrit.Sts2.Core.Rewards.Reward), "<Player>k__BackingField").SetValue(reward, owner);
    foreach (int delta in skipFirst ? new[] { -1, 1, 1 } : [1, -1, -1])
        rewardCounterMethod.Invoke(null, [reward, delta]);
    Assert(divine.RewardScore == 1, "Divine Anthony gives a taken card precedence over a same-reward skip in either order");
}

var addPreview = AccessTools.Method(typeof(CardCmd), nameof(CardCmd.PreviewCardPileAdd),
    [typeof(CardPileAddResult), typeof(float), typeof(MegaCrit.Sts2.Core.Nodes.CommonUi.CardPreviewStyle)]);
var guardedPreview = AccessTools.Method(typeof(GoldenCirclet).Assembly.GetType("FunnyFriends.CardAddPreview")!, "Show",
    [typeof(CardPileAddResult), typeof(float), typeof(MegaCrit.Sts2.Core.Nodes.CommonUi.CardPreviewStyle)]);
var throwPreview = AccessTools.Method(typeof(EngineStubs), nameof(EngineStubs.ThrowCardPreview));
harness.Patch(addPreview, prefix: new HarmonyMethod(throwPreview));
try
{
    guardedPreview.Invoke(null, [
        default(CardPileAddResult), 1.2f, MegaCrit.Sts2.Core.Nodes.CommonUi.CardPreviewStyle.HorizontalLayout
    ]);
    Assert(EngineStubs.CardPreviewFailures == 1, "Visual-only preview failure returns control to gameplay");
}
finally
{
    harness.Unpatch(addPreview, throwPreview);
}

Assert(ModelDb.Card<Fx>().CanonicalKeywords.ToHashSet().SetEquals([CardKeyword.Exhaust, CardKeyword.Ethereal]), "fx has both Exhaust and Ethereal");
foreach (var card in ModelDb.CardPool<TokenCardPool>().AllCards.Concat(ModelDb.CardPool<StatusCardPool>().AllCards).OfType<BaseLib.Abstracts.CustomCardModel>().Where(c => c.GetType().Assembly == typeof(Ed).Assembly))
    Assert(card.CustomPortraitPath is { } portrait && portrait.StartsWith("res://FunnyFriends/portraits/") && portrait.EndsWith(".tres"), $"{card.GetType().Name} uses atlas portrait path");
foreach (var relic in types.Select(t => ModelDb.GetById<AbstractModel>(ModelDb.GetId(t))).OfType<FriendRelic>())
    Assert(relic.PackedIconPath.StartsWith("res://FunnyFriends/") && relic.PackedIconPath.EndsWith(".png"), $"{relic.GetType().Name} uses .png icon path");
foreach (var power in types.Select(t => ModelDb.GetById<AbstractModel>(ModelDb.GetId(t))).OfType<FriendPower>())
    if (power.CustomPackedIconPath is { } icon && icon.StartsWith("res://FunnyFriends/"))
        Assert(icon.EndsWith(".png"), $"{power.GetType().Name} uses .png power icon path");


var queueRelic = AccessTools.Method(typeof(Fx), "QueueRelicReward");
ModelId? expectedDeferredId = null;
for (int peer = 0; peer < 2; peer++)
{
    var run = NewRun(1);
    var player = run.Players[0];
    var room = new CombatRoom(new CombatState(runState: run));
    ((List<AbstractRoom>)AccessTools.Field(typeof(RunState), "_currentRooms").GetValue(run)!).Add(room);
    var fx = room.CombatState.CreateCard<Fx>(player);
    TestRngInjector.AddRelicOverride<Anchor>();
    queueRelic.Invoke(fx, [new MegaCrit.Sts2.Core.Random.Rng(123)]);
    Assert(player.Relics.Count == 0, "fx reserves its relic without obtaining it during combat (peer=" + peer + ")");
    var reward = (MegaCrit.Sts2.Core.Rewards.RelicReward)room.ExtraRewards[player].Single();
    expectedDeferredId ??= reward.Relic!.Id;
    Assert(reward.Relic!.Id == expectedDeferredId, "fx deferred relic agrees across independent peer states");
    var restoredReward = (MegaCrit.Sts2.Core.Rewards.RelicReward)MegaCrit.Sts2.Core.Rewards.Reward.FromSerializable(reward.ToSerializable(), player);
    Assert(restoredReward.Relic!.Id == reward.Relic.Id, "native extra reward serialization preserves the deferred relic");
    await restoredReward.SelectUnsynchronized();
    Assert(player.GetRelic<Anchor>() != null, "deferred relic can be obtained through the native post-combat reward path");
}
var lianxiRun = NewRun(1);
var lianxiRoom = new CombatRoom(new CombatState(runState: lianxiRun));
((List<AbstractRoom>)AccessTools.Field(typeof(RunState), "_currentRooms").GetValue(lianxiRun)!).Add(lianxiRoom);
TestRngInjector.AddRelicOverride<Lianxi>();
queueRelic.Invoke(lianxiRoom.CombatState.CreateCard<Fx>(lianxiRun.Players[0]), [new MegaCrit.Sts2.Core.Random.Rng(123)]);
Assert(lianxiRun.Players[0].GetRelic<Lianxi>() == null && ((MegaCrit.Sts2.Core.Rewards.RelicReward)lianxiRoom.ExtraRewards[lianxiRun.Players[0]].Single()).Relic is Lianxi, "fx defers Lianxi itself, so its pickup choices cannot start during combat");


var combatRun = NewRun(4);
var combat = new CombatState(runState: combatRun);
foreach (var player in combatRun.Players)
{
    player.ResetCombatState();
    combat.AddPlayer(player);
}
int[] energy = [0, 0, 1, 3];
for (int i = 0; i < energy.Length; i++) combatRun.Players[i].PlayerCombatState!.GainEnergy(energy[i]);
var pressure = combat.CreateCard<Pressure>(combatRun.Players[0]);
var pressureTarget = combatRun.Players[1];
var existingAllyCard = combat.CreateCard<StrikeIronclad>(pressureTarget);
var pressureTurnField = AccessTools.Field(typeof(CombatManager), "_turnState");
var prevPressureTurn = pressureTurnField.GetValue(CombatManager.Instance);
var pressureDummyEnemy = combat.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, null);
combat.AddCreature(pressureDummyEnemy);
var pressureTurnState = Activator.CreateInstance(pressureTurnField.FieldType, [combat])!;
AccessTools.Property(pressureTurnField.FieldType, "IsInProgress").SetValue(pressureTurnState, true);
pressureTurnField.SetValue(CombatManager.Instance, pressureTurnState);
try
{
await CardPileCmd.Add(existingAllyCard, PileType.Hand);
var pressurePlay = new CardPlay { Card = pressure, Target = pressureTarget.Creature, Player = combatRun.Players[0], ResultPile = PileType.Exhaust, Resources = new ResourceInfo { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 }, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
await (Task)AccessTools.Method(typeof(Pressure), "OnPlay").Invoke(pressure, [new ThrowingPlayerChoiceContext(), pressurePlay])!;
var pressureHand = PileType.Hand.GetPile(pressureTarget).Cards.ToArray();
Assert(existingAllyCard.Pile?.Type == PileType.Discard, "Pressure discards target ally's existing hand");
Assert(pressureHand.Length == 5 && pressureHand.All(c => c.Type == CardType.Attack && !c.IsUpgraded),
    "Pressure adds 5 random Attack cards to target ally's hand");
var pressurePoolIds = pressureTarget.Character.CardPool.AllCards.Select(c => c.Id).ToHashSet();
Assert(pressureHand.All(c => pressurePoolIds.Contains(c.Id)), "Pressure generates Attack cards from target ally's character pool");
var upgradedPressure = combat.CreateCard<Pressure>(combatRun.Players[0]);
CardCmd.Upgrade(upgradedPressure);
var upgradedPressurePlay = new CardPlay { Card = upgradedPressure, Target = pressureTarget.Creature, Player = combatRun.Players[0], ResultPile = PileType.Exhaust, Resources = new ResourceInfo { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 }, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
await (Task)AccessTools.Method(typeof(Pressure), "OnPlay").Invoke(upgradedPressure, [new ThrowingPlayerChoiceContext(), upgradedPressurePlay])!;
Assert(PileType.Hand.GetPile(pressureTarget).Cards.Count == 5
    && PileType.Hand.GetPile(pressureTarget).Cards.All(c => c.Type == CardType.Attack && c.IsUpgraded),
    "Upgraded Pressure discards hand and adds 5 upgraded random Attack cards");
}
finally
{
    pressureTurnField.SetValue(CombatManager.Instance, prevPressureTurn);
}
foreach (var player in combatRun.Players) Assert(player.PlayerCombatState!.Energy >= 0, "energy remains nonnegative");
var borrower = combatRun.Players[0];

var noBlock = (FxNoBlockPower)ModelDb.Power<FxNoBlockPower>().ToMutable();
AccessTools.Property(typeof(PowerModel), "Owner").SetValue(noBlock, borrower.Creature);
Assert(noBlock.ModifyBlockMultiplicative(borrower.Creature, 37, ValueProp.Unpowered, null, null) == 0, "fx no-block also blocks unpowered relic block");
Assert(noBlock.ModifyBlockMultiplicative(combatRun.Players[1].Creature, 37, ValueProp.Unpowered, null, null) == 1, "fx no-block does not affect allies");
var sanhua = (Sanhua)ModelDb.Relic<Sanhua>().ToMutable();
borrower.AddRelicInternal(sanhua);
Assert(sanhua.ModifyBlockMultiplicative(borrower.Creature, 10, ValueProp.Move, pressure, null) == 0, "Sanhua blocks card-sourced block");
Assert(sanhua.ModifyBlockMultiplicative(borrower.Creature, 10, ValueProp.Unpowered, pressure, null) == 0, "Sanhua also blocks unpowered card-sourced block");
Assert(sanhua.ModifyBlockMultiplicative(borrower.Creature, 37, ValueProp.Unpowered, null, null) == 1, "Sanhua preserves its own 37 block and other non-card sources");
Assert(sanhua.ModifyBlockMultiplicative(combatRun.Players[1].Creature, 10, ValueProp.Move, pressure, null) == 1, "Sanhua does not block teammates gaining block");


var bangzhuiRun = NewRun(1);
var bangzhuiPlayer = bangzhuiRun.Players[0];
var bangzhuiRelic = (Bangzhui)ModelDb.Relic<Bangzhui>().ToMutable();
Assert(bangzhuiRelic.Rarity == MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Rare && bangzhuiRelic.HasUponPickupEffect,
    "Bangzhui is a Rare Regent relic with a pickup effect");
bangzhuiPlayer.AddRelicInternal(bangzhuiRelic);
await bangzhuiRelic.AfterObtained();
Assert(bangzhuiPlayer.Deck.Cards.OfType<StinkyCat>().Count() == 0
    && bangzhuiPlayer.Deck.Cards.OfType<MegaCrit.Sts2.Core.Models.Cards.Begone>().Count() == 1,
    "Bangzhui adds Begone (and not StinkyCat) to deck on pickup");
// Enable the combat lifecycle gate for this isolated fixture, without replacing card-pile commands.
var runningGetter = AccessTools.PropertyGetter(typeof(CombatManager), "IsInProgress");
harness.Patch(runningGetter, prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Yes)));
try
{
    await ZodiacChecks.CheckCombat(Assert);

    var lessonRun = NewRun(2);
    var lessonOwner = lessonRun.Players[0];
    var lessonRoom = new CombatRoom(new CombatState(runState: lessonRun));
    lessonRun.PushRoom(lessonRoom);
    var lessonState = lessonRoom.CombatState;
    foreach (var participant in lessonRun.Players)
    {
        participant.ResetCombatState();
        lessonState.AddPlayer(participant);
    }

    var lessonContext = new ThrowingPlayerChoiceContext();
    var study = (StudyApp)ModelDb.Relic<StudyApp>().ToMutable();
    lessonOwner.AddRelicInternal(study);
    await study.AfterObtained();
    var deckHomework = lessonOwner.Deck.Cards.OfType<Homework>().Single();
    Assert(study.HomeworkAdded && deckHomework.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Slither
        && deckHomework.DynamicVars.HpLoss.BaseValue == 7 && deckHomework.Keywords.Contains(CardKeyword.Ethereal),
        "Study App permanently adds one Ethereal Slither Homework at pickup");
    var homework = (Homework)lessonState.CloneCard(deckHomework);
    homework.DeckVersion = deckHomework;
    int lessonHp = lessonOwner.Creature.CurrentHp;
    TestRngInjector.AddRelicOverride<Anchor>();
    var homeworkPlay = new CardPlay
    {
        Card = homework, Player = lessonOwner, ResultPile = PileType.None, Target = null, IsAutoPlay = false,
        Resources = new ResourceInfo { EnergySpent = 3, EnergyValue = 3, StarsSpent = 0, StarValue = 0 }, PlayIndex = 0, PlayCount = 1
    };
    await (Task)AccessTools.Method(typeof(Homework), "OnPlay").Invoke(homework, [lessonContext, homeworkPlay])!;
    Assert(lessonOwner.Creature.CurrentHp == lessonHp - 7 && homework.DynamicVars.HpLoss.BaseValue == 10
        && lessonRoom.ExtraRewards[lessonOwner].Single() is MegaCrit.Sts2.Core.Rewards.RelicReward,
        "Homework loses 7 HP, increases the future cost to 10, and queues a relic reward");
    var restoredStudy = (StudyApp)RelicModel.FromSerializable(study.ToSerializable());
    lessonOwner.AddRelicInternal(restoredStudy);
    await restoredStudy.BeforeRoomEntered(lessonRoom);
    Assert(lessonOwner.Deck.Cards.OfType<Homework>().Single() == deckHomework
        && deckHomework.DynamicVars.HpLoss.BaseValue == 10
        && CardModel.FromSerializable(deckHomework.ToSerializable()).DynamicVars.HpLoss.BaseValue == 10,
        "Study App avoids duplicate grants after load and the deck card saves its increased HP loss");
    CardCmd.Upgrade(deckHomework);
    Assert(deckHomework.IsUpgraded && !deckHomework.Keywords.Contains(CardKeyword.Ethereal)
        && deckHomework.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Slither,
        "Homework upgrade removes Ethereal and keeps Slither");

    var legacyStudy = (StudyApp)ModelDb.Relic<StudyApp>().ToMutable();
    lessonOwner.AddRelicInternal(legacyStudy);
    legacyStudy.HomeworkExtraHpLoss = 6;
    await legacyStudy.BeforeRoomEntered(lessonRoom);
    await legacyStudy.BeforeRoomEntered(lessonRoom);
    Assert(lessonOwner.Deck.Cards.OfType<Homework>().Select(card => card.DynamicVars.HpLoss.BaseValue).SequenceEqual([10m, 13m]),
        "Legacy Study App grants Homework once and preserves the old extra HP loss");

    var angryUser = lessonState.CreateCard<AngryUser>(lessonOwner);
    await CardPileCmd.Add(angryUser, PileType.Play);
    var angryPlay = new CardPlay
    {
        Card = angryUser, Player = lessonOwner, ResultPile = PileType.Discard, Target = null, IsAutoPlay = false,
        Resources = new ResourceInfo { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 }, PlayIndex = 0, PlayCount = 1
    };
    var playAngryUser = AccessTools.Method(typeof(AngryUser), "OnPlay");
    await (Task)playAngryUser.Invoke(angryUser, [lessonContext, angryPlay])!;
    CardCmd.Upgrade(angryUser);
    await (Task)playAngryUser.Invoke(angryUser, [lessonContext, angryPlay])!;
    Assert(lessonRun.Players.All(player => player.PlayerCombatState!.Hand.Cards.OfType<Anger>()
            .Select(card => card.IsUpgraded).SequenceEqual([false, true])),
        "Angry User adds ordinary or upgraded Anger to each player hand");

    var pbEnemy = lessonState.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, "pb-target");
    lessonState.AddCreature(pbEnemy);
    var poisonBall = lessonState.CreateCard<PoisonBall>(lessonOwner);
    await CardPileCmd.Add(poisonBall, PileType.Play);
    var otherCard = lessonState.CreateCard<StrikeIronclad>(lessonOwner);
    await poisonBall.AfterCardDrawn(lessonContext, otherCard, fromHandDraw: true);
    Assert(lessonOwner.Creature.GetPower<MegaCrit.Sts2.Core.Models.Powers.PoisonPower>() is null,
        "Poison Ball does not poison owner when a different card is drawn");
    await poisonBall.AfterCardDrawn(lessonContext, poisonBall, fromHandDraw: true);
    Assert(lessonOwner.Creature.GetPower<MegaCrit.Sts2.Core.Models.Powers.PoisonPower>()?.Amount == 1,
        "Drawing Poison Ball applies one Poison to its owner");
    var playPoisonBall = AccessTools.Method(typeof(PoisonBall), "OnPlay");
    var getPoisonBallLoc = AccessTools.Method(typeof(PoisonBall), "GetResultLocationForCardPlay");
    var pbPlay = new CardPlay
    {
        Card = poisonBall, Player = lessonOwner, Target = pbEnemy, ResultPile = PileType.Discard, IsAutoPlay = false,
        Resources = new ResourceInfo { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, PlayIndex = 0, PlayCount = 1
    };
    await (Task)playPoisonBall.Invoke(poisonBall, [lessonContext, pbPlay])!;
    Assert(pbEnemy.GetPower<MegaCrit.Sts2.Core.Models.Powers.PoisonPower>()?.Amount == 5
        && poisonBall.DynamicVars.Poison.BaseValue == 10,
        "Poison Ball applies 5 Poison and increases its combat Poison by 5");
    var pbLoc = (CardLocation)getPoisonBallLoc.Invoke(poisonBall, null)!;
    Assert(pbLoc.player == lessonRun.Players[1] && pbLoc.pileType == PileType.Draw && pbLoc.position == CardPilePosition.Random,
        "Poison Ball passes to a random living ally's draw pile");
    await (Task)playPoisonBall.Invoke(poisonBall, [lessonContext, pbPlay])!;
    Assert(pbEnemy.GetPower<MegaCrit.Sts2.Core.Models.Powers.PoisonPower>()?.Amount == 15
        && poisonBall.DynamicVars.Poison.BaseValue == 15,
        "Second Poison Ball play applies 10 Poison and scales to 15");
    var upgradedPb = lessonState.CreateCard<PoisonBall>(lessonOwner);
    CardCmd.Upgrade(upgradedPb);
    Assert(upgradedPb.DynamicVars.Poison.BaseValue == 7 && upgradedPb.DynamicVars["Increase"].BaseValue == 7,
        "Upgraded Poison Ball starts at 7 Poison and increases by 7");
    var upgPlay = new CardPlay
    {
        Card = upgradedPb, Player = lessonOwner, Target = pbEnemy, ResultPile = PileType.Discard, IsAutoPlay = false,
        Resources = new ResourceInfo { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, PlayIndex = 0, PlayCount = 1
    };
    await (Task)playPoisonBall.Invoke(upgradedPb, [lessonContext, upgPlay])!;
    Assert(pbEnemy.GetPower<MegaCrit.Sts2.Core.Models.Powers.PoisonPower>()?.Amount == 22
        && upgradedPb.DynamicVars.Poison.BaseValue == 14,
        "Upgraded Poison Ball applies 7 Poison and scales to 14");
    lessonState.RemoveCreature(pbEnemy);

    var curse = lessonState.CreateCard<AnthonyCurse>(lessonOwner);
    await CardPileCmd.Add(curse, PileType.Hand);
    await CreatureCmd.GainBlock(lessonOwner.Creature, 27, ValueProp.Unpowered, null);
    await curse.BeforeFlushLate(lessonContext, lessonOwner);
    await CardPileCmd.Add(curse, PileType.Discard);
    await curse.AfterSideTurnEnd(lessonContext, CombatSide.Player, [lessonOwner.Creature]);
    Assert(lessonOwner.Creature.Block == 15, "Anthony Curse caps block after the hand has been discarded");

    var divine = (DivineAnthony)ModelDb.Relic<DivineAnthony>().ToMutable();
    lessonOwner.AddRelicInternal(divine);
    await CardPileCmd.Add(Enumerable.Range(0, 10).Select(_ => lessonState.CreateCard<StrikeIronclad>(lessonOwner)).ToArray(), PileType.Draw);
    divine.RewardScore = 2;
    await divine.BeforeCombatStart();
    divine.RewardScore = -3;
    await divine.BeforeCombatStart();
    Assert(lessonOwner.PlayerCombatState!.DrawPile.Cards.OfType<Joy>().Count() == 2
        && lessonOwner.PlayerCombatState.DrawPile.Cards.OfType<Sadness>().Count() == 3
        && !lessonOwner.PlayerCombatState.DrawPile.Cards.TakeLast(5).All(card => card is Joy or Sadness),
        "Divine Anthony shuffles Joy or Sadness into the draw pile according to the signed score");

    var spirit = (SpiritAnthony)ModelDb.Relic<SpiritAnthony>().ToMutable();
    lessonOwner.AddRelicInternal(spirit);
    int drawSize = lessonOwner.PlayerCombatState.DrawPile.Cards.Count;
    await spirit.BeforeCombatStart();
    Assert(lessonOwner.PlayerCombatState.DrawPile.Cards.Count == drawSize + 10
        && lessonOwner.Deck.Cards.OfType<Homework>().Count() == 2, "Spirit Anthony adds ten temporary cards to the draw pile");


    var bashRun = NewRun(2);
    var bashOwner = bashRun.Players[0];
    var bashAlly = bashRun.Players[1];
    var bashCombat = new CombatState(runState: bashRun);
    foreach (var participant in bashRun.Players) { participant.ResetCombatState(); bashCombat.AddPlayer(participant); }
    var perfectCard = ModelDb.Relic<PerfectCard>().ToMutable();
    bashOwner.AddRelicInternal(perfectCard);
    var bash = bashCombat.CreateCard<Bash>(bashOwner);
    var allyBash = bashCombat.CreateCard<Bash>(bashAlly);
    var strike = bashCombat.CreateCard<StrikeIronclad>(bashOwner);
    await CardPileCmd.Add([bash, strike], PileType.Draw);
    await CardPileCmd.Add(allyBash, PileType.Draw);
    Assert(!perfectCard.HasUponPickupEffect && bash.EnergyCost.GetAmountToSpend() == 1
        && allyBash.EnergyCost.GetAmountToSpend() == 2 && strike.EnergyCost.GetAmountToSpend() == 1,
        "PerfectCard has no pickup effect and discounts only its owner's Bash");
    bash.EnergyCost.SetUntilPlayed(0);
    Assert(bash.EnergyCost.GetAmountToSpend() == 0, "PerfectCard keeps free Bash at zero cost");

    foreach (var (players, rest, interveningShop) in new[] { (1, false, false), (2, false, false), (2, true, false), (4, true, true) })
    {
        var run = NewRun(players);
        var owner = run.Players[0];
        var state = new CombatState(runState: run);
        foreach (var participant in run.Players) { participant.ResetCombatState(); state.AddPlayer(participant); }
        var ed = (Ed)ModelDb.Relic<Ed>().ToMutable();
        owner.AddRelicInternal(ed);
        Assert(ed.IsAllowed(run) == (players > 1), "ed is excluded from singleplayer relic rolls");
        if (rest) await ed.AfterRoomEntered(new RestSiteRoom());
        if (interveningShop) await ed.AfterRoomEntered(new MerchantRoom());
        var restored = (Ed)RelicModel.FromSerializable(ed.ToSerializable());
        Assert(restored.BerriesRipened == (rest && !interveningShop), "ed persists the immediately preceding rest-site flag");
        await ed.AfterRoomEntered(new CombatRoom(state));
        var shuffleCount = run.Rng.Shuffle.ToSerializable().counter;
        await ed.BeforeCombatStart();
        var draw = owner.PlayerCombatState!.DrawPile.Cards;
        Assert(draw.Count == (players > 1 ? 3 : 0) && draw.All(c => rest && !interveningShop ? c is RipeGreenBerry : c is GreenBerry)
            && !ed.BerriesRipened && owner.Deck.Cards.All(c => c is not BerryCard)
            && run.Rng.Shuffle.ToSerializable().counter == shuffleCount + (players > 1 ? 3 : 0),
            "ed uses synchronized random insertion for the expected berries and consumes the flag");
    }
    // Draw plays a debug audio cue even in test mode. Keep native draw logic and bypass that cue.
    var drawInternal = AccessTools.Method(typeof(CardPileCmd), "DrawInternal");
    var drawMoveNext = AccessTools.Method(drawInternal.GetCustomAttributes(typeof(System.Runtime.CompilerServices.AsyncStateMachineAttribute), false)
        .Cast<System.Runtime.CompilerServices.AsyncStateMachineAttribute>().Single().StateMachineType, "MoveNext");
    harness.Patch(drawMoveNext, transpiler: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.SuppressDebugAudio)));
    foreach (bool ripe in new[] { false, true })
    {
        var run = NewRun(2);
        var owner = run.Players[0];
        var ally = run.Players[1];
        var state = new CombatState(runState: run);
        foreach (var participant in run.Players)
        {
            participant.ResetCombatState();
            state.AddPlayer(participant);
            for (int i = 0; i < 2; i++)
                await CardPileCmd.Add(state.CreateCard<SnakeDoesNotBite>(participant), PileType.Draw);
        }
        await CreatureCmd.SetCurrentHp(ally.Creature, ally.Creature.MaxHp - 5);
        var berry = ripe ? (BerryCard)state.CreateCard<RipeGreenBerry>(owner) : state.CreateCard<GreenBerry>(owner);
        await CardPileCmd.Add(berry, PileType.Play);
        var play = new CardPlay { Card = berry, Player = owner, Target = ally.Creature, ResultPile = PileType.Exhaust, Resources = new ResourceInfo { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 }, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
        await (Task)AccessTools.Method(typeof(BerryCard), "OnPlay").Invoke(berry, [new ThrowingPlayerChoiceContext(), play])!;
        Assert(berry.TargetType == TargetType.AnyAlly && berry.Keywords.Contains(CardKeyword.Exhaust)
            && berry.EnergyCost.GetResolved() == 0 && ally.Creature.Block == 8
            && owner.Creature.Block == 0 && owner.PlayerCombatState!.Hand.Cards.Count == 2
            && ally.PlayerCombatState!.Hand.Cards.Count == (ripe ? 2 : 0)
            && (ally.Creature.GetPower<MegaCrit.Sts2.Core.Models.Powers.PoisonPower>()?.Amount ?? 0) == (ripe ? 0 : 3)
            && ally.Creature.CurrentHp == ally.Creature.MaxHp - (ripe ? 2 : 5),
            "berry applies the specified ally effects and draws (ripe=" + ripe + ")");
    }
    // Test Bangzhui combat start + StinkyCat Status card (Unplayable, draw 1 on draw, +3 Joy on exhaust or transform).
    var catRun = NewRun(1);
    var catPlayer = catRun.Players[0];
    catPlayer.ResetCombatState();
    var catCombat = new CombatState(runState: catRun) { CurrentSide = CombatSide.Player };
    catCombat.AddPlayer(catPlayer);
    var bangzhuiCombatRelic = (Bangzhui)ModelDb.Relic<Bangzhui>().ToMutable();
    catPlayer.AddRelicInternal(bangzhuiCombatRelic);
    await bangzhuiCombatRelic.BeforeCombatStart();
    var shuffledCat = PileType.Draw.GetPile(catPlayer).Cards.OfType<StinkyCat>().SingleOrDefault();
    Assert(shuffledCat is not null
        && shuffledCat.Type == CardType.Status
        && shuffledCat.Rarity == CardRarity.Status
        && shuffledCat.Keywords.Contains(CardKeyword.Unplayable),
        "Bangzhui shuffles an Unplayable Status StinkyCat into Draw pile at combat start");
    await CardPileCmd.Add(shuffledCat!, PileType.Hand);
    await CardPileCmd.Add(catCombat.CreateCard<StrikeIronclad>(catPlayer), PileType.Draw);
    int handBeforeCatDraw = PileType.Hand.GetPile(catPlayer).Cards.Count;
    Assert(!shuffledCat!.ShouldRetainThisTurn, "StinkyCat does not have Retain before being drawn");
    await shuffledCat.AfterCardDrawn(new ThrowingPlayerChoiceContext(), shuffledCat, fromHandDraw: false);
    Assert(PileType.Hand.GetPile(catPlayer).Cards.Count == handBeforeCatDraw + 1
        && shuffledCat.ShouldRetainThisTurn,
        "StinkyCat draws 1 card and gains Retain for that turn when drawn");
    shuffledCat.EndOfTurnCleanup();
    Assert(!shuffledCat.ShouldRetainThisTurn, "StinkyCat loses single-turn Retain after turn end");
    int joysBeforeExhaust = PileType.Hand.GetPile(catPlayer).Cards.Count(c => c is MegaCrit.Sts2.Core.Models.Cards.Joy);
    await shuffledCat.AfterCardExhausted(new ThrowingPlayerChoiceContext(), shuffledCat, causedByEthereal: false);
    Assert(PileType.Hand.GetPile(catPlayer).Cards.Count(c => c is MegaCrit.Sts2.Core.Models.Cards.Joy) == joysBeforeExhaust + 3,
        "StinkyCat adds 3 Joy to hand when exhausted");
    var catToTransform = catCombat.CreateCard<StinkyCat>(catPlayer);
    await CardPileCmd.Add(catToTransform, PileType.Hand);
    int joysBeforeTransform = PileType.Hand.GetPile(catPlayer).Cards.Count(c => c is MegaCrit.Sts2.Core.Models.Cards.Joy);
    await CardCmd.Transform(catToTransform, catCombat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.MinionStrike>(catPlayer));
    Assert(PileType.Hand.GetPile(catPlayer).Cards.Count(c => c is MegaCrit.Sts2.Core.Models.Cards.Joy) == joysBeforeTransform + 3,
        "StinkyCat adds 3 Joy to hand when transformed");

    // Test Alster: 2 Ritual on combat start + 25% more enemy damage taken.
    var alsterRelic = (Alster)ModelDb.Relic<Alster>().ToMutable();
    catPlayer.AddRelicInternal(alsterRelic);
    await alsterRelic.BeforeCombatStart();
    var alsterEnemy = catCombat.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, null);
    catCombat.AddCreature(alsterEnemy);
    Assert(catPlayer.Creature.GetPower<MegaCrit.Sts2.Core.Models.Powers.RitualPower>()?.Amount == 2,
        "Alster grants 2 Ritual at combat start");
    Assert(alsterRelic.ModifyDamageMultiplicative(catPlayer.Creature, 10, ValueProp.Move, alsterEnemy, null, null) == 1.25m
        && alsterRelic.ModifyDamageMultiplicative(alsterEnemy, 10, ValueProp.Move, catPlayer.Creature, null, null) == 1m,
        "Alster increases enemy attack damage taken by 25%");

    // Test Kitty: snapshots hand before flush (Uncommon/Rare blocks extra turn even after hand is flushed),
    // retains current Block on extra turn (no bonus energy/draw), once per combat.
    var kittyRun = NewRun(1);
    var kittyPlayer = kittyRun.Players[0];
    kittyPlayer.ResetCombatState();
    var kittyCombat = new CombatState(runState: kittyRun) { CurrentSide = CombatSide.Player };
    kittyCombat.AddPlayer(kittyPlayer);
    var kittyRelic = (Kitty)ModelDb.Relic<Kitty>().ToMutable();
    kittyPlayer.AddRelicInternal(kittyRelic);
    var kittyCtx = new ThrowingPlayerChoiceContext();
    await kittyRelic.BeforeCombatStart();
    await kittyRelic.AfterSideTurnStart(CombatSide.Player, [kittyPlayer.Creature], kittyCombat);
    var uncommonInHand = kittyCombat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.Inflame>(kittyPlayer);
    await CardPileCmd.Add(uncommonInHand, PileType.Hand);
    await kittyRelic.BeforeFlushLate(kittyCtx, kittyPlayer);
    await CardPileCmd.Add(uncommonInHand, PileType.Discard); // simulate FlushPlayerHand emptying hand before ShouldTakeExtraTurnEarly
    Assert(!kittyRelic.ShouldTakeExtraTurnEarly(kittyPlayer), "Kitty does not trigger when hand had an Uncommon card before flush");
    await kittyRelic.AfterSideTurnStart(CombatSide.Player, [kittyPlayer.Creature], kittyCombat);
    var rareInHand = kittyCombat.CreateCard<MegaCrit.Sts2.Core.Models.Cards.DemonForm>(kittyPlayer);
    await CardPileCmd.Add(rareInHand, PileType.Hand);
    await kittyRelic.BeforeFlushLate(kittyCtx, kittyPlayer);
    await CardPileCmd.Add(rareInHand, PileType.Discard);
    Assert(!kittyRelic.ShouldTakeExtraTurnEarly(kittyPlayer), "Kitty does not trigger when hand had a Rare card before flush");
    await kittyRelic.AfterSideTurnStart(CombatSide.Player, [kittyPlayer.Creature], kittyCombat);
    var strikeInHand = kittyCombat.CreateCard<StrikeIronclad>(kittyPlayer);
    await CardPileCmd.Add(strikeInHand, PileType.Hand);
    await kittyRelic.BeforeFlushLate(kittyCtx, kittyPlayer);
    await CardPileCmd.Add(strikeInHand, PileType.Discard);
    Assert(kittyRelic.ShouldTakeExtraTurnEarly(kittyPlayer), "Kitty triggers extra turn when hand has no Uncommon or Rare cards");
    Assert(kittyRelic.ShouldClearBlock(kittyPlayer.Creature), "Kitty does not retain Block on normal turns");
    await kittyRelic.AfterTakingExtraTurn(kittyPlayer);
    Assert(!kittyRelic.ShouldTakeExtraTurnEarly(kittyPlayer), "Kitty triggers only once per combat");
    Assert(!kittyRelic.ShouldClearBlock(kittyPlayer.Creature), "Kitty retains current Block when entering the extra turn");
    await kittyRelic.AfterSideTurnStart(CombatSide.Player, [kittyPlayer.Creature], kittyCombat);
    Assert(kittyRelic.ShouldClearBlock(kittyPlayer.Creature), "Kitty only retains Block for the extra turn, not subsequent turns");
    for (int d = 0; d < 3; d++)
        await CardPileCmd.Add(kittyCombat.CreateCard<DefendIronclad>(kittyPlayer), PileType.Draw);
    int kittyEnergyBefore = kittyPlayer.PlayerCombatState!.Energy;
    int kittyHandBefore = PileType.Hand.GetPile(kittyPlayer).Cards.Count;
    await kittyRelic.AfterPlayerTurnStart(kittyCtx, kittyPlayer);
    Assert(kittyPlayer.PlayerCombatState!.Energy == kittyEnergyBefore
        && PileType.Hand.GetPile(kittyPlayer).Cards.Count == kittyHandBefore,
        "Kitty no longer grants bonus Energy or extra Draw on the extra turn");
    await ZodiacChecks.CheckNewCombat(Assert);
    harness.Unpatch(drawMoveNext, HarmonyPatchType.Transpiler, harness.Id);
}
finally { harness.Unpatch(runningGetter, HarmonyPatchType.Prefix, harness.Id); }
var blasphemer = (BlasphemerPower)ModelDb.Power<BlasphemerPower>().ToMutable();
AccessTools.Property(typeof(PowerModel), "Owner").SetValue(blasphemer, borrower.Creature);
await blasphemer.AfterApplied(null, null);
Assert(blasphemer.ModifyDamageMultiplicative(combatRun.Players[1].Creature, 10, ValueProp.Move, borrower.Creature, pressure, null) == 3, "blasphemer triples owner's attack damage on application turn");
Assert(blasphemer.ModifyDamageMultiplicative(borrower.Creature, 10, ValueProp.Move, combatRun.Players[1].Creature, null, null) == 1, "blasphemer does not amplify allies' damage");

var pickupA = NewRun(1);
var anthony = (Anthony)ModelDb.Relic<Anthony>().ToMutable();
pickupA.Players[0].AddRelicInternal(anthony);
var anthonyStackProp = AccessTools.Property(typeof(RunManager), nameof(RunManager.CardSelectorStack));
var prevAnthonyStack = anthonyStackProp.GetValue(RunManager.Instance);
var prevAnthonyNetId = MegaCrit.Sts2.Core.Context.LocalContext.NetId;
var anthonyChoicesProp = AccessTools.Property(typeof(RunManager), nameof(RunManager.PlayerChoiceSynchronizer));
var prevAnthonyChoices = anthonyChoicesProp.GetValue(RunManager.Instance);
var net = (MegaCrit.Sts2.Core.Multiplayer.NetSingleplayerGameService)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MegaCrit.Sts2.Core.Multiplayer.NetSingleplayerGameService));
var pickedIndices = new[] { 0, 2, 4, 6, 8, 10, 11, 12, 13, 14 };
try
{
    using var choicesA = new MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceSynchronizer(net, pickupA);
    anthonyChoicesProp.SetValue(RunManager.Instance, choicesA);
    anthonyStackProp.SetValue(RunManager.Instance, new MegaCrit.Sts2.Core.CardSelection.CardSelectorStack(pickupA));
    MegaCrit.Sts2.Core.Context.LocalContext.NetId = pickupA.Players[0].NetId;
    var selectorA = new MegaCrit.Sts2.Core.TestSupport.TestCardSelector();
    selectorA.PrepareToSelect(pickedIndices);
    using var scopeA = MegaCrit.Sts2.Core.CardSelection.CardSelectorStack.SetTestSelector(selectorA);
    await anthony.AfterObtained();
}
finally
{
    anthonyChoicesProp.SetValue(RunManager.Instance, prevAnthonyChoices);
    anthonyStackProp.SetValue(RunManager.Instance, prevAnthonyStack);
    MegaCrit.Sts2.Core.Context.LocalContext.NetId = prevAnthonyNetId;
}
var pickupB = NewRun(1);
var replayed = (Anthony)RelicModel.FromSerializable(anthony.ToSerializable());
pickupB.Players[0].AddRelicInternal(replayed);
try
{
    using var choicesB = new MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceSynchronizer(net, pickupB);
    anthonyChoicesProp.SetValue(RunManager.Instance, choicesB);
    anthonyStackProp.SetValue(RunManager.Instance, new MegaCrit.Sts2.Core.CardSelection.CardSelectorStack(pickupB));
    MegaCrit.Sts2.Core.Context.LocalContext.NetId = pickupB.Players[0].NetId;
    var selectorB = new MegaCrit.Sts2.Core.TestSupport.TestCardSelector();
    selectorB.PrepareToSelect(pickedIndices);
    using var scopeB = MegaCrit.Sts2.Core.CardSelection.CardSelectorStack.SetTestSelector(selectorB);
    await replayed.AfterObtained();
}
finally
{
    anthonyChoicesProp.SetValue(RunManager.Instance, prevAnthonyChoices);
    anthonyStackProp.SetValue(RunManager.Instance, prevAnthonyStack);
    MegaCrit.Sts2.Core.Context.LocalContext.NetId = prevAnthonyNetId;
}
Assert(pickupA.Players[0].Deck.Cards.Count == 10, "Anthony adds exactly ten cards");
Assert(pickupA.Players[0].Deck.Cards.Select(c => c.Id).SequenceEqual(pickupB.Players[0].Deck.Cards.Select(c => c.Id)), "Anthony pickup replay from post-obtain serialization produces identical cards");
Assert(anthony.RollIndex == replayed.RollIndex, "Anthony pickup does not advance a serialized RNG counter twice");

var neow = (Neow)ModelDb.Event<Neow>().ToMutable();
var options = (IEnumerable<MegaCrit.Sts2.Core.Events.EventOption>)AccessTools.Property(typeof(Neow), "PositiveOptions").GetValue(neow)!;
Assert(options.Count(o => o.Relic is FriendRelic) == 3, "Neow compendium includes all three custom options");
var pael = (Pael)ModelDb.Event<Pael>().ToMutable();
var paelPool3Prop = AccessTools.Property(typeof(Pael), "OptionPool3");
var paelCompendium = (List<MegaCrit.Sts2.Core.Events.EventOption>)paelPool3Prop.GetValue(pael)!;
Assert(paelCompendium.Count(o => o.Relic is PondFish) == 1, "Pael compendium includes PondFish once");
var charField = AccessTools.Field(typeof(Player), "<Character>k__BackingField")!;
Player MakeCharPlayer<TChar>(ulong id) where TChar : CharacterModel
{
    var p = Player.CreateForNewRun<Deprived>(UnlockState.all, id);
    charField.SetValue(p, ModelDb.Character<TChar>());
    return p;
}
var ironcladRun = RunState.CreateForTest(players: [MakeCharPlayer<Ironclad>(1)], seed: "PONDFISH1");
var paelForIronclad = (Pael)ModelDb.Event<Pael>().ToMutable();
AccessTools.Property(typeof(EventModel), "Owner").SetValue(paelForIronclad, ironcladRun.Players[0]);
Assert(((List<MegaCrit.Sts2.Core.Events.EventOption>)paelPool3Prop.GetValue(paelForIronclad)!).Any(o => o.Relic is PondFish),
    "Pael offers PondFish to non-Necrobinder characters");
var necroRun = RunState.CreateForTest(players: [MakeCharPlayer<Necrobinder>(1)], seed: "PONDFISH2");
var paelForNecro = (Pael)ModelDb.Event<Pael>().ToMutable();
AccessTools.Property(typeof(EventModel), "Owner").SetValue(paelForNecro, necroRun.Players[0]);
Assert(!((List<MegaCrit.Sts2.Core.Events.EventOption>)paelPool3Prop.GetValue(paelForNecro)!).Any(o => o.Relic is PondFish),
    "Pael excludes PondFish for Necrobinder");

// PondFish transforms character, starter relic, character cards by index, and builds 2 removals + 8 filtered card rewards.
var pfPlayer = ironcladRun.Players[0];
pfPlayer.AddRelicInternal(ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.BurningBlood>().ToMutable());
foreach (var starterCard in ModelDb.Character<Ironclad>().StartingDeck)
    await CardPileCmd.Add(ironcladRun.CreateCard(starterCard, pfPlayer), PileType.Deck);
// Upgrade and enchant one Strike to verify Strike -> StrikeNecrobinder preserves 1 upgrade + enchantment.
var upgradedStrike = pfPlayer.Deck.Cards.OfType<StrikeIronclad>().First();
CardCmd.Upgrade(upgradedStrike);
CardCmd.Enchant<MegaCrit.Sts2.Core.Models.Enchantments.Slither>(upgradedStrike, 1);
pfPlayer.PopulateRelicGrabBagIfNecessary(new MegaCrit.Sts2.Core.Random.Rng(42));
var colorlessKeep = ironcladRun.CreateCard<AngryUser>(pfPlayer);
await CardPileCmd.Add(colorlessKeep, PileType.Deck);
var oldPoolCards = ModelDb.Character<Ironclad>().CardPool.AllCards.ToArray();
var necroPoolCards = ModelDb.Character<Necrobinder>().CardPool.AllCards.ToArray();
var expectedTransformedIds = pfPlayer.Deck.Cards
    .Select(c =>
    {
        int idx = Array.FindIndex(oldPoolCards, p => p.Id == c.Id);
        if (idx < 0) return c.Id;
        if (c.Rarity == CardRarity.Basic && c.Tags.Contains(CardTag.Strike)) return ModelDb.Card<StrikeNecrobinder>().Id;
        if (c.Rarity == CardRarity.Basic && c.Tags.Contains(CardTag.Defend)) return ModelDb.Card<DefendNecrobinder>().Id;
        return idx < necroPoolCards.Length ? necroPoolCards[idx].Id : ModelDb.Card<Unleash>().Id;
    })
    .Concat([ModelDb.Card<Bodyguard>().Id, ModelDb.Card<Unleash>().Id])
    .OrderBy(id => id.ToString(), StringComparer.Ordinal)
    .ToArray();
var pfRelic = (PondFish)ModelDb.Relic<PondFish>().ToMutable();
pfPlayer.AddRelicInternal(pfRelic);
await pfRelic.AfterObtained();
Assert(pfPlayer.Character is Necrobinder, "PondFish transforms player character into Necrobinder");
Assert(pfPlayer.GetRelic<MegaCrit.Sts2.Core.Models.Relics.BoundPhylactery>() != null
    && pfPlayer.GetRelic<MegaCrit.Sts2.Core.Models.Relics.BurningBlood>() == null,
    "PondFish replaces BurningBlood with BoundPhylactery");
Assert(pfPlayer.Deck.Cards.Select(c => c.Id).OrderBy(id => id.ToString(), StringComparer.Ordinal).SequenceEqual(expectedTransformedIds),
    "PondFish maps Strike/Defend to Necrobinder Strike/Defend, transforms other character cards by index, and preserves non-character cards");
Assert(pfPlayer.Deck.Cards.OfType<StrikeNecrobinder>().Count(c => c.CurrentUpgradeLevel == 1 && c.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Slither) == 1,
    "PondFish preserves up to 1 upgrade level and compatible enchantments on transformed cards");
Assert(pfPlayer.Deck.Cards.OfType<Bodyguard>().Any(c => c.IsUpgraded)
    && pfPlayer.Deck.Cards.OfType<Unleash>().Any(c => c.IsUpgraded),
    "PondFish adds an upgraded Bodyguard and an upgraded Unleash to the deck");
Assert(Player.FromSerializable(pfPlayer.ToSerializable()).Character is Necrobinder,
    "PondFish character change survives player serialization");
var pfRewards = pfRelic.BuildCompensationRewards(pfPlayer, ModelDb.Character<Necrobinder>());
Assert(pfRewards.Count == 10 && pfRewards.OfType<MegaCrit.Sts2.Core.Rewards.CardRemovalReward>().Count() == 2
    && pfRewards.OfType<MegaCrit.Sts2.Core.Rewards.CardReward>().Count() == 8,
    "PondFish builds 2 CardRemovalRewards and 8 CardRewards");
var expectedBuckets = new (CardRarity Rarity, CardType Type)[]
{
    (CardRarity.Common, CardType.Attack), (CardRarity.Common, CardType.Skill),
    (CardRarity.Uncommon, CardType.Attack), (CardRarity.Uncommon, CardType.Skill), (CardRarity.Uncommon, CardType.Power),
    (CardRarity.Rare, CardType.Attack), (CardRarity.Rare, CardType.Skill), (CardRarity.Rare, CardType.Power)
};
var cardRewards = pfRewards.OfType<MegaCrit.Sts2.Core.Rewards.CardReward>().ToArray();
for (int bi = 0; bi < expectedBuckets.Length; bi++)
{
    var offered = MegaCrit.Sts2.Core.Factories.CardFactory.CreateForReward(pfPlayer, 3, cardRewards[bi].Options).Select(r => r.Card).ToArray();
    Assert(offered.Length == 3 && offered.All(c => c.Rarity == expectedBuckets[bi].Rarity && c.Type == expectedBuckets[bi].Type),
        $"PondFish reward {bi} offers 3 {expectedBuckets[bi].Rarity} {expectedBuckets[bi].Type} cards");
}
// Touch of Orobas upgraded starter relic -> PhylacteryUnbound
var upgradedStarterRun = RunState.CreateForTest(players: [MakeCharPlayer<Ironclad>(1)], seed: "PONDFISH3");
var upgradedPlayer = upgradedStarterRun.Players[0];
upgradedPlayer.AddRelicInternal(ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.BlackBlood>().ToMutable());
var pfRelic2 = (PondFish)ModelDb.Relic<PondFish>().ToMutable();
upgradedPlayer.AddRelicInternal(pfRelic2);
await pfRelic2.AfterObtained();
Assert(upgradedPlayer.GetRelic<MegaCrit.Sts2.Core.Models.Relics.PhylacteryUnbound>() != null
    && upgradedPlayer.GetRelic<MegaCrit.Sts2.Core.Models.Relics.BlackBlood>() == null,
    "PondFish replaces TouchOfOrobas-upgraded starter relic with PhylacteryUnbound");
foreach (int playerCount in new[] { 1, 2, 4 })
{
    var eventRun = NewRun(playerCount);
    var ownedNeow = (Neow)ModelDb.Event<Neow>().ToMutable();
    AccessTools.Property(typeof(EventModel), "Owner").SetValue(ownedNeow, eventRun.Players[0]);
    var ownedOptions = ((IEnumerable<MegaCrit.Sts2.Core.Events.EventOption>)AccessTools.Property(typeof(Neow), "PositiveOptions").GetValue(ownedNeow)!).ToArray();
    Assert(ownedOptions.Any(o => o.Relic is SweetFish) == (playerCount > 1), "SweetFish is multiplayer-only (players=" + playerCount + ")");
    Assert(!ownedOptions.Any(o => o.Relic is PerfectCard), "PerfectCard excluded for non-Ironclad");
}
var eventPoolIds = ModelDb.RelicPool<EventRelicPool>().AllRelics.Select(r => r.Id).ToHashSet();
var sharedPoolIds = ModelDb.RelicPool<SharedRelicPool>().AllRelics.Select(r => r.Id).ToHashSet();
foreach (var anthonyRelic in new RelicModel[] { ModelDb.Relic<Anthony>(), ModelDb.Relic<SpiritAnthony>(), ModelDb.Relic<DivineAnthony>() })
{
    Assert(anthonyRelic.Rarity == MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Event, $"{anthonyRelic.Id.Entry} has Event rarity");
    Assert(eventPoolIds.Contains(anthonyRelic.Id) && !sharedPoolIds.Contains(anthonyRelic.Id),
        $"{anthonyRelic.Id.Entry} is in EventRelicPool and excluded from SharedRelicPool");
}
Assert(!options.Any(o => o.Relic is Anthony or SpiritAnthony or DivineAnthony),
    "Neow PositiveOptions excludes Anthony relics");
var neowAllOptions = neow.AllPossibleOptions.ToArray();
Assert(neowAllOptions.Any(o => o.Relic is Anthony)
    && neowAllOptions.Any(o => o.Relic is SpiritAnthony)
    && neowAllOptions.Any(o => o.Relic is DivineAnthony),
    "Neow AllPossibleOptions includes all three Anthony relics");
var generateNeowOptions = AccessTools.Method(typeof(Neow), "GenerateInitialOptions");
int anthonyReplacements = 0;
for (int i = 0; i < 400; i++)
{
    var sampleRun = RunState.CreateForTest(
        players: [Player.CreateForNewRun<Deprived>(UnlockState.all, 1)], seed: $"ANTHONY{i}");
    var sampleNeowA = (Neow)ModelDb.Event<Neow>().ToMutable();
    AccessTools.Property(typeof(EventModel), "Owner").SetValue(sampleNeowA, sampleRun.Players[0]);
    AccessTools.Property(typeof(EventModel), "Rng").SetValue(sampleNeowA, new MegaCrit.Sts2.Core.Random.Rng(sampleRun.Players[0], sampleNeowA.Id, 1));
    var sampleNeowB = (Neow)ModelDb.Event<Neow>().ToMutable();
    AccessTools.Property(typeof(EventModel), "Owner").SetValue(sampleNeowB, sampleRun.Players[0]);
    AccessTools.Property(typeof(EventModel), "Rng").SetValue(sampleNeowB, new MegaCrit.Sts2.Core.Random.Rng(sampleRun.Players[0], sampleNeowB.Id, 1));
    var resA = ((IReadOnlyList<MegaCrit.Sts2.Core.Events.EventOption>)generateNeowOptions.Invoke(sampleNeowA, null)!).ToArray();
    var resB = ((IReadOnlyList<MegaCrit.Sts2.Core.Events.EventOption>)generateNeowOptions.Invoke(sampleNeowB, null)!).ToArray();
    Assert(resA.Select(o => o.Relic?.Id).SequenceEqual(resB.Select(o => o.Relic?.Id)),
        $"Neow option generation is deterministic for ANTHONY{i}");
    if (resA.Length == 3 && resA[0].Relic is Anthony && resA[1].Relic is SpiritAnthony && resA[2].Relic is DivineAnthony)
        anthonyReplacements++;
}
Assert(anthonyReplacements is >= 5 and <= 45,
    $"Neow replaces all 3 options with Anthony trio at ~5% rate (got {anthonyReplacements}/400)");
var flowerRun = NewRun(1);
var flowerPlayer = flowerRun.Players[0];
flowerPlayer.ResetCombatState();
var flowerCombat = new CombatState(runState: flowerRun) { CurrentSide = CombatSide.Player };
flowerCombat.AddPlayer(flowerPlayer);
var flowerDummy = flowerCombat.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, null);
flowerCombat.AddCreature(flowerDummy);
var angryFlower = (AngryFlower)ModelDb.Relic<AngryFlower>().ToMutable();
flowerPlayer.AddRelicInternal(angryFlower);
Assert(ModelDb.Relic<AngryFlower>().Rarity == MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Shop
    && ModelDb.RelicPool<SharedRelicPool>().AllRelics.Any(r => r is AngryFlower),
    "AngryFlower is a Shop relic in SharedRelicPool");
Assert(ModelDb.Relic<CalmFlower>().Rarity == MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Event
    && !ModelDb.Relic<CalmFlower>().IsAllowed(flowerRun),
    "CalmFlower is excluded from pools and drops");
Assert(ModelDb.Relic<AngryFlower>().HoverTips.Count() == 2
    && ModelDb.Relic<CalmFlower>().HoverTips.Count() == 3,
    "AngryFlower and CalmFlower hover tips do not recurse infinitely");
Assert(angryFlower.ModifyDamageMultiplicative(flowerDummy, 10, ValueProp.Move, flowerPlayer.Creature, null, null) == 2m
    && angryFlower.ModifyDamageMultiplicative(flowerPlayer.Creature, 10, ValueProp.Move, flowerDummy, null, null) == 2m
    && angryFlower.ModifyDamageMultiplicative(flowerDummy, 10, ValueProp.Move, flowerDummy, null, null) == 1m,
    "AngryFlower doubles powered attack damage dealt and taken by its owner");
var flowerCtx = new ThrowingPlayerChoiceContext();
for (int t = 0; t < 3; t++)
{
    await angryFlower.BeforeSideTurnStart(flowerCtx, CombatSide.Player, [flowerPlayer.Creature], flowerCombat);
    await angryFlower.AfterPlayerTurnStartEarly(flowerCtx, flowerPlayer);
}
var calmFlower = flowerPlayer.GetRelic<CalmFlower>();
Assert(calmFlower != null && flowerPlayer.GetRelic<AngryFlower>() == null,
    "AngryFlower transforms into CalmFlower every 3 turns");
Assert(calmFlower!.ModifyDamageMultiplicative(flowerDummy, 10, ValueProp.Move, flowerPlayer.Creature, null, null) == 1m
    && calmFlower.ModifyDamageMultiplicative(flowerPlayer.Creature, 10, ValueProp.Move, flowerDummy, null, null) == 1m,
    "CalmFlower has no damage modifier");
int energyBeforeCalmSwitch = flowerPlayer.PlayerCombatState!.Energy;
for (int t = 0; t < 3; t++)
{
    await calmFlower.BeforeSideTurnStart(flowerCtx, CombatSide.Player, [flowerPlayer.Creature], flowerCombat);
    await calmFlower.AfterPlayerTurnStartEarly(flowerCtx, flowerPlayer);
}
Assert(flowerPlayer.GetRelic<AngryFlower>() != null && flowerPlayer.GetRelic<CalmFlower>() == null
    && flowerPlayer.PlayerCombatState!.Energy == energyBeforeCalmSwitch + 2,
    "CalmFlower transforms back into AngryFlower and grants 2 Energy every 3 turns");
var divineFlower = (DivineFlower)ModelDb.Relic<DivineFlower>().ToMutable();
flowerPlayer.AddRelicInternal(divineFlower);
int energyBeforeDivine = flowerPlayer.PlayerCombatState!.Energy;
for (int t = 0; t < 24; t++)
{
    await divineFlower.BeforeSideTurnStart(flowerCtx, CombatSide.Player, [flowerPlayer.Creature], flowerCombat);
    await divineFlower.AfterPlayerTurnStartEarly(flowerCtx, flowerPlayer);
}
Assert(divineFlower.TurnsSeen == 24
    && flowerPlayer.PlayerCombatState!.Energy == energyBeforeDivine
    && divineFlower.ModifyDamageMultiplicative(flowerDummy, 10, ValueProp.Move, flowerPlayer.Creature, null, null) == 1m,
    "DivineFlower does not trigger before turn 25");
await divineFlower.BeforeSideTurnStart(flowerCtx, CombatSide.Player, [flowerPlayer.Creature], flowerCombat);
await divineFlower.AfterPlayerTurnStartEarly(flowerCtx, flowerPlayer);
Assert(divineFlower.TurnsSeen == 0 && divineFlower.DisplayAmount == 25
    && flowerPlayer.PlayerCombatState!.Energy == energyBeforeDivine + 3
    && divineFlower.ModifyDamageMultiplicative(flowerDummy, 10, ValueProp.Move, flowerPlayer.Creature, null, null) == 3m,
    "DivineFlower grants 3 Energy and triple attack damage on turn 25");
await divineFlower.BeforeSideTurnStart(flowerCtx, CombatSide.Player, [flowerPlayer.Creature], flowerCombat);
Assert(divineFlower.TurnsSeen == 1
    && divineFlower.ModifyDamageMultiplicative(flowerDummy, 10, ValueProp.Move, flowerPlayer.Creature, null, null) == 1m,
    "DivineFlower triple damage expires on the next turn");
var buffetModel = ModelDb.Event<FriendshipBuffet>();
Assert(buffetModel.Acts.Any(a => a.Id == ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Hive>().Id),
    "FriendshipBuffet targets Act 2 (Hive) for BaseLib registration");
Assert(!buffetModel.IsAllowed(NewRun(1)) && buffetModel.IsAllowed(NewRun(2)),
    "FriendshipBuffet is multiplayer-only");
var buffetRun = NewRun(3);
var buffetHost = buffetRun.Players[0];
await CreatureCmd.SetCurrentHp(buffetHost.Creature, 6);
var buffetEvent = (FriendshipBuffet)buffetModel.ToMutable();
AccessTools.Property(typeof(EventModel), "Owner").SetValue(buffetEvent, buffetHost);
var buffetOptions = ((IReadOnlyList<MegaCrit.Sts2.Core.Events.EventOption>)AccessTools.Method(typeof(FriendshipBuffet), "GenerateInitialOptions").Invoke(buffetEvent, null)!).ToArray();
Assert(buffetOptions.Length == 4
    && !buffetOptions[0].IsLocked
    && buffetOptions[1].IsLocked
    && buffetOptions[2].IsLocked
    && !buffetOptions[3].IsLocked,
    "FriendshipBuffet locks options when player lacks enough HP to survive the cost");
await CreatureCmd.SetCurrentHp(buffetHost.Creature, 20);
buffetOptions = ((IReadOnlyList<MegaCrit.Sts2.Core.Events.EventOption>)AccessTools.Method(typeof(FriendshipBuffet), "GenerateInitialOptions").Invoke(buffetEvent, null)!).ToArray();
Assert(buffetOptions.All(o => !o.IsLocked),
    "FriendshipBuffet unlocks all 4 options when player has enough HP");

// Test StrandedPiggy (Act 1 Underdocks event) and Piggy (Event relic).
Assert(ModelDb.Relic<Piggy>().Rarity == MegaCrit.Sts2.Core.Entities.Relics.RelicRarity.Event
    && ModelDb.RelicPool<EventRelicPool>().AllRelics.Any(r => r is Piggy)
    && !ModelDb.RelicPool<SharedRelicPool>().AllRelics.Any(r => r is Piggy),
    "Piggy is an Event relic in EventRelicPool only");
var piggyModel = ModelDb.Event<StrandedPiggy>();
Assert(piggyModel.Acts.Any(a => a.Id == ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Underdocks>().Id),
    "StrandedPiggy targets Act 1 (Underdocks)");
var piggyActHarness = new Harmony("FunnyFriends.Validation.PiggyAct");
try
{
    BaseLib.Patches.Content.AddActContent.Patch(piggyActHarness);
    var underdocksAct = (MegaCrit.Sts2.Core.Models.Acts.Underdocks)ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Underdocks>().ToMutable();
    Assert(underdocksAct.AllEvents.Count(e => e.Id == piggyModel.Id) == 1,
        "BaseLib registers StrandedPiggy once in Underdocks.AllEvents");
    underdocksAct.GenerateRooms(new MegaCrit.Sts2.Core.Random.Rng(4242UL), MegaCrit.Sts2.Core.Unlocks.UnlockState.all, true, false);
    var underdocksRoomSet = (MegaCrit.Sts2.Core.Rooms.RoomSet)AccessTools.Field(typeof(ActModel), "_rooms").GetValue(underdocksAct)!;
    var underdocksEvents = (List<EventModel>)AccessTools.Field(typeof(MegaCrit.Sts2.Core.Rooms.RoomSet), "events").GetValue(underdocksRoomSet)!;
    Assert(underdocksEvents.Count(e => e.Id == piggyModel.Id) == 2,
        "StrandedPiggy appears twice in Underdocks RoomSet.events (2x encounter weight)");
    var roundTrippedRoomSet = MegaCrit.Sts2.Core.Rooms.RoomSet.FromSave(underdocksRoomSet.ToSave());
    var roundTrippedEvents = (List<EventModel>)AccessTools.Field(typeof(MegaCrit.Sts2.Core.Rooms.RoomSet), "events").GetValue(roundTrippedRoomSet)!;
    Assert(roundTrippedEvents.Count(e => e.Id == piggyModel.Id) == 2,
        "StrandedPiggy 2x weight survives RoomSet ToSave/FromSave cleanly");
}
finally
{
    piggyActHarness.UnpatchAll(piggyActHarness.Id);
}
var piggyRun = NewRun(1);
var piggyOwner = piggyRun.Players[0];
int goldBeforePiggy = piggyOwner.Gold;
var piggyEvent = (StrandedPiggy)piggyModel.ToMutable();
await piggyEvent.BeginEvent(piggyOwner, null, isPreFinished: false);
Assert(piggyEvent.CurrentOptions.Count == 2
    && piggyEvent.CurrentOptions[0].TextKey == "SAVE"
    && piggyEvent.CurrentOptions[1].TextKey == "IGNORE",
    "StrandedPiggy starts with [SAVE, IGNORE]");
await piggyEvent.CurrentOptions[1].Chosen();
Assert(piggyOwner.Gold == goldBeforePiggy
    && piggyEvent.CurrentOptions.Count == 2
    && piggyEvent.CurrentOptions[0].TextKey == "IGNORE_1"
    && piggyEvent.CurrentOptions[1].TextKey == "SAVE_1",
    "StrandedPiggy ignore #1 swaps options to [IGNORE, SAVE] and grants no gold");
await piggyEvent.CurrentOptions[0].Chosen();
Assert(piggyEvent.CurrentOptions[0].TextKey == "SAVE_2"
    && piggyEvent.CurrentOptions[1].TextKey == "IGNORE_2",
    "StrandedPiggy ignore #2 swaps options to [SAVE, IGNORE]");
await piggyEvent.CurrentOptions[1].Chosen();
Assert(piggyEvent.CurrentOptions[0].TextKey == "IGNORE_3"
    && piggyEvent.CurrentOptions[1].TextKey == "SAVE_3",
    "StrandedPiggy ignore #3 swaps options to [IGNORE, SAVE]");
await piggyEvent.CurrentOptions[0].Chosen();
Assert(piggyEvent.CurrentOptions.Count == 2
    && piggyEvent.CurrentOptions[0].TextKey == "SAVE_FINAL_A"
    && piggyEvent.CurrentOptions[1].TextKey == "SAVE_FINAL_B",
    "StrandedPiggy ignore #4 leaves only two SAVE options");
await piggyEvent.CurrentOptions[0].Chosen();
Assert(piggyEvent.IsFinished && piggyOwner.Relics.Any(r => r is Piggy),
    "StrandedPiggy grants Piggy relic and finishes when rescued");

// Test PigRelic family (Piggy + 20 pighub relics), Rest Site "Pig Transform..." & "Pig Split...", and icon scaling.
var allPigRelics = ModelDb.RelicPool<EventRelicPool>().AllRelics.OfType<PigRelic>().ToList();
Assert(allPigRelics.Count == 21
    && ModelDb.RelicPool<SharedRelicPool>().AllRelics.OfType<PigRelic>().Count() == 0,
    "All 21 PigRelics (Piggy + 20 variants) are in EventRelicPool only");
var pigTransformRun = NewRun(1);
var pigPlayer = pigTransformRun.Players[0];
var p1 = await RelicCmd.Obtain<Piggy>(pigPlayer);
var p2 = await RelicCmd.Obtain<PigZeroScore>(pigPlayer);
Assert(p1.PigIconScalePercent is >= 75 and <= 125
    && p2.PigIconScalePercent is >= 75 and <= 125
    && p1.PigIconScale is >= 0.75f and <= 1.25f
    && p2.PigIconScale is >= 0.75f and <= 1.25f,
    "Each obtained PigRelic gets a randomized icon scale in [0.75x, 1.25x]");
var p1Restored = (Piggy)RelicModel.FromSerializable(p1.ToSerializable());
Assert(p1Restored.PigIconScalePercent == p1.PigIconScalePercent,
    "PigRelic [SavedProperty] PigIconScalePercent serializes cleanly for save/checksum");
var restOptions = new List<MegaCrit.Sts2.Core.Entities.RestSite.RestSiteOption>();
foreach (var r in pigPlayer.Relics)
    r.TryModifyRestSiteOptions(pigPlayer, restOptions);
Assert(restOptions.OfType<PigTransformRestSiteOption>().Count() == 1
    && restOptions.OfType<PigSplitRestSiteOption>().Count() == 1,
    "Multiple PigRelics add one PigTransformRestSiteOption and one PigSplitRestSiteOption at rest sites");
var iconPathPatch = typeof(BaseLib.Abstracts.CustomRestSiteOption).Assembly
    .GetType("BaseLib.Abstracts.CustomRestSiteOptionIconPath", throwOnError: true)!;
harness.CreateClassProcessor(iconPathPatch).Patch();
var pigOption = restOptions.OfType<PigTransformRestSiteOption>().Single();
var pigSplitOption = restOptions.OfType<PigSplitRestSiteOption>().Single();
var iconPathGetter = AccessTools.PropertyGetter(typeof(MegaCrit.Sts2.Core.Entities.RestSite.RestSiteOption), "IconPath");
Assert((string)iconPathGetter.Invoke(pigOption, null)! == "res://FunnyFriends/images/piggy.png"
    && (string)iconPathGetter.Invoke(pigSplitOption, null)! == "res://FunnyFriends/images/piggy.png",
    "Both PigTransformRestSiteOption and PigSplitRestSiteOption resolve IconPath via BaseLib CustomRestSiteOption");
var beforePigIds = pigPlayer.Relics.OfType<PigRelic>().Select(r => r.Id).ToArray();
bool transformed = await pigOption.OnSelect();
var afterPigIds = pigPlayer.Relics.OfType<PigRelic>().Select(r => r.Id).ToArray();
Assert(transformed && afterPigIds.Length == 2
    && afterPigIds[0] != beforePigIds[0]
    && afterPigIds[1] != beforePigIds[1],
    "PigTransformRestSiteOption replaces all owned PigRelics with random PigRelics");

// Test PigSplit without Pig404 (+1 Piggy) and with duplicate Pig404 (+2 Piggy max).
int piggiesBeforeSplit = pigPlayer.Relics.OfType<Piggy>().Count();
bool split1 = await pigSplitOption.OnSelect();
Assert(split1 && pigPlayer.Relics.OfType<Piggy>().Count() == piggiesBeforeSplit + 1,
    "PigSplit grants 1 Piggy by default");
await RelicCmd.Obtain<Pig404>(pigPlayer);
await RelicCmd.Obtain<Pig404>(pigPlayer);
int piggiesBefore404Split = pigPlayer.Relics.OfType<Piggy>().Count();
bool split2 = await pigSplitOption.OnSelect();
Assert(split2 && pigPlayer.Relics.OfType<Piggy>().Count() == piggiesBefore404Split + 2,
    "Pig404 grants +1 extra Piggy on PigSplit, stacking at most once even with duplicates");

// Test updated PigRelics behavior: Pig500Ton, PigGhost (8-turn counter), PigTurtle (first HP loss + retain block), PigStayUpLate.
pigPlayer.ResetCombatState();
var pigCombat = new CombatState(runState: pigTransformRun) { CurrentSide = CombatSide.Player };
pigCombat.AddPlayer(pigPlayer);
var pigEnemy = pigCombat.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, null);
pigCombat.AddCreature(pigEnemy);
var pig500 = await RelicCmd.Obtain<Pig500Ton>(pigPlayer);
int pigCountNow = pigPlayer.Relics.OfType<PigRelic>().Count();
int enemyHpBefore500 = pigEnemy.CurrentHp;
var pigCtx = new ThrowingPlayerChoiceContext();
AccessTools.Property(typeof(PlayerCombatState), "TurnNumber").SetValue(pigPlayer.PlayerCombatState!, 1);
await pig500.AfterPlayerTurnStart(pigCtx, pigPlayer);
Assert(pigEnemy.CurrentHp == enemyHpBefore500 - (3 + 3 * pigCountNow),
    "Pig500Ton deals 3 + 3 per owned PigRelic to all enemies at combat start");

var pigGhost = await RelicCmd.Obtain<PigGhost>(pigPlayer);
for (int t = 0; t < 7; t++)
{
    await pigGhost.BeforeSideTurnStart(pigCtx, CombatSide.Player, [pigPlayer.Creature], pigCombat);
    await pigGhost.AfterPlayerTurnStartEarly(pigCtx, pigPlayer);
}
Assert(pigGhost.TurnsSeen == 7 && (pigPlayer.Creature.GetPower<MegaCrit.Sts2.Core.Models.Powers.IntangiblePower>()?.Amount ?? 0) == 0,
    "PigGhost does not grant Intangible before turn 8");
await pigGhost.BeforeSideTurnStart(pigCtx, CombatSide.Player, [pigPlayer.Creature], pigCombat);
await pigGhost.AfterPlayerTurnStartEarly(pigCtx, pigPlayer);
Assert(pigGhost.TurnsSeen == 0 && pigPlayer.Creature.GetPower<MegaCrit.Sts2.Core.Models.Powers.IntangiblePower>()?.Amount == 1,
    "PigGhost grants 1 Intangible every 8 turns across combats");

var pigTurtle = await RelicCmd.Obtain<PigTurtle>(pigPlayer);
await pigTurtle.BeforeCombatStart();
Assert(pigTurtle.ShouldClearBlock(pigPlayer.Creature), "PigTurtle does not retain block before taking HP loss");
int blockBeforeTurtle = pigPlayer.Creature.Block;
var pigRunRunningGetter = AccessTools.PropertyGetter(typeof(CombatManager), "IsInProgress");
harness.Patch(pigRunRunningGetter, prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Yes)));
try
{
    await pigTurtle.AfterDamageReceived(pigCtx, pigPlayer.Creature,
        new MegaCrit.Sts2.Core.Entities.Creatures.DamageResult(pigPlayer.Creature, ValueProp.Move) { UnblockedDamage = 5 },
        ValueProp.Move, pigEnemy, null);
}
finally { harness.Unpatch(pigRunRunningGetter, HarmonyPatchType.Prefix, harness.Id); }
Assert(pigPlayer.Creature.Block == blockBeforeTurtle + 15 && !pigTurtle.ShouldClearBlock(pigPlayer.Creature),
    "PigTurtle grants 15 Block and prevents block clear next turn on first HP loss");
await pigTurtle.AfterSideTurnStart(CombatSide.Player, [pigPlayer.Creature], pigCombat);
Assert(pigTurtle.ShouldClearBlock(pigPlayer.Creature),
    "PigTurtle clears block-retain flag after next turn start");
await ZealotAndCookingChecks.Run(harness);
await WaWeiChecks.Run(harness);
await CoconutChecks.Run(harness);
await ActiveRelicChecks.Run(harness);
PortraitCompatibilityChecks.Run();
await PinkChecks.Run(harness);
await PinkDominionChecks.Run(harness);

Console.WriteLine("ALL CHECKS PASSED (engine/UI stubbed; not a real network session)");

static RunState NewRun(int count) => RunState.CreateForTest(
    players: Enumerable.Range(0, count).Select(i => Player.CreateForNewRun<Deprived>(UnlockState.all, (ulong)i + 1)).ToArray(), seed: "FUNNYTEST");
static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception("FAIL: " + message);
    Console.WriteLine("PASS: " + message);
}

static object WeakTableValue(Type owner, string fieldName, object key)
{
    var table = AccessTools.Field(owner, fieldName).GetValue(null)!;
    object?[] arguments = [key, null];
    if (!(bool)AccessTools.Method(table.GetType(), "TryGetValue").Invoke(table, arguments)!)
        throw new Exception("Missing fixture in " + fieldName);
    return arguments[1]!;
}

static class EngineStubs
{
    public static int CardPreviewFailures { get; private set; }

    public static void ThrowCardPreview()
    {
        CardPreviewFailures++;
        throw new ObjectDisposedException("simulated portrait");
    }

    public static IEnumerable<CodeInstruction> SuppressDebugAudio(IEnumerable<CodeInstruction> instructions)
    {
        var getter = AccessTools.PropertyGetter(typeof(MegaCrit.Sts2.Core.Audio.Debug.NDebugAudioManager), "Instance");
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(getter))
            {
                instruction.opcode = System.Reflection.Emit.OpCodes.Ldnull;
                instruction.operand = null;
            }
            yield return instruction;
        }
    }

    public static MegaCrit.Sts2.Core.Multiplayer.Game.MerchantSynchronizer Merchant = null!;
    public static bool UseMerchant(ref MegaCrit.Sts2.Core.Multiplayer.Game.MerchantSynchronizer __result)
    {
        __result = Merchant;
        return false;
    }

    public static bool Args(ref string[] __result) { __result = ["--headless"]; return false; }
    public static bool Yes(ref bool __result) { __result = true; return false; }
    public static bool No(ref bool __result) { __result = false; return false; }
    public static bool Log(string text) { Console.WriteLine(text); return false; }
    public static bool NoSaveManager(ref MegaCrit.Sts2.Core.Saves.SaveManager? __result) { __result = null; return false; }
    public static bool HoverTips(ref IEnumerable<MegaCrit.Sts2.Core.HoverTips.IHoverTip> __result) { __result = []; return false; }
    public static bool Text(MegaCrit.Sts2.Core.Localization.LocString __instance, ref string __result) { __result = __instance.LocEntryKey; return false; }
}

