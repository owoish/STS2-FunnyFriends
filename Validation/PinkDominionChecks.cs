using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Dread;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

static class PinkDominionChecks
{
    public static async Task Run(Harmony harness)
    {
        var pink = ModelDb.Encounter<PinkBoss>();
        Check(pink.GetDominion() is PinkDominion && pink.GetDominion().ExtraHoverTips.Count() == 1,
            "Pink registers Dog through the native boss Dominion and exposes its hover tip");

        var players = new[] { Player.CreateForNewRun<Deprived>(UnlockState.all, 1), Player.CreateForNewRun<Deprived>(UnlockState.all, 2) };
        var run = RunState.CreateForTest(players: players, acts: [ModelDb.Act<Hive>()], gameMode: GameMode.Dread, seed: "PINKDOG");
        run.Act.SetBossEncounter(pink);
        var dread = run.RunModels.OfType<DreadRunModel>().Single();
        dread.OnRunCreated(run);
        await dread.BeforeActEntered();
        Check(run.Dominion is PinkDominion, "Dread applies Pink's Dominion when entering its act");

        var standard = RunState.CreateForTest(acts: [ModelDb.Act<Hive>()], seed: "PINKDOG");
        standard.Act.SetBossEncounter(pink);
        Check(standard.Dominion == null && !standard.RunModels.OfType<DreadRunModel>().Any(),
            "a standard act with Pink has no Dominion");

        var normalEncounter = ModelDb.AllEncounters.First(e => e.RoomType == RoomType.Monster && e.AllPossibleMonsters.Any());
        var room = new CombatRoom(normalEncounter.ToMutable(), run);
        var state = room.CombatState;
        Check(state.Dominion == run.Dominion, "regular encounters inherit the act Dominion");

        var localId = LocalContext.NetId;
        var running = AccessTools.PropertyGetter(typeof(CombatManager), nameof(CombatManager.IsInProgress));
        harness.Patch(running, prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Yes)));
        try
        {
            LocalContext.NetId = 1;
            var context = new ThrowingPlayerChoiceContext();
            foreach (var player in players)
            {
                player.ResetCombatState();
                state.AddPlayer(player);
                player.PlayerCombatState!.GainEnergy(1);
            }

            var owner = players[0];
            var teammate = players[1];
            var ownerDefend = state.CreateCard<DefendIronclad>(owner);
            var unaffordable = state.CreateCard<SnakeDoesNotBite>(owner);
            var unplayable = state.CreateCard<CrossBomb>(owner);
            var teammateDefend = state.CreateCard<DefendIronclad>(teammate);
            foreach (var card in new CardModel[] { ownerDefend, unaffordable, unplayable, teammateDefend })
                await CardPileCmd.Add(card, PileType.Hand);

            await Hook.AfterPlayerTurnStart(state, context, owner);
            Check(ownerDefend.Affliction is PinkDog && unaffordable.Affliction == null && unplayable.Affliction == null
                && teammateDefend.Affliction == null, "one playable card is marked in the active player's hand");
            await Hook.AfterPlayerTurnStart(state, context, teammate);
            Check(teammateDefend.Affliction is PinkDog, "each player receives a separate Dog");

            var ownerMaxHp = owner.Creature.MaxHp;
            var ownerHp = owner.Creature.CurrentHp;
            var teammateMaxHp = teammate.Creature.MaxHp;
            var teammateHp = teammateMaxHp - 3;
            teammate.Creature.SetCurrentHpInternal(teammateHp);
            var otherTeammateCard = state.CreateCard<DefendIronclad>(teammate);
            await CardPileCmd.Add(otherTeammateCard, PileType.Play);
            await Hook.BeforeCardPlayed(state, NewPlay(otherTeammateCard));
            Check(teammateDefend.Affliction == null && teammateDefend.Pile?.Type == PileType.Hand
                && teammate.Creature.CurrentHp == teammateHp - 2
                && teammate.Creature.MaxHp == teammateMaxHp,
                "playing a different card immediately clears Dog in hand and costs two HP without reducing max HP");
            Check(ownerDefend.Affliction is PinkDog && owner.Creature.CurrentHp == ownerHp && owner.Creature.MaxHp == ownerMaxHp,
                "one player's play does not trigger Dog in a teammate's hand");
            await Hook.BeforeCardPlayed(state, NewPlay(otherTeammateCard));
            Check(teammate.Creature.CurrentHp == teammateHp - 2, "the consumed Dog does not charge twice");
            await CardPileCmd.Add(ownerDefend, PileType.Play);
            await Hook.BeforeCardPlayed(state, NewPlay(ownerDefend));
            Check(ownerDefend.Affliction == null && owner.Creature.CurrentHp == ownerHp,
                "playing the marked card clears Dog safely");

            await CardPileCmd.Add(ownerDefend, PileType.Hand);
            await Hook.AfterPlayerTurnStart(state, context, owner);
            await Hook.AfterPlayerTurnStart(state, context, teammate);
            await CardPileCmd.Add(ownerDefend, PileType.Discard);
            var otherOwnerCard = state.CreateCard<DefendIronclad>(owner);
            await CardPileCmd.Add(otherOwnerCard, PileType.Play);
            await Hook.BeforeCardPlayed(state, NewPlay(otherOwnerCard));
            Check(ownerDefend.Affliction is PinkDog && owner.Creature.CurrentHp == ownerHp,
                "a marked card outside the hand does not trigger on another play");
            await Hook.AfterSideTurnEnd(state, CombatSide.Player, [owner.Creature]);
            Check(ownerDefend.Affliction == null && teammateDefend.Affliction is PinkDog,
                "the mark clears from a discarded card when its owner's turn ends");
            await Hook.AfterPlayerTurnStart(state, context, owner);
            Check(unaffordable.Affliction == null && unplayable.Affliction == null, "a hand with no playable cards receives no Dog");

            var bossRoom = new CombatRoom(pink.ToMutable(), run);
            await dread.BeforeRoomEntered(bossRoom);
            Check(run.Dominion == null && bossRoom.CombatState.Dominion == null,
                "Dread removes the act Dominion on entering Pink's boss fight");
        }
        finally
        {
            harness.Unpatch(running, HarmonyPatchType.Prefix, harness.Id);
            LocalContext.NetId = localId;
        }
    }

    private static CardPlay NewPlay(CardModel card) => new()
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

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }
}
