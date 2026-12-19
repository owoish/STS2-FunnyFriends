using System.Reflection;
using System.Runtime.CompilerServices;
using FunnyFriends;

internal static class PortraitCompatibilityChecks
{
    internal static void Run()
    {
        var patch = typeof(Ed).Assembly.GetType("FunnyFriends.RegentPortraitCompatibility")!;
        var finalizer = patch.GetMethod("Finalizer", BindingFlags.Static | BindingFlags.NonPublic)!;
        Exception? Handle(Exception? error) => (Exception?)finalizer.Invoke(null, [error]);

        try
        {
            regentCardsAnimeRework.PortraitPatch.RestoreDefaultState();
            throw new InvalidOperationException("Fixture failed to throw");
        }
        catch (ObjectDisposedException error)
        {
            if (Handle(error) != null) throw new Exception("Known portrait exception was not contained");
        }

        var unrelated = new ObjectDisposedException("UnrelatedObject");
        if (!ReferenceEquals(Handle(unrelated), unrelated) || Handle(null) != null)
            throw new Exception("Portrait compatibility changed unrelated execution");
        Console.WriteLine("PASS: disposed Regent portrait is contained without swallowing unrelated exceptions");
    }
}

// Matches the failing workshop postfix's stack frame without loading the workshop mod.
namespace regentCardsAnimeRework
{
    internal static class PortraitPatch
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RestoreDefaultState() => throw new ObjectDisposedException("Godot.CompressedTexture2D");
    }
}
