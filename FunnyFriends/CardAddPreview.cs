using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace FunnyFriends;

internal static class CardAddPreview
{
    private static bool _logged;

    internal static void Show(CardPileAddResult result, float time = 1.2f, CardPreviewStyle style = CardPreviewStyle.HorizontalLayout)
    {
        try
        {
            CardCmd.PreviewCardPileAdd(result, time, style);
        }
        catch (Exception error)
        {
            // The card is already added. A local preview failure must not abort the next game action.
            if (_logged) return;
            _logged = true;
            Main.Log.Warn($"Card add preview failed: {error}");
        }
    }

    internal static void Show(IReadOnlyList<CardPileAddResult> results, float time = 1.2f, CardPreviewStyle style = CardPreviewStyle.HorizontalLayout)
    {
        foreach (var result in results)
            Show(result, time, style);
    }
}
