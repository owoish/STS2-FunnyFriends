using System.Diagnostics;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace FunnyFriends;

[HarmonyPatch(typeof(NCard), nameof(NCard.UpdateVisuals))]
internal static class RegentPortraitCompatibility
{
    // The portrait postfix runs during synchronized PlayCardAction, before the card
    // effect. A cosmetic failure here must not cause only one peer to skip the play.
    private static Exception? Finalizer(Exception? __exception)
    {
        if (__exception is not ObjectDisposedException) return __exception;
        foreach (var frame in new StackTrace(__exception).GetFrames())
        {
            var method = frame.GetMethod();
            if (method?.DeclaringType?.FullName != "regentCardsAnimeRework.PortraitPatch"
                || method.Name != "RestoreDefaultState") continue;

            if (!_logged)
            {
                _logged = true;
                Main.Log.Warn("Ignored RegentCardsAnimeRework's disposed portrait while refreshing card visuals.");
            }
            return null;
        }
        return __exception;
    }

    private static bool _logged;
}
