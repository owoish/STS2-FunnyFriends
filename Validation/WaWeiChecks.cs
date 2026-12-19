using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

static class WaWeiChecks
{
    public static async Task Run(Harmony harness)
    {
        var canonical = ModelDb.Card<WaWei>();
        Check(canonical.Rarity == CardRarity.Uncommon && canonical.Type == CardType.Attack
            && canonical.EnergyCost.GetAmountToSpend() == 0
            && canonical.CanonicalKeywords.Contains(CardKeyword.Retain)
            && canonical.Tags.ToHashSet().SetEquals([CardTag.Wah])
            && ModelDb.CardPool<FoolCardPool>().AllCards.OfType<WaWei>().Count() == 1,
            "Wa Wei is a retained zero-cost uncommon Wah attack in the Fool pool");
        var upgraded = canonical.ToMutable();
        CardCmd.Upgrade(upgraded);
        Check(canonical.DynamicVars.Damage.BaseValue == 4 && upgraded.DynamicVars.Damage.BaseValue == 6,
            "Wa Wei upgrades from four to six damage");

        var manager = CombatManager.Instance;
        var turnField = AccessTools.Field(typeof(CombatManager), "_turnState");
        var previousTurn = turnField.GetValue(manager);
        var trackerState = AccessTools.Field(typeof(CombatStateTracker), "_state");
        var previousTrackerState = trackerState.GetValue(manager.StateTracker);
        var localId = LocalContext.NetId;
        var sfx = AccessTools.Method(typeof(SfxCmd), nameof(SfxCmd.Play), [typeof(string), typeof(float)]);
        var cardPlay = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(CardModel), nameof(CardModel.OnPlayWrapper)));
        harness.Patch(sfx, prefix: new HarmonyMethod(typeof(WaWeiChecks), nameof(SkipSound)));
        harness.Patch(cardPlay, transpiler: new HarmonyMethod(typeof(WaWeiChecks), nameof(ReplaceGodotClock)));
        try
        {
            var peerResults = new List<string>();
            foreach (ulong peer in new ulong[] { 1, 2 })
            {
                LocalContext.NetId = peer;
                var owner = Player.CreateForNewRun<Deprived>(UnlockState.all, 1)!;
                var run = RunState.CreateForTest(players: [owner], seed: "WAWEI");
                var state = new CombatState(ModelDb.Encounter<PinkBoss>().ToMutable(), run);
                var turn = Activator.CreateInstance(turnField.FieldType, [state])!;
                AccessTools.Property(turnField.FieldType, "IsInProgress").SetValue(turn, true);
                turnField.SetValue(manager, turn);
                manager.StateTracker.SetState(state);
                owner.ResetCombatState();
                state.AddPlayer(owner);
                var enemy = state.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, "pink");
                state.AddCreature(enemy);
                var context = new ThrowingPlayerChoiceContext();

                var waWei = state.CreateCard<WaWei>(owner);
                await CardPileCmd.Add(waWei, PileType.Hand);
                var cho = state.CreateCard<ChoChorus>(owner)!;
                manager.History.CardPlayStarted(state, MakePlay(cho));
                await CardCmd.AutoPlay(context, waWei, enemy);
                Check(enemy.CurrentHp == enemy.MaxHp - 4 && waWei.Pile?.Type == PileType.Discard,
                    $"Wa Wei deals four damage on peer {peer}");
                Check(MelodyCmd.HasWahMelody(owner) && MelodyCmd.HasChoMelody(owner)
                    && !MelodyCmd.HasKiMelody(owner), "Wa Wei produces Wah and retains other current melodies");

                await Hook.AfterSideTurnEnd(state, CombatSide.Player, [owner.Creature]);
                owner.PlayerCombatState!.IncrementTurnNumber();
                var retainedMelodies = MelodyCmd.MelodyCount(owner);
                Check(MelodyCmd.MelodyCount(owner) == 2 && MelodyCmd.HasWahMelody(owner)
                    && MelodyCmd.HasChoMelody(owner),
                    "the next player turn keeps both melodies present at the previous turn end");
                var ki = state.CreateCard<KiChant>(owner);
                var kiPlay = MakePlay(ki);
                manager.History.CardPlayStarted(state, kiPlay);
                Check(MelodyCmd.IsFirstPlayOfMelody(kiPlay, CardTag.Ki)
                    && !MelodyCmd.IsFirstPlayOfMelody(MakePlay(waWei), CardTag.Wah)
                    && MelodyCmd.AllMelodiesCompletion(kiPlay) == 0,
                    "retained melodies combine with new plays and trigger all-melodies completion");
                var combinedMelodies = MelodyCmd.MelodyCount(owner);
                Check(combinedMelodies == 3, "new melodies combine with retained melodies");

                await Hook.AfterSideTurnEnd(state, CombatSide.Player, [owner.Creature]);
                owner.PlayerCombatState.IncrementTurnNumber();
                Check(MelodyCmd.MelodyCount(owner) == 0 && owner.Creature.GetPower<WaWeiMelodyPower>() == null,
                    "retention expires after the following player turn without refreshing itself");
                peerResults.Add($"{enemy.MaxHp - enemy.CurrentHp},{canonical.DynamicVars.Damage.BaseValue},{upgraded.DynamicVars.Damage.BaseValue},{retainedMelodies},{combinedMelodies},0");
            }
            Check(peerResults.Distinct().Count() == 1, "Wa Wei sequence agrees across independent peers");
        }
        finally
        {
            harness.Unpatch(sfx, HarmonyPatchType.Prefix, harness.Id);
            harness.Unpatch(cardPlay, HarmonyPatchType.Transpiler, harness.Id);
            turnField.SetValue(manager, previousTurn);
            trackerState.SetValue(manager.StateTracker, previousTrackerState);
            LocalContext.NetId = localId;
        }
    }

    private static CardPlay MakePlay(CardModel card) => new()
    {
        Card = card,
        Player = card.Owner,
        Target = null,
        ResultPile = PileType.Discard,
        Resources = new ResourceInfo { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 },
        IsAutoPlay = false,
        PlayIndex = 0,
        PlayCount = 1
    };

    private static bool SkipSound() => false;
    private static ulong TestTicks() => (ulong)Environment.TickCount64;

    private static IEnumerable<CodeInstruction> ReplaceGodotClock(IEnumerable<CodeInstruction> instructions)
        => Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(Godot.Time), nameof(Godot.Time.GetTicksMsec)),
            AccessTools.Method(typeof(WaWeiChecks), nameof(TestTicks)));

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }
}
