using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Models.Dread;

namespace FunnyFriends;

public sealed class PinkDominion : DominionModel, ICustomModel
{
    public override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromAffliction<PinkDog>();

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (!player.Creature.IsAlive) return;

        var dog = ModelDb.Affliction<PinkDog>();
        var eligible = PileType.Hand.GetPile(player).Cards
            .Where(card => dog.CanAfflict(card) && card.CanPlay())
            .ToArray();
        if (eligible.Length == 0) return;

        var selected = eligible[player.RunState.Rng.CombatCardSelection.NextInt(eligible.Length)];
        if (await CardCmd.Afflict<PinkDog>(selected, 1) != null && LocalContext.IsMe(player))
            PinkSounds.Play(PinkSounds.Dog);
    }
}

public sealed class PinkDog : AfflictionModel, ICustomModel
{
    public override bool HasExtraCardText => true;
    public override bool CanAfflictUnplayableCards => false;

    public override async Task BeforeCardPlayed(CardPlay play)
    {
        var marked = Card;
        if (play.Player != marked.Owner) return;

        if (play.Card == marked)
        {
            CardCmd.ClearAffliction(marked);
            return;
        }

        if (marked.Pile?.Type != PileType.Hand) return;

        // Consume the mark before HP-loss hooks can trigger another card play.
        CardCmd.ClearAffliction(marked);
        if (LocalContext.IsMe(play.Player)) PinkSounds.Play(PinkSounds.Dog);
        await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(), play.Player.Creature, 2,
            ValueProp.Unblockable | ValueProp.Unpowered, null, null);
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && participants.Contains(Card.Owner.Creature))
            CardCmd.ClearAffliction(Card);
        return Task.CompletedTask;
    }
}
