using Godot;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace FunnyFriends;

internal static class PinkSounds
{
    internal const string Mew = "pink_mew.wav";
    internal const string Hurt = "pink_hurt.wav";
    internal const string Attack = "pink_attack.wav";
    internal const string Dog = "snd_pombark.wav";
    private static readonly Dictionary<string, AudioStreamWav> Streams = [];
    private static readonly HashSet<string> Failed = [];

    internal static string? ForTrigger(MonsterModel? monster, string trigger)
        => (monster, trigger) switch { (Pink, "Hit") => Hurt, (Pink, "Attack") => Attack, _ => null };

    internal static void Play(string cue)
    {
        if (TestMode.IsOn || Failed.Contains(cue) || NCombatRoom.Instance is not { } room) return;
        // Audio is local presentation only. Never await it, advance RNG, send a message, or let
        // an unavailable audio device/asset interrupt a synchronized gameplay operation.
        try
        {
            string nodeName = "FunnyFriends_" + cue.Replace('.', '_');
            var player = room.GetNodeOrNull<AudioStreamPlayer>(nodeName);
            if (player == null)
            {
                if (!Streams.TryGetValue(cue, out var stream))
                {
                    stream = AudioStreamWav.LoadFromBuffer(Godot.FileAccess.GetFileAsBytes("res://FunnyFriends/pink/audio/" + cue));
                    stream.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
                    Streams.Add(cue, stream);
                }
                player = new AudioStreamPlayer { Name = nodeName, Stream = stream, MaxPolyphony = 8 };
                room.AddChild(player);
                var tree = room.GetTree();
                var audio = player;
                tree.ProcessFrame += UpdateVolume;
                audio.TreeExiting += () => tree.ProcessFrame -= UpdateVolume;
                void UpdateVolume()
                {
                    if (GodotObject.IsInstanceValid(audio)) SetVolume(audio);
                }
            }
            SetVolume(player);
            player.Play();
        }
        catch (Exception error)
        {
            Failed.Add(cue);
            Main.Log.Warn($"Pink sound unavailable ({cue}): {error.Message}");
        }
    }

    private static void SetVolume(AudioStreamPlayer player)
    {
        var settings = SaveManager.Instance.SettingsSave;
        player.VolumeLinear = settings.VolumeMaster * settings.VolumeSfx;
    }
}
