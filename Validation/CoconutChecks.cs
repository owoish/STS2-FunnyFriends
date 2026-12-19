using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

static class CoconutChecks
{
    public static async Task Run(Harmony harness)
    {
        var canonical = ModelDb.Relic<CoconutFanatic>();
        var coconut = ModelDb.Card<Coconut>();
        Check(canonical.Rarity == RelicRarity.Rare && ModelDb.RelicPool<SharedRelicPool>().AllRelics.Contains(canonical),
            "Coconut Fanatic is a shared rare relic");
        Check(coconut.Type == CardType.Attack && coconut.EnergyCost.Canonical == 1
            && coconut.CanonicalKeywords.Contains(CardKeyword.Exhaust), "Coconut is a one-cost Exhaust Attack");

        var run = RunState.CreateForTest(players:
            [Player.CreateForNewRun<Deprived>(UnlockState.all, 1), Player.CreateForNewRun<Deprived>(UnlockState.all, 2)], seed: "COCONUT");
        var owner = run.Players[0];
        var ally = run.Players[1];
        var fanatic = (CoconutFanatic)canonical.ToMutable();
        owner.AddRelicInternal(fanatic);
        var state = new CombatState(ModelDb.Encounter<PinkBoss>().ToMutable(), run);
        var manager = CombatManager.Instance;
        var turnField = AccessTools.Field(typeof(CombatManager), "_turnState");
        var previousTurn = turnField.GetValue(manager);
        var turn = Activator.CreateInstance(turnField.FieldType, [state])!;
        AccessTools.Property(turnField.FieldType, "IsInProgress").SetValue(turn, true);
        var trackerState = AccessTools.Field(typeof(CombatStateTracker), "_state");
        var previousTracker = trackerState.GetValue(manager.StateTracker);
        var previousLocal = LocalContext.NetId;
        var sfx = AccessTools.Method(typeof(SfxCmd), nameof(SfxCmd.Play), [typeof(string), typeof(float)]);
        harness.Patch(sfx, prefix: new HarmonyMethod(typeof(CoconutChecks), nameof(SkipSound)));
        try
        {
            LocalContext.NetId = owner.NetId;
            turnField.SetValue(manager, turn);
            manager.StateTracker.SetState(state);
            foreach (var player in run.Players)
            {
                player.ResetCombatState();
                state.AddPlayer(player);
            }
            var enemy = state.CreateCreature(ModelDb.Monster<Pink>().ToMutable(), CombatSide.Enemy, "pink");
            state.AddCreature(enemy);

            var skill = state.CreateCard<DefendIronclad>(owner);
            var otherAttack = state.CreateCard<StrikeIronclad>(ally);
            var originalTop = state.CreateCard<StrikeIronclad>(owner);
            await CardPileCmd.Add(originalTop, PileType.Draw);
            await CardPileCmd.AddGeneratedCardToCombat(skill, PileType.Hand, owner);
            await CardPileCmd.AddGeneratedCardToCombat(otherAttack, PileType.Hand, ally);
            Check(fanatic.RollIndex == 0 && skill.Pile?.Type == PileType.Hand && otherAttack.Pile?.Type == PileType.Hand,
                "skills, another player's generation, and regular pile moves do not roll");

            SetNextRoll(owner, fanatic, shouldReplace: false);
            var missed = await CardPileCmd.AddGeneratedCardToCombat(state.CreateCard<Shiv>(owner), PileType.Discard, owner);
            Check(missed.cardAdded is Shiv, "an unsuccessful roll leaves the generated Attack unchanged");
            SetNextRoll(owner, fanatic, shouldReplace: true);
            var result = await CardPileCmd.AddGeneratedCardToCombat(state.CreateCard<Shiv>(owner), PileType.Draw, owner, CardPilePosition.Top);
            Check(result.cardAdded is Coconut && PileType.Draw.GetPile(owner).Cards.SequenceEqual([result.cardAdded, originalTop]),
                "a successful roll replaces the generated Attack and keeps its requested position");

            SetNextRoll(owner, fanatic, shouldReplace: true);
            var shiv = await Shiv.CreateInHand(ally, state, owner);
            Check(shiv is Coconut && shiv.Owner == ally && shiv.Pile?.Type == PileType.Hand,
                "a Shiv created for another player returns the replacement to its generator");
            SetNextRoll(owner, fanatic, shouldReplace: true);
            var forged = await ForgeCmd.Forge(5, owner, fanatic);
            Check(!forged.Any() && PileType.Hand.GetPile(owner).Cards.OfType<Coconut>().Count() == 1,
                "Forge can produce a Coconut without returning a nonexistent Sovereign Blade");
            SetNextRoll(owner, fanatic, shouldReplace: true);
            var transformed = await CardCmd.Transform(originalTop, state.CreateCard<StrikeIronclad>(owner), CardPreviewStyle.None);
            Check(transformed?.cardAdded is Coconut && PileType.Draw.GetPile(owner).Cards[1] == transformed.Value.cardAdded,
                "combat transformations that generate Attacks replace them in place");

            var attack = (Coconut)result.cardAdded;
            Check(attack.IsValidTarget(enemy) && attack.IsValidTarget(ally.Creature)
                && !attack.IsValidTarget(owner.Creature) && !attack.IsValidTarget(null)
                && !state.CreateCard<StrikeIronclad>(owner).IsValidTarget(ally.Creature),
                "Coconut can target living enemies and teammates in multiplayer, but not self or null");
            var context = new ThrowingPlayerChoiceContext();
            int hp = enemy.CurrentHp;
            var play = new CardPlay
            {
                Card = attack, Player = owner, Target = enemy, ResultPile = PileType.Exhaust,
                Resources = new ResourceInfo { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 },
                IsAutoPlay = false, PlayIndex = 0, PlayCount = 1
            };
            await (Task)AccessTools.Method(typeof(Coconut), "OnPlay").Invoke(attack, [context, play])!;
            var history = manager.History.Entries.OfType<DamageReceivedEntry>().Last();
            Check(history.Result.UnblockedDamage == 15 && enemy.CurrentHp == hp && enemy.Block == 15,
                "Coconut deals 15, restores 15 HP and grants the target 15 Block");
            Check(enemy.GetPower<PoisonPower>()?.Amount == 15 && enemy.GetPower<DoomPower>()?.Amount == 15
                && enemy.GetPower<StrengthPower>() == null, "Coconut applies 15 Poison and 15 Doom while leaving Strength unchanged");
            var turnEnd = enemy.GetPowerInstances<CoconutTurnEndDamage>().Single();
            await turnEnd.AfterSideTurnEnd(context, CombatSide.Player, [ally.Creature]);
            Check(enemy.Block == 15 && enemy.GetPowerInstances<CoconutTurnEndDamage>().Contains(turnEnd),
                "a teammate ending their turn does not trigger the caster's delayed hit");
            await turnEnd.AfterSideTurnEnd(context, CombatSide.Player, [owner.Creature]);
            Check(enemy.CurrentHp == hp && enemy.Block == 0 && !enemy.GetPowerInstances<CoconutTurnEndDamage>().Any(),
                "the caster's turn-end hit is absorbed by 15 Block and is consumed");
            var delayed = enemy.GetPowerInstances<CoconutDelayedDamage>().Single();
            await delayed.AfterSideTurnStart(CombatSide.Player, [owner.Creature], state);
            Check(enemy.GetPowerInstances<CoconutDelayedDamage>().Contains(delayed), "the delayed hit waits for the target's turn");
            await delayed.AfterSideTurnStart(CombatSide.Enemy, [enemy], state);
            Check(enemy.CurrentHp == hp - 15 && !enemy.GetPowerInstances<CoconutDelayedDamage>().Any(),
                "the second delayed hit deals 15 once at the target's turn start");

            var allyAttack = state.CreateCard<Coconut>(owner);
            int allyHp = ally.Creature.CurrentHp;
            var allyPlay = new CardPlay
            {
                Card = allyAttack, Player = owner, Target = ally.Creature, ResultPile = PileType.Exhaust,
                Resources = new ResourceInfo { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 },
                IsAutoPlay = false, PlayIndex = 0, PlayCount = 1
            };
            await (Task)AccessTools.Method(typeof(Coconut), "OnPlay").Invoke(allyAttack, [context, allyPlay])!;
            Check(ally.Creature.CurrentHp == allyHp && ally.Creature.Block == 15
                && ally.Creature.GetPower<PoisonPower>()?.Amount == 15
                && ally.Creature.GetPower<DoomPower>()?.Amount == 15
                && ally.Creature.GetPowerInstances<CoconutTurnEndDamage>().Count() == 1
                && ally.Creature.GetPowerInstances<CoconutDelayedDamage>().Count() == 1,
                "Coconut played on a teammate applies all damage, heal, block, and debuff effects to the teammate");
            ally.Creature.SetCurrentHpInternal(0);
            Check(!allyAttack.IsValidTarget(ally.Creature), "Coconut cannot target a dead teammate");
        }
        finally
        {
            harness.Unpatch(sfx, HarmonyPatchType.Prefix, harness.Id);
            turnField.SetValue(manager, previousTurn);
            trackerState.SetValue(manager.StateTracker, previousTracker);
            LocalContext.NetId = previousLocal;
        }
    }

    private static void SetNextRoll(Player owner, CoconutFanatic relic, bool shouldReplace)
    {
        while ((new Rng(owner, relic.Id, (ulong)relic.RollIndex + 1).NextInt(4) == 0) != shouldReplace)
            relic.RollIndex++;
    }

    private static bool SkipSound() => false;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }
}
