using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

static class ZealotAndCookingChecks
{
    public static async Task Run(Harmony harness)
    {
        CheckPool<OverworldZealot, ColorlessCardPool>();
        CheckPool<EndZealot, NecrobinderCardPool>();
        CheckPool<SieveZealot, FoolCardPool>();
        Check(ModelDb.Card<OverworldZealot>().CustomPortraitPath == "res://FunnyFriends/portraits/overworld-zealot.tres"
            && ModelDb.Card<SieveZealot>().CustomPortraitPath == "res://FunnyFriends/portraits/sieve-zealot.tres"
            && ModelDb.Card<EndZealot>().CustomPortraitPath == "res://FunnyFriends/portraits/end-zealot.tres",
            "the three Zealots use their own card portraits");
        Check(ModelDb.Card<Pressure>().CanonicalKeywords.ToHashSet().SetEquals([CardKeyword.Retain, CardKeyword.Exhaust]),
            "Pressure retains and exhausts");
        Check(ModelDb.RelicPool<NecrobinderRelicPool>().AllRelics.OfType<Wortox>().Count() == 1
            && !ModelDb.RelicPool<SharedRelicPool>().AllRelics.Any(r => r is Wortox)
            && ModelDb.Relic<Wortox>().Rarity == RelicRarity.Common && !ModelDb.Relic<Wortox>().HasUponPickupEffect,
            "Wortox is a Necrobinder common with no pickup effect");

        var localId = LocalContext.NetId;
        var sfx = AccessTools.Method(typeof(SfxCmd), nameof(SfxCmd.Play), [typeof(string), typeof(float)]);
        var manager = CombatManager.Instance;
        var turnField = AccessTools.Field(typeof(CombatManager), "_turnState");
        var previousTurn = turnField.GetValue(manager);
        var trackerState = AccessTools.Field(typeof(CombatStateTracker), "_state");
        var previousTrackerState = trackerState.GetValue(manager.StateTracker);
        var cardPlay = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(CardModel), nameof(CardModel.OnPlayWrapper)));
        var impaledTooltip = AccessTools.Method(typeof(ImpaledPower), nameof(ImpaledPower.AfterApplied));
        harness.Patch(sfx, prefix: new HarmonyMethod(typeof(ZealotAndCookingChecks), nameof(SkipSound)));
        harness.Patch(cardPlay, transpiler: new HarmonyMethod(typeof(ZealotAndCookingChecks), nameof(ReplaceGodotClock)));
        harness.Patch(impaledTooltip, prefix: new HarmonyMethod(typeof(ZealotAndCookingChecks), nameof(SkipImpaledPlayerNameLookup)));
        try
        {
            foreach (ulong peer in new ulong[] { 1, 2 })
            {
                LocalContext.NetId = peer;
                var owner = Player.CreateForNewRun<Deprived>(UnlockState.all, 1);
                var ally = Player.CreateForNewRun<Deprived>(UnlockState.all, 2);
                var run = RunState.CreateForTest(players: [owner, ally], seed: "COOKING");
                var state = new CombatState(ModelDb.Encounter<PinkBoss>().ToMutable(), run);
                var turn = Activator.CreateInstance(turnField.FieldType, [state])!;
                AccessTools.Property(turnField.FieldType, "IsInProgress").SetValue(turn, true);
                turnField.SetValue(manager, turn);
                manager.StateTracker.SetState(state);
                foreach (var player in run.Players)
                {
                    player.ResetCombatState();
                    state.AddPlayer(player);
                }

                var enemy = state.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, "pink");
                state.AddCreature(enemy);
                var context = new ThrowingPlayerChoiceContext();
                var fish = (SweetFish)ModelDb.Relic<SweetFish>().ToMutable();
                owner.AddRelicInternal(fish);
                await fish.BeforeCombatStart();
                var pressureCard = PileType.Hand.GetPile(owner).Cards.OfType<Pressure>().Single();
                Check(pressureCard.TargetType == TargetType.AnyAlly, "SweetFish adds Pressure targeting an ally");

                var wortox = (Wortox)ModelDb.Relic<Wortox>().ToMutable();
                owner.AddRelicInternal(wortox);
                await wortox.AfterCardPlayed(context, MakePlay(state.CreateCard<Soul>(ally)));
                await wortox.AfterCardPlayed(context, MakePlay(pressureCard));
                Check(!owner.IsOstyAlive, "teammate Souls and other cards do not trigger Wortox");
                var soul = state.CreateCard<Soul>(owner);
                await Hook.AfterCardPlayed(state, context, MakePlay(soul));
                Check(owner.Osty?.MaxHp == 2, $"Wortox summons two on peer {peer}");
                await Hook.AfterCardPlayed(state, context, MakePlay(soul));
                Check(owner.Osty?.MaxHp == 4 && !ally.IsOstyAlive, "Wortox adds two HP to existing Osty on every Soul play");

                var defend = state.CreateCard<DefendNecrobinder>(owner);
                await CardPileCmd.Add(defend, PileType.Hand);
                CardCmd.ApplyKeyword(defend, CardKeyword.Ethereal);
                await PlayEffect(state.CreateCard<OverworldZealot>(owner), context);
                await PlayEffect(state.CreateCard<EndZealot>(owner), context);
                await PlayEffect(state.CreateCard<SieveZealot>(owner), context);
                await Hook.AfterCardDrawn(state, context, defend, fromHandDraw: true);
                Check(defend.Pile?.Type == PileType.Discard && owner.Creature.Block == 5, "two Zealots matching one drawn Defend play it once");
                var allyDefend = state.CreateCard<DefendIronclad>(ally);
                await CardPileCmd.Add(allyDefend, PileType.Hand);
                await Hook.AfterCardDrawn(state, context, allyDefend, fromHandDraw: true);
                Check(allyDefend.Pile?.Type == PileType.Hand && ally.Creature.Block == 0, "Zealots leave teammate draws alone");

                var etherealSkill = state.CreateCard<SnakeDoesNotBite>(owner);
                CardCmd.ApplyKeyword(etherealSkill, CardKeyword.Ethereal);
                await CardPileCmd.Add(etherealSkill, PileType.Hand);
                await Hook.AfterCardDrawn(state, context, etherealSkill, fromHandDraw: false);
                Check(etherealSkill.Pile?.Type == PileType.Discard, "End Zealot plays an Ethereal card drawn outside the opening hand");

                var shot = state.CreateCard<HeavyShot>(owner);
                await CardPileCmd.Add(shot, PileType.Hand);
                await Hook.AfterCardDrawn(state, context, shot, fromHandDraw: true);
                Check(shot.Pile?.Type == PileType.Discard && ArrowCmd.CreatureIsImpaledByPlayersArrow(enemy, owner),
                    "Sieve Zealot plays a Shoot-tagged card and fires an arrow");

            }
        }
        finally
        {
            harness.Unpatch(sfx, HarmonyPatchType.Prefix, harness.Id);
            harness.Unpatch(cardPlay, HarmonyPatchType.Transpiler, harness.Id);
            harness.Unpatch(impaledTooltip, HarmonyPatchType.Prefix, harness.Id);
            turnField.SetValue(manager, previousTurn);
            trackerState.SetValue(manager.StateTracker, previousTrackerState);
            LocalContext.NetId = localId;
        }
    }

    private static bool SkipSound() => false;

    private static bool SkipImpaledPlayerNameLookup(ref Task __result)
    {
        __result = Task.CompletedTask;
        return false;
    }

    private static ulong TestTicks() => (ulong)Environment.TickCount64;

    private static IEnumerable<CodeInstruction> ReplaceGodotClock(IEnumerable<CodeInstruction> instructions)
        => Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(Godot.Time), nameof(Godot.Time.GetTicksMsec)),
            AccessTools.Method(typeof(ZealotAndCookingChecks), nameof(TestTicks)));

    private static void CheckPool<TCard, TPool>() where TCard : CardModel where TPool : CardPoolModel
    {
        var card = ModelDb.Card<TCard>().ToMutable();
        Check(ModelDb.CardPool<TPool>().AllCards.OfType<TCard>().Count() == 1
            && card.Type == CardType.Power && card.Rarity == CardRarity.Rare
            && card.EnergyCost.GetAmountToSpend() == 2, $"{typeof(TCard).Name} is a two-energy rare power in {typeof(TPool).Name}");
        CardCmd.Upgrade(card);
        Check(card.EnergyCost.GetAmountToSpend() == 1, $"{typeof(TCard).Name} upgrades to one energy");
    }

    private static Task PlayEffect(CardModel card, PlayerChoiceContext context, Creature? target = null)
        => (Task)AccessTools.Method(card.GetType(), "OnPlay").Invoke(card, [context, MakePlay(card, target)])!;

    private static CardPlay MakePlay(CardModel card, Creature? target = null) => new()
    {
        Card = card,
        Player = card.Owner,
        Target = target,
        ResultPile = PileType.Discard,
        Resources = new ResourceInfo { EnergySpent = 0, EnergyValue = 0, StarsSpent = 0, StarValue = 0 },
        IsAutoPlay = false,
        PlayIndex = 0,
        PlayCount = 1
    };

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }
}
