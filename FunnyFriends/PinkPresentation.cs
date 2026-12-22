using MegaCrit.Sts2.Core.TestSupport;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Saves;
using System.Runtime.CompilerServices;

namespace FunnyFriends;

internal static class PinkPresentation
{
    internal const string MusicPath = "res://FunnyFriends/pink/pink.ogg";
    private static readonly System.Reflection.FieldInfo? MusicProxyField =
        AccessTools.Field(typeof(NRunMusicController), "_proxy");
    private static readonly System.Reflection.FieldInfo? StopMusicCallbackField =
        AccessTools.Field(typeof(NRunMusicController), "_stopMusic");

    // Stop only the currently playing FMOD music event without calling NRunMusicController.StopMusic(),
    // which unloads the Act FMOD banks and clears _currentTrack (causing native FMOD crashes on later UpdateTrack calls).
    internal static void PauseNativeMusic(NRunMusicController? controller)
    {
        if (TestMode.IsOn || controller is null || !GodotObject.IsInstanceValid(controller))
            return;

        if (MusicProxyField?.GetValue(controller) is GodotObject proxy
            && GodotObject.IsInstanceValid(proxy)
            && StopMusicCallbackField?.GetValue(null) is StringName stopMusic)
        {
            proxy.Call(stopMusic);
        }
    }

    internal static void StartMusic(NRunMusicController controller)
    {
        if (TestMode.IsOn) return;
        PauseNativeMusic(controller);
        StopMusic(controller);
        // Load bytes directly: source .ogg does not need Godot editor import metadata.
        var stream = AudioStreamOggVorbis.LoadFromBuffer(Godot.FileAccess.GetFileAsBytes(MusicPath));
        stream.Loop = true;
        var settings = SaveManager.Instance.SettingsSave;
        var audio = new AudioStreamPlayer { Name = "FunnyFriendsPinkMusic", Stream = stream, VolumeLinear = settings.VolumeMaster * settings.VolumeBgm };
        controller.AddChild(audio);
        if (NCombatRoom.Instance is { } ownerRoom)
        {
            void OwnerExited()
            {
                if (GodotObject.IsInstanceValid(controller)
                    && ReferenceEquals(controller.GetNodeOrNull<AudioStreamPlayer>("FunnyFriendsPinkMusic"), audio))
                    StopMusic(controller);
            }
            ownerRoom.TreeExiting += OwnerExited;
            audio.TreeExiting += () =>
            {
                if (GodotObject.IsInstanceValid(ownerRoom)) ownerRoom.TreeExiting -= OwnerExited;
            };
        }
        // Respect changes made in the settings menu during the fight, without touching gameplay.
        var tree = controller.GetTree();
        tree.ProcessFrame += UpdateVolume;
        audio.TreeExiting += () => tree.ProcessFrame -= UpdateVolume;
        void UpdateVolume()
        {
            if (GodotObject.IsInstanceValid(audio)) audio.VolumeLinear = settings.VolumeMaster * settings.VolumeBgm;
        }
        audio.Play();
    }
    internal static void StopMusic(NRunMusicController controller)
    {
        if (controller.GetNodeOrNull<AudioStreamPlayer>("FunnyFriendsPinkMusic") is not { } audio) return;
        audio.Stop();
        controller.RemoveChild(audio);
        audio.QueueFree();
    }
}

[HarmonyPatch(typeof(NRunMusicController), nameof(NRunMusicController.PlayCustomMusic))]
internal static class PinkMusicPatch
{
    private static bool Prefix(NRunMusicController __instance, string customMusic)
    {
        if (customMusic != PinkPresentation.MusicPath) return true;
        PinkPresentation.StartMusic(__instance);
        return false;
    }
}

