using FunnyFriends;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.ValueProps;

static class PinkChecks
{
    static readonly PlayerChoiceContext Context = new ThrowingPlayerChoiceContext();

    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: Pink: " + name);
        Console.WriteLine("PASS: Pink: " + name);
    }

    static async Task<(RunState Run, CombatState State, PinkGhost Ghost, Pink Pink)> Fight(int count, int ascension = 0)
    {
        var run = RunState.CreateForTest(
            players: Enumerable.Range(0, count).Select(i => Player.CreateForNewRun<Deprived>(UnlockState.all, (ulong)i + 1)).ToArray(),
            seed: "PINKTEST",
            ascensionLevel: ascension);
        var encounter = (PinkBoss)ModelDb.Encounter<PinkBoss>().ToMutable();
        var state = new CombatState(encounter, run);
        var turnType = typeof(CombatManager).Assembly.GetType("MegaCrit.Sts2.Core.Combat.CombatTurnState")!;
        var turnState = Activator.CreateInstance(turnType, [state])!;
        AccessTools.Property(turnType, "IsInProgress").SetValue(turnState, true);
        AccessTools.Field(typeof(CombatManager), "_turnState").SetValue(CombatManager.Instance, turnState);
        CombatManager.Instance.StateTracker.SetState(state);
        foreach (var player in run.Players) { player.ResetCombatState(); state.AddPlayer(player); }
        var room = new CombatRoom(state);
        ((List<AbstractRoom>)AccessTools.Field(typeof(RunState), "_currentRooms").GetValue(run)!).Add(room);
        var ghost = (PinkGhost)ModelDb.Monster<PinkGhost>().ToMutable();
        var pink = (Pink)ModelDb.Monster<Pink>().ToMutable();
        foreach (var (monster, slot) in new (MonsterModel, string)[] { (ghost, "ghost"), (pink, "pink") })
        {
            var creature = state.CreateCreature(monster, CombatSide.Enemy, slot);
            state.AddCreature(creature);
            monster.SetUpForCombat();
            monster.RollMove(run.Players.Select(p => p.Creature));
        }
        await ghost.AfterAddedToRoom();
        await pink.AfterAddedToRoom();
        return (run, state, ghost, pink);
    }

    static Task TriggerTurnEndInHand(CrossBomb bomb)
        => (Task)AccessTools.Method(typeof(CrossBomb), "OnTurnEndInHand").Invoke(bomb, [Context])!;

    public static async Task Run(Harmony harness)
    {
        var previousLocalId = MegaCrit.Sts2.Core.Context.LocalContext.NetId;
        MegaCrit.Sts2.Core.Context.LocalContext.NetId = 1;
        var running = AccessTools.PropertyGetter(typeof(CombatManager), "IsInProgress");
        harness.Patch(running, prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Yes)));
        try
        {
            BaseLib.Patches.Content.AddActContent.Patch(harness);
            Check(ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Hive>().GenerateAllEncounters().Count(e => e is PinkBoss) == 1, "BaseLib registers the boss exactly once in act two");
            Check(!ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Glory>().GenerateAllEncounters().Any(e => e is PinkBoss), "boss is excluded from act three");

            var backgroundFit = AccessTools.Method(typeof(Pink).Assembly.GetType("FunnyFriends.PinkBackgroundPatch")!, "Fit");
            foreach (var size in new[] { new Godot.Vector2(1280, 720), new Godot.Vector2(1920, 1080), new Godot.Vector2(2560, 1440), new Godot.Vector2(3440, 1440) })
            {
                var (scale, offset) = ((float, Godot.Vector2))backgroundFit.Invoke(null, [size])!;
                Check(scale > 0 && 1920 * scale <= size.X + 0.01f && 1080 * scale <= size.Y + 0.01f && offset.X >= -0.01f && offset.Y >= -0.01f, "background composition fits viewport " + size);
            }

            // Animation & sound routing: reuse old animations, no attack animation for PinkGhost.
            var animationRouting = typeof(PinkGhost).Assembly.GetType("FunnyFriends.PinkAnimationPatch")!;
            var resolveAnimation = AccessTools.Method(animationRouting, "Resolve");
            Check(resolveAnimation.Invoke(null, [ModelDb.Monster<PinkGhost>(), "Attack"]) == null, "ghost has no attack animation");
            Check(resolveAnimation.Invoke(null, [ModelDb.Monster<PinkGhost>(), "Hit"]) == null, "ghost has no hit animation");
            Check(resolveAnimation.Invoke(null, [ModelDb.Monster<PinkGhost>(), "Cast"]) == null, "ghost cast trigger is not invented");
            Check(resolveAnimation.Invoke(null, [ModelDb.Monster<Pink>(), "Hit"]) != null && resolveAnimation.Invoke(null, [ModelDb.Monster<Pink>(), "Attack"]) != null, "Pink hurt and attack triggers use the imported animations");
            var sounds = typeof(PinkGhost).Assembly.GetType("FunnyFriends.PinkSounds")!;
            var soundRoute = AccessTools.Method(sounds, "ForTrigger");
            Check((string?)soundRoute.Invoke(null, [ModelDb.Monster<Pink>(), "Attack"]) == "pink_attack.wav", "Pink attacks route to the supplied attack sound");
            Check((string?)soundRoute.Invoke(null, [ModelDb.Monster<Pink>(), "Hit"]) == "pink_hurt.wav", "Pink hits route to the supplied hurt sound");
            Check(soundRoute.Invoke(null, [ModelDb.Monster<PinkGhost>(), "Attack"]) == null && soundRoute.Invoke(null, [ModelDb.Monster<PinkGhost>(), "Idle"]) == null, "ghost does not emit Pink attack/hurt sounds");

            // HP checks (normal & ToughEnemies ascension).
            var normalFight = await Fight(1, ascension: 0);
            Check(normalFight.Ghost.Creature.MaxHp == 267 && normalFight.Pink.Creature.MaxHp == 137, "normal HP: Ghost 267, Pink 137");
            var hasAscension = AccessTools.Method(typeof(RunManager), nameof(RunManager.HasAscension));
            harness.Patch(hasAscension, prefix: new HarmonyMethod(typeof(EngineStubs), nameof(EngineStubs.Yes)));
            try
            {
                var toughFight = await Fight(1, ascension: (int)AscensionLevel.ToughEnemies);
                Check(toughFight.Ghost.Creature.MaxHp == 282 && toughFight.Pink.Creature.MaxHp == 142, "ToughEnemies HP: Ghost 282, Pink 142");
            }
            finally { harness.Unpatch(hasAscension, HarmonyPatchType.Prefix, harness.Id); }

            // Pink 3-turn cycle & attack animation gating.
            var attackWait = AccessTools.Method(typeof(Pink).Assembly.GetType("FunnyFriends.PinkAnimationPatch")!, "WaitForAttack");
            harness.Patch(attackWait, prefix: new HarmonyMethod(typeof(PinkAttackProbe), nameof(PinkAttackProbe.Hold)));
            try
            {
                var pinkFight = await Fight(1);
                var player = pinkFight.Run.Players[0];
                var target = player.Creature;
                await CreatureCmd.SetMaxAndCurrentHp(target, 500);

                // Turn 1: 16 damage
                Check(pinkFight.Pink.NextMove.Id == "STRIKE", "Pink turn 1 is 16-damage strike");
                PinkAttackProbe.Gate = new TaskCompletionSource();
                int beforeHp = target.CurrentHp;
                var strikeTask = pinkFight.Pink.PerformMove();
                Check(!strikeTask.IsCompleted && target.CurrentHp == beforeHp, "Pink strike waits for attack animation");
                PinkAttackProbe.Gate.SetResult();
                await strikeTask;
                Check(target.CurrentHp == beforeHp - 16, "Pink turn 1 deals 16 damage");

                // Turn 2: CrossBomb status card to hand
                pinkFight.Pink.RollMove([target]);
                Check(pinkFight.Pink.NextMove.Id == "CROSS_BOMB" && pinkFight.Pink.NextMove.Intents.Single() is StatusIntent { CardCount: 1 }, "Pink turn 2 intends StatusIntent(1)");
                await pinkFight.Pink.PerformMove();
                Check(player.PlayerCombatState!.Hand.Cards.Single() is CrossBomb, "Pink turn 2 adds CrossBomb to hand");

                // Turn 3: 3x3 attack
                pinkFight.Pink.RollMove([target]);
                Check(pinkFight.Pink.NextMove.Id == "TRIPLE_ATTACK" && pinkFight.Pink.NextMove.Intents.Single() is MultiAttackIntent { Repeats: 3 }, "Pink turn 3 intends 3x3");
                PinkAttackProbe.Gate = new TaskCompletionSource();
                beforeHp = target.CurrentHp;
                var tripleTask = pinkFight.Pink.PerformMove();
                Check(!tripleTask.IsCompleted && target.CurrentHp == beforeHp, "Pink 3x3 waits for attack animation");
                PinkAttackProbe.Gate.SetResult();
                await tripleTask;
                Check(target.CurrentHp == beforeHp - 9, "Pink turn 3 deals 3x3 = 9 damage");

                // Turn 4 loops back to Turn 1
                pinkFight.Pink.RollMove([target]);
                Check(pinkFight.Pink.NextMove.Id == "STRIKE", "Pink loops back to STRIKE on turn 4");
            }
            finally { harness.Unpatch(attackWait, HarmonyPatchType.Prefix, harness.Id); }

            // Ghost 4-turn cycle (including multiplayer heal scaling).
            foreach (int players in new[] { 1, 2, 4 })
            {
                var (run, _, ghost, pink) = await Fight(players);
                var targets = run.Players.Select(p => p.Creature).ToArray();
                foreach (var t in targets) await CreatureCmd.SetMaxAndCurrentHp(t, 500);

                // Turn 1: 22 block to self and Pink
                Check(ghost.NextMove.Id == "DEFEND" && ghost.NextMove.Intents.Single() is DefendIntent, $"Ghost turn 1 is DEFEND (players={players})");
                await ghost.PerformMove();
                Check(ghost.Creature.Block == 22 && pink.Creature.Block == 22, $"Ghost turn 1 grants 22 block to self and Pink (players={players})");

                // Turn 2: 7 damage + 2 Weak
                ghost.RollMove(targets);
                Check(ghost.NextMove.Id == "WEAK_ATTACK" && ghost.NextMove.Intents.OfType<SingleAttackIntent>().Any() && ghost.NextMove.Intents.OfType<DebuffIntent>().Any(), $"Ghost turn 2 is 7 dmg + Weak (players={players})");
                await ghost.PerformMove();
                Check(targets.All(t => t.CurrentHp == 493 && t.GetPower<WeakPower>()?.Amount == 2), $"Ghost turn 2 deals 7 damage and applies 2 Weak (players={players})");

                // Turn 3: 1x3 + 1 Strength to self and Pink
                ghost.RollMove(targets);
                Check(ghost.NextMove.Id == "STRENGTH_ATTACK" && ghost.NextMove.Intents.OfType<MultiAttackIntent>().Single().Repeats == 3 && ghost.NextMove.Intents.OfType<BuffIntent>().Any(), $"Ghost turn 3 is 1x3 + Strength (players={players})");
                await ghost.PerformMove();
                Check(targets.All(t => t.CurrentHp == 490) && ghost.Creature.GetPower<StrengthPower>()?.Amount == 1 && pink.Creature.GetPower<StrengthPower>()?.Amount == 1, $"Ghost turn 3 deals 1x3 and gives 1 Strength to self and Pink (players={players})");

                // Turn 4: Heal Pink 30 * playerCount
                ghost.RollMove(targets);
                Check(ghost.NextMove.Id == "HEAL_PINK" && ghost.NextMove.Intents.Single() is HealIntent, $"Ghost turn 4 is HEAL_PINK (players={players})");
                await CreatureCmd.SetCurrentHp(pink.Creature, 1);
                int expectedHp = Math.Min(pink.Creature.MaxHp, 1 + 30 * players);
                await ghost.PerformMove();
                Check(pink.Creature.CurrentHp == expectedHp, $"Ghost turn 4 heals Pink by 30*{players} (players={players})");

                // Turn 5: Loops back to DEFEND
                ghost.RollMove(targets);
                Check(ghost.NextMove.Id == "DEFEND", $"Ghost loops back to DEFEND (players={players})");
            }

            // Ghost Intangible while Pink is alive, loses it when Pink dies, summons half-HP Pink next turn and regains Intangible.
            {
                var (run, state, ghost, pink) = await Fight(1);
                var player = run.Players[0].Creature;
                Check(ghost.Creature.HasPower<PinkIntangiblePower>(), "Ghost starts with PinkIntangiblePower while Pink is alive");
                await CreatureCmd.Damage(Context, ghost.Creature, 50, ValueProp.Move, player, null, null);
                Check(ghost.Creature.CurrentHp == 266, "Ghost takes only 1 damage while Pink is alive");

                // Debuffs received by Ghost are halved (rounded up) while Pink is alive; buffs are unchanged
                await PowerCmd.Apply<PoisonPower>(Context, ghost.Creature, 5, player, null);
                Check(ghost.Creature.GetPower<PoisonPower>()?.Amount == 3, "Ghost halves incoming odd debuff rounding up (5 -> 3 Poison)");
                await PowerCmd.Apply<PoisonPower>(Context, ghost.Creature, 4, player, null);
                Check(ghost.Creature.GetPower<PoisonPower>()?.Amount == 5, "Ghost halves incoming even debuff (4 -> +2 Poison)");
                await PowerCmd.Apply<WeakPower>(Context, ghost.Creature, 1, player, null);
                Check(ghost.Creature.GetPower<WeakPower>()?.Amount == 1, "Ghost keeps 1-stack debuff at 1 (ceil(1/2) = 1)");
                await PowerCmd.Apply<StrengthPower>(Context, ghost.Creature, -5, player, null);
                Check(ghost.Creature.GetPower<StrengthPower>()?.Amount == -3, "Ghost halves negative Strength debuff rounding up (-5 -> -3)");
                await PowerCmd.Apply<StrengthPower>(Context, ghost.Creature, 3, ghost.Creature, null);
                Check(ghost.Creature.GetPower<StrengthPower>() == null, "Ghost does not halve incoming positive buffs (+3 cancels -3)");

                // Kill Pink
                await CreatureCmd.Kill(pink.Creature);
                Check(pink.Creature.IsDead && !ghost.Creature.HasPower<PinkIntangiblePower>(), "Ghost loses Intangible immediately when Pink dies");
                await PowerCmd.Apply<PoisonPower>(Context, ghost.Creature, 5, player, null);
                Check(ghost.Creature.GetPower<PoisonPower>()?.Amount == 10, "Ghost receives full debuff stacks after Pink dies (+5 Poison)");
                await CreatureCmd.Damage(Context, ghost.Creature, 50, ValueProp.Move, player, null, null);
                Check(ghost.Creature.CurrentHp == 216, "Ghost takes full damage when Pink is dead");

                // Ghost executes Turn 1 (DEFEND), then next turn intends SUMMON
                await ghost.PerformMove();
                ghost.RollMove([player]);
                Check(ghost.NextMove.Id == "SUMMON" && ghost.NextMove.Intents.Single() is SummonIntent, "Ghost intends SUMMON on the turn after Pink dies");

                await ghost.PerformMove();
                var revivedPink = state.Enemies.FirstOrDefault(c => c.Monster is Pink && c.IsAlive);
                Check(revivedPink != null, "Ghost summons a living Pink");
                Check(revivedPink!.CurrentHp == (int)Math.Ceiling(revivedPink.MaxHp / 2m), "Revived Pink has half of its MaxHp");
                Check(ghost.Creature.HasPower<PinkIntangiblePower>(), "Ghost regains Intangible after summoning Pink");
                await CreatureCmd.Damage(Context, ghost.Creature, 50, ValueProp.Unblockable | ValueProp.Move, player, null, null);
                Check(ghost.Creature.CurrentHp == 215, "Ghost damage is capped at 1 again after summoning Pink");

                // After SUMMON, Ghost resumes Turn 2 (WEAK_ATTACK)
                ghost.RollMove([player]);
                Check(ghost.NextMove.Id == "WEAK_ATTACK", "Ghost resumes cycle at WEAK_ATTACK after summoning Pink");
            }

            // CrossBomb & PinkStasisPower (singleplayer & multiplayer)
            {
                var (run, state, ghost, pink) = await Fight(2);
                var p1 = run.Players[0];
                var p2 = run.Players[1];
                await CreatureCmd.SetMaxAndCurrentHp(p1.Creature, 200);
                await CreatureCmd.SetMaxAndCurrentHp(p2.Creature, 200);

                var p1Bomb1 = state.CreateCard<CrossBomb>(p1);
                var p1Left = state.CreateCard<Pressure>(p1);
                var p1Mid = state.CreateCard<SnakeDoesNotBite>(p1);
                var p1Right = state.CreateCard<Pressure>(p1);
                await CardPileCmd.Add(p1Bomb1, PileType.Hand);
                await CardPileCmd.Add(p1Left, PileType.Hand);
                await CardPileCmd.Add(p1Mid, PileType.Hand);
                await CardPileCmd.Add(p1Right, PileType.Hand);

                Check(p1Bomb1.Type == CardType.Status && p1Bomb1.Rarity == CardRarity.Status && p1Bomb1.Keywords.Contains(CardKeyword.Unplayable) && p1Bomb1.HasTurnEndInHandEffect,
                    "CrossBomb has Status type/rarity, Unplayable keyword, and turn-end effect");

                // First trigger for p1: stasises p1Left and p1Right (excludes self p1Bomb1!)
                await TriggerTurnEndInHand(p1Bomb1);
                var stasis = pink.Creature.GetPower<PinkStasisPower>();
                Check(stasis != null && stasis.Amount == 2 && stasis.StasisedCards.SequenceEqual([p1Left, p1Right]),
                    "CrossBomb stasises leftmost and rightmost other cards onto Pink");
                Check(p1.PlayerCombatState!.Hand.Cards.SequenceEqual([p1Bomb1, p1Mid]),
                    "Middle card and CrossBomb remain in hand");
                var rawExtraTips = (IEnumerable<IHoverTip>)AccessTools.Property(typeof(PinkStasisPower), "ExtraHoverTips").GetValue(stasis)!;
                var dedupedTips = IHoverTip.RemoveDupes(rawExtraTips).OfType<CardHoverTip>().ToArray();
                Check(dedupedTips.Length == 2 && dedupedTips.Select(t => t.Card).SequenceEqual([p1Left, p1Right]),
                    "PinkStasisPower hover tips preserve duplicate card previews through RemoveDupes");

                // Second trigger for p1 while already having stasised cards: deals 4 damage
                int p1HpBefore = p1.Creature.CurrentHp;
                await TriggerTurnEndInHand(p1Bomb1);
                Check(p1.Creature.CurrentHp == p1HpBefore - 4,
                    "CrossBomb deals 4 damage when player already has stasised cards");

                // Multiplayer: p2 has 1 other card -> stasises that 1 card (not blocked by p1's stasis)
                var p2Bomb = state.CreateCard<CrossBomb>(p2);
                var p2Only = state.CreateCard<Pressure>(p2);
                await CardPileCmd.Add(p2Bomb, PileType.Hand);
                await CardPileCmd.Add(p2Only, PileType.Hand);
                int p2HpBefore = p2.Creature.CurrentHp;
                await TriggerTurnEndInHand(p2Bomb);
                Check(p2.Creature.CurrentHp == p2HpBefore && stasis!.Amount == 3 && stasis.HasCardsFor(p2),
                    "Multiplayer teammate can stasis their own card independently and single-card hand stasises once");

                // Kill Pink -> all stasised cards return to their respective owners' hands!
                await CreatureCmd.Kill(pink.Creature);
                Check(p1.PlayerCombatState!.Hand.Cards.Contains(p1Left) && p1.PlayerCombatState!.Hand.Cards.Contains(p1Right),
                    "Killing Pink returns p1's stasised cards to p1's hand");
                Check(p2.PlayerCombatState!.Hand.Cards.Contains(p2Only),
                    "Killing Pink returns p2's stasised card to p2's hand");

                // When Pink does not exist -> CrossBomb directly deals 4 damage!
                p1HpBefore = p1.Creature.CurrentHp;
                await TriggerTurnEndInHand(p1Bomb1);
                Check(p1.Creature.CurrentHp == p1HpBefore - 4,
                    "CrossBomb directly deals 4 damage when Pink does not exist");
            }
        }
        finally
        {
            harness.Unpatch(running, HarmonyPatchType.Prefix, harness.Id);
            AccessTools.Field(typeof(CombatManager), "_turnState").SetValue(CombatManager.Instance, null);
            MegaCrit.Sts2.Core.Context.LocalContext.NetId = previousLocalId;
        }
    }
}

static class PinkAttackProbe
{
    internal static TaskCompletionSource Gate = new();
    public static bool Hold(ref Task __result) { __result = Gate.Task; return false; }
}