[HarmonyPatch]
internal static class StopPinkMusicPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        => [AccessTools.Method(typeof(NRunMusicController), nameof(NRunMusicController.StopCustomMusic)), AccessTools.Method(typeof(NRunMusicController), nameof(NRunMusicController.StopMusic))];
    private static void Prefix(NRunMusicController __instance)
    {
        if (TestMode.IsOff) PinkPresentation.StopMusic(__instance);
    }
}

[HarmonyPatch(typeof(CombatRoom), nameof(CombatRoom.Exit))]
internal static class PinkMusicRoomExitPatch
{
    private static void Prefix(CombatRoom __instance)
    {
        if (TestMode.IsOff && __instance.CombatState.Encounter is PinkBoss
            && NRunMusicController.Instance is { } controller)
            controller.StopCustomMusic();
    }
}

[HarmonyPatch(typeof(NCreature), nameof(NCreature.SetAnimationTrigger))]
internal static class PinkAnimationPatch
{
    private sealed class Playback { public bool Connected; }
    private static readonly ConditionalWeakTable<NCreature, Playback> Playbacks = new();

    internal static async Task WaitForAttack(Creature creature)
    {
        if (TestMode.IsOn || creature.GetCreatureNode()?.Visuals.Body is not AnimatedSprite2D sprite
            || sprite.Animation != "attack" || !sprite.IsPlaying()) return;
        var completion = new TaskCompletionSource();
        void Finish() => completion.TrySetResult();
        sprite.AnimationFinished += Finish;
        sprite.TreeExiting += Finish;
        try { await completion.Task; }
        finally
        {
            if (GodotObject.IsInstanceValid(sprite))
            {
                sprite.AnimationFinished -= Finish;
                sprite.TreeExiting -= Finish;
            }
        }
    }

    // A null result means that this mod leaves the native trigger entirely alone.
    internal static (string Key, float Scale)? Resolve(MonsterModel? monster, string trigger)
        => (monster, trigger) switch
        {
            (Pink, "Idle") => ("pink_idle", 5f),
            (Pink, "Attack") => ("pink_attack", 2.5f),
            (Pink, "Hit") => ("pink_hurt", 2.5f),
            (PinkGhost, "Idle") => ("ghost_idle", 348f / 84f),
            _ => null
        };

    private static void Postfix(NCreature __instance, string trigger)
    {
        if (PinkSounds.ForTrigger(__instance.Entity.Monster, trigger) is { } cue) PinkSounds.Play(cue);
        var spec = Resolve(__instance.Entity.Monster, trigger);
        // In particular, an unexpected ghost Attack goes through the native method above;
        // no invented attack animation or replacement gameplay is supplied here.
        if (spec == null || TestMode.IsOn || __instance.Visuals.Body is not AnimatedSprite2D sprite) return;
        var playback = Playbacks.GetValue(__instance, _ => new Playback());
        if (!playback.Connected)
        {
            playback.Connected = true;
            // A single completion handler belongs to the actual player. Interrupted clips do not
            // leave old timers behind, so a previous hit/attack can never reset a later animation.
            sprite.AnimationFinished += () =>
            {
                if (GodotObject.IsInstanceValid(__instance) && sprite.IsInsideTree() && __instance.Entity.IsAlive)
                    __instance.SetAnimationTrigger("Idle");
            };
        }
        var animationName = spec.Value.Key[(spec.Value.Key.IndexOf('_') + 1)..];
        sprite.Stop();
        sprite.Play(animationName);
        var texture = sprite.SpriteFrames.GetFrameTexture(animationName, 0);
        sprite.Scale = Vector2.One * spec.Value.Scale;
        sprite.Position = new Vector2(0, -texture.GetHeight() * spec.Value.Scale / 2);
    }
}

[HarmonyPatch(typeof(NCreature), nameof(NCreature.StartReviveAnim))]
internal static class PinkReviveAnimationPatch
{
    private static void Postfix(NCreature __instance)
    {
        if (__instance.Entity.Monster is PinkMonster && TestMode.IsOff) __instance.SetAnimationTrigger("Idle");
    }
}
